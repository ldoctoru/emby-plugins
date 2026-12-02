using System;
using System.Collections.Generic;
using System.Linq;
using MediaNewsletter.Core;
using Xunit;

namespace MediaNewsletter.Tests
{
    public class GrouperTests
    {
        static readonly DateTimeOffset T0 = new DateTimeOffset(2026, 11, 20, 12, 0, 0, TimeSpan.Zero);
        static readonly Strings En = new Strings(Language.English);

        static NewItem Film(long id, string name, double hours) =>
            new NewItem { Id = id.ToString(), Name = name, Year = 2025, DateCreated = T0.AddHours(hours), Genres = new[] { "Drama" }, RuntimeMinutes = 134, Rating = 7.8f };

        static NewItem Ep(long series, string show, int season, int ep, double hours, bool isNew = false) => new NewItem
        {
            Id = (series * 1000 + season * 100 + ep).ToString(), IsEpisode = true, Name = "E" + ep, SeriesId = series.ToString(), SeriesName = show,
            Season = season, Episode = ep, DateCreated = T0.AddHours(hours), SeriesIsNew = isNew, SeriesYear = 2022, Overview = "Episode plot", SeriesOverview = "Show plot"
        };

        [Fact]
        public void GroupsEpisodesBySeriesAndSeason()
        {
            var entries = Grouper.Group(new[] { Ep(1, "Severance", 2, 1, 1), Ep(1, "Severance", 2, 2, 2), Ep(1, "Severance", 2, 3, 3), Ep(1, "Severance", 1, 9, 0) }, En);
            Assert.Equal(2, entries.Count);
            var s2 = entries.Single(e => e.Detail.StartsWith("Season 2"));
            Assert.Equal("Season 2 · 3 new episodes (E1–E3)", s2.Detail);
            Assert.Equal("1", s2.LinkId);
            Assert.Equal("Show plot", s2.Overview);
            Assert.Equal("Season 1 · 1 new episode (E9)", entries.Single(e => e.Detail.StartsWith("Season 1")).Detail);
            Assert.Equal("Episode plot", entries.Single(e => e.Detail.StartsWith("Season 1")).Overview);
        }

        [Fact]
        public void NewSeriesIsOneEntry()
        {
            var entries = Grouper.Group(new[] { Ep(2, "The Bear", 1, 1, 1, true), Ep(2, "The Bear", 1, 2, 1, true), Ep(2, "The Bear", 2, 1, 1, true) }, En);
            var e = Assert.Single(entries);
            Assert.Equal(EntryKind.NewSeries, e.Kind);
            Assert.Equal("New series · 2 seasons · 3 new episodes", e.Detail);
        }

        [Fact]
        public void FilmsAndShowsNewestFirst()
        {
            var entries = Grouper.Group(new[] { Film(10, "Old", 1), Ep(1, "Show", 1, 1, 5), Film(11, "New", 9) }, En);
            Assert.Equal(new[] { "New", "Show", "Old" }, entries.Select(e => e.Title));
        }

        [Fact]
        public void MetaLineForFilm() =>
            Assert.Equal("2025 · Drama · 2h 14m · ★ 7.8", Grouper.Group(new[] { Film(1, "A", 0) }, En)[0].MetaLine(En));

        [Theory]
        [InlineData(new[] { 1, 2, 3, 4, 7, 9, 10 }, "E1–E4, E7, E9–E10")]
        [InlineData(new[] { 5 }, "E5")]
        [InlineData(new int[0], "")]
        public void EpisodeRanges(int[] numbers, string expected) => Assert.Equal(expected, Grouper.Ranges(numbers));
    }

    public class StringsTests
    {
        [Fact]
        public void RomanianPluralsAndDates()
        {
            var ro = new Strings(Language.Romana);
            Assert.Equal("1 episod nou", ro.EpisodesCount(1));
            Assert.Equal("4 episoade noi", ro.EpisodesCount(4));
            Assert.Equal("20 de episoade noi", ro.EpisodesCount(20));
            Assert.Equal("29 noiembrie 2026", ro.Date(new DateTimeOffset(2026, 11, 29, 0, 0, 0, TimeSpan.Zero)));
            Assert.Equal("2 h 05 min", ro.Runtime(125));
        }

