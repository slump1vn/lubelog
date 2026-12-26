using CarCareTracker.Logic;
using CarCareTracker.Models;
using Xunit;

namespace CarCareTracker.Tests
{
    public class MoneyMeetingRulesTests
    {
        [Fact]
        public void ReviewedCycleIsTheLastFinishedOne()
        {
            var (start, end) = MoneyMeetingRules.ReviewedCycle(new DateOnly(2026, 12, 26), 5);
            Assert.Equal(new DateOnly(2026, 11, 5), start);
            Assert.Equal(new DateOnly(2026, 12, 4), end);
            //on the first day of a new cycle the one that just ended is reviewed.
            var (s2, e2) = MoneyMeetingRules.ReviewedCycle(new DateOnly(2026, 12, 5), 5);
            Assert.Equal(new DateOnly(2026, 11, 5), s2);
            Assert.Equal(new DateOnly(2026, 12, 4), e2);
        }

        [Fact]
        public void NotesAreTrimmedAndCut()
        {
            Assert.Equal(string.Empty, MoneyMeetingRules.NormalizeNote("  \n "));
            Assert.Equal(string.Empty, MoneyMeetingRules.NormalizeNote(null));
            Assert.Equal("a\nb", MoneyMeetingRules.NormalizeNote(" a\r\nb "));
            Assert.Equal(MoneyMeetingRules.MaxNoteLength, MoneyMeetingRules.NormalizeNote(new string('x', 5000)).Length);
        }

        [Fact]
        public void NewestNotesOfTheRightCycleAreFound()
        {
            var cycle = new DateOnly(2026, 11, 5);
            var entries = new List<BudgetAuditEntry>
            {
                new() { Entity = MoneyMeetingRules.AuditEntity, Action = MoneyMeetingRules.ActionFor(cycle), After = "old", TimestampUtc = new DateTime(2026, 12, 5, 0, 0, 0, DateTimeKind.Utc) },
                new() { Entity = MoneyMeetingRules.AuditEntity, Action = MoneyMeetingRules.ActionFor(cycle), After = "new", UserId = 3, TimestampUtc = new DateTime(2026, 12, 6, 0, 0, 0, DateTimeKind.Utc) },
                new() { Entity = MoneyMeetingRules.AuditEntity, Action = MoneyMeetingRules.ActionFor(new DateOnly(2026, 10, 5)), After = "other cycle", TimestampUtc = new DateTime(2026, 12, 7, 0, 0, 0, DateTimeKind.Utc) },
                new() { Entity = nameof(BudgetProfile), Action = MoneyMeetingRules.ActionFor(cycle), After = "not a meeting", TimestampUtc = new DateTime(2026, 12, 8, 0, 0, 0, DateTimeKind.Utc) }
            };
            var notes = MoneyMeetingRules.FindNotes(entries, cycle);
            Assert.Equal("new", notes!.Text);
            Assert.Equal(3, notes.UserId);
            Assert.Null(MoneyMeetingRules.FindNotes(entries, new DateOnly(2026, 9, 5)));
        }
    }
}
