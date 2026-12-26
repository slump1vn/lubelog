namespace CarCareTracker.Models
{
    public enum SpendRequestStatus
    {
        Pending = 0,
        Approved = 1,
        Declined = 2
    }
    /// <summary>One partner asking the other to agree to an unplanned shared expense.</summary>
    public class SpendRequest
    {
        public string Id { get; set; } = string.Empty;
        public int RequesterUserId { get; set; }
        public long Amount { get; set; }
        public string Purpose { get; set; } = string.Empty;
        /// <summary>The fund the money would come from.</summary>
        public string FundKey { get; set; } = string.Empty;
        public string FundName { get; set; } = string.Empty;
        public DateTime CreatedUtc { get; set; }
        public SpendRequestStatus Status { get; set; } = SpendRequestStatus.Pending;
        public int AnsweredByUserId { get; set; }
        public DateTime? AnsweredUtc { get; set; }
    }
    public class SpendRequestInput
    {
        public long Amount { get; set; }
        public string Purpose { get; set; } = string.Empty;
        public string FundKey { get; set; } = string.Empty;
    }
    public class SpendAnswerInput
    {
        public string Id { get; set; } = string.Empty;
        public bool Approve { get; set; }
    }
    public class SpendRequestsViewModel
    {
        public int CurrentUserId { get; set; }
        public long ApprovalThreshold { get; set; }
        /// <summary>Funds a request may draw from (never personal funds).</summary>
        public List<Fund> Funds { get; set; } = new List<Fund>();
        /// <summary>Newest first.</summary>
        public List<SpendRequest> Requests { get; set; } = new List<SpendRequest>();
        public Dictionary<int, string> UserNames { get; set; } = new Dictionary<int, string>();
    }
}
