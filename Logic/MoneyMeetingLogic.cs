using CarCareTracker.External.Interfaces;
using CarCareTracker.Models;

namespace CarCareTracker.Logic
{
    public interface IMoneyMeetingLogic
    {
        MoneyMeetingViewModel GetView(int userId);
        /// <summary>Saves the notes for the last finished cycle. An empty text is refused.</summary>
        bool SaveNotes(int userId, string? text);
    }
    public class MoneyMeetingLogic : IMoneyMeetingLogic
    {
        private readonly IBudgetLogic _budgetLogic;
        private readonly IBudgetDataAccess _budgetData;
        private readonly IBankTransactionDataAccess _transactionData;
        public MoneyMeetingLogic(IBudgetLogic budgetLogic, IBudgetDataAccess budgetData, IBankTransactionDataAccess transactionData)
        {
            _budgetLogic = budgetLogic;
            _budgetData = budgetData;
            _transactionData = transactionData;
        }
        private static DateOnly Today => DateOnly.FromDateTime(SepayRules.ToVietnamTime(DateTime.UtcNow));
        public MoneyMeetingViewModel GetView(int userId)
        {
            var householdId = _budgetLogic.GetHouseholdId(userId);
            var profile = _budgetData.GetBudgetProfile(householdId);
            var (start, end) = MoneyMeetingRules.ReviewedCycle(Today, profile?.CycleStartDay ?? 1);
            var totals = AssistantRules.Totals(AssistantRules.InRange(ReconciliationRules.WithGaps(_transactionData.GetSince(householdId, SepayLogic.HistoryStartUtc)), start, end));
            return new MoneyMeetingViewModel
            {
                HasProfile = profile != null,
                CycleStart = start,
                CycleEnd = end,
                MoneyIn = totals.In,
                MoneyOut = totals.Out,
                UnrecordedOut = totals.UnrecordedOut,
                UncategorizedOut = totals.Uncategorized,
                Limits = DashboardRules.GetLimits(profile, totals.ByCategory, 0),
                Notes = MoneyMeetingRules.FindNotes(_budgetData.GetAuditEntries(householdId, 200), start),
                UserNames = _budgetLogic.GetHouseholdMembers(householdId).ToDictionary(x => x.UserId, x => x.Name)
            };
        }
        public bool SaveNotes(int userId, string? text)
        {
            var note = MoneyMeetingRules.NormalizeNote(text);
            if (note.Length == 0)
            {
                return false;
            }
            var householdId = _budgetLogic.GetHouseholdId(userId);
            var profile = _budgetData.GetBudgetProfile(householdId);
            var (start, _) = MoneyMeetingRules.ReviewedCycle(Today, profile?.CycleStartDay ?? 1);
            return _budgetData.AddAuditEntry(new BudgetAuditEntry
            {
                HouseholdId = householdId,
                UserId = userId,
                TimestampUtc = DateTime.UtcNow,
                Entity = MoneyMeetingRules.AuditEntity,
                Action = MoneyMeetingRules.ActionFor(start),
                After = note
            });
        }
    }
}
