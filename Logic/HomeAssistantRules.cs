using CarCareTracker.Models;
using CarCareTracker.Models.Api;
using System.Globalization;

namespace CarCareTracker.Logic
{
    /// <summary>Pure rules behind the Home Assistant views, so they can be tested without storage.</summary>
    public static class HomeAssistantRules
    {
        public const int DefaultWithinDays = 14;
        public const int DefaultWithinDistance = 500;
        public const int MaxAttentionLines = 10;

        public static string UrgencyName(ReminderUrgency urgency) => urgency switch
        {
            ReminderUrgency.PastDue => "past_due",
            ReminderUrgency.VeryUrgent => "very_urgent",
            ReminderUrgency.Urgent => "urgent",
            _ => "not_urgent"
        };

        /// <summary>The reminder as Home Assistant sees it. Days and distance are only given for the metric the reminder goes by.</summary>
        public static HaReminderDto ToDto(ReminderRecordViewModel reminder, string vehicleName, int withinDays, int withinDistance)
        {
            bool byDate = reminder.UserMetric == ReminderMetric.Date || reminder.UserMetric == ReminderMetric.Both;
            bool byOdometer = reminder.UserMetric == ReminderMetric.Odometer || reminder.UserMetric == ReminderMetric.Both;
            var dto = new HaReminderDto
            {
                Id = reminder.Id,
                VehicleId = reminder.VehicleId,
                Vehicle = vehicleName,
                Description = reminder.Description,
                Urgency = UrgencyName(reminder.Urgency),
                DueDate = byDate ? DateOnly.FromDateTime(reminder.Date) : null,
                DueInDays = byDate ? reminder.DueDays : null,
                DueOdometer = byOdometer ? reminder.Mileage : null,
                DueInDistance = byOdometer ? reminder.DueMileage : null
            };
            dto.Attention = reminder.Urgency == ReminderUrgency.PastDue
                || (dto.DueInDays.HasValue && dto.DueInDays.Value <= withinDays)
                || (dto.DueInDistance.HasValue && dto.DueInDistance.Value <= withinDistance);
            return dto;
        }

        /// <summary>Clamps the asked thresholds to sensible values; unset gives the defaults.</summary>
        public static (int Days, int Distance) Thresholds(int? days, int? distance) =>
            (Math.Clamp(days ?? DefaultWithinDays, 0, 365), Math.Clamp(distance ?? DefaultWithinDistance, 0, 20000));

        /// <summary>Most urgent first: late ones, then the soonest by days, then by distance.</summary>
        public static List<HaReminderDto> Order(IEnumerable<HaReminderDto> reminders) =>
            reminders.OrderByDescending(x => x.Urgency == "past_due")
                .ThenByDescending(x => x.Attention)
                .ThenBy(x => x.DueInDays ?? int.MaxValue)
                .ThenBy(x => x.DueInDistance ?? int.MaxValue)
                .ToList();

        public static HaVehiclesDto Vehicles(List<HaReminderDto> reminders)
        {
            var ordered = Order(reminders);
            var attention = ordered.Where(x => x.Attention).ToList();
            return new HaVehiclesDto
            {
                AttentionCount = attention.Count,
                PastDueCount = attention.Count(x => x.Urgency == "past_due"),
                AttentionText = string.Join("\n", attention.Take(MaxAttentionLines).Select(Line)),
                Reminders = ordered
            };
        }

        /// <summary>One notification line in Vietnamese, e.g. "Honda Vision: Thay nhớt (còn 5 ngày hoặc 120 km)".</summary>
        public static string Line(HaReminderDto x)
        {
            var parts = new List<string>();
            if (x.DueInDays.HasValue)
            {
                parts.Add(x.DueInDays.Value < 0 ? $"quá hạn {-x.DueInDays.Value} ngày" : $"còn {x.DueInDays.Value} ngày");
            }
            if (x.DueInDistance.HasValue)
            {
                parts.Add(x.DueInDistance.Value < 0 ? $"quá {(-x.DueInDistance.Value).ToString("N0", CultureInfo.InvariantCulture)} km" : $"còn {x.DueInDistance.Value.ToString("N0", CultureInfo.InvariantCulture)} km");
            }
            return $"{x.Vehicle}: {x.Description} ({string.Join(" hoặc ", parts)})";
        }

        /// <summary>Spending this cycle against each monthly limit. Only categories with a limit are listed.</summary>
        public static List<HaLimitDto> Limits(BudgetProfile? profile, IEnumerable<(string Category, long Amount)> spending)
        {
            var spent = spending.ToDictionary(x => x.Category, x => x.Amount);
            var limits = new List<HaLimitDto>();
            foreach (var fund in profile?.Funds ?? new List<Fund>())
            {
                foreach (var category in fund.Categories.Where(x => x.MonthlyLimit > 0))
                {
                    var name = $"{fund.Name}: {category.Name}";
                    var amount = spent.GetValueOrDefault(name);
                    limits.Add(new HaLimitDto { Name = name, Limit = category.MonthlyLimit, Spent = amount, Percent = (int)Math.Min(amount * 100 / category.MonthlyLimit, 9999) });
                }
            }
            return limits.OrderByDescending(x => x.Percent).ToList();
        }
    }
}
