using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Mail;
using System.Net.Mime;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Data.Enums;
using Jellyfin.Database.Implementations.Enums;
using JellyfinNewsletter.Configuration;
using MediaBrowser.Controller;
using MediaBrowser.Controller.Drawing;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Drawing;
using MediaBrowser.Model.Entities;
using MediaNewsletter.Core;
using Microsoft.Extensions.Logging;

namespace JellyfinNewsletter
{
    /// <summary>What was sent last (kept as JSON in the plugin's data folder).</summary>
    public sealed class SendState
    {
        public DateTimeOffset? LastSentUtc { get; set; }
        /// <summary>The planned slot (server local time) the last scheduled send was for.</summary>
        public DateTime? LastSlot { get; set; }
        public int LastEntries { get; set; }
        public int LastRecipients { get; set; }
        public string LastError { get; set; } = "";
        public DateTimeOffset? LastTestAt { get; set; }
        public string LastTestResult { get; set; } = "";
        public bool LastTestOk { get; set; }
    }

    /// <summary>Collects new titles from Jellyfin, builds the email and sends it (by email and Telegram).</summary>
    public sealed class NewsletterService
    {
        readonly ILibraryManager library;
        readonly IImageProcessor images;
        readonly IServerApplicationHost host;
        readonly ILogger<NewsletterService> log;

        static readonly object StateLock = new object();
        static readonly SemaphoreSlim RunLock = new SemaphoreSlim(1, 1);
        static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions { WriteIndented = true };

        const int PosterWidth = 180;

        public NewsletterService(ILibraryManager library, IImageProcessor images, IServerApplicationHost host, ILogger<NewsletterService> log)
        {
            this.library = library;
            this.images = images;
            this.host = host;
            this.log = log;
        }

        static PluginConfiguration Config => Plugin.Instance?.Configuration ?? new PluginConfiguration();

        static string StatePath
        {
            get
            {
                var dir = Plugin.Instance?.DataFolderPath ?? Path.GetTempPath();
                Directory.CreateDirectory(dir);
                return Path.Combine(dir, "state.json");
            }
        }

        public SendState ReadState() => LoadState(log);

        public void WriteState(SendState s) => SaveState(s);

        static SendState LoadState(ILogger logger)
        {
            lock (StateLock)
            {
                try { return File.Exists(StatePath) ? JsonSerializer.Deserialize<SendState>(File.ReadAllText(StatePath), JsonOptions) ?? new SendState() : new SendState(); }
                catch (Exception e) { logger?.LogWarning("Newsletter: can't read {Path}: {Error}", StatePath, e.Message); return new SendState(); }
            }
        }

        static void SaveState(SendState s)
        {
            lock (StateLock)
            {
                var tmp = StatePath + ".tmp";
                File.WriteAllText(tmp, JsonSerializer.Serialize(s, JsonOptions));
                File.Move(tmp, StatePath, true);
            }
        }

        public string ServerName(PluginConfiguration o) =>
            string.IsNullOrWhiteSpace(o.ServerName) ? (string.IsNullOrWhiteSpace(host.FriendlyName) ? "Jellyfin" : host.FriendlyName) : o.ServerName.Trim();

        public Issue NewIssue(PluginConfiguration o, SendState state, DateTimeOffset now)
        {
            var s = new Strings(o.Language);
            var since = state.LastSentUtc ?? now.AddDays(-Math.Max(1, o.LookbackDays));
            return new Issue
            {
                Title = string.IsNullOrWhiteSpace(o.Title) ? s.DefaultTitle : o.Title,
                Intro = string.IsNullOrWhiteSpace(o.Intro) ? s.DefaultIntro : o.Intro,
                ServerUrl = (o.ServerUrl ?? "").Trim(),
                ServerName = ServerName(o),
                Language = o.Language,
                MaxEntries = o.MaxEntries,
                HideOverviewsAbove = o.HideOverviewsAbove,
                Since = since,
                Until = now,
                Theme = o.Theme,
                Server = ServerKind.Jellyfin
            };
        }

        /// <summary>Film and series library names on this server (for the settings page).</summary>
        public List<string> LibraryNames() =>
            (library.GetVirtualFolders() ?? new List<VirtualFolderInfo>())
                .Where(f => IsVideoLibrary(f.CollectionType))
                .Select(f => f.Name).ToList();

