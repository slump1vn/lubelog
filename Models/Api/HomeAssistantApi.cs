namespace CarCareTracker.Models.Api
{
    // Read-only views for Home Assistant (docs/HOME-ASSISTANT.md). Only a Home Assistant token reaches them.

    public class HaSummaryDto
    {
        public DateTime GeneratedAtUtc { get; set; }
        /// <summary>ISO 4217, "VND".</summary>
        public string Currency { get; set; } = "VND";
        public HaFinanceDto Finance { get; set; } = new();
        public HaVehiclesDto Vehicles { get; set; } = new();
    }
    public class HaFinanceDto
    {
        /// <summary>False until the joint account is set up on the website.</summary>
        public bool Linked { get; set; }
        /// <summary>Null until the bank has reported a balance.</summary>
        public long? Balance { get; set; }
        public DateTime? LastSyncUtc { get; set; }
        public DateOnly CycleStart { get; set; }
        public DateOnly CycleEnd { get; set; }
        /// <summary>Days of the budget cycle left, today included.</summary>
        public int DaysLeft { get; set; }
        public long MoneyIn { get; set; }
        public long MoneyOut { get; set; }
        public long Net { get; set; }
        /// <summary>Money out for the whole cycle at the pace so far; null in the first two days.</summary>
        public long? ProjectedOut { get; set; }
        /// <summary>Part of MoneyOut found only from the bank balance, not reported as a transaction.</summary>
        public long UnrecordedOut { get; set; }
        /// <summary>The next paydays and bills, soonest first (at most 6).</summary>
        public List<UpcomingDto> Upcoming { get; set; } = new();
        /// <summary>Categories that have a monthly limit, with what was spent this cycle.</summary>
        public List<HaLimitDto> Limits { get; set; } = new();
        /// <summary>How many limits are used up (100% or more).</summary>
        public int LimitsExceeded { get; set; }
    }
    public class HaLimitDto
    {
        /// <summary>"Fund: Category".</summary>
        public string Name { get; set; } = string.Empty;
        public long Limit { get; set; }
        public long Spent { get; set; }
        /// <summary>Percent of the limit used, whole number, can be above 100.</summary>
        public int Percent { get; set; }
    }
    public class HaVehiclesDto
    {
        /// <summary>Reminders that need attention now (past due, or due within the asked days or kilometres).</summary>
        public int AttentionCount { get; set; }
        public int PastDueCount { get; set; }
        /// <summary>One line per reminder that needs attention, most urgent first (at most 10); empty when none.</summary>
        public string AttentionText { get; set; } = string.Empty;
        public List<HaReminderDto> Reminders { get; set; } = new();
    }
    public class HaReminderDto
    {
        public int Id { get; set; }
        public int VehicleId { get; set; }
        /// <summary>For example "2020 Honda Vision".</summary>
        public string Vehicle { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        /// <summary>"not_urgent", "urgent", "very_urgent" or "past_due" (the app's own thresholds).</summary>
        public string Urgency { get; set; } = string.Empty;
        /// <summary>True when past due or within the asked days or kilometres.</summary>
        public bool Attention { get; set; }
        /// <summary>Due date, when the reminder goes by date.</summary>
        public DateOnly? DueDate { get; set; }
        /// <summary>Days left (negative when late); null when the reminder goes by odometer only.</summary>
        public int? DueInDays { get; set; }
        /// <summary>Odometer at which it is due, when the reminder goes by odometer.</summary>
        public int? DueOdometer { get; set; }
        /// <summary>Distance left (negative when late); null when the reminder goes by date only.</summary>
        public int? DueInDistance { get; set; }
    }
}
