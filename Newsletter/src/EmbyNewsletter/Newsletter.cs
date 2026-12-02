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
using System.Threading;
using System.Threading.Tasks;
using MediaNewsletter.Core;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Controller.Drawing;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Drawing;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.Logging;
using MediaBrowser.Model.Querying;
using MediaBrowser.Model.Serialization;

namespace EmbyNewsletter
{
    /// <summary>What was sent last (kept in Emby's plugin configuration folder).</summary>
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

    /// <summary>Collects new titles from Emby, builds the email and sends it.</summary>
    public sealed class Newsletter
    {
        readonly ILibraryManager library;
        readonly IImageProcessor images;
        readonly IJsonSerializer json;
        readonly IApplicationPaths paths;
        readonly ILogger log;
        readonly string serverName;

        static readonly object StateLock = new object();

        const int PosterWidth = 180;

        public Newsletter(ILibraryManager library, IImageProcessor images, IJsonSerializer json, IApplicationPaths paths, ILogger log, string serverName)
        {
            this.library = library;
            this.images = images;
            this.json = json;
            this.paths = paths;
            this.log = log;
            this.serverName = serverName;
        }

        string StatePath => Path.Combine(paths.PluginConfigurationsPath, "EmbyNewsletter.state.json");

        public SendState ReadState()
        {
            lock (StateLock)
            {
                try { return File.Exists(StatePath) ? json.DeserializeFromFile<SendState>(StatePath) ?? new SendState() : new SendState(); }
                catch (Exception e) { log.Warn("Newsletter: can't read {0}: {1}", StatePath, e.Message); return new SendState(); }
            }
        }

        public void WriteState(SendState s)
        {
            lock (StateLock) json.SerializeToFile(s, StatePath);
        }

        public string ServerName(PluginOptions o) => string.IsNullOrWhiteSpace(o.ServerName) ? serverName : o.ServerName.Trim();

