using CarCareTracker.External.Interfaces;
using CarCareTracker.Models;
using CarCareTracker.Models.Api;

namespace CarCareTracker.Logic
{
    public interface ISpendRequestLogic
    {
        SpendRequestsViewModel GetView(int userId);
        /// <summary>Returns an error message (English, to be translated) or null on success.</summary>
        (SpendRequest? Request, string? Error) Ask(int userId, SpendRequestInput input);
        /// <summary>Returns an error message (English, to be translated) or null on success.</summary>
        (SpendRequest? Request, string? Error) Answer(int userId, SpendAnswerInput input);
        /// <summary>How many requests wait for this user's answer.</summary>
        int CountWaitingFor(int userId);
        /// <summary>Requests still waiting for an answer, for Home Assistant to announce.</summary>
        List<HaSpendRequestDto> GetPendingForHomeAssistant(int userId);
    }
    public class SpendRequestLogic : ISpendRequestLogic
    {
        private const int EntryLimit = 300;
        private readonly IBudgetLogic _budgetLogic;
        private readonly IBudgetDataAccess _budgetData;
        public SpendRequestLogic(IBudgetLogic budgetLogic, IBudgetDataAccess budgetData)
        {
            _budgetLogic = budgetLogic;
            _budgetData = budgetData;
        }
        private List<SpendRequest> Load(int householdId) => SpendRequestRules.Build(_budgetData.GetAuditEntries(householdId, EntryLimit));
        public SpendRequestsViewModel GetView(int userId)
        {
            var householdId = _budgetLogic.GetHouseholdId(userId);
            var profile = _budgetData.GetBudgetProfile(householdId);
            return new SpendRequestsViewModel
            {
                CurrentUserId = userId,
                ApprovalThreshold = profile?.ApprovalThreshold ?? 0,
                Funds = SpendRequestRules.RequestableFunds(profile),
                Requests = Load(householdId).Take(20).ToList(),
                UserNames = _budgetLogic.GetHouseholdMembers(householdId).ToDictionary(x => x.UserId, x => x.Name)
            };
        }
        public int CountWaitingFor(int userId)
        {
            return Load(_budgetLogic.GetHouseholdId(userId)).Count(x => SpendRequestRules.CanAnswer(x, userId));
        }
        public List<HaSpendRequestDto> GetPendingForHomeAssistant(int userId)
        {
            var householdId = _budgetLogic.GetHouseholdId(userId);
            var members = _budgetLogic.GetHouseholdMembers(householdId).DistinctBy(x => x.UserId).ToList();
            var names = members.ToDictionary(x => x.UserId, x => x.Name);
            return Load(householdId).Where(x => x.Status == SpendRequestStatus.Pending).Select(x => new HaSpendRequestDto
            {
                Id = x.Id,
                RequesterId = x.RequesterUserId,
                Requester = names.GetValueOrDefault(x.RequesterUserId, x.RequesterUserId.ToString()),
                Amount = x.Amount,
                Purpose = x.Purpose,
                Fund = x.FundName,
                CreatedAtUtc = DateTime.SpecifyKind(x.CreatedUtc, DateTimeKind.Utc),
                WaitingIds = members.Select(m => m.UserId).Where(id => id != x.RequesterUserId).ToList()
            }).ToList();
        }
        public (SpendRequest? Request, string? Error) Ask(int userId, SpendRequestInput input)
        {
            var householdId = _budgetLogic.GetHouseholdId(userId);
            var profile = _budgetData.GetBudgetProfile(householdId);
            var error = SpendRequestRules.Validate(input, profile);
            if (error != null)
            {
                return (null, error);
            }
            var fund = SpendRequestRules.RequestableFunds(profile).First(x => x.Key == input.FundKey);
            var request = new SpendRequest
            {
                Id = Guid.NewGuid().ToString("N"),
                RequesterUserId = userId,
                Amount = input.Amount,
                Purpose = SpendRequestRules.NormalizePurpose(input.Purpose),
                FundKey = fund.Key,
                FundName = fund.Name,
                CreatedUtc = DateTime.UtcNow
            };
            return _budgetData.AddAuditEntry(SpendRequestRules.AskEntry(householdId, request)) ? (request, null) : (null, "The request could not be saved");
        }
        public (SpendRequest? Request, string? Error) Answer(int userId, SpendAnswerInput input)
        {
            var householdId = _budgetLogic.GetHouseholdId(userId);
            var request = Load(householdId).FirstOrDefault(x => x.Id == input?.Id);
            if (request == null)
            {
                return (null, "That request was not found");
            }
            if (!SpendRequestRules.CanAnswer(request, userId))
            {
                return (request, request.Status != SpendRequestStatus.Pending ? "That request was already answered" : "Your partner has to answer your request");
            }
            var saved = _budgetData.AddAuditEntry(new BudgetAuditEntry
            {
                HouseholdId = householdId,
                UserId = userId,
                TimestampUtc = DateTime.UtcNow,
                Entity = SpendRequestRules.AuditEntity,
                Action = input!.Approve ? SpendRequestRules.ApproveAction : SpendRequestRules.DeclineAction,
                Before = request.Id
            });
            if (!saved)
            {
                return (null, "The answer could not be saved");
            }
            return (Load(householdId).First(x => x.Id == request.Id), null);
        }
    }
}
