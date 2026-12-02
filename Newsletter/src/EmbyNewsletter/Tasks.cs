using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MediaNewsletter.Core;
using MediaBrowser.Model.Logging;
using MediaBrowser.Model.Tasks;

namespace EmbyNewsletter
{
    /// <summary>Scheduled Tasks → Newsletter → Send Newsletter Now: sends what was added since the last one, whatever the schedule.</summary>
    public sealed class SendNowTask : IScheduledTask
    {
        readonly ILogger log;
        public SendNowTask(ILogManager logManager) { log = logManager.GetLogger("Newsletter"); }

        public string Name => "Send Newsletter Now";
        public string Key => "NewsletterSendNow";
        public string Description => "Sends the newsletter now to every recipient (only when something new was added).";
        public string Category => "Newsletter";
        public IEnumerable<TaskTriggerInfo> GetDefaultTriggers() => Array.Empty<TaskTriggerInfo>();

        public async Task Execute(CancellationToken cancellationToken, IProgress<double> progress)
        {
            var result = await Plugin.Instance.CreateNewsletter().RunAsync(Plugin.Instance.Options, false, null, cancellationToken).ConfigureAwait(false);
            log.Info("Newsletter: send now: {0}", result);
            progress.Report(100);
        }
    }

    /// <summary>
    /// Checks every hour whether the schedule on the settings page is due, and sends once per planned slot.
    /// Hidden from the Scheduled Tasks list: the schedule lives on the settings page.
    /// </summary>
    public sealed class ScheduleCheckTask : IScheduledTask, IConfigurableScheduledTask
    {
        readonly ILogger log;
        public ScheduleCheckTask(ILogManager logManager) { log = logManager.GetLogger("Newsletter"); }

        public string Name => "Newsletter Schedule";
        public string Key => "NewsletterScheduleCheck";
        public string Description => "Sends the newsletter when the schedule on the settings page is due.";
        public string Category => "Newsletter";
        public bool IsHidden => true;
        public bool IsEnabled => true;
        public bool IsLogged => false;

        public IEnumerable<TaskTriggerInfo> GetDefaultTriggers() => new[]
        {
            new TaskTriggerInfo { Type = TaskTriggerInfo.TriggerInterval, IntervalTicks = TimeSpan.FromMinutes(15).Ticks }
        };

        public async Task Execute(CancellationToken cancellationToken, IProgress<double> progress)
        {
            var o = Plugin.Instance.Options;
            var nl = Plugin.Instance.CreateNewsletter();
            var now = DateTime.Now;
            var slot = Schedule.LastSlot(now, o.Frequency, o.Weekday, o.DayOfMonth, o.Hour);
            var state = nl.ReadState();
            var action = Timing.Decide(now, slot, state.LastSlot);
            if (action == ScheduleAction.Arm)
            {
                // the slot passed before the plugin or this schedule existed: don't send it, wait for the next one
                state.LastSlot = slot;
                nl.WriteState(state);
                log.Info("Newsletter: schedule armed; first issue at {0:yyyy-MM-dd HH:mm}", Timing.NextSlot(now, o.Frequency, o.Weekday, o.DayOfMonth, o.Hour));
                return;
            }
            if (action != ScheduleAction.Send) return;
            log.Info("Newsletter: scheduled issue for {0:yyyy-MM-dd HH:mm}", slot);
            var result = await nl.RunAsync(o, false, slot, cancellationToken).ConfigureAwait(false);
            log.Info("Newsletter: scheduled issue: {0}", result);
            progress.Report(100);
        }
    }
}
