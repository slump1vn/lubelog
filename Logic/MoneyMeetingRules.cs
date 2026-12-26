using CarCareTracker.Models;

namespace CarCareTracker.Logic
{
    /// <summary>Pure rules for the monthly money meeting.</summary>
    public static class MoneyMeetingRules
    {
        public const string AuditEntity = "MoneyMeeting";
        public const int MaxNoteLength = 2000;
        /// <summary>Last finished budget cycle as of today (the cycle before the one running now).</summary>
        public static (DateOnly Start, DateOnly End) ReviewedCycle(DateOnly today, int cycleStartDay)
        {
            return AssistantRules.PeriodRange(today, cycleStartDay, AssistantPeriod.Previous);
        }
        /// <summary>The audit entry that holds notes for a cycle: Action carries the cycle's first day.</summary>
        public static string ActionFor(DateOnly cycleStart) => cycleStart.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        /// <summary>Trimmed notes cut to the maximum length; empty when there is nothing to keep.</summary>
        public static string NormalizeNote(string? text)
        {
            var trimmed = (text ?? string.Empty).Replace("\r\n", "\n").Trim();
            return trimmed.Length > MaxNoteLength ? trimmed[..MaxNoteLength] : trimmed;
        }
        /// <summary>The newest notes saved for the cycle, or null.</summary>
        public static MoneyMeetingNote? FindNotes(IEnumerable<BudgetAuditEntry> entries, DateOnly cycleStart)
        {
            var action = ActionFor(cycleStart);
            var entry = entries.Where(x => x.Entity == AuditEntity && x.Action == action).OrderByDescending(x => x.TimestampUtc).FirstOrDefault();
            return entry == null ? null : new MoneyMeetingNote { UserId = entry.UserId, TimestampUtc = entry.TimestampUtc, Text = entry.After };
        }
    }
}
