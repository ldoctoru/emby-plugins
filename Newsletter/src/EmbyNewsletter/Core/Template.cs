using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Text;

namespace EmbyNewsletter.Core
{
    /// <summary>
    /// The email as HTML (tables and inline styles only, so Gmail, Apple Mail and Outlook all show it the same) and as
    /// plain text.
    /// </summary>
    public static class Template
    {
        const string Bg = "#141414", Card = "#1f1f1f", Fg = "#f2f2f2", Grey = "#a8a8a8", Line = "#2e2e2e", Accent = "#52b54b";

        static string E(string s) => WebUtility.HtmlEncode(s ?? "");

        public static string Html(Issue issue, IList<Entry> all, Strings s, string preface = "")
        {
            var shown = all.Take(issue.MaxEntries > 0 ? issue.MaxEntries : all.Count).ToList();
            bool overviews = issue.HideOverviewsAbove == 0 || (issue.HideOverviewsAbove > 0 && all.Count <= issue.HideOverviewsAbove);
            var title = s.Fill(issue.Title, issue.ServerName, issue.Since, issue.Until);
            var intro = s.Fill(issue.Intro, issue.ServerName, issue.Since, issue.Until);

            var sb = new StringBuilder();
            sb.Append("<!DOCTYPE html><html><head><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width, initial-scale=1\">");
            sb.Append("<title>").Append(E(title)).Append("</title></head>");
            sb.Append($"<body style=\"margin:0;padding:0;background:{Bg};\">");
            sb.Append($"<table role=\"presentation\" width=\"100%\" cellpadding=\"0\" cellspacing=\"0\" style=\"background:{Bg};\"><tr><td align=\"center\" style=\"padding:24px 12px;\">");
            sb.Append($"<table role=\"presentation\" width=\"100%\" cellpadding=\"0\" cellspacing=\"0\" style=\"max-width:640px;font-family:-apple-system,Segoe UI,Helvetica,Arial,sans-serif;color:{Fg};\">");

            if (!string.IsNullOrEmpty(preface))
                sb.Append($"<tr><td style=\"padding:12px 16px;margin-bottom:12px;background:{Card};border-radius:10px;color:{Grey};font-size:14px;\">{E(preface)}</td></tr><tr><td style=\"height:12px\"></td></tr>");

            sb.Append($"<tr><td style=\"padding:8px 4px 4px 4px;font-size:28px;font-weight:700;color:{Fg};\">{E(title)}</td></tr>");
            sb.Append($"<tr><td style=\"padding:0 4px 20px 4px;font-size:15px;color:{Grey};\">{E(intro)}</td></tr>");

            if (shown.Count == 0)
                sb.Append($"<tr><td style=\"padding:16px;background:{Card};border-radius:10px;color:{Grey};\">{E(s.NothingNew)}</td></tr>");

            foreach (var group in new[] { (s.Movies, shown.Where(e => e.Kind == EntryKind.Movie).ToList()), (s.Series, shown.Where(e => e.Kind != EntryKind.Movie).ToList()) })
            {
                if (group.Item2.Count == 0) continue;
                sb.Append($"<tr><td style=\"padding:16px 4px 8px 4px;font-size:13px;font-weight:700;letter-spacing:1px;text-transform:uppercase;color:{Grey};\">{E(group.Item1)}</td></tr>");
                foreach (var e in group.Item2)
                {
                    var link = issue.LinkFor(e.LinkId);
                    sb.Append($"<tr><td style=\"padding:0 0 10px 0;\"><table role=\"presentation\" width=\"100%\" cellpadding=\"0\" cellspacing=\"0\" style=\"background:{Card};border-radius:10px;border:1px solid {Line};\"><tr><td style=\"padding:14px 16px;\">");
                    var titleHtml = E(e.Title);
                    if (link.Length > 0) titleHtml = $"<a href=\"{E(link)}\" style=\"color:{Fg};text-decoration:none;\">{titleHtml}</a>";
                    sb.Append($"<div style=\"font-size:18px;font-weight:700;\">{titleHtml}</div>");
                    if (e.Detail.Length > 0)
                        sb.Append($"<div style=\"font-size:14px;color:{Accent};padding-top:3px;\">{E(e.Detail)}</div>");
                    var meta = e.MetaLine(s);
                    if (meta.Length > 0) sb.Append($"<div style=\"font-size:13px;color:{Grey};padding-top:3px;\">{E(meta)}</div>");
                    if (overviews && !string.IsNullOrWhiteSpace(e.Overview))
                        sb.Append($"<div style=\"font-size:14px;line-height:1.45;color:{Fg};padding-top:8px;\">{E(Short(e.Overview, 320))}</div>");
                    sb.Append("</td></tr></table></td></tr>");
                }
            }
            if (all.Count > shown.Count)
                sb.Append($"<tr><td style=\"padding:4px;color:{Grey};font-size:14px;\">{E(s.More(all.Count - shown.Count))}</td></tr>");

            if (!string.IsNullOrWhiteSpace(issue.ServerUrl))
                sb.Append($"<tr><td align=\"center\" style=\"padding:20px 4px 8px 4px;\"><a href=\"{E(issue.ServerUrl)}\" style=\"display:inline-block;padding:12px 22px;background:{Fg};color:#111111;border-radius:8px;font-weight:700;text-decoration:none;font-size:15px;\">{E(s.Watch + " " + issue.ServerName)}</a></td></tr>");
            sb.Append($"<tr><td align=\"center\" style=\"padding:16px 4px;color:#6f6f6f;font-size:12px;\">{E(s.Fill(s.FooterWhy, issue.ServerName, issue.Since, issue.Until))}</td></tr>");
            sb.Append("</table></td></tr></table></body></html>");
            return sb.ToString();
        }

        public static string Text(Issue issue, IList<Entry> all, Strings s, string preface = "")
        {
            var shown = all.Take(issue.MaxEntries > 0 ? issue.MaxEntries : all.Count).ToList();
            var sb = new StringBuilder();
            if (!string.IsNullOrEmpty(preface)) sb.Append(preface).Append("\n\n");
            sb.Append(s.Fill(issue.Title, issue.ServerName, issue.Since, issue.Until)).Append('\n');
            sb.Append(s.Fill(issue.Intro, issue.ServerName, issue.Since, issue.Until)).Append("\n\n");
            if (shown.Count == 0) sb.Append(s.NothingNew).Append('\n');
            foreach (var e in shown)
            {
                sb.Append("• ").Append(e.Title);
                if (e.Detail.Length > 0) sb.Append(" — ").Append(e.Detail);
                sb.Append('\n');
                var meta = e.MetaLine(s);
                if (meta.Length > 0) sb.Append("  ").Append(meta).Append('\n');
                var link = issue.LinkFor(e.LinkId);
                if (link.Length > 0) sb.Append("  ").Append(link).Append('\n');
            }
            if (all.Count > shown.Count) sb.Append(s.More(all.Count - shown.Count)).Append('\n');
            sb.Append('\n').Append(s.Fill(s.FooterWhy, issue.ServerName, issue.Since, issue.Until)).Append('\n');
            return sb.ToString();
        }

        static string Short(string s, int max)
        {
            s = s.Trim();
            if (s.Length <= max) return s;
            var cut = s.LastIndexOf(' ', max - 1);
            return s.Substring(0, cut > max / 2 ? cut : max - 1).TrimEnd(',', '.', ';') + "…";
        }
    }
}
