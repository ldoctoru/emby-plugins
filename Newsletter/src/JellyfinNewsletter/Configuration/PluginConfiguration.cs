using System;
using MediaBrowser.Model.Plugins;
using MediaNewsletter.Core;

namespace JellyfinNewsletter.Configuration
{
    /// <summary>The settings saved by the plugin page (Dashboard → Plugins → Newsletter). Same fields and defaults as the Emby plugin.</summary>
    public class PluginConfiguration : BasePluginConfiguration
    {
        // schedule
        public Frequency Frequency { get; set; } = Frequency.Weekly;
        public DayOfWeek Weekday { get; set; } = DayOfWeek.Sunday;
        public int DayOfMonth { get; set; } = 1;
        public int Hour { get; set; } = 10;

        // content
        public Language Language { get; set; } = Language.English;
        public Theme Theme { get; set; } = Theme.Automatic;
        public PosterMode Posters { get; set; } = PosterMode.Embedded;
        public string Recipients { get; set; } = "";
        public string Libraries { get; set; } = "";
        public bool IncludeMovies { get; set; } = true;
        public bool IncludeSeries { get; set; } = true;
        public int LookbackDays { get; set; } = 7;
        public int MaxEntries { get; set; } = 20;
        public int HideOverviewsAbove { get; set; } = 10;
        public string ServerName { get; set; } = "";
        /// <summary>Where the titles link to; empty = no links (posters then can't be "From the Server" either).</summary>
        public string ServerUrl { get; set; } = "";
        public string Subject { get; set; } = "";
        public string Title { get; set; } = "";
        public string Intro { get; set; } = "";

        // mail
        public string SmtpHost { get; set; } = "smtp.gmail.com";
        public int SmtpPort { get; set; } = 587;
        public bool SmtpTls { get; set; } = true;
        public string SmtpUser { get; set; } = "";
        public string SmtpPassword { get; set; } = "";
        public string FromName { get; set; } = "";
        public string FromAddress { get; set; } = "";
        public string TestAddress { get; set; } = "";

        // Telegram
        public bool TelegramEnabled { get; set; }
        public string TelegramToken { get; set; } = "";
        public string TelegramChats { get; set; } = "";
        public bool TelegramPosters { get; set; } = true;
    }
}
