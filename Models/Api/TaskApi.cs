namespace CarCareTracker.Models.Api
{
    // Shared to-do list of the household: /api/v1/tasks for the apps, /api/v1/ha/tasks for Home Assistant.

    public class TaskMemberDto
    {
        /// <summary>User id; can be negative (the admin account). 0 is never a member: it means everybody.</summary>
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
        /// <summary>"app" or "ha": where this member gets reminders at the exact time.</summary>
        public string ReminderChannel { get; set; } = TaskReminderChannel.App;
    }
    public class TaskReminderDto
    {
        public DateTime AtUtc { get; set; }
        /// <summary>The occurrence this reminder is for.</summary>
        public DateOnly DueDate { get; set; }
    }
    public class TaskDto
    {
        public int Id { get; set; }
        /// <summary>Send it back as the ETag ("version") in If-Match when changing the task.</summary>
        public int Version { get; set; }
        public string Title { get; set; } = string.Empty;
        public string Notes { get; set; } = string.Empty;
        /// <summary>User id, or 0 for everybody.</summary>
        public int AssigneeId { get; set; }
        /// <summary>Name of the assignee; empty for everybody.</summary>
        public string Assignee { get; set; } = string.Empty;
        public DateOnly? DueDate { get; set; }
        /// <summary>HH:mm, Vietnam time; null when only the day matters.</summary>
        public string? DueTime { get; set; }
        public bool Important { get; set; }
        public List<int> ReminderMinutes { get; set; } = new();
        /// <summary>RFC 5545 rule such as "FREQ=WEEKLY;BYDAY=MO,TH"; null when it does not repeat.</summary>
        public string? Repeat { get; set; }
        /// <summary>The rule in Vietnamese; empty when it does not repeat.</summary>
        public string RepeatText { get; set; } = string.Empty;
        public bool RepeatFromCompletion { get; set; }
        public bool HideFromHomeAssistant { get; set; }
        public bool Done { get; set; }
        /// <summary>"overdue", "today", "week" (next 7 days), "later" or "none" (no due date).</summary>
        public string Bucket { get; set; } = string.Empty;
        /// <summary>The coming reminders, soonest first, also of the next occurrences.</summary>
        public List<TaskReminderDto> Reminders { get; set; } = new();
        public string CreatedBy { get; set; } = string.Empty;
        public string UpdatedBy { get; set; } = string.Empty;
        public DateTime UpdatedAtUtc { get; set; }
    }
    /// <summary>A finished task, or one finished occurrence of a repeating task.</summary>
    public class TaskDoneDto
    {
        public int TaskId { get; set; }
        public string Title { get; set; } = string.Empty;
        public DateOnly? Occurrence { get; set; }
        public DateTime CompletedAtUtc { get; set; }
        public string CompletedBy { get; set; } = string.Empty;
        /// <summary>Only the newest completion of a task can be undone.</summary>
        public bool CanReopen { get; set; }
    }
    public class TaskListDto
    {
        public DateOnly Today { get; set; }
        /// <summary>The caller's user id, to tell "mine" apart.</summary>
        public int MyId { get; set; }
        public List<TaskMemberDto> Members { get; set; } = new();
        /// <summary>Open tasks: overdue first, then by due date; those without a date last.</summary>
        public List<TaskDto> Open { get; set; } = new();
        /// <summary>Finished in the last 30 days, newest first (at most 50).</summary>
        public List<TaskDoneDto> Done { get; set; } = new();
        /// <summary>In the bin, newest first; gone for good after 30 days.</summary>
        public List<TaskDto> Deleted { get; set; } = new();
    }
    public class TaskInput
    {
        public string? Title { get; set; }
        public string? Notes { get; set; }
        public int AssigneeId { get; set; }
        /// <summary>yyyy-MM-dd or empty.</summary>
        public string? DueDate { get; set; }
        /// <summary>HH:mm or empty.</summary>
        public string? DueTime { get; set; }
        public bool Important { get; set; }
        public List<int>? ReminderMinutes { get; set; }
        /// <summary>RFC 5545 rule or empty. Supported: FREQ DAILY, WEEKLY (BYDAY), MONTHLY (BYMONTHDAY), YEARLY; INTERVAL; UNTIL.</summary>
        public string? Repeat { get; set; }
        public bool RepeatFromCompletion { get; set; }
        public bool HideFromHomeAssistant { get; set; }
    }
    /// <summary>Which occurrence is finished or undone, so that two people pressing at once count once.</summary>
    public class TaskOccurrenceRequest
    {
        /// <summary>The due date shown when the button was pressed (yyyy-MM-dd); empty for a task without one.</summary>
        public string? Occurrence { get; set; }
    }
    public class TaskSettingsDto
    {
        /// <summary>"app" or "ha".</summary>
        public string? ReminderChannel { get; set; }
    }

    public class HaTasksDto
    {
        public DateTime GeneratedAtUtc { get; set; }
        public DateOnly Today { get; set; }
        /// <summary>True when this token may finish and reopen tasks.</summary>
        public bool CanComplete { get; set; }
        public int OpenCount { get; set; }
        public int TodayCount { get; set; }
        public int OverdueCount { get; set; }
        public List<TaskMemberDto> Members { get; set; } = new();
        /// <summary>Open tasks, then what was finished today. Tasks hidden from Home Assistant are left out.</summary>
        public List<HaTaskDto> Items { get; set; } = new();
        /// <summary>Reminders of the members who chose Home Assistant: the last hour and what is coming, soonest first.</summary>
        public List<HaTaskReminderDto> Reminders { get; set; } = new();
        /// <summary>Requests to spend from a shared fund that wait for the partner's answer. Home Assistant tells the partner once.</summary>
        public List<HaSpendRequestDto> SpendRequests { get; set; } = new();
    }
    public class HaSpendRequestDto
    {
        public string Id { get; set; } = string.Empty;
        public int RequesterId { get; set; }
        public string Requester { get; set; } = string.Empty;
        public long Amount { get; set; }
        public string Purpose { get; set; } = string.Empty;
        public string Fund { get; set; } = string.Empty;
        public DateTime CreatedAtUtc { get; set; }
        /// <summary>Members who have to answer: everybody but the requester.</summary>
        public List<int> WaitingIds { get; set; } = new();
    }
    public class HaTaskDto
    {
        /// <summary>"id" or "id:yyyy-MM-dd": the task and the occurrence.</summary>
        public string Uid { get; set; } = string.Empty;
        public int Id { get; set; }
        public DateOnly? Occurrence { get; set; }
        public string Title { get; set; } = string.Empty;
        public string Notes { get; set; } = string.Empty;
        public int AssigneeId { get; set; }
        public string Assignee { get; set; } = string.Empty;
        public DateOnly? DueDate { get; set; }
        /// <summary>Due moment with the Vietnam offset; null when the task has no time.</summary>
        public DateTimeOffset? DueAt { get; set; }
        public bool Important { get; set; }
        public bool Repeats { get; set; }
        public bool Done { get; set; }
        public string Bucket { get; set; } = string.Empty;
        public DateTime? CompletedAtUtc { get; set; }
        public int CreatedById { get; set; }
        public string CreatedBy { get; set; } = string.Empty;
    }
    public class HaTaskReminderDto
    {
        /// <summary>Stable id of this reminder, to send it only once.</summary>
        public string Key { get; set; } = string.Empty;
        public DateTimeOffset At { get; set; }
        /// <summary>Uid of the occurrence it is for.</summary>
        public string Uid { get; set; } = string.Empty;
        public string Title { get; set; } = string.Empty;
        /// <summary>When it is due, in Vietnamese, e.g. "17:00 hôm nay".</summary>
        public string Text { get; set; } = string.Empty;
        /// <summary>User ids to remind.</summary>
        public List<int> MemberIds { get; set; } = new();
    }
}
