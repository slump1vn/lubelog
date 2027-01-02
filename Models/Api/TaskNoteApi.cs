namespace CarCareTracker.Models.Api
{
    // Reading a photo of a handwritten to-do note: /api/v1/tasks/read-note and /api/v1/tasks/batch, and the same on the website.

    /// <summary>One task the AI found in the note. Nothing is saved until the person confirms the list.</summary>
    public class TaskDraftDto
    {
        public string Title { get; set; } = string.Empty;
        public string Notes { get; set; } = string.Empty;
        /// <summary>User id, or 0 for both of us (also when the name on the note matches nobody).</summary>
        public int AssigneeId { get; set; }
        /// <summary>yyyy-MM-dd or empty.</summary>
        public string DueDate { get; set; } = string.Empty;
        /// <summary>HH:mm or empty.</summary>
        public string DueTime { get; set; } = string.Empty;
        public bool Important { get; set; }
        /// <summary>True when the handwriting of this line was hard to read: the person should look at it twice.</summary>
        public bool Unsure { get; set; }
        /// <summary>What to check, in English (the app translates it); empty when nothing.</summary>
        public List<string> Warnings { get; set; } = new();
        /// <summary>True when an open task with the same title exists already.</summary>
        public bool Duplicate { get; set; }
    }
    public class TaskNoteReadResult
    {
        public bool Success { get; set; }
        public string Message { get; set; } = string.Empty;
        public List<TaskDraftDto> Items { get; set; } = new();
        /// <summary>The date the AI counted "tomorrow" and weekdays from (yyyy-MM-dd, Vietnam time).</summary>
        public string Today { get; set; } = string.Empty;
    }
    public class TaskBatchRequest
    {
        /// <summary>A new UUID per reading, so that pressing Save twice adds each task once.</summary>
        public string? Key { get; set; }
        public List<TaskInput> Tasks { get; set; } = new();
    }
    public class TaskBatchResult
    {
        public int Added { get; set; }
        /// <summary>Tasks that were not added, with the reason in English.</summary>
        public List<TaskBatchFailure> Failed { get; set; } = new();
    }
    public class TaskBatchFailure
    {
        public int Index { get; set; }
        public string Title { get; set; } = string.Empty;
        public string Message { get; set; } = string.Empty;
    }
}
