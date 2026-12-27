namespace CarCareTracker.Models
{
    /// <summary>The couple's notes from one monthly money meeting.</summary>
    public class MoneyMeetingNote
    {
        public int UserId { get; set; }
        public DateTime TimestampUtc { get; set; }
        public string Text { get; set; } = string.Empty;
    }
    public class MoneyMeetingNoteInput
    {
        public string Text { get; set; } = string.Empty;
    }
    /// <summary>One-page summary of the last finished budget cycle, to talk through once a month.</summary>
    public class MoneyMeetingViewModel
    {
        public bool HasProfile { get; set; }
        public DateOnly CycleStart { get; set; }
        public DateOnly CycleEnd { get; set; }
        public long MoneyIn { get; set; }
        public long MoneyOut { get; set; }
        public long Net => MoneyIn - MoneyOut;
        /// <summary>Part of MoneyOut found only from the bank balance.</summary>
        public long UnrecordedOut { get; set; }
        /// <summary>Money out with no category, so not counted against any limit.</summary>
        public long UncategorizedOut { get; set; }
        /// <summary>Categories with a limit, fullest first, for the whole cycle.</summary>
        public List<CategoryLimitStatus> Limits { get; set; } = new List<CategoryLimitStatus>();
        /// <summary>Notes saved for this cycle; null when none yet.</summary>
        public MoneyMeetingNote? Notes { get; set; }
        public Dictionary<int, string> UserNames { get; set; } = new Dictionary<int, string>();
    }
}
