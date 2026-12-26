using CarCareTracker.Logic;
using CarCareTracker.Models;
using Xunit;

namespace CarCareTracker.Tests
{
    public class SpendRequestRulesTests
    {
        private static BudgetProfile Profile() => new BudgetProfile
        {
            Funds = new List<Fund>
            {
                new Fund { Key = "shared", Name = "Chi tiêu chung", Kind = FundKind.Shared },
                new Fund { Key = "sói", Name = "Quỹ riêng Sói", Kind = FundKind.Personal },
                new Fund { Key = "emergency", Name = "Dự phòng", Kind = FundKind.Emergency }
            }
        };
        private static SpendRequest Request(string id = "r1", int requester = 1, long amount = 2_000_000) => new SpendRequest
        {
            Id = id, RequesterUserId = requester, Amount = amount, Purpose = "Sửa máy giặt", FundKey = "shared", FundName = "Chi tiêu chung",
            CreatedUtc = new DateTime(2026, 12, 20, 3, 0, 0, DateTimeKind.Utc)
        };
        private static BudgetAuditEntry Answer(string id, int user, string action, int day = 21) => new BudgetAuditEntry
        {
            Entity = SpendRequestRules.AuditEntity, Action = action, Before = id, UserId = user, TimestampUtc = new DateTime(2026, 12, day, 3, 0, 0, DateTimeKind.Utc)
        };

        [Fact]
        public void PersonalFundsCannotBeRequested()
        {
            Assert.Equal(new[] { "shared", "emergency" }, SpendRequestRules.RequestableFunds(Profile()).Select(x => x.Key));
            Assert.NotNull(SpendRequestRules.Validate(new SpendRequestInput { Amount = 1_000_000, Purpose = "Quà", FundKey = "sói" }, Profile()));
        }

        [Fact]
        public void ValidationNeedsAmountPurposeAndFund()
        {
            Assert.Null(SpendRequestRules.Validate(new SpendRequestInput { Amount = 1_000_000, Purpose = "Quà", FundKey = "shared" }, Profile()));
            Assert.NotNull(SpendRequestRules.Validate(new SpendRequestInput { Amount = 0, Purpose = "Quà", FundKey = "shared" }, Profile()));
            Assert.NotNull(SpendRequestRules.Validate(new SpendRequestInput { Amount = 5, Purpose = " ", FundKey = "shared" }, Profile()));
            Assert.NotNull(SpendRequestRules.Validate(new SpendRequestInput { Amount = 5, Purpose = "x", FundKey = "none" }, Profile()));
            Assert.NotNull(SpendRequestRules.Validate(new SpendRequestInput { Amount = 5, Purpose = "x", FundKey = "shared" }, null));
        }

        [Fact]
        public void OnlyThePartnerCanAnswerAndOnlyOnce()
        {
            var entries = new List<BudgetAuditEntry>
            {
                SpendRequestRules.AskEntry(-1, Request()),
                Answer("r1", 1, SpendRequestRules.ApproveAction, 21), //the requester answering themselves is ignored
                Answer("r1", 2, SpendRequestRules.DeclineAction, 22),
                Answer("r1", 3, SpendRequestRules.ApproveAction, 23) //too late
            };
            var request = Assert.Single(SpendRequestRules.Build(entries));
            Assert.Equal(SpendRequestStatus.Declined, request.Status);
            Assert.Equal(2, request.AnsweredByUserId);
        }

        [Fact]
        public void PendingRequestWaitsForThePartnerNewestFirst()
        {
            var older = Request("a"); older.CreatedUtc = older.CreatedUtc.AddDays(-5);
            var entries = new List<BudgetAuditEntry> { SpendRequestRules.AskEntry(-1, older), SpendRequestRules.AskEntry(-1, Request("b")), new BudgetAuditEntry { Entity = "Other", Action = "Ask", After = "{}" } };
            var requests = SpendRequestRules.Build(entries);
            Assert.Equal(new[] { "b", "a" }, requests.Select(x => x.Id));
            Assert.True(SpendRequestRules.CanAnswer(requests[0], 2));
            Assert.False(SpendRequestRules.CanAnswer(requests[0], 1));
        }

        [Fact]
        public void DamagedEntriesAreSkippedAndPurposeIsCut()
        {
            var entries = new List<BudgetAuditEntry> { new BudgetAuditEntry { Entity = SpendRequestRules.AuditEntity, Action = SpendRequestRules.AskAction, After = "{nope" }, SpendRequestRules.AskEntry(-1, Request()) };
            Assert.Single(SpendRequestRules.Build(entries));
            Assert.Equal(SpendRequestRules.MaxPurposeLength, SpendRequestRules.NormalizePurpose(new string('a', 999)).Length);
        }
    }
}
