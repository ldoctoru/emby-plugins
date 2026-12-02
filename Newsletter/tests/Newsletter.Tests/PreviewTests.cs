using System;
using System.IO;
using MediaNewsletter.Core;
using Xunit;

namespace MediaNewsletter.Tests
{
    /// <summary>Writes a sample newsletter to $NEWSLETTER_PREVIEW (a folder) to look at in a browser; does nothing otherwise.</summary>
    public class PreviewTests
    {
        [Fact]
        public void WritesSamplePreview()
        {
            var dir = Environment.GetEnvironmentVariable("NEWSLETTER_PREVIEW");
            var t0 = new DateTimeOffset(2026, 11, 28, 12, 0, 0, TimeSpan.Zero);
            var items = new[]
            {
                new NewItem { Id = "1", Name = "Dune: Part Two", Year = 2024, DateCreated = t0, Genres = new[] { "Science Fiction", "Adventure" }, RuntimeMinutes = 166, Rating = 8.2f, OfficialRating = "PG-13",
                    Overview = "Paul Atreides unites with Chani and the Fremen while on a warpath of revenge against the conspirators who destroyed his family." },
                new NewItem { Id = "2", Name = "Conclave", Year = 2024, DateCreated = t0.AddHours(-30), Genres = new[] { "Drama", "Thriller" }, RuntimeMinutes = 120, Rating = 7.3f,
                    Overview = "Cardinal Lawrence oversees one of the world's most secretive and ancient events, selecting a new Pope." },
                new NewItem { Id = "11", IsEpisode = true, SeriesId = "100", SeriesName = "Severance", SeriesYear = 2022, SeriesRating = 8.7f, SeriesGenres = new[] { "Drama", "Mystery" }, Season = 2, Episode = 5, DateCreated = t0.AddHours(-2),
                    SeriesOverview = "Mark leads a team of office workers whose memories have been surgically divided between their work and personal lives." },
                new NewItem { Id = "12", IsEpisode = true, SeriesId = "100", SeriesName = "Severance", SeriesYear = 2022, SeriesRating = 8.7f, SeriesGenres = new[] { "Drama", "Mystery" }, Season = 2, Episode = 6, DateCreated = t0.AddHours(-1),
                    SeriesOverview = "Mark leads a team of office workers whose memories have been surgically divided between their work and personal lives." },
                new NewItem { Id = "21", IsEpisode = true, SeriesId = "200", SeriesName = "MobLand", SeriesYear = 2025, SeriesRating = 7.9f, SeriesGenres = new[] { "Crime", "Drama" }, Season = 1, Episode = 1, DateCreated = t0.AddHours(-50), SeriesIsNew = true,
                    SeriesOverview = "Two mob families clash in a war that threatens to topple empires and lives." },
            };
            foreach (var lang in new[] { Language.English, Language.Romana })
            {
                var s = new Strings(lang);
                var issue = new Issue { Title = s.DefaultTitle, Intro = s.DefaultIntro, ServerName = "KongFlix", ServerUrl = "https://emby.whivil.eu", Language = lang,
                    Since = t0.AddDays(-7), Until = t0, Theme = Theme.Automatic, HideOverviewsAbove = 3 };
                foreach (var id in new[] { "1", "2", "100", "200" }) issue.Posters[id] = "poster-" + id + ".png";
                var html = Template.Html(issue, Grouper.Group(items, s), s);
                Assert.Contains("Severance", html);
                if (!string.IsNullOrEmpty(dir)) File.WriteAllText(Path.Combine(dir, "preview-" + lang + ".html"), html);
            }
        }
    }
}