        static bool IsVideoLibrary(CollectionTypeOptions? ct) =>
            ct == null || ct == CollectionTypeOptions.movies || ct == CollectionTypeOptions.tvshows || ct == CollectionTypeOptions.mixed;

        /// <summary>Typed library names that don't exist on the server.</summary>
        public List<string> UnknownLibraries(PluginConfiguration o)
        {
            var names = new HashSet<string>(LibraryNames(), StringComparer.OrdinalIgnoreCase);
            return SplitLibraries(o.Libraries).Where(n => !names.Contains(n)).ToList();
        }

        static List<string> SplitLibraries(string text) =>
            (text ?? "").Split(new[] { ',', ';', '\n' }).Select(t => t.Trim()).Where(t => t.Length > 0).ToList();

        /// <summary>Films and episodes added in (since, until] in the chosen libraries, as newsletter entries.</summary>
        public List<Entry> Collect(PluginConfiguration o, Issue issue)
        {
            var sw = Stopwatch.StartNew();
            var wanted = new HashSet<string>(SplitLibraries(o.Libraries), StringComparer.OrdinalIgnoreCase);
            var parents = new List<Guid>();
            foreach (var f in library.GetVirtualFolders() ?? new List<VirtualFolderInfo>())
            {
                if (!IsVideoLibrary(f.CollectionType)) continue;
                if (wanted.Count > 0 && !wanted.Contains(f.Name)) continue;
                if (Guid.TryParse(f.ItemId, out var g) && g != Guid.Empty) parents.Add(g);
            }
            var types = new List<BaseItemKind>();
            if (o.IncludeMovies) types.Add(BaseItemKind.Movie);
            if (o.IncludeSeries) types.Add(BaseItemKind.Episode);
            if (parents.Count == 0 || types.Count == 0) return new List<Entry>();

            var since = issue.Since.UtcDateTime;
            var until = issue.Until.UtcDateTime;
            var items = library.GetItemList(new InternalItemsQuery
            {
                IncludeItemTypes = types.ToArray(),
                Recursive = true,
                IsVirtualItem = false,
                AncestorIds = parents.ToArray(),
                MinDateCreated = since,
                OrderBy = new[] { (ItemSortBy.DateCreated, SortOrder.Descending) }
            }).Where(i => Utc(i.DateCreated) > since && Utc(i.DateCreated) <= until).ToList();

            var news = items.Select(i => ToNewItem(i, since)).Where(n => n != null).ToList();
            var entries = Grouper.Group(news, new Strings(o.Language));
            log.LogInformation("Newsletter: {Titles} titles added since {Since:u} -> {Entries} entries ({Ms} ms)", news.Count, issue.Since, entries.Count, sw.ElapsedMilliseconds);
            return entries;
        }

        /// <summary>Jellyfin stores DateCreated in UTC; treat an unspecified kind as UTC.</summary>
        static DateTime Utc(DateTime d) => d.Kind == DateTimeKind.Local ? d.ToUniversalTime() : DateTime.SpecifyKind(d, DateTimeKind.Utc);

        static string IdText(Guid id) => id.ToString("N", CultureInfo.InvariantCulture);

        static NewItem ToNewItem(BaseItem i, DateTime sinceUtc)
        {
            var n = new NewItem
            {
                Id = IdText(i.Id),
                Name = i.Name ?? "",
                Year = i.ProductionYear,
                DateCreated = new DateTimeOffset(Utc(i.DateCreated)),
                Genres = i.Genres ?? Array.Empty<string>(),
                Overview = i.Overview ?? "",
                RuntimeMinutes = i.RunTimeTicks.HasValue ? (int)(i.RunTimeTicks.Value / TimeSpan.TicksPerMinute) : 0,
                Rating = i.CommunityRating,
                OfficialRating = i.OfficialRating ?? ""
            };
            if (i is Episode ep)
            {
                var series = ep.Series;
                if (series == null) return null;
                n.IsEpisode = true;
                n.SeriesId = IdText(series.Id);
                n.SeriesName = series.Name ?? ep.SeriesName ?? "";
                n.SeriesOverview = series.Overview ?? "";
                n.SeriesGenres = series.Genres ?? Array.Empty<string>();
                n.SeriesYear = series.ProductionYear;
                n.SeriesRating = series.CommunityRating;
                n.SeriesIsNew = Utc(series.DateCreated) > sinceUtc;
                n.OfficialRating = series.OfficialRating ?? n.OfficialRating;
                n.Season = ep.ParentIndexNumber;
                n.Episode = ep.IndexNumber;
            }
            return n;
        }