        [Fact]
        public void EnglishDateAndFill()
        {
            var en = new Strings(Language.English);
            var from = new DateTimeOffset(2026, 11, 22, 0, 0, 0, TimeSpan.Zero);
            var to = new DateTimeOffset(2026, 11, 29, 0, 0, 0, TimeSpan.Zero);
            Assert.Equal("Films and series added from November 22, 2026 to November 29, 2026.", en.Fill(en.DefaultIntro, "KongFlix", from, to));
            Assert.Equal("New on KongFlix", en.Fill(en.DefaultSubject, "KongFlix", from, to));
        }
    }

    public class ScheduleTests
    {
        [Fact]
        public void WeeklySlotIsLastSundayAtHour()
        {
            // Tuesday 2026-12-01 09:00 → Sunday 2026-11-29 10:00
            Assert.Equal(new DateTime(2026, 11, 29, 10, 0, 0), Schedule.LastSlot(new DateTime(2026, 12, 1, 9, 0, 0), Frequency.Weekly, DayOfWeek.Sunday, 1, 10));
            // Sunday 09:00, before the hour → the previous Sunday
            Assert.Equal(new DateTime(2026, 11, 22, 10, 0, 0), Schedule.LastSlot(new DateTime(2026, 11, 29, 9, 0, 0), Frequency.Weekly, DayOfWeek.Sunday, 1, 10));
        }

        [Fact]
        public void EveryTwoWeeksSkipsOddWeeks()
        {
            var start = new DateTime(2026, 11, 1, 12, 0, 0);
            var slots = Enumerable.Range(0, 60).Select(d => Schedule.LastSlot(start.AddDays(d), Frequency.EveryTwoWeeks, DayOfWeek.Sunday, 1, 10).Value).Distinct().ToList();
            Assert.True(slots.Count >= 4);
            Assert.All(slots, x => Assert.Equal(DayOfWeek.Sunday, x.DayOfWeek));
            for (int i = 1; i < slots.Count; i++) Assert.Equal(14, (slots[i] - slots[i - 1]).TotalDays);
        }

        [Fact]
        public void MonthlyCapsAtMonthEnd()
        {
            Assert.Equal(new DateTime(2026, 11, 30, 8, 0, 0), Schedule.LastSlot(new DateTime(2026, 12, 15, 0, 0, 0), Frequency.Monthly, DayOfWeek.Sunday, 31, 8));
            Assert.Equal(new DateTime(2026, 12, 1, 8, 0, 0), Schedule.LastSlot(new DateTime(2026, 12, 1, 8, 30, 0), Frequency.Monthly, DayOfWeek.Sunday, 1, 8));
        }

        [Fact]
        public void OffHasNoSlot() => Assert.Null(Schedule.LastSlot(DateTime.Now, Frequency.Off, DayOfWeek.Sunday, 1, 10));

        [Fact]
        public void DueOncePerSlotAndNotAfterLongOutage()
        {
            var slot = new DateTime(2026, 11, 29, 10, 0, 0);
            Assert.True(Schedule.IsDue(slot.AddMinutes(10), slot, null));
            Assert.False(Schedule.IsDue(slot.AddMinutes(20), slot, slot));
            Assert.True(Schedule.IsDue(slot.AddMinutes(20), slot, slot.AddDays(-7)));
            Assert.False(Schedule.IsDue(slot.AddHours(13), slot, slot.AddDays(-7)));
            Assert.False(Schedule.IsDue(slot, null, null));
        }

        [Fact]
        public void ParsesRecipients()
        {
            var list = Schedule.ParseRecipients("a@x.ro\n b@y.com ; A@x.ro, not-an-address,\nc d@z.ro\n");
            Assert.Equal(new[] { "a@x.ro", "b@y.com" }, list);
        }
    }

    public class TemplateTests
    {
        static Issue NewIssue(int max = 20, int hideAbove = 10) => new Issue
        {
            Title = "What's new on {server}", Intro = "From {from}", ServerName = "KongFlix", ServerUrl = "https://emby.example",
            MaxEntries = max, HideOverviewsAbove = hideAbove,
            Since = new DateTimeOffset(2026, 11, 22, 0, 0, 0, TimeSpan.Zero), Until = new DateTimeOffset(2026, 11, 29, 0, 0, 0, TimeSpan.Zero)
        };

        static List<Entry> Entries(int n) => Enumerable.Range(1, n).Select(i => new Entry
        {
            Kind = i % 2 == 0 ? EntryKind.Episodes : EntryKind.Movie, LinkId = i.ToString(), Title = "Title <" + i + ">", Overview = "Plot " + i, Detail = i % 2 == 0 ? "Season 1 · 1 new episode" : ""
        }).ToList();

