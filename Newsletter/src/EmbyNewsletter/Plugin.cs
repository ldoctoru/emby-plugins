using System;
using System.IO;
using System.Linq;
using System.Threading;
using Emby.Web.GenericEdit.Elements;
using EmbyNewsletter.Core;
using MediaBrowser.Common;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Common.Plugins;
using MediaBrowser.Controller;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Plugins;
using MediaBrowser.Model.Drawing;
using MediaBrowser.Model.Logging;
using MediaBrowser.Model.Serialization;

namespace EmbyNewsletter
{
    public class Plugin : BasePluginSimpleUI<PluginOptions>, IHasThumbImage
    {
        public static Plugin Instance { get; private set; }

        readonly IApplicationHost host;
        readonly ILogger log;

        static StatusItem lastTest = new StatusItem("Test email", "Not sent yet. Tick \"Send a Test Email When I Save\" and save.", ItemStatus.Unavailable);

        public Plugin(IApplicationHost applicationHost, ILogManager logManager) : base(applicationHost)
        {
            Instance = this;
            host = applicationHost;
            log = logManager.GetLogger(Name);
        }

        public override string Name => "Newsletter";
        public override string Description => "Emails your users the films and episodes added to Emby, on a schedule you set.";
        public override Guid Id => new Guid("a5d67d9f-a0aa-4f0b-aaa6-0db459a0f09d");

        public PluginOptions Options => GetOptions();

        public Newsletter CreateNewsletter()
        {
            var server = host.Resolve<IServerApplicationHost>();
            return new Newsletter(host.Resolve<ILibraryManager>(), host.Resolve<IJsonSerializer>(), host.Resolve<IApplicationPaths>(), log,
                server?.FriendlyName ?? "Emby");
        }

        protected override PluginOptions OnBeforeShowUI(PluginOptions o)
        {
            try
            {
                var nl = CreateNewsletter();
                var state = nl.ReadState();
                var issue = nl.NewIssue(o, state, DateTimeOffset.UtcNow);
                var entries = nl.Collect(o, issue);
                var s = new Strings(o.Language);
                var next = entries.Count == 0 ? s.NothingNew
                    : entries.Count + " entries since " + s.Date(issue.Since) + ": " + string.Join(" · ", entries.Take(10).Select(e => e.Title + (e.Detail.Length > 0 ? " (" + e.Detail + ")" : "")));
                var slot = Schedule.LastSlot(DateTime.Now, o.Frequency, o.Weekday, o.DayOfMonth, o.Hour);
                var recipients = Schedule.ParseRecipients(o.Recipients).Count;
                o.Preview = new StatusItem("Next issue", next + " · " + recipients + " recipients · " + When(o), entries.Count > 0 ? ItemStatus.Succeeded : ItemStatus.Unavailable);
                o.LastSent = state.LastSentUtc.HasValue
                    ? new StatusItem("Last sent", state.LastSentUtc.Value.ToLocalTime().ToString("yyyy-MM-dd HH:mm") + " · " + state.LastEntries + " entries to " + state.LastRecipients + " recipients" +
                        (state.LastError.Length > 0 ? " · failed: " + state.LastError : ""), state.LastError.Length > 0 ? ItemStatus.Warning : ItemStatus.Succeeded)
                    : new StatusItem("Last sent", "Never." + (state.LastError.Length > 0 ? " Last error: " + state.LastError : ""), state.LastError.Length > 0 ? ItemStatus.Failed : ItemStatus.Unavailable);
            }
            catch (Exception e)
            {
                log.Warn("Newsletter: preview failed: {0}", e.Message);
                o.Preview = new StatusItem("Next issue", "Couldn't build the preview: " + e.Message, ItemStatus.Failed);
            }
            o.TestResult = lastTest;
            return base.OnBeforeShowUI(o);
        }

        static string When(PluginOptions o)
        {
            switch (o.Frequency)
            {
                case Frequency.Weekly: return "every " + o.Weekday + " at " + o.Hour.ToString("00") + ":00";
                case Frequency.EveryTwoWeeks: return "every other " + o.Weekday + " at " + o.Hour.ToString("00") + ":00";
                case Frequency.Monthly: return "on day " + o.DayOfMonth + " of each month at " + o.Hour.ToString("00") + ":00";
                default: return "automatic sending is off";
            }
        }

        protected override bool OnOptionsSaving(PluginOptions o)
        {
            if (o.SendTestOnSave)
            {
                o.SendTestOnSave = false;
                try
                {
                    using (var cts = new CancellationTokenSource(TimeSpan.FromSeconds(60)))
                    {
                        var result = CreateNewsletter().RunAsync(o, true, null, cts.Token).GetAwaiter().GetResult();
                        var ok = result.Contains(" recipients") && !result.Contains("Failed:");
                        lastTest = new StatusItem("Test email", DateTime.Now.ToString("HH:mm") + " · " + result, ok ? ItemStatus.Succeeded : ItemStatus.Failed);
                    }
                }
                catch (Exception e)
                {
                    log.Warn("Newsletter: test email failed: {0}", e.Message);
                    lastTest = new StatusItem("Test email", DateTime.Now.ToString("HH:mm") + " · " + e.Message, ItemStatus.Failed);
                }
            }
            return base.OnOptionsSaving(o);
        }

        public Stream GetThumbImage() => GetType().Assembly.GetManifestResourceStream(GetType().Namespace + ".thumb.png");
        public ImageFormat ThumbImageFormat => ImageFormat.Png;
    }
}