        BaseItem ItemFor(string id) => Guid.TryParse(id, out var g) ? library.GetItemById(g) : null;

        /// <summary>
        /// Posters for the entries that will be shown: Embedded = JPEGs resized by Jellyfin (bytes per LinkId, referenced as
        /// cid:pN); FromTheServer = image URLs; Off = none. <paramref name="serverUrlOverride"/> is used by the browser preview.
        /// </summary>
        public async Task<Dictionary<string, byte[]>> PreparePostersAsync(PluginConfiguration o, Issue issue, IList<Entry> entries, CancellationToken ct,
            PosterMode? modeOverride = null, string serverUrlOverride = null)
        {
            var mode = modeOverride ?? o.Posters;
            var serverUrl = serverUrlOverride ?? o.ServerUrl;
            var bytes = new Dictionary<string, byte[]>();
            issue.Posters = new Dictionary<string, string>();
            if (mode == PosterMode.Off) return bytes;
            var sw = Stopwatch.StartNew();
            int fallback = 0;
            foreach (var e in entries.Take(issue.MaxEntries > 0 ? issue.MaxEntries : entries.Count))
            {
                ct.ThrowIfCancellationRequested();
                var item = ItemFor(e.LinkId);
                if (item == null || !item.HasImage(ImageType.Primary, 0)) continue;
                if (mode == PosterMode.Embedded)
                {
                    var data = await ResizeAsync(item).ConfigureAwait(false);
                    if (data != null)
                    {
                        bytes[e.LinkId] = data;
                        issue.Posters[e.LinkId] = "cid:" + Issue.PosterContentId(e.LinkId);
                        continue;
                    }
                    fallback++;
                }
                var url = Issue.PosterUrl(ServerKind.Jellyfin, serverUrl, e.LinkId, PosterWidth);
                if (url.Length > 0) issue.Posters[e.LinkId] = url;
            }
            log.LogInformation("Newsletter: posters {Mode}: {Embedded} embedded ({Kb} KB), {Linked} from the server, {Ms} ms", mode, bytes.Count,
                bytes.Values.Sum(b => b.Length) / 1024, issue.Posters.Count - bytes.Count, sw.ElapsedMilliseconds);
            if (fallback > 0) log.LogWarning("Newsletter: {Count} posters couldn't be resized and are loaded from the server instead", fallback);
            return bytes;
        }

        /// <summary>Poster JPEGs with captions for Telegram (always resized here, whatever the email's poster mode).</summary>
        async Task<List<(byte[] Jpeg, string Caption)>> TelegramPostersAsync(Issue issue, IList<Entry> entries, IDictionary<string, byte[]> already)
        {
            var list = new List<(byte[], string)>();
            foreach (var e in entries.Take(issue.MaxEntries > 0 ? issue.MaxEntries : entries.Count))
            {
                byte[] data = null;
                if (already != null) already.TryGetValue(e.LinkId, out data);
                if (data == null)
                {
                    var item = ItemFor(e.LinkId);
                    if (item == null || !item.HasImage(ImageType.Primary, 0)) continue;
                    data = await ResizeAsync(item).ConfigureAwait(false);
                }
                if (data != null) list.Add((data, TelegramFormat.Caption(e)));
            }
            return list;
        }

