using System;
using System.Collections.Generic;
using System.Linq;

namespace MediaNewsletter.Core
{
    public static class Grouper
    {
        /// <summary>
        /// Films one by one; episodes per series and season ("Season 2 · 4 new episodes (E1–E4)"); a series added in
        /// the period as one "New series" entry. Newest first.
        /// </summary>
        public static List<Entry> Group(IEnumerable<NewItem> items, Strings s)
        {
            var list = items.ToList();
            var entries = new List<Entry>();

            foreach (var m in list.Where(i => !i.IsEpisode))
            {
                entries.Add(new Entry
                {
                    Kind = EntryKind.Movie,
                    LinkId = m.Id,
                    Title = m.Name,
                    Year = m.Year,
                    Genres = m.Genres,
                    Overview = m.Overview,
                    RuntimeMinutes = m.RuntimeMinutes,
                    Rating = m.Rating,
                    OfficialRating = m.OfficialRating,
                    Newest = m.DateCreated
                });
            }

            foreach (var series in list.Where(i => i.IsEpisode).GroupBy(i => i.SeriesId))
            {
                var first = series.First();
                var common = new Func<Entry>(() => new Entry
                {
                    LinkId = first.SeriesId,
                    Title = first.SeriesName,
                    Year = first.SeriesYear,
                    Genres = first.SeriesGenres,
                    Overview = first.SeriesOverview,
                    Rating = first.SeriesRating,
                    OfficialRating = first.OfficialRating,
                    Newest = series.Max(e => e.DateCreated)
                });
                if (series.Any(e => e.SeriesIsNew))
                {
                    var e = common();
                    e.Kind = EntryKind.NewSeries;
                    int seasons = series.Select(x => x.Season ?? 0).Distinct().Count();
                    e.Detail = s.NewSeries + " · " + s.SeasonsCount(seasons) + " · " + s.EpisodesCount(series.Count());
                    entries.Add(e);
                    continue;
                }
                foreach (var season in series.GroupBy(x => x.Season ?? 0).OrderBy(g => g.Key))
                {
                    var e = common();
                    e.Kind = EntryKind.Episodes;
                    e.Newest = season.Max(x => x.DateCreated);
                    var numbers = season.Where(x => x.Episode.HasValue).Select(x => x.Episode.Value).Distinct().OrderBy(n => n).ToList();
                    var range = Ranges(numbers);
                    e.Detail = s.Season(season.Key) + " · " + s.EpisodesCount(season.Count()) + (range.Length > 0 ? " (" + range + ")" : "");
                    if (season.Count() == 1) e.Overview = string.IsNullOrWhiteSpace(season.First().Overview) ? e.Overview : season.First().Overview;
                    entries.Add(e);
                }
            }

            return entries.OrderByDescending(e => e.Newest).ThenBy(e => e.Title, StringComparer.OrdinalIgnoreCase).ToList();
        }

        /// <summary>[1,2,3,4,7,9,10] → "E1–E4, E7, E9–E10".</summary>
        public static string Ranges(IList<int> numbers)
        {
            var parts = new List<string>();
            int i = 0;
            while (i < numbers.Count)
            {
                int j = i;
                while (j + 1 < numbers.Count && numbers[j + 1] == numbers[j] + 1) j++;
                parts.Add(i == j ? "E" + numbers[i] : "E" + numbers[i] + "–E" + numbers[j]);
                i = j + 1;
            }
            return string.Join(", ", parts);
        }
    }

    public static class Schedule
    {
        /// <summary>
        /// The most recent planned send time at or before <paramref name="now"/> (local time), or null when off.
        /// Weekly / every 2 weeks: the weekday at the hour (every 2 weeks counts weeks since 2026-01-05); monthly: the
        /// day of month (capped at the month's last day) at the hour.
        /// </summary>
        public static DateTime? LastSlot(DateTime now, Frequency f, DayOfWeek day, int dayOfMonth, int hour)
        {
            hour = Math.Max(0, Math.Min(23, hour));
            switch (f)
            {
                case Frequency.Weekly:
                case Frequency.EveryTwoWeeks:
                {
                    var slot = now.Date.AddHours(hour);
                    while (slot.DayOfWeek != day || slot > now) slot = slot.AddDays(-1);
                    if (f == Frequency.EveryTwoWeeks)
                    {
                        var anchor = new DateTime(2026, 1, 5); // a Monday
                        int weeks = (int)Math.Floor((slot.Date - anchor.Date).TotalDays / 7);
                        if (Math.Abs(weeks) % 2 == 1) slot = slot.AddDays(-7);
                    }
                    return slot;
                }
                case Frequency.Monthly:
                {
                    DateTime SlotIn(int y, int m) =>
                        new DateTime(y, m, Math.Min(Math.Max(1, dayOfMonth), DateTime.DaysInMonth(y, m))).AddHours(hour);
                    var slot = SlotIn(now.Year, now.Month);
                    if (slot > now) { var prev = now.AddMonths(-1); slot = SlotIn(prev.Year, prev.Month); }
                    return slot;
                }
                default:
                    return null;
            }
        }

        /// <summary>Send when the latest slot hasn't been sent yet and is less than 12 hours old (no catch-up after a long outage).</summary>
        public static bool IsDue(DateTime now, DateTime? lastSlot, DateTime? lastSentSlot)
        {
            if (!lastSlot.HasValue) return false;
            if (lastSentSlot.HasValue && lastSentSlot.Value >= lastSlot.Value) return false;
            return now - lastSlot.Value < TimeSpan.FromHours(12);
        }

        /// <summary>Recipients: one per line (or separated by commas / semicolons), only valid-looking addresses, no duplicates.</summary>
        public static List<string> ParseRecipients(string text)
        {
            return (text ?? "").Split('\n', '\r', ',', ';')
                .Select(t => t.Trim())
                .Where(t => t.Length > 3 && t.IndexOf('@') > 0 && t.IndexOf('@') < t.Length - 1 && !t.Contains(" "))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
    }
}
