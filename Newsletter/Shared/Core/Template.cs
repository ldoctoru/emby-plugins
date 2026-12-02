using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Text;

namespace MediaNewsletter.Core
{
    /// <summary>
    /// The email as HTML (tables and inline styles, so Gmail, Apple Mail and Outlook show it the same) and as plain text.
    /// The colour schemes are declared, so mail apps don't re-colour it: Automatic = light inline colours plus a
    /// prefers-color-scheme: dark block; Light / Dark = that palette only.
    /// </summary>
    public static class Template
    {
        sealed class Palette
        {
            public string Bg, Card, Fg, Grey, Line, Accent, ButtonBg, ButtonFg, Note, Footer;
        }

        static readonly Palette Light = new Palette
        {
            Bg = "#f4f4f5", Card = "#ffffff", Fg = "#18181b", Grey = "#62626b", Line = "#e4e4e7", Accent = "#2f8a2a",
            ButtonBg = "#18181b", ButtonFg = "#ffffff", Note = "#ececef", Footer = "#8a8a93"
        };

        static readonly Palette Dark = new Palette
        {
            Bg = "#141414", Card = "#1f1f1f", Fg = "#f2f2f2", Grey = "#a8a8a8", Line = "#2e2e2e", Accent = "#52b54b",
            ButtonBg = "#f2f2f2", ButtonFg = "#111111", Note = "#1f1f1f", Footer = "#6f6f6f"
        };

        static string E(string s) => WebUtility.HtmlEncode(s ?? "");

        /// <summary>The dark-mode overrides used by Automatic (class names on the elements below).</summary>
        static string DarkCss(Palette d) =>
            "@media (prefers-color-scheme: dark){" +
            $".nl-bg{{background:{d.Bg}!important}}.nl-card{{background:{d.Card}!important;border-color:{d.Line}!important}}" +
            $".nl-fg,.nl-fg a{{color:{d.Fg}!important}}.nl-grey{{color:{d.Grey}!important}}.nl-accent{{color:{d.Accent}!important}}" +
            $".nl-note{{background:{d.Note}!important;color:{d.Grey}!important}}.nl-foot{{color:{d.Footer}!important}}" +
            $".nl-btn{{background:{d.ButtonBg}!important;color:{d.ButtonFg}!important}}}}";

        public static string Html(Issue issue, IList<Entry> all, Strings s, string preface = "")
        {
            var p = issue.Theme == Theme.Dark ? Dark : Light;
            var scheme = issue.Theme == Theme.Automatic ? "light dark" : issue.Theme == Theme.Dark ? "dark" : "light";
            var shown = all.Take(issue.MaxEntries > 0 ? issue.MaxEntries : all.Count).ToList();
            bool overviews = issue.HideOverviewsAbove == 0 || (issue.HideOverviewsAbove > 0 && all.Count <= issue.HideOverviewsAbove);
            var title = s.Fill(issue.Title, issue.ServerName, issue.Since, issue.Until);
            var intro = s.Fill(issue.Intro, issue.ServerName, issue.Since, issue.Until);

            var sb = new StringBuilder();
            sb.Append("<!DOCTYPE html><html><head><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width, initial-scale=1\">");
            sb.Append($"<meta name=\"color-scheme\" content=\"{scheme}\"><meta name=\"supported-color-schemes\" content=\"{scheme}\">");
            sb.Append($"<style>:root{{color-scheme:{scheme};supported-color-schemes:{scheme}}}");
            if (issue.Theme == Theme.Automatic) sb.Append(DarkCss(Dark));
            sb.Append("</style><title>").Append(E(title)).Append("</title></head>");
            sb.Append($"<body class=\"nl-bg\" style=\"margin:0;padding:0;background:{p.Bg};\">");
            sb.Append($"<table role=\"presentation\" class=\"nl-bg\" width=\"100%\" cellpadding=\"0\" cellspacing=\"0\" style=\"background:{p.Bg};\"><tr><td align=\"center\" style=\"padding:24px 12px;\">");
            sb.Append($"<table role=\"presentation\" width=\"100%\" cellpadding=\"0\" cellspacing=\"0\" style=\"max-width:640px;font-family:-apple-system,Segoe UI,Helvetica,Arial,sans-serif;color:{p.Fg};\">");

            if (!string.IsNullOrEmpty(preface))
                sb.Append($"<tr><td class=\"nl-note\" style=\"padding:12px 16px;background:{p.Note};border-radius:10px;color:{p.Grey};font-size:14px;\">{E(preface)}</td></tr><tr><td style=\"height:12px\"></td></tr>");

            sb.Append($"<tr><td class=\"nl-fg\" style=\"padding:8px 4px 4px 4px;font-size:28px;font-weight:700;color:{p.Fg};\">{E(title)}</td></tr>");
            sb.Append($"<tr><td class=\"nl-grey\" style=\"padding:0 4px 20px 4px;font-size:15px;color:{p.Grey};\">{E(intro)}</td></tr>");

            if (shown.Count == 0)
                sb.Append($"<tr><td class=\"nl-card nl-grey\" style=\"padding:16px;background:{p.Card};border-radius:10px;color:{p.Grey};\">{E(s.NothingNew)}</td></tr>");

            foreach (var group in new[] { (s.Movies, shown.Where(e => e.Kind == EntryKind.Movie).ToList()), (s.Series, shown.Where(e => e.Kind != EntryKind.Movie).ToList()) })
            {
                if (group.Item2.Count == 0) continue;
                sb.Append($"<tr><td class=\"nl-grey\" style=\"padding:16px 4px 8px 4px;font-size:13px;font-weight:700;letter-spacing:1px;text-transform:uppercase;color:{p.Grey};\">{E(group.Item1)}</td></tr>");
                foreach (var e in group.Item2) Card(sb, issue, e, s, p, overviews, PosterSize(overviews));
            }
            if (all.Count > shown.Count)
                sb.Append($"<tr><td class=\"nl-grey\" style=\"padding:4px;color:{p.Grey};font-size:14px;\">{E(s.More(all.Count - shown.Count))}</td></tr>");

            if (!string.IsNullOrWhiteSpace(issue.ServerUrl))
                sb.Append($"<tr><td align=\"center\" style=\"padding:20px 4px 8px 4px;\"><a class=\"nl-btn\" href=\"{E(issue.ServerUrl)}\" style=\"display:inline-block;padding:12px 22px;background:{p.ButtonBg};color:{p.ButtonFg};border-radius:8px;font-weight:700;text-decoration:none;font-size:15px;\">{E(s.Watch + " " + issue.ServerName)}</a></td></tr>");
            sb.Append($"<tr><td align=\"center\" class=\"nl-foot\" style=\"padding:16px 4px;color:{p.Footer};font-size:12px;\">{E(s.Fill(s.FooterWhy, issue.ServerName, issue.Since, issue.Until))}</td></tr>");
            sb.Append("</table></td></tr></table></body></html>");
            return sb.ToString();
        }

