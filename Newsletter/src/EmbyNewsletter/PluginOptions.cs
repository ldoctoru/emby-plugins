using System;
using System.ComponentModel;
using Emby.Web.GenericEdit;
using Emby.Web.GenericEdit.Elements;
using MediaNewsletter.Core;
using MediaBrowser.Model.Attributes;

namespace EmbyNewsletter
{
    /// <summary>The settings page (Dashboard → Plugins → Newsletter).</summary>
    public class PluginOptions : EditableOptionsBase
    {
        public override string EditorTitle => "Newsletter";

        public override string EditorDescription =>
            "Emails your users what was added to Emby: films one by one, new episodes grouped by series and season. " +
            "Gmail works with an app password (Google Account → Security → App passwords).";

        // ---------------------------------------------------------------- status
        [DisplayName("Next Issue")]
        [Description("What would be sent now: added since the last newsletter (or the look-back days the first time).")]
        public StatusItem Preview { get; set; } = new StatusItem();

        [DisplayName("Last Sent")]
        public StatusItem LastSent { get; set; } = new StatusItem();

        [DisplayName("Test Email")]
        public StatusItem TestResult { get; set; } = new StatusItem();

        // ---------------------------------------------------------------- schedule
        [DisplayName("Send")]
        [Description("How often the newsletter goes out. Off = only with Scheduled Tasks → Newsletter → Send Newsletter Now.")]
        public Frequency Frequency { get; set; } = Frequency.Weekly;

        [DisplayName("Day of the Week")]
        [Description("For Weekly and Every Two Weeks.")]
        public DayOfWeek Weekday { get; set; } = DayOfWeek.Sunday;

        [DisplayName("Day of the Month")]
        [Description("For Monthly (29-31 become the last day in shorter months).")]
        [MinValue(1), MaxValue(31)]
        public int DayOfMonth { get; set; } = 1;

        [DisplayName("Hour")]
        [Description("Hour of the day on the server's clock (0-23).")]
        [MinValue(0), MaxValue(23)]
        public int Hour { get; set; } = 10;

        // ---------------------------------------------------------------- content
        [DisplayName("Language")]
        public Language Language { get; set; } = Language.English;

        [DisplayName("Theme")]
        [Description("Automatic: light, and dark in mail apps set to dark mode.")]
        public Theme Theme { get; set; } = Theme.Automatic;

        [DisplayName("Posters")]
        [Description("Embedded: attached inside the email (always shows). From the Server: loaded from the server address when the email is opened (smaller email). Off: no pictures.")]
        public PosterMode Posters { get; set; } = PosterMode.Embedded;

        [DisplayName("Recipients")]
        [Description("One email address per line.")]
        [EditMultiline(5)]
        public string Recipients { get; set; } = "";

        [DisplayName("Libraries")]
        [Description("Library names separated by commas, e.g. Movies, TV Shows. Empty = every film and series library.")]
        public string Libraries { get; set; } = "";

        [DisplayName("Include Films")]
        public bool IncludeMovies { get; set; } = true;

        [DisplayName("Include Series")]
        public bool IncludeSeries { get; set; } = true;

        [DisplayName("Look Back (Days) for the First Issue")]
        [MinValue(1), MaxValue(365)]
        public int LookbackDays { get; set; } = 7;

        [DisplayName("Maximum Entries")]
        [Description("Longer lists end with \"…and N more\".")]
        [MinValue(1), MaxValue(200)]
        public int MaxEntries { get; set; } = 20;

        [DisplayName("Hide Plots Above")]
        [Description("Leave out the plots when there are more entries than this. 0 = always show, -1 = never.")]
        [MinValue(-1), MaxValue(200)]
        public int HideOverviewsAbove { get; set; } = 10;

        [DisplayName("Server Name")]
        [Description("Shown in the subject and title, e.g. KongFlix. Empty = the server's name.")]
        public string ServerName { get; set; } = "";

        [DisplayName("Server Address for Links")]
        [Description("Where the titles link to, e.g. https://emby.whivil.eu. Empty = no links.")]
        public string ServerUrl { get; set; } = "https://emby.whivil.eu";

        [DisplayName("Subject")]
        [Description("Empty = \"New on {server}\". You can use {server}, {from} and {to}.")]
        public string Subject { get; set; } = "";

        [DisplayName("Title")]
        [Description("Empty = \"What's new on {server}\".")]
        public string Title { get; set; } = "";

        [DisplayName("Intro")]
        [Description("Empty = \"Films and series added from {from} to {to}.\"")]
        [EditMultiline(3)]
        public string Intro { get; set; } = "";

        // ---------------------------------------------------------------- mail
        [DisplayName("SMTP Server")]
        public string SmtpHost { get; set; } = "smtp.gmail.com";

        [DisplayName("SMTP Port")]
        [Description("587 (STARTTLS) for Gmail.")]
        [MinValue(1), MaxValue(65535)]
        public int SmtpPort { get; set; } = 587;

        [DisplayName("Use STARTTLS")]
        public bool SmtpTls { get; set; } = true;

        [DisplayName("SMTP User")]
        [Description("For Gmail: your full Gmail address.")]
        public string SmtpUser { get; set; } = "";

        [DisplayName("SMTP Password")]
        [Description("For Gmail: a 16-character app password, not your Google password.")]
        [IsPassword]
        public string SmtpPassword { get; set; } = "";

        [DisplayName("From Name")]
        [Description("Empty = the server name.")]
        public string FromName { get; set; } = "";

        [DisplayName("From Address")]
        [Description("Empty = the SMTP user.")]
        public string FromAddress { get; set; } = "";

        // ---------------------------------------------------------------- Telegram
        [DisplayName("Also Send to Telegram")]
        [Description("Posts the newsletter to Telegram chats too: the list with links, then the posters as albums.")]
        public bool TelegramEnabled { get; set; }

        [DisplayName("Telegram Bot Token")]
        [Description("From @BotFather (/newbot). Add the bot to the group or channel first.")]
        [IsPassword]
        public string TelegramToken { get; set; } = "";

        [DisplayName("Telegram Chats")]
        [Description("Chat ids separated by commas: a person (710404876), a group (-1001234567890) or a public channel (@name). A person must have started the bot first.")]
        public string TelegramChats { get; set; } = "";

        [DisplayName("Posters in Telegram")]
        public bool TelegramPosters { get; set; } = true;

        [DisplayName("Send a Test Email When I Save")]
        [Description("Sends the next issue, marked as a test, to the address below (or the SMTP user), and to the Telegram chats when Telegram is on. The result shows under Test Email.")]
        public bool SendTestOnSave { get; set; }

        [DisplayName("Test Address")]
        public string TestAddress { get; set; } = "";
    }
}