        [Fact]
        public void HtmlEscapesAndLinks()
        {
            var html = Template.Html(NewIssue(), Entries(2), new Strings(Language.English));
            Assert.Contains("Title &lt;1&gt;", html);
            Assert.DoesNotContain("Title <1>", html);
            Assert.Contains("https://emby.example/web/index.html#!/item?id=1", html);
            Assert.Contains("What&#39;s new on KongFlix", html);
            Assert.Contains("Plot 1", html);
            Assert.Contains(">Films<", html);
            Assert.Contains(">Series<", html);
        }

        [Fact]
        public void CapsEntriesAndHidesPlotsWhenLong()
        {
            var html = Template.Html(NewIssue(max: 5, hideAbove: 10), Entries(12), new Strings(Language.English));
            Assert.Contains("…and 7 more", html);
            Assert.DoesNotContain("Plot 1<", html);
            Assert.DoesNotContain("Title &lt;6&gt;", html);
        }

        [Fact]
        public void TextVersionHasTitlesAndLinks()
        {
            var text = Template.Text(NewIssue(), Entries(2), new Strings(Language.Romana));
            Assert.Contains("• Title <2> — Season 1 · 1 new episode", text);
            Assert.Contains("https://emby.example/web/index.html#!/item?id=2", text);
            Assert.Contains("Primești acest e-mail", text);
        }

        [Fact]
        public void EmptyIssueSaysNothingNew() =>
            Assert.Contains("Nothing new in this period.", Template.Html(NewIssue(), new List<Entry>(), new Strings(Language.English)));

        [Fact]
        public void TestPrefaceShown() =>
            Assert.Contains("The email settings work", Template.Html(NewIssue(), Entries(1), new Strings(Language.English), new Strings(Language.English).TestBody));
    }
}

namespace MediaNewsletter.Tests
{
    public class Phase2Tests
    {
        static Issue NewIssue(Theme theme) => new Issue
        {
            Title = "T", Intro = "I", ServerName = "KongFlix", ServerUrl = "https://emby.example", Theme = theme,
            Since = new DateTimeOffset(2026, 11, 22, 0, 0, 0, TimeSpan.Zero), Until = new DateTimeOffset(2026, 11, 29, 0, 0, 0, TimeSpan.Zero)
        };

        static readonly List<Entry> One = new List<Entry> { new Entry { Kind = EntryKind.Movie, LinkId = "7", Title = "Film" } };

        [Fact]
        public void AutomaticDeclaresBothSchemesAndDarkBlock()
        {
            var html = Template.Html(NewIssue(Theme.Automatic), One, new Strings(Language.English));
            Assert.Contains("content=\"light dark\"", html);
            Assert.Contains("prefers-color-scheme: dark", html);
            Assert.Contains("background:#f4f4f5", html);
        }

        [Fact]
        public void LightAndDarkAreForced()
        {
            var light = Template.Html(NewIssue(Theme.Light), One, new Strings(Language.English));
            Assert.Contains("content=\"light\"", light);
            Assert.DoesNotContain("prefers-color-scheme", light);
            var dark = Template.Html(NewIssue(Theme.Dark), One, new Strings(Language.English));
            Assert.Contains("content=\"dark\"", dark);
            Assert.Contains("background:#141414", dark);
            Assert.DoesNotContain("prefers-color-scheme", dark);
        }

        [Fact]
        public void PostersEmbeddedUrlOrNone()
        {
            var i = NewIssue(Theme.Light);
            Assert.DoesNotContain("<img", Template.Html(i, One, new Strings(Language.English)));
            i.Posters["7"] = "cid:" + Issue.PosterContentId("7");
            Assert.Contains("src=\"cid:p7\"", Template.Html(i, One, new Strings(Language.English)));
            i.Posters["7"] = Issue.PosterUrl(ServerKind.Emby, "https://emby.example/", "7", 180);
            Assert.Contains("src=\"https://emby.example/emby/Items/7/Images/Primary?maxWidth=180&amp;quality=80\"", Template.Html(i, One, new Strings(Language.English)));
            Assert.Equal("", Issue.PosterUrl(ServerKind.Emby, "", "7", 180));
        }

        const string Guid1 = "4b1c6a2e9f0d4e8a9c3b7d5e1f2a3b4c";

