using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MediaBrowser.Model.Tasks;
using MediaNewsletter.Core;
using Microsoft.Extensions.Logging;

namespace JellyfinNewsletter
{
    /// <summary>Scheduled Tasks → Newsletter → Send Newsletter Now: sends what was added since the last one, whatever the schedule.</summary>
    public sealed class SendNowTask : IScheduledTask
    {
        readonly NewsletterService newsletter;
        readonly ILogger<SendNowTask> log;

        public SendNowTask(NewsletterService newsletter, ILogger<SendNowTask> log)
        {
            this.newsletter = newsletter;
            this.log = log;
        }

        public string Name => "Send Newsletter Now";
        public string Key => "NewsletterSendNow";
        public string Description => "Sends the newsletter now to every recipient (only when something new was added).";
        public string Category => "Newsletter";
        public IEnumerable<TaskTriggerInfo> GetDefaultTriggers() => Array.Empty<TaskTriggerInfo>();

        public async Task ExecuteAsync(IProgress<double> progress, CancellationToken cancellationToken)
        {
            var (result, _) = await newsletter.RunAsync(false, null, cancellationToken).ConfigureAwait(false);
            log.LogInformation("Newsletter: send now: {Result}", result);
            progress.Report(100);
        }
    }

    /// <summary>
    /// Checks every 15 minutes whether the schedule on the settings page is due, and sends once per planned slot.
    /// Hidden from the Scheduled Tasks list: the schedule lives on the settings page.
    /// </summary>
    public sealed class ScheduleCheckTask : IScheduledTask, IConfigurableScheduledTask
    {
        readonly NewsletterService newsletter;
        readonly ILogger<ScheduleCheckTask> log;

        public ScheduleCheckTask(NewsletterService newsletter, ILogger<ScheduleCheckTask> log)
        {
            this.newsletter = newsletter;
            this.log = log;
        }

        public string Name => "Newsletter Schedule";
        public string Key => "NewsletterScheduleCheck";
        public string Description => "Sends the newsletter when the schedule on the settings page is due.";
        public string Category => "Newsletter";
        public bool IsHidden => true;
        public bool IsEnabled => true;
        public bool IsLogged => false;

        public IEnumerable<TaskTriggerInfo> GetDefaultTriggers() => new[]
        {
            new TaskTriggerInfo { Type = TaskTriggerInfoType.IntervalTrigger, IntervalTicks = TimeSpan.FromMinutes(15).Ticks }
        };

        public async Task ExecuteAsync(IProgress<double> progress, CancellationToken cancellationToken)
        {
            var o = Plugin.Instance.Configuration;
            var now = DateTime.Now;
            var slot = Schedule.LastSlot(now, o.Frequency, o.Weekday, o.DayOfMonth, o.Hour);
            var state = newsletter.ReadState();
            var action = Timing.Decide(now, slot, state.LastSlot);
            if (action == ScheduleAction.Arm)
            {
                // the slot passed before the plugin or this schedule existed: don't send it, wait for the next one
                state.LastSlot = slot;
                newsletter.WriteState(state);
                log.LogInformation("Newsletter: schedule armed; first issue at {Next:yyyy-MM-dd HH:mm}", Timing.NextSlot(now, o.Frequency, o.Weekday, o.DayOfMonth, o.Hour));
                return;
            }
            if (action != ScheduleAction.Send) return;
            log.LogInformation("Newsletter: scheduled issue for {Slot:yyyy-MM-dd HH:mm}", slot);
            var (result, _) = await newsletter.RunAsync(false, slot, cancellationToken).ConfigureAwait(false);
            log.LogInformation("Newsletter: scheduled issue: {Result}", result);
            progress.Report(100);
        }
    }
}