        /// <summary>Posts the issue to the Telegram chats; returns "" when off, else a short result.</summary>
        async Task<(string Text, bool Ok, bool AnySent)> SendTelegramAsync(PluginConfiguration o, Issue issue, IList<Entry> entries, Strings s, string preface,
            IDictionary<string, byte[]> posters, CancellationToken ct)
        {
            if (!o.TelegramEnabled) return ("", true, false);
            var chats = TelegramFormat.ParseChats(o.TelegramChats);
            if (string.IsNullOrWhiteSpace(o.TelegramToken) || chats.Count == 0)
                return ("Telegram: set the bot token and at least one chat id.", false, false);
            var sw = Stopwatch.StartNew();
            var messages = TelegramFormat.Messages(issue, entries, s, preface);
            var photos = o.TelegramPosters ? await TelegramPostersAsync(issue, entries, posters).ConfigureAwait(false) : new List<(byte[], string)>();
            var client = new TelegramClient(o.TelegramToken);
            var failed = await client.SendIssueAsync(chats, messages, photos, ct).ConfigureAwait(false);
            log.LogInformation("Newsletter: Telegram bot {Bot}: {Messages} messages + {Posters} posters to {Ok} of {Chats} chats in {Ms} ms{Failed}", TelegramFormat.MaskToken(o.TelegramToken),
                messages.Count, photos.Count, chats.Count - failed.Count, chats.Count, sw.ElapsedMilliseconds, failed.Count > 0 ? "; failed: " + string.Join("; ", failed) : "");
            var text = $"Telegram: {chats.Count - failed.Count} of {chats.Count} chats" + (failed.Count > 0 ? " (failed: " + string.Join("; ", failed) + ")" : "");
            return (text, failed.Count == 0, failed.Count < chats.Count);
        }

        async Task<byte[]> ResizeAsync(BaseItem item)
        {
            try
            {
                var options = new ImageProcessingOptions
                {
                    Item = item,
                    ItemId = item.Id,
                    Image = item.GetImageInfo(ImageType.Primary, 0),
                    ImageIndex = 0,
                    MaxWidth = PosterWidth,
                    Quality = 80,
                    SupportedOutputFormats = new[] { ImageFormat.Jpg }
                };
                // Jellyfin writes the resized image to its cache and returns the file
                var result = await images.ProcessImage(options).ConfigureAwait(false);
                if (!string.IsNullOrEmpty(result.Path) && File.Exists(result.Path) && (result.MimeType ?? "image/jpeg").Contains("jpeg", StringComparison.OrdinalIgnoreCase))
                {
                    var data = await File.ReadAllBytesAsync(result.Path).ConfigureAwait(false);
                    if (data.Length > 0 && data.Length < 400 * 1024) return data;
                }
            }
            catch (Exception e)
            {
                log.LogDebug("Newsletter: resizing the poster of {Name} failed: {Error}", item.Name, e.Message);
            }
            // the original file when it's already small
            try
            {
                var path = item.GetImagePath(ImageType.Primary, 0);
                if (!string.IsNullOrEmpty(path) && File.Exists(path) && new FileInfo(path).Length <= 250 * 1024
                    && (path.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".jpeg", StringComparison.OrdinalIgnoreCase)))
                    return await File.ReadAllBytesAsync(path).ConfigureAwait(false);
            }
            catch (Exception) { }
            return null;
        }