        [Fact]
        public void JellyfinLinksAndPostersUseGuidsWithoutEmbyPrefix()
        {
            Assert.Equal("https://jf.example/Items/" + Guid1 + "/Images/Primary?maxWidth=180&quality=80",
                Issue.PosterUrl(ServerKind.Jellyfin, "https://jf.example/", Guid1, 180));
            var i = new Issue { ServerUrl = "https://jf.example", Server = ServerKind.Jellyfin };
            Assert.Equal("https://jf.example/web/#/details?id=" + Guid1, i.LinkFor(Guid1));
            Assert.Equal("p" + Guid1, Issue.PosterContentId(Guid1));
            var emby = new Issue { ServerUrl = "https://emby.example/" };
            Assert.Equal("https://emby.example/web/index.html#!/item?id=7", emby.LinkFor("7"));
            Assert.Equal("", new Issue { Server = ServerKind.Jellyfin }.LinkFor(Guid1));
        }

        [Fact]
        public void JellyfinEpisodesGroupBySeriesGuid()
        {
            var s = new Strings(Language.English);
            var items = new[]
            {
                new NewItem { Id = "e1", IsEpisode = true, SeriesId = Guid1, SeriesName = "Severance", Season = 2, Episode = 1, DateCreated = new DateTimeOffset(2026, 11, 28, 12, 0, 0, TimeSpan.Zero) },
                new NewItem { Id = "e2", IsEpisode = true, SeriesId = Guid1, SeriesName = "Severance", Season = 2, Episode = 2, DateCreated = new DateTimeOffset(2026, 11, 28, 12, 0, 0, TimeSpan.Zero).AddHours(1) },
            };
            var entries = Grouper.Group(items, s);
            Assert.Single(entries);
            Assert.Equal(Guid1, entries[0].LinkId);
        }

        [Fact]
        public void ArmsFirstThenSendsLaterSlotsOnce()
        {
            var slot = new DateTime(2026, 11, 29, 10, 0, 0);
            Assert.Equal(ScheduleAction.Arm, Timing.Decide(slot.AddHours(2), slot, null));
            Assert.Equal(ScheduleAction.Nothing, Timing.Decide(slot.AddHours(2), slot, slot));
            var next = slot.AddDays(7);
            Assert.Equal(ScheduleAction.Send, Timing.Decide(next.AddMinutes(5), next, slot));
            Assert.Equal(ScheduleAction.Nothing, Timing.Decide(next.AddMinutes(5), null, slot));
        }

        [Fact]
        public void NextSlotAfterNow()
        {
            var now = new DateTime(2026, 11, 29, 12, 0, 0); // Sunday, after 10:00
            Assert.Equal(new DateTime(2026, 12, 6, 10, 0, 0), Timing.NextSlot(now, Frequency.Weekly, DayOfWeek.Sunday, 1, 10));
            Assert.Equal(new DateTime(2026, 11, 29, 14, 0, 0), Timing.NextSlot(now, Frequency.Weekly, DayOfWeek.Sunday, 1, 14));
            Assert.Equal(new DateTime(2026, 12, 1, 8, 0, 0), Timing.NextSlot(now, Frequency.Monthly, DayOfWeek.Sunday, 1, 8));
            Assert.Null(Timing.NextSlot(now, Frequency.Off, DayOfWeek.Sunday, 1, 8));
        }

        [Fact]
        public void CompactCardsWhenPlotsHidden()
        {
            var i = NewIssue(Theme.Light);
            i.Posters["7"] = "cid:p7";
            i.HideOverviewsAbove = 10;
            Assert.Contains("width=\"90\" height=\"135\"", Template.Html(i, One, new Strings(Language.English)));
            i.HideOverviewsAbove = -1;
            var compact = Template.Html(i, One, new Strings(Language.English));
            Assert.Contains("width=\"60\" height=\"90\"", compact);
            Assert.Contains("valign=\"middle\"", compact);
        }

        [Fact]
        public void NextIssueTextCountsFirst()
        {
            var t = Timing.NextIssueText(14, 1, "every Sunday at 10:00", new DateTime(2026, 12, 6, 10, 0, 0), new[] { "A", "B" });
            Assert.Equal("14 entries · 1 recipient · every Sunday at 10:00 · next: Sunday 6 Dec 10:00. A · B", t);
            Assert.StartsWith("1 entry · 0 recipients", Timing.NextIssueText(1, 0, "x", null, new[] { "A" }));
        }
    }
}
