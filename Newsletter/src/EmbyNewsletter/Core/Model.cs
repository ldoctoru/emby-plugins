using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace EmbyNewsletter.Core
{
    public enum Language { English, Romana }

    public enum Frequency { Off, Weekly, EveryTwoWeeks, Monthly }

    /// <summary>A film or an episode added to Emby (filled by the plugin from the library).</summary>
    public sealed class NewItem
    {
        public long Id { get; set; }
        public bool IsEpisode { get; set; }
        public string Name { get; set; } = "";
        public int? Year { get; set; }
        public DateTimeOffset DateCreated { get; set; }
        public string[] Genres { get; set; } = Array.Empty<string>();
        public string Overview { get; set; } = "";
        public int RuntimeMinutes { get; set; }
        public float? Rating { get; set; }
        public string OfficialRating { get; set; } = "";

        // episodes
        public long SeriesId { get; set; }
        public string SeriesName { get; set; } = "";
        public string SeriesOverview { get; set; } = "";
        public string[] SeriesGenres { get; set; } = Array.Empty<string>();
        public int? SeriesYear { get; set; }
        public float? SeriesRating { get; set; }
        /// <summary>The series itself was added to Emby in the period (a brand-new show).</summary>
        public bool SeriesIsNew { get; set; }
        public int? Season { get; set; }
        public int? Episode { get; set; }
    }

    public enum EntryKind { Movie, Episodes, NewSeries }

    /// <summary>One block in the newsletter: a film, a season's new episodes, or a new series.</summary>
    public sealed class Entry
    {
        public EntryKind Kind { get; set; }
        /// <summary>Emby id the title links to (the film, or the series).</summary>
        public long LinkId { get; set; }
        public string Title { get; set; } = "";
        public int? Year { get; set; }
        /// <summary>"Season 2 · 4 new episodes (E1–E4)".</summary>
        public string Detail { get; set; } = "";
        public string[] Genres { get; set; } = Array.Empty<string>();
        public string Overview { get; set; } = "";
        public int RuntimeMinutes { get; set; }
        public float? Rating { get; set; }
        public string OfficialRating { get; set; } = "";
        public DateTimeOffset Newest { get; set; }

        public string MetaLine(Strings s)
        {
            var parts = new List<string>();
            if (Year.HasValue) parts.Add(Year.Value.ToString(CultureInfo.InvariantCulture));
            if (Genres.Length > 0) parts.Add(string.Join(", ", Genres.Take(3)));
            if (Kind == EntryKind.Movie && RuntimeMinutes > 0) parts.Add(s.Runtime(RuntimeMinutes));
            if (Rating.HasValue && Rating.Value > 0) parts.Add("★ " + Rating.Value.ToString("0.0", CultureInfo.InvariantCulture));
            if (!string.IsNullOrEmpty(OfficialRating)) parts.Add(OfficialRating);
            return string.Join(" · ", parts);
        }
    }

    /// <summary>What the newsletter says, as set on the settings page.</summary>
    public sealed class Issue
    {
        public string Title { get; set; } = "";
        public string Intro { get; set; } = "";
        public string ServerUrl { get; set; } = "";
        public string ServerName { get; set; } = "";
        public Language Language { get; set; } = Language.English;
        public int MaxEntries { get; set; } = 20;
        /// <summary>Plots are left out when there are more entries than this (0 = always shown, -1 = never).</summary>
        public int HideOverviewsAbove { get; set; } = 10;
        public DateTimeOffset Since { get; set; }
        public DateTimeOffset Until { get; set; }

        public string LinkFor(long id) =>
            string.IsNullOrWhiteSpace(ServerUrl) ? "" : ServerUrl.TrimEnd('/') + "/web/index.html#!/item?id=" + id.ToString(CultureInfo.InvariantCulture);
    }
}
