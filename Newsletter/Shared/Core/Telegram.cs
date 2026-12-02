using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace MediaNewsletter.Core
{
    /// <summary>The newsletter as Telegram messages (HTML parse mode): a list message, then the posters as albums.</summary>
    public static class TelegramFormat
    {
        public const int MessageLimit = 4096;
        public const int CaptionLimit = 1024;
        public const int AlbumSize = 10;

        /// <summary>Telegram's HTML mode needs only &amp;, &lt; and &gt; escaped.</summary>
        public static string Esc(string s) => (s ?? "").Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;");

        static string EscAttr(string s) => Esc(s).Replace("\"", "&quot;");

        /// <summary>"<b>Title</b> — Season 2 · 2 new episodes (E5–E6)\n2024 · Drama · ★ 8.2" with the title linked.</summary>
        public static string EntryLine(Issue issue, Entry e, Strings s)
        {
            var link = issue.LinkFor(e.LinkId);
            var title = "<b>" + Esc(e.Title) + "</b>";
            if (link.Length > 0) title = "<a href=\"" + EscAttr(link) + "\">" + title + "</a>";
            var sb = new StringBuilder("• ").Append(title);
            if (e.Detail.Length > 0) sb.Append(" — ").Append(Esc(e.Detail));
            var meta = e.MetaLine(s);
            if (meta.Length > 0) sb.Append("\n   <i>").Append(Esc(meta)).Append("</i>");
            return sb.ToString();
        }

        /// <summary>The list as one or more messages under Telegram's 4096-character limit (split between entries).</summary>
        public static List<string> Messages(Issue issue, IList<Entry> all, Strings s, string preface = "")
        {
            var shown = all.Take(issue.MaxEntries > 0 ? issue.MaxEntries : all.Count).ToList();
            var head = new StringBuilder();
            if (!string.IsNullOrEmpty(preface)) head.Append("<i>").Append(Esc(preface)).Append("</i>\n\n");
            head.Append("<b>").Append(Esc(s.Fill(issue.Title, issue.ServerName, issue.Since, issue.Until))).Append("</b>\n");
            head.Append(Esc(s.Fill(issue.Intro, issue.ServerName, issue.Since, issue.Until)));

            var blocks = new List<string> { head.ToString() };
            if (shown.Count == 0) blocks.Add(Esc(s.NothingNew));
            foreach (var group in new[] { (s.Movies, shown.Where(e => e.Kind == EntryKind.Movie).ToList()), (s.Series, shown.Where(e => e.Kind != EntryKind.Movie).ToList()) })
            {
                if (group.Item2.Count == 0) continue;
                blocks.Add("<b>" + Esc(group.Item1.ToUpperInvariant()) + "</b>");
                blocks.AddRange(group.Item2.Select(e => EntryLine(issue, e, s)));
            }
            if (all.Count > shown.Count) blocks.Add(Esc(s.More(all.Count - shown.Count)));
            if (!string.IsNullOrWhiteSpace(issue.ServerUrl))
                blocks.Add("<a href=\"" + EscAttr(issue.ServerUrl) + "\">" + Esc(s.Watch + " " + issue.ServerName) + "</a>");

            var messages = new List<string>();
            var cur = new StringBuilder();
            foreach (var b in blocks)
            {
                var block = b.Length > MessageLimit - 10 ? b.Substring(0, MessageLimit - 10) : b;
                var sep = cur.Length == 0 ? "" : "\n\n";
                if (cur.Length + sep.Length + block.Length > MessageLimit)
                {
                    messages.Add(cur.ToString());
                    cur.Clear();
                    sep = "";
                }
                cur.Append(sep).Append(block);
            }
            if (cur.Length > 0) messages.Add(cur.ToString());
            return messages;
        }

        /// <summary>A poster's caption: the title and the season line (no links, short).</summary>
        public static string Caption(Entry e)
        {
            var c = "<b>" + Esc(e.Title) + "</b>" + (e.Detail.Length > 0 ? "\n" + Esc(e.Detail) : "");
            return c.Length <= CaptionLimit ? c : c.Substring(0, CaptionLimit - 1) + "…";
        }

        /// <summary>Chat ids from the settings: "-1001234567890, 710404876, @channel".</summary>
        public static List<string> ParseChats(string text) =>
            (text ?? "").Split(',', ';', '\n', ' ').Select(t => t.Trim()).Where(t => Regex.IsMatch(t, @"^(-?\d{3,20}|@[A-Za-z0-9_]{4,64})$"))
                .Distinct().ToList();

        /// <summary>"1234567:AAE…" → "1234567:***" for the log.</summary>
        public static string MaskToken(string token)
        {
            var t = (token ?? "").Trim();
            int colon = t.IndexOf(':');
            return colon > 0 ? t.Substring(0, colon) + ":***" : "***";
        }
    }

    /// <summary>Bot API client (sendMessage, sendMediaGroup) over HttpClient; the handler is injectable for tests.</summary>
    public sealed class TelegramClient
    {
        readonly HttpClient http;
        readonly string token;
        public string BaseUrl { get; set; } = "https://api.telegram.org";
        /// <summary>Pause between requests (Telegram allows ~20 messages a minute to one group).</summary>
        public TimeSpan Gap { get; set; } = TimeSpan.FromMilliseconds(1100);

        public TelegramClient(string token, HttpMessageHandler handler = null)
        {
            this.token = (token ?? "").Trim();
            http = handler == null ? new HttpClient() : new HttpClient(handler);
            http.Timeout = TimeSpan.FromSeconds(60);
        }

        string Url(string method) => BaseUrl.TrimEnd('/') + "/bot" + token + "/" + method;

        static async Task Check(HttpResponseMessage res, string what)
        {
            var body = await res.Content.ReadAsStringAsync().ConfigureAwait(false);
            if (!res.IsSuccessStatusCode || body.IndexOf("\"ok\":true", StringComparison.Ordinal) < 0)
            {
                var m = Regex.Match(body, "\"description\"\\s*:\\s*\"([^\"]*)\"");
                throw new InvalidOperationException(what + ": " + (m.Success ? m.Groups[1].Value : "HTTP " + (int)res.StatusCode));
            }
        }

        public async Task SendMessageAsync(string chat, string html, CancellationToken ct)
        {
            var form = new FormUrlEncodedContent(new[]
            {
                new KeyValuePair<string, string>("chat_id", chat),
                new KeyValuePair<string, string>("text", html),
                new KeyValuePair<string, string>("parse_mode", "HTML"),
                new KeyValuePair<string, string>("disable_web_page_preview", "true")
            });
            using (var res = await http.PostAsync(Url("sendMessage"), form, ct).ConfigureAwait(false))
                await Check(res, "sendMessage").ConfigureAwait(false);
        }

        /// <summary>Up to 10 photos as one album (a single photo goes through sendPhoto).</summary>
        public async Task SendAlbumAsync(string chat, IList<(byte[] Jpeg, string Caption)> photos, CancellationToken ct)
        {
            if (photos.Count == 0) return;
            using (var form = new MultipartFormDataContent())
            {
                form.Add(new StringContent(chat), "chat_id");
                if (photos.Count == 1)
                {
                    form.Add(new StringContent(photos[0].Caption), "caption");
                    form.Add(new StringContent("HTML"), "parse_mode");
                    form.Add(Jpeg(photos[0].Jpeg), "photo", "poster.jpg");
                    using (var res = await http.PostAsync(Url("sendPhoto"), form, ct).ConfigureAwait(false))
                        await Check(res, "sendPhoto").ConfigureAwait(false);
                    return;
                }
                var media = new StringBuilder("[");
                for (int i = 0; i < photos.Count; i++)
                {
                    if (i > 0) media.Append(',');
                    media.Append("{\"type\":\"photo\",\"media\":\"attach://p").Append(i.ToString(CultureInfo.InvariantCulture))
                        .Append("\",\"parse_mode\":\"HTML\",\"caption\":\"").Append(JsonEsc(photos[i].Caption)).Append("\"}");
                    form.Add(Jpeg(photos[i].Jpeg), "p" + i.ToString(CultureInfo.InvariantCulture), "p" + i + ".jpg");
                }
                media.Append(']');
                form.Add(new StringContent(media.ToString()), "media");
                using (var res = await http.PostAsync(Url("sendMediaGroup"), form, ct).ConfigureAwait(false))
                    await Check(res, "sendMediaGroup").ConfigureAwait(false);
            }
        }

        static ByteArrayContent Jpeg(byte[] b)
        {
            var c = new ByteArrayContent(b);
            c.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("image/jpeg");
            return c;
        }

        public static string JsonEsc(string s)
        {
            var sb = new StringBuilder();
            foreach (var ch in s ?? "")
            {
                switch (ch)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (ch < 0x20) sb.Append("\\u").Append(((int)ch).ToString("x4", CultureInfo.InvariantCulture));
                        else sb.Append(ch);
                        break;
                }
            }
            return sb.ToString();
        }

        /// <summary>The list messages, then (when given) the posters in albums of 10. Returns per-chat failures.</summary>
        public async Task<List<string>> SendIssueAsync(IList<string> chats, IList<string> messages, IList<(byte[] Jpeg, string Caption)> posters, CancellationToken ct)
        {
            var failed = new List<string>();
            foreach (var chat in chats)
            {
                try
                {
                    foreach (var m in messages)
                    {
                        await SendMessageAsync(chat, m, ct).ConfigureAwait(false);
                        await Task.Delay(Gap, ct).ConfigureAwait(false);
                    }
                    for (int i = 0; i < posters.Count; i += TelegramFormat.AlbumSize)
                    {
                        await SendAlbumAsync(chat, posters.Skip(i).Take(TelegramFormat.AlbumSize).ToList(), ct).ConfigureAwait(false);
                        await Task.Delay(Gap, ct).ConfigureAwait(false);
                    }
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
                catch (Exception e)
                {
                    failed.Add(chat + ": " + e.Message.Replace(token, "***"));
                }
            }
            return failed;
        }
    }
}