        public async Task<List<string>> SendAsync(PluginConfiguration o, IList<string> recipients, string subject, string html, string text, CancellationToken ct,
            IDictionary<string, byte[]> posters = null)
        {
            var failed = new List<string>();
            var fromAddress = string.IsNullOrWhiteSpace(o.FromAddress) ? o.SmtpUser : o.FromAddress.Trim();
            var fromName = string.IsNullOrWhiteSpace(o.FromName) ? ServerName(o) : o.FromName.Trim();
            if (string.IsNullOrWhiteSpace(o.SmtpHost) || string.IsNullOrWhiteSpace(fromAddress))
                throw new InvalidOperationException("Set SMTP Server and SMTP User (or From Address) first.");

            using (var client = new SmtpClient(o.SmtpHost.Trim(), o.SmtpPort))
            {
                client.EnableSsl = o.SmtpTls;
                client.DeliveryMethod = SmtpDeliveryMethod.Network;
                client.Timeout = 30000;
                if (!string.IsNullOrEmpty(o.SmtpUser))
                {
                    client.UseDefaultCredentials = false;
                    client.Credentials = new NetworkCredential(o.SmtpUser.Trim(), (o.SmtpPassword ?? "").Replace(" ", ""));
                }
                foreach (var to in recipients)
                {
                    ct.ThrowIfCancellationRequested();
                    try
                    {
                        using (var msg = new MailMessage())
                        {
                            msg.From = new MailAddress(fromAddress, fromName, Encoding.UTF8);
                            msg.To.Add(new MailAddress(to));
                            msg.Subject = subject;
                            msg.SubjectEncoding = Encoding.UTF8;
                            msg.BodyEncoding = Encoding.UTF8;
                            msg.AlternateViews.Add(AlternateView.CreateAlternateViewFromString(text, Encoding.UTF8, MediaTypeNames.Text.Plain));
                            var htmlView = AlternateView.CreateAlternateViewFromString(html, Encoding.UTF8, MediaTypeNames.Text.Html);
                            if (posters != null)
                            {
                                foreach (var kv in posters)
                                {
                                    // a new stream per message: one stream can't be read by two messages
                                    var res = new LinkedResource(new MemoryStream(kv.Value), MediaTypeNames.Image.Jpeg)
                                    {
                                        ContentId = Issue.PosterContentId(kv.Key),
                                        TransferEncoding = TransferEncoding.Base64
                                    };
                                    htmlView.LinkedResources.Add(res);
                                }
                            }
                            msg.AlternateViews.Add(htmlView);
                            await client.SendMailAsync(msg, ct).ConfigureAwait(false);
                            log.LogInformation("Newsletter: sent to {To}", Mask(to));
                        }
                    }
                    catch (OperationCanceledException) { throw; }
                    catch (Exception e)
                    {
                        var why = e.InnerException != null ? e.Message + " (" + e.InnerException.Message + ")" : e.Message;
                        log.LogWarning("Newsletter: sending to {To} failed: {Error}", Mask(to), why);
                        failed.Add(to + ": " + why);
                    }
                }
            }
            return failed;
        }

        /// <summary>"1 entry", "3 entries".</summary>
        public static string Count(int n, string one, string many) => n.ToString(CultureInfo.InvariantCulture) + " " + (n == 1 ? one : many);

        /// <summary>"liviu@pine.ro" → "li***@pine.ro" for the log.</summary>
        public static string Mask(string address)
        {
            int at = address.IndexOf('@');
            if (at <= 0) return "***";
            return address.Substring(0, Math.Min(2, at)) + "***" + address.Substring(at);
        }

        /// <summary>The next issue as HTML for the browser preview (posters loaded from <paramref name="baseUrl"/>).</summary>
        public async Task<string> PreviewHtmlAsync(string baseUrl, CancellationToken ct)
        {
            var o = Config;
            var s = new Strings(o.Language);
            var issue = NewIssue(o, ReadState(), DateTimeOffset.UtcNow);
            var entries = Collect(o, issue);
            await PreparePostersAsync(o, issue, entries, ct, o.Posters == PosterMode.Off ? PosterMode.Off : PosterMode.FromTheServer, baseUrl).ConfigureAwait(false);
            // with nothing new the template shows its "Nothing new in this period" line (and nothing would be sent)
            return Template.Html(issue, entries, s);
        }

        /// <summary>Builds and sends an issue to the recipients. Records it in the state unless it's a test.</summary>
        public async Task<(string Result, bool Ok)> RunAsync(bool test, DateTime? slot, CancellationToken ct)
        {
            await RunLock.WaitAsync(ct).ConfigureAwait(false);
            try { return await RunLockedAsync(Config, test, slot, ct).ConfigureAwait(false); }
            finally { RunLock.Release(); }
        }

