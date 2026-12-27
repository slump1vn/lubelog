using CarCareTracker.Models;
using System.Text.Json;

namespace CarCareTracker.Logic
{
    /// <summary>
    /// The "ask before you spend" rule. Requests and answers are stored as append-only budget audit entries
    /// (Entity "SpendRequest"); the current state of a request is worked out from them.
    /// </summary>
    public static class SpendRequestRules
    {
        public const string AuditEntity = "SpendRequest";
        public const string AskAction = "Ask";
        public const string ApproveAction = "Approve";
        public const string DeclineAction = "Decline";
        public const int MaxPurposeLength = 200;

        /// <summary>Funds a request may draw from: everything except a partner's personal money.</summary>
        public static List<Fund> RequestableFunds(BudgetProfile? profile)
        {
            return (profile?.Funds ?? new List<Fund>()).Where(x => x.Kind != FundKind.Personal).ToList();
        }
        /// <summary>Why a new request is refused; null when it is fine.</summary>
        public static string? Validate(SpendRequestInput? input, BudgetProfile? profile)
        {
            if (profile == null)
            {
                return "Set up the budget first";
            }
            if (input == null || input.Amount <= 0)
            {
                return "Enter an amount above zero";
            }
            if (string.IsNullOrWhiteSpace(input.Purpose))
            {
                return "Say what the money is for";
            }
            if (!RequestableFunds(profile).Any(x => x.Key == input.FundKey))
            {
                return "Choose a shared fund";
            }
            return null;
        }
        public static string NormalizePurpose(string? purpose)
        {
            var text = (purpose ?? string.Empty).Trim();
            return text.Length > MaxPurposeLength ? text[..MaxPurposeLength] : text;
        }
        /// <summary>Only the other partner can answer, and only once.</summary>
        public static bool CanAnswer(SpendRequest request, int userId)
        {
            return request.Status == SpendRequestStatus.Pending && request.RequesterUserId != userId;
        }
        public static BudgetAuditEntry AskEntry(int householdId, SpendRequest request)
        {
            return new BudgetAuditEntry
            {
                HouseholdId = householdId,
                UserId = request.RequesterUserId,
                TimestampUtc = request.CreatedUtc,
                Entity = AuditEntity,
                Action = AskAction,
                After = JsonSerializer.Serialize(request)
            };
        }
        /// <summary>Current state of every request, newest first, from the audit entries (any order).</summary>
        public static List<SpendRequest> Build(IEnumerable<BudgetAuditEntry> entries)
        {
            var requests = new Dictionary<string, SpendRequest>();
            var spendEntries = entries.Where(x => x.Entity == AuditEntity).OrderBy(x => x.TimestampUtc).ThenBy(x => x.Id).ToList();
            foreach (var entry in spendEntries.Where(x => x.Action == AskAction))
            {
                try
                {
                    var request = JsonSerializer.Deserialize<SpendRequest>(entry.After);
                    if (request != null && !string.IsNullOrEmpty(request.Id))
                    {
                        requests[request.Id] = request;
                    }
                }
                catch (JsonException)
                {
                    //a damaged entry is skipped rather than hiding the others.
                }
            }
            foreach (var entry in spendEntries.Where(x => x.Action == ApproveAction || x.Action == DeclineAction))
            {
                if (requests.TryGetValue(entry.Before, out var request) && CanAnswer(request, entry.UserId))
                {
                    request.Status = entry.Action == ApproveAction ? SpendRequestStatus.Approved : SpendRequestStatus.Declined;
                    request.AnsweredByUserId = entry.UserId;
                    request.AnsweredUtc = entry.TimestampUtc;
                }
            }
            return requests.Values.OrderByDescending(x => x.CreatedUtc).ToList();
        }
    }
}
