using CarCareTracker.Models.Api;

namespace CarCareTracker.Models
{
    public class TaskFormViewModel
    {
        /// <summary>Null when adding.</summary>
        public TaskDto? Task { get; set; }
        public int MyId { get; set; }
        public DateOnly Today { get; set; }
        public List<TaskMemberDto> Members { get; set; } = new();
    }
    public class TaskSaveRequest
    {
        /// <summary>0 when adding.</summary>
        public int Id { get; set; }
        public int Version { get; set; }
        /// <summary>A new UUID per opened form, so that a double click adds one task.</summary>
        public string? Key { get; set; }
        public TaskInput? Task { get; set; }
    }
    public class TaskActionRequest
    {
        public int Id { get; set; }
        public string? Occurrence { get; set; }
    }
}