        public Issue NewIssue(PluginOptions o, SendState state, DateTimeOffset now)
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
                Theme = o.Theme
            };
        }

        /// <summary>Films and episodes added in (since, until] in the chosen libraries, as newsletter entries.</summary>
        public List<Entry> Collect(PluginOptions o, Issue issue)
        {
            var sw = Stopwatch.StartNew();
            var wanted = new HashSet<string>((o.Libraries ?? "").Split(',', ';').Select(t => t.Trim()).Where(t => t.Length > 0), StringComparer.OrdinalIgnoreCase);
            var parents = new List<long>();
            foreach (var f in library.GetVirtualFolders() ?? new List<VirtualFolderInfo>())
            {
                var ct = f.CollectionType ?? "";
                if (ct.Length > 0 && ct != "movies" && ct != "tvshows" && ct != "mixed") continue;
                if (wanted.Count > 0 && !wanted.Contains(f.Name)) continue;
                BaseItem folder = long.TryParse(f.ItemId, out var n) ? library.GetItemById(n) : Guid.TryParse(f.ItemId, out var g) ? library.GetItemById(g) : null;
                if (folder != null) parents.Add(folder.InternalId);
            }
            var types = new List<string>();
            if (o.IncludeMovies) types.Add("Movie");
            if (o.IncludeSeries) types.Add("Episode");
            if (parents.Count == 0 || types.Count == 0) return new List<Entry>();

            var items = library.GetItemList(new InternalItemsQuery
            {
                IncludeItemTypes = types.ToArray(),
                Recursive = true,
                IsVirtualItem = false,
                AncestorIds = parents.ToArray(),
                MinDateCreated = issue.Since,
                OrderBy = new[] { (ItemSortBy.DateCreated, SortOrder.Descending) }
            }).Where(i => i.DateCreated > issue.Since && i.DateCreated <= issue.Until).ToList();

            var news = items.Select(i => ToNewItem(i, issue.Since)).Where(n => n != null).ToList();
            var entries = Grouper.Group(news, new Strings(o.Language));
            log.Info("Newsletter: {0} titles added since {1:u} → {2} entries ({3} ms)", news.Count, issue.Since, entries.Count, sw.ElapsedMilliseconds);
            return entries;
        }

        static NewItem ToNewItem(BaseItem i, DateTimeOffset since)
        {
            var n = new NewItem
            {
                Id = i.InternalId.ToString(CultureInfo.InvariantCulture),
                Name = i.Name ?? "",
                Year = i.ProductionYear,
                DateCreated = i.DateCreated,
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
                n.SeriesId = series.InternalId.ToString(CultureInfo.InvariantCulture);
                n.SeriesName = series.Name ?? ep.SeriesName ?? "";
                n.SeriesOverview = series.Overview ?? "";
                n.SeriesGenres = series.Genres ?? Array.Empty<string>();
                n.SeriesYear = series.ProductionYear;
                n.SeriesRating = series.CommunityRating;
                n.SeriesIsNew = series.DateCreated > since;
                n.OfficialRating = series.OfficialRating ?? n.OfficialRating;
                n.Season = ep.ParentIndexNumber;
                n.Episode = ep.IndexNumber;
            }
            return n;
        }

        BaseItem ItemFor(string id) => long.TryParse(id, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? library.GetItemById(n) : null;

        /// <summary>
        /// Posters for the entries that will be shown: Embedded = JPEGs resized by Emby (bytes per LinkId, referenced as
        /// cid:pN); FromTheServer = image URLs; Off = none.
        /// </summary>
        public async Task<Dictionary<string, byte[]>> PreparePostersAsync(PluginOptions o, Issue issue, IList<Entry> entries, CancellationToken ct)
        {
            var bytes = new Dictionary<string, byte[]>();
            issue.Posters = new Dictionary<string, string>();
            if (o.Posters == PosterMode.Off) return bytes;
            var sw = Stopwatch.StartNew();
            int fallback = 0;
            foreach (var e in entries.Take(issue.MaxEntries > 0 ? issue.MaxEntries : entries.Count))
            {
                var item = ItemFor(e.LinkId);
                if (item == null || !item.HasImage(ImageType.Primary, 0)) continue;
                if (o.Posters == PosterMode.Embedded)
                {
                    var data = await ResizeAsync(item, ct).ConfigureAwait(false);
                    if (data != null)
                    {
                        bytes[e.LinkId] = data;
                        issue.Posters[e.LinkId] = "cid:" + Issue.PosterContentId(e.LinkId);
                        continue;
                    }
                    fallback++;
                }
                var url = Issue.PosterUrl(ServerKind.Emby, o.ServerUrl, e.LinkId, PosterWidth);
                if (url.Length > 0) issue.Posters[e.LinkId] = url;
            }
            log.Info("Newsletter: posters {0}: {1} embedded ({2} KB), {3} from the server, {4} ms", o.Posters, bytes.Count,
                bytes.Values.Sum(b => b.Length) / 1024, issue.Posters.Count - bytes.Count, sw.ElapsedMilliseconds);
            if (fallback > 0) log.Warn("Newsletter: {0} posters couldn't be resized and are loaded from the server instead", fallback);
            return bytes;
        }

        /// <summary>Poster JPEGs with captions for Telegram (always resized here, whatever the email's poster mode).</summary>
        async Task<List<(byte[] Jpeg, string Caption)>> TelegramPostersAsync(Issue issue, IList<Entry> entries, IDictionary<string, byte[]> already, CancellationToken ct)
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
                    data = await ResizeAsync(item, ct).ConfigureAwait(false);
                }
                if (data != null) list.Add((data, TelegramFormat.Caption(e)));
            }
            return list;
        }

        /// <summary>Posts the issue to the Telegram chats; returns "" when off, else a short result.</summary>
        async Task<(string Text, bool Ok, bool AnySent)> SendTelegramAsync(PluginOptions o, Issue issue, IList<Entry> entries, Strings s, string preface,
            IDictionary<string, byte[]> posters, CancellationToken ct)
        {
            if (!o.TelegramEnabled) return ("", true, false);
            var chats = TelegramFormat.ParseChats(o.TelegramChats);
            if (string.IsNullOrWhiteSpace(o.TelegramToken) || chats.Count == 0)
                return ("Telegram: set the bot token and at least one chat id.", false, false);
            var sw = Stopwatch.StartNew();
            var messages = TelegramFormat.Messages(issue, entries, s, preface);
            var photos = o.TelegramPosters ? await TelegramPostersAsync(issue, entries, posters, ct).ConfigureAwait(false) : new List<(byte[], string)>();
            var client = new TelegramClient(o.TelegramToken);
            var failed = await client.SendIssueAsync(chats, messages, photos, ct).ConfigureAwait(false);
            log.Info("Newsletter: Telegram bot {0}: {1} messages + {2} posters to {3} of {4} chats in {5} ms{6}", TelegramFormat.MaskToken(o.TelegramToken),
                messages.Count, photos.Count, chats.Count - failed.Count, chats.Count, sw.ElapsedMilliseconds, failed.Count > 0 ? "; failed: " + string.Join("; ", failed) : "");
            var text = $"Telegram: {chats.Count - failed.Count} of {chats.Count} chats" + (failed.Count > 0 ? " (failed: " + string.Join("; ", failed) + ")" : "");
            return (text, failed.Count == 0, failed.Count < chats.Count);
        }

        async Task<byte[]> ResizeAsync(BaseItem item, CancellationToken ct)
        {
            try
            {
                var info = item.GetImageInfo(ImageType.Primary, 0);
                var options = new ImageProcessingOptions
                {
                    Item = item,
                    ItemId = item.InternalId,
                    Image = info,
                    ImageIndex = 0,
                    MaxWidth = PosterWidth,
                    Quality = 80,
                    Enhancers = Array.Empty<MediaBrowser.Controller.Providers.IImageEnhancer>(),
                    SupportedOutputFormats = new[] { ImageFormat.Jpg }
                };
                using (var ms = new MemoryStream())
                {
                    await images.ProcessImage(options, ms, ct).ConfigureAwait(false);
                    if (ms.Length > 0 && ms.Length < 400 * 1024) return ms.ToArray();
                }
            }
            catch (Exception e)
            {
                log.Debug("Newsletter: resizing the poster of {0} failed: {1}", item.Name, e.Message);
            }
            // the original file when it's already small
            try
            {
                var path = item.GetImagePath(ImageType.Primary, 0);
                if (!string.IsNullOrEmpty(path) && File.Exists(path) && new FileInfo(path).Length <= 250 * 1024
                    && (path.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".jpeg", StringComparison.OrdinalIgnoreCase)))
                    return File.ReadAllBytes(path);
            }
            catch (Exception) { }
            return null;
        }

        /// <summary>Sends one email per recipient. Returns the addresses that failed (with the reason).</summary>
        public async Task<List<string>> SendAsync(PluginOptions o, IList<string> recipients, string subject, string html, string text, CancellationToken ct,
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
                                    var res = new LinkedResource(new MemoryStream(kv.Value), MediaTypeNames.Image.Jpeg)
                                    {
                                        ContentId = Issue.PosterContentId(kv.Key),
                                        TransferEncoding = TransferEncoding.Base64
                                    };
                                    htmlView.LinkedResources.Add(res);
                                }
                            }
                            msg.AlternateViews.Add(htmlView);
                            await client.SendMailAsync(msg).ConfigureAwait(false);
                            log.Info("Newsletter: sent to {0}", Mask(to));
                        }
                    }
                    catch (Exception e)
                    {
                        var why = e.InnerException != null ? e.Message + " (" + e.InnerException.Message + ")" : e.Message;
                        log.Warn("Newsletter: sending to {0} failed: {1}", Mask(to), why);
                        failed.Add(to + ": " + why);
                    }
                }
            }
            return failed;
        }

        /// <summary>"liviu@pine.ro" → "li***@pine.ro" for the log.</summary>
        public static string Mask(string address)
        {
            int at = address.IndexOf('@');
            if (at <= 0) return "***";
            return address.Substring(0, Math.Min(2, at)) + "***" + address.Substring(at);
        }

        /// <summary>Builds and sends an issue to the recipients. Records it in the state unless it's a test.</summary>
        public async Task<string> RunAsync(PluginOptions o, bool test, DateTime? slot, CancellationToken ct)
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
                if (to.Count == 0 && !o.TelegramEnabled) return "No test address: fill Test Address or SMTP User.";
            }
            else
            {
                to = Schedule.ParseRecipients(o.Recipients);
                if (to.Count == 0 && !o.TelegramEnabled) return "No recipients: add email addresses under Recipients, or turn on Telegram.";
                if (entries.Count == 0)
                {
                    if (slot.HasValue) { state.LastSlot = slot; WriteState(state); }
                    return "Nothing new since " + s.Date(issue.Since) + "; nothing sent.";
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
            var failed = to.Count > 0 ? await SendAsync(o, to, subject, html, text, ct, posters).ConfigureAwait(false) : new List<string>();
            var result = to.Count == 0 ? $"{entries.Count} entries; no email recipients."
                : $"{entries.Count} entries to {to.Count - failed.Count} of {to.Count} recipients" + (failed.Count > 0 ? ". Failed: " + string.Join("; ", failed) : ".");
            (string Text, bool Ok, bool AnySent) tg;
            try { tg = await SendTelegramAsync(o, issue, entries, s, preface, posters, ct).ConfigureAwait(false); }
            catch (OperationCanceledException) { throw; }
            catch (Exception e) { log.Warn("Newsletter: Telegram failed: {0}", e.Message); tg = ("Telegram failed: " + e.Message, false, false); }
            if (tg.Text.Length > 0) result += " " + tg.Text;
            if (test)
            {
                state.LastTestAt = now;
                state.LastTestResult = result;
                state.LastTestOk = failed.Count == 0 && tg.Ok;
                WriteState(state);
            }
            if (!test && ((to.Count > 0 && failed.Count < to.Count) || tg.AnySent))
            {
                state.LastSentUtc = now;
                if (slot.HasValue) state.LastSlot = slot;
                state.LastEntries = entries.Count;
                state.LastRecipients = to.Count - failed.Count;
                state.LastError = string.Join("; ", failed.Concat(tg.Ok ? new string[0] : new[] { tg.Text }));
                WriteState(state);
            }
            else if (!test)
            {
                state.LastError = string.Join("; ", failed.Concat(tg.Ok ? new string[0] : new[] { tg.Text }));
                WriteState(state);
            }
            return result;
        }
    }
}