        /// <summary>Full posters next to plots; small ones for compact cards when plots are hidden.</summary>
        public static (int W, int H) PosterSize(bool overviews) => overviews ? (90, 135) : (60, 90);

        static void Card(StringBuilder sb, Issue issue, Entry e, Strings s, Palette p, bool overviews, (int W, int H) size)
        {
            int pad = overviews ? 12 : 10;
            var link = issue.LinkFor(e.LinkId);
            sb.Append($"<tr><td style=\"padding:0 0 10px 0;\"><table role=\"presentation\" class=\"nl-card\" width=\"100%\" cellpadding=\"0\" cellspacing=\"0\" style=\"background:{p.Card};border-radius:10px;border:1px solid {p.Line};\"><tr>");
            if (issue.Posters != null && issue.Posters.TryGetValue(e.LinkId, out var src) && !string.IsNullOrEmpty(src))
            {
                var img = $"<img src=\"{E(src)}\" width=\"{size.W}\" height=\"{size.H}\" alt=\"\" style=\"display:block;width:{size.W}px;height:{size.H}px;border-radius:{(overviews ? 6 : 4)}px;object-fit:cover;border:0;\">";
                if (link.Length > 0) img = $"<a href=\"{E(link)}\">{img}</a>";
                sb.Append($"<td width=\"{size.W}\" valign=\"top\" style=\"padding:{pad}px 0 {pad}px {pad}px;width:{size.W}px;\">{img}</td>");
            }
            sb.Append(overviews ? "<td valign=\"top\" style=\"padding:14px 16px;\">" : "<td valign=\"middle\" style=\"padding:10px 14px;\">");
            var titleHtml = E(e.Title);
            if (link.Length > 0) titleHtml = $"<a href=\"{E(link)}\" style=\"color:{p.Fg};text-decoration:none;\">{titleHtml}</a>";
            sb.Append($"<div class=\"nl-fg\" style=\"font-size:18px;font-weight:700;color:{p.Fg};\">{titleHtml}</div>");
            if (e.Detail.Length > 0)
                sb.Append($"<div class=\"nl-accent\" style=\"font-size:14px;color:{p.Accent};padding-top:3px;\">{E(e.Detail)}</div>");
            var meta = e.MetaLine(s);
            if (meta.Length > 0) sb.Append($"<div class=\"nl-grey\" style=\"font-size:13px;color:{p.Grey};padding-top:3px;\">{E(meta)}</div>");
            if (overviews && !string.IsNullOrWhiteSpace(e.Overview))
                sb.Append($"<div class=\"nl-fg\" style=\"font-size:14px;line-height:1.45;color:{p.Fg};padding-top:8px;\">{E(Short(e.Overview, 320))}</div>");
            sb.Append("</td></tr></table></td></tr>");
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
