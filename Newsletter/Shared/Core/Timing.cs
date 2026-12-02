using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace MediaNewsletter.Core
{
    public enum ScheduleAction
    {
        Nothing,
        /// <summary>First check after install or after the schedule changed: the slot that already passed is marked as handled, not sent.</summary>
        Arm,
        Send
    }

    public static class Timing
    {
        /// <summary>What the 15-minute check does with the latest planned slot.</summary>
        public static ScheduleAction Decide(DateTime now, DateTime? lastSlot, DateTime? handledSlot)
        {
            if (!lastSlot.HasValue) return ScheduleAction.Nothing;
            if (!handledSlot.HasValue) return ScheduleAction.Arm;
            return Schedule.IsDue(now, lastSlot, handledSlot) ? ScheduleAction.Send : ScheduleAction.Nothing;
        }

        /// <summary>The next planned send after <paramref name="now"/>, or null when off.</summary>
        public static DateTime? NextSlot(DateTime now, Frequency f, DayOfWeek day, int dayOfMonth, int hour)
        {
            if (f == Frequency.Off) return null;
            hour = Math.Max(0, Math.Min(23, hour));
            for (int d = 0; d <= 62; d++)
            {
                var t = now.Date.AddDays(d).AddHours(hour);
                if (t <= now) continue;
                if (Schedule.LastSlot(t, f, day, dayOfMonth, hour) == t) return t;
            }
            return null;
        }

        public static string When(Frequency f, DayOfWeek day, int dayOfMonth, int hour)
        {
            var h = hour.ToString("00", CultureInfo.InvariantCulture) + ":00";
            switch (f)
            {
                case Frequency.Weekly: return "every " + day + " at " + h;
                case Frequency.EveryTwoWeeks: return "every other " + day + " at " + h;
                case Frequency.Monthly: return "on day " + dayOfMonth + " of each month at " + h;
                default: return "automatic sending is off";
            }
        }

        static string Plural(int n, string one) => n + " " + one + (n == 1 ? "" : "s");

        /// <summary>"14 entries · 1 recipient · every Sunday at 10:00 · next: Sunday 6 Dec 10:00" then the first titles.</summary>
        public static string NextIssueText(int entries, int recipients, string when, DateTime? next, IEnumerable<string> titles)
        {
            var head = Plural(entries, "entry").Replace("entrys", "entries") + " · " + Plural(recipients, "recipient") + " · " + when;
            if (next.HasValue) head += " · next: " + next.Value.ToString("dddd d MMM HH:mm", CultureInfo.InvariantCulture);
            var list = titles.ToList();
            return list.Count == 0 ? head + ". Nothing new yet." : head + ". " + string.Join(" · ", list);
        }
    }
}
