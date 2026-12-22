namespace CarCareTracker.Models
{
    /// <summary>Where a member gets the reminder at the exact time, so that nobody is reminded twice.</summary>
    public static class TaskReminderChannel
    {
        /// <summary>Scheduled on the phone by the app itself.</summary>
        public const string App = "app";
        /// <summary>Pushed by Home Assistant.</summary>
        public const string HomeAssistant = "ha";
        public static bool IsKnown(string? channel) => channel == App || channel == HomeAssistant;
    }
    /// <summary>
    /// One thing to do for the household. A repeating task is a single record: its due date is the open occurrence,
    /// and finishing it moves the due date on to the next one. Dates and times are wall-clock time in Vietnam.
    /// </summary>
    public class HouseholdTask
    {
        /// <summary>AssigneeId of a task for everybody: whoever does it first finishes it. No user has the id 0.</summary>
        public const int Everyone = 0;
        public int Id { get; set; }
        public int HouseholdId { get; set; }
        /// <summary>Goes up with every change; the ETag of the API.</summary>
        public int Version { get; set; }
        public string Title { get; set; } = string.Empty;
        public string Notes { get; set; } = string.Empty;
        public int AssigneeId { get; set; }
        /// <summary>yyyy-MM-dd; empty when the task has no due date.</summary>
        public string DueDate { get; set; } = string.Empty;
        /// <summary>HH:mm; empty when the task is due some time that day.</summary>
        public string DueTime { get; set; } = string.Empty;
        public bool Important { get; set; }
        /// <summary>Minutes before the due time (before 08:00 when the task has no time).</summary>
        public List<int> ReminderMinutes { get; set; } = new();
        /// <summary>RFC 5545 recurrence rule without the "RRULE:" prefix; empty when it does not repeat.</summary>
        public string Repeat { get; set; } = string.Empty;
        /// <summary>First date of the series: it decides which weeks or months count when the interval is above 1.</summary>
        public string RepeatStart { get; set; } = string.Empty;
        /// <summary>True: the next date counts from the day it was done. False: from the calendar.</summary>
        public bool RepeatFromCompletion { get; set; }
        public bool HideFromHomeAssistant { get; set; }
        /// <summary>Set when the task (or the last occurrence of the series) is done.</summary>
        public bool Done { get; set; }
        /// <summary>Newest last, at most TaskRules.MaxCompletions.</summary>
        public List<TaskCompletion> Completions { get; set; } = new();
        public int CreatedById { get; set; }
        public string CreatedBy { get; set; } = string.Empty;
        public DateTime CreatedAtUtc { get; set; }
        public string UpdatedBy { get; set; } = string.Empty;
        public DateTime UpdatedAtUtc { get; set; }
        /// <summary>Set while the task is in the bin; it is removed for good after 30 days.</summary>
        public DateTime? DeletedAtUtc { get; set; }
        /// <summary>Hash of the Idempotency-Key it was made with, so that a retry does not add it twice.</summary>
        public string Fingerprint { get; set; } = string.Empty;
    }
    public class TaskCompletion
    {
        /// <summary>The due date that was finished; empty for a task without one.</summary>
        public string Occurrence { get; set; } = string.Empty;
        /// <summary>The due date before it was finished, to put back when it is undone.</summary>
        public string PreviousDueDate { get; set; } = string.Empty;
        public DateTime AtUtc { get; set; }
        public int ById { get; set; }
        public string By { get; set; } = string.Empty;
    }
    /// <summary>A member's own settings; Id is the user id.</summary>
    public class TaskSettings
    {
        public int Id { get; set; }
        public string ReminderChannel { get; set; } = TaskReminderChannel.App;
    }
}