        async Task<(string Result, bool Ok)> RunLockedAsync(PluginConfiguration o, bool test, DateTime? slot, CancellationToken ct)
        {
            var s = new Strings(o.Language);
            var state = ReadState();
            var now = DateTimeOffset.UtcNow;
            var issue = NewIssue(o, state, now);
            var entries = Collect(o, issue);
            List<string> to;
            if (test)
            {
                var addr = string.IsNullOrWhiteSpace(o.TestAddress) ? o.SmtpUser : o.TestAddress.Trim();
                to = Schedule.ParseRecipients(addr);
                if (to.Count == 0 && !o.TelegramEnabled) return Test(state, now, "No test address: fill Test Address or SMTP User.", false);
            }
            else
            {
                to = Schedule.ParseRecipients(o.Recipients);
                if (to.Count == 0 && !o.TelegramEnabled) return ("No recipients: add email addresses under Recipients, or turn on Telegram.", false);
                if (entries.Count == 0)
                {
                    if (slot.HasValue) { state.LastSlot = slot; WriteState(state); }
                    return ("Nothing new since " + s.Date(issue.Since) + "; nothing sent.", true);
                }
            }

            var subjectTemplate = string.IsNullOrWhiteSpace(o.Subject) ? s.DefaultSubject : o.Subject;
            var subject = s.Fill(subjectTemplate, issue.ServerName, issue.Since, issue.Until);
            var preface = "";
            if (test)
            {
                subject = s.Fill(s.TestSubject, issue.ServerName, issue.Since, issue.Until);
                preface = s.TestBody;
            }
            var posters = await PreparePostersAsync(o, issue, entries, ct).ConfigureAwait(false);
            var html = Template.Html(issue, entries, s, preface);
            var text = Template.Text(issue, entries, s, preface);
            List<string> failed;
            try { failed = to.Count > 0 ? await SendAsync(o, to, subject, html, text, ct, posters).ConfigureAwait(false) : new List<string>(); }
            catch (InvalidOperationException e) { failed = to.Select(t => t + ": " + e.Message).ToList(); }
            var result = to.Count == 0 ? Count(entries.Count, "entry", "entries") + "; no email recipients."
                : Count(entries.Count, "entry", "entries") + $" to {to.Count - failed.Count} of " + Count(to.Count, "recipient", "recipients") +
                  (failed.Count > 0 ? ". Failed: " + string.Join("; ", failed) : ".");
            (string Text, bool Ok, bool AnySent) tg;
            try { tg = await SendTelegramAsync(o, issue, entries, s, preface, posters, ct).ConfigureAwait(false); }
            catch (OperationCanceledException) { throw; }
            catch (Exception e) { log.LogWarning("Newsletter: Telegram failed: {Error}", e.Message); tg = ("Telegram failed: " + e.Message, false, false); }
            if (tg.Text.Length > 0) result += " " + tg.Text;
            var ok = failed.Count == 0 && tg.Ok;
            if (test) return Test(state, now, result, ok);

            var errors = string.Join("; ", failed.Concat(tg.Ok ? Array.Empty<string>() : new[] { tg.Text }));
            if ((to.Count > 0 && failed.Count < to.Count) || tg.AnySent)
            {
                state.LastSentUtc = now;
                if (slot.HasValue) state.LastSlot = slot;
                state.LastEntries = entries.Count;
                state.LastRecipients = to.Count - failed.Count;
            }
            state.LastError = errors;
            WriteState(state);
            return (result, ok);
        }

        (string, bool) Test(SendState state, DateTimeOffset now, string result, bool ok)
        {
            state.LastTestAt = now;
            state.LastTestResult = result;
            state.LastTestOk = ok;
            WriteState(state);
            log.LogInformation("Newsletter: test: {Result}", result);
            return (result, ok);
        }

        /// <summary>
        /// Called when the settings are saved: a changed schedule starts with its next slot, so moving the hour to earlier
        /// today doesn't send at once. Static: it runs even before the service has been created after a restart.
        /// </summary>
        public static void Rearm(PluginConfiguration old, PluginConfiguration o, ILogger logger)
        {
            if (old != null && old.Frequency == o.Frequency && old.Weekday == o.Weekday && old.DayOfMonth == o.DayOfMonth && old.Hour == o.Hour) return;
            var state = LoadState(logger);
            state.LastSlot = Schedule.LastSlot(DateTime.Now, o.Frequency, o.Weekday, o.DayOfMonth, o.Hour);
            SaveState(state);
            logger?.LogInformation("Newsletter: schedule changed to {When}; next issue {Next:yyyy-MM-dd HH:mm}", Timing.When(o.Frequency, o.Weekday, o.DayOfMonth, o.Hour),
                Timing.NextSlot(DateTime.Now, o.Frequency, o.Weekday, o.DayOfMonth, o.Hour));
        }
    }
}
