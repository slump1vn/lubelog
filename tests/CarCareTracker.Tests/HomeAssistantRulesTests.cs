using CarCareTracker.Logic;
using CarCareTracker.Models;
using Xunit;

namespace CarCareTracker.Tests
{
    public class HomeAssistantRulesTests
    {
        private static ReminderRecordViewModel Reminder(ReminderMetric metric, ReminderUrgency urgency, int dueDays, int dueMileage, string description = "Thay nhớt") => new()
        {
            Id = 1, VehicleId = 2, Description = description, UserMetric = metric, Metric = metric, Urgency = urgency,
            Date = new DateTime(2026, 12, 20), Mileage = 12_000, DueDays = dueDays, DueMileage = dueMileage
        };

        [Fact]
        public void ThresholdsDefaultAndAreClamped()
        {
            Assert.Equal((14, 500), HomeAssistantRules.Thresholds(null, null));
            Assert.Equal((365, 20000), HomeAssistantRules.Thresholds(100000, 999999));
            Assert.Equal((0, 0), HomeAssistantRules.Thresholds(-5, -5));
        }

        [Fact]
        public void DateOnlyReminderHasNoDistance()
        {
            var dto = HomeAssistantRules.ToDto(Reminder(ReminderMetric.Date, ReminderUrgency.Urgent, 10, 0), "Honda Vision", 14, 500);
            Assert.Equal(10, dto.DueInDays);
            Assert.Null(dto.DueInDistance);
            Assert.Null(dto.DueOdometer);
            Assert.True(dto.Attention);
            Assert.Equal("urgent", dto.Urgency);
        }

        [Fact]
        public void OdometerOnlyReminderHasNoDate()
        {
            var dto = HomeAssistantRules.ToDto(Reminder(ReminderMetric.Odometer, ReminderUrgency.NotUrgent, 0, 900), "Honda Vision", 14, 500);
            Assert.Null(dto.DueInDays);
            Assert.Null(dto.DueDate);
            Assert.Equal(900, dto.DueInDistance);
            //0 days is not "due today" for an odometer reminder, and 900 km is outside 500 km.
            Assert.False(dto.Attention);
        }

        [Fact]
        public void ReminderWithinEitherThresholdNeedsAttention()
        {
            Assert.True(HomeAssistantRules.ToDto(Reminder(ReminderMetric.Both, ReminderUrgency.NotUrgent, 90, 400), "x", 14, 500).Attention);
            Assert.True(HomeAssistantRules.ToDto(Reminder(ReminderMetric.Both, ReminderUrgency.NotUrgent, 14, 5000), "x", 14, 500).Attention);
            Assert.False(HomeAssistantRules.ToDto(Reminder(ReminderMetric.Both, ReminderUrgency.NotUrgent, 15, 501), "x", 14, 500).Attention);
        }

        [Fact]
        public void PastDueAlwaysNeedsAttention()
        {
            Assert.True(HomeAssistantRules.ToDto(Reminder(ReminderMetric.Date, ReminderUrgency.PastDue, -3, 0), "x", 0, 0).Attention);
        }

        [Fact]
        public void VehiclesSummaryOrdersLateFirstAndWritesLines()
        {
            var soon = HomeAssistantRules.ToDto(Reminder(ReminderMetric.Date, ReminderUrgency.Urgent, 5, 0, "Bảo dưỡng"), "Honda Vision", 14, 500);
            var late = HomeAssistantRules.ToDto(Reminder(ReminderMetric.Both, ReminderUrgency.PastDue, -2, -1200, "Thay nhớt"), "Honda Vision", 14, 500);
            var far = HomeAssistantRules.ToDto(Reminder(ReminderMetric.Date, ReminderUrgency.NotUrgent, 200, 0, "Đăng kiểm"), "Honda Vision", 14, 500);
            var summary = HomeAssistantRules.Vehicles(new List<CarCareTracker.Models.Api.HaReminderDto> { far, soon, late });
            Assert.Equal(2, summary.AttentionCount);
            Assert.Equal(1, summary.PastDueCount);
            Assert.Equal("Thay nhớt", summary.Reminders[0].Description);
            Assert.Equal(3, summary.Reminders.Count);
            Assert.Equal("Honda Vision: Thay nhớt (quá hạn 2 ngày hoặc quá 1,200 km)\nHonda Vision: Bảo dưỡng (còn 5 ngày)", summary.AttentionText);
        }

        [Fact]
        public void NoAttentionGivesEmptyText()
        {
            var far = HomeAssistantRules.ToDto(Reminder(ReminderMetric.Date, ReminderUrgency.NotUrgent, 200, 0), "x", 14, 500);
            var summary = HomeAssistantRules.Vehicles(new List<CarCareTracker.Models.Api.HaReminderDto> { far });
            Assert.Equal(0, summary.AttentionCount);
            Assert.Equal(string.Empty, summary.AttentionText);
        }

        [Fact]
        public void LimitsShowPercentOnlyForCategoriesWithALimit()
        {
            var profile = new BudgetProfile
            {
                Funds = new List<Fund>
                {
                    new() { Name = "Chung", Categories = new List<BudgetCategory> { new() { Name = "Ăn uống", MonthlyLimit = 4_000_000 }, new() { Name = "Khác", MonthlyLimit = 0 } } },
                    new() { Name = "Xe", Categories = new List<BudgetCategory> { new() { Name = "Xăng", MonthlyLimit = 500_000 } } }
                }
            };
            var limits = HomeAssistantRules.Limits(profile, new List<(string, long)> { ("Chung: Ăn uống", 1_000_000), ("Xe: Xăng", 600_000), ("Chung: Khác", 9) });
            Assert.Equal(2, limits.Count);
            Assert.Equal("Xe: Xăng", limits[0].Name);
            Assert.Equal(120, limits[0].Percent);
            Assert.Equal(25, limits[1].Percent);
            Assert.Empty(HomeAssistantRules.Limits(null, new List<(string, long)>()));
        }

        [Fact]
        public void IntegrationTokenRoundTripsAndRejectsJunk()
        {
            var secret = SessionRules.NewSecret();
            var token = SessionRules.FormatIntegrationToken(42, secret);
            Assert.StartsWith("hass_42.", token);
            Assert.True(SessionRules.TryParseIntegrationToken(token, out int id, out string parsed));
            Assert.Equal(42, id);
            Assert.Equal(secret, parsed);
            foreach (var bad in new[] { null, "", "hass_", "hass_42", "hass_42.", "hass_x.abc", "hass_0." + secret, "hass_-1." + secret, "oauth_42." + secret, "hass_42.short" })
            {
                Assert.False(SessionRules.TryParseIntegrationToken(bad, out _, out _));
            }
        }
    }
}
