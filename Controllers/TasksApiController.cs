using CarCareTracker.Logic;
using CarCareTracker.Models;
using CarCareTracker.Models.Api;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;

namespace CarCareTracker.Controllers
{
    /// <summary>
    /// The household's shared to-do list for the apps. Writes need a Bearer header. Changing a task needs If-Match
    /// with its version; finishing one names the occurrence, so pressing twice counts once.
    /// </summary>
    [ApiController]
    [Authorize]
    [Route("api/v1/tasks")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public class TasksApiController : ControllerBase
    {
        private readonly ITaskLogic _taskLogic;
        private readonly ITaskNoteLogic _noteLogic;
        public TasksApiController(ITaskLogic taskLogic, ITaskNoteLogic noteLogic)
        {
            _taskLogic = taskLogic;
            _noteLogic = noteLogic;
        }
        private int UserId => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "0");
        private string UserName => User.Identity?.Name ?? string.Empty;
        private bool HasBearer => (Request.Headers.Authorization.ToString() ?? string.Empty).StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase);
        private ObjectResult NeedsBearer() => Problem(statusCode: StatusCodes.Status403Forbidden, title: "Bearer token required", detail: "Send the OAuth access token in the Authorization header.");
        private ObjectResult RuleProblem(int status, string title, string message)
        {
            var problem = ProblemDetailsFactory.CreateProblemDetails(HttpContext, statusCode: status, title: title);
            problem.Extensions["errors"] = new List<ApiIssueDto> { new() { Code = FinanceApiRules.IssueCode(message), Message = message } };
            return new ObjectResult(problem) { StatusCode = status, ContentTypes = { "application/problem+json" } };
        }
        private ActionResult<TaskDto> Answer(TaskResult result)
        {
            if (result.Task != null)
            {
                Response.Headers.ETag = $"\"{result.Task.Version}\"";
            }
            return result.Outcome switch
            {
                TaskOutcome.Ok => Ok(result.Task),
                TaskOutcome.Created => StatusCode(StatusCodes.Status201Created, result.Task),
                TaskOutcome.NotFound => Problem(statusCode: StatusCodes.Status404NotFound, title: result.Message),
                TaskOutcome.Invalid => RuleProblem(StatusCodes.Status422UnprocessableEntity, "Invalid task", result.Message),
                TaskOutcome.Stale => RuleProblem(StatusCodes.Status412PreconditionFailed, "Changed by someone else", result.Message),
                TaskOutcome.Conflict => RuleProblem(StatusCodes.Status409Conflict, "Task has moved on", result.Message),
                _ => Problem(statusCode: StatusCodes.Status500InternalServerError, title: "Could not save the task")
            };
        }

        /// <summary>Open tasks, what was finished lately, the bin, and the members.</summary>
        [HttpGet]
        public ActionResult<TaskListDto> List()
        {
            return _taskLogic.GetList(UserId);
        }
        [HttpGet("{id:int}")]
        public ActionResult<TaskDto> Get(int id)
        {
            return Answer(_taskLogic.Get(UserId, id));
        }
        /// <summary>Adds a task. A retry with the same Idempotency-Key returns the first one (200) instead of adding another (201).</summary>
        [HttpPost]
        public ActionResult<TaskDto> Add([FromBody] TaskInput input)
        {
            if (!HasBearer)
            {
                return NeedsBearer();
            }
            var key = Request.Headers["Idempotency-Key"].ToString();
            if (!string.IsNullOrEmpty(key) && !FinanceApiRules.IsWellFormedIdempotencyKey(key))
            {
                return Problem(statusCode: StatusCodes.Status400BadRequest, title: "Invalid Idempotency-Key", detail: "Use 8 to 64 printable characters, e.g. a UUID.");
            }
            return Answer(_taskLogic.Add(UserId, UserName, input, key));
        }
        /// <summary>Reads 1 to 3 photos (JPEG or PNG, at most 8 MB each) of a handwritten to-do note into draft tasks. Nothing is saved and the photos are not stored; send the confirmed tasks to POST /batch.</summary>
        [HttpPost("read-note")]
        [RequestSizeLimit(TaskNoteLogic.MaxImages * FoodLogic.MaxImageBytes + 64 * 1024)]
        public async Task<ActionResult<TaskNoteReadResult>> ReadNote([FromForm] List<IFormFile> files)
        {
            if (!HasBearer)
            {
                return NeedsBearer();
            }
            if (files == null || !files.Any(x => x != null && x.Length > 0))
            {
                return Problem(statusCode: StatusCodes.Status400BadRequest, title: "Invalid photos", detail: "Take a photo of the note first");
            }
            var (images, error) = await FoodImages.Load(files.Take(TaskNoteLogic.MaxImages + 1).ToList(), HttpContext.RequestAborted);
            if (!string.IsNullOrEmpty(error))
            {
                return Problem(statusCode: StatusCodes.Status400BadRequest, title: "Invalid photos", detail: error);
            }
            return await _noteLogic.Read(UserId, images);
        }
        /// <summary>Adds up to 50 tasks at once (the confirmed drafts of a reading). A task that fails is listed and does not stop the others. A retry with the same Idempotency-Key adds each task once.</summary>
        [HttpPost("batch")]
        public ActionResult<TaskBatchResult> AddBatch([FromBody] TaskBatchRequest request)
        {
            if (!HasBearer)
            {
                return NeedsBearer();
            }
            if (request?.Tasks == null || request.Tasks.Count == 0 || request.Tasks.Count > TaskNoteLogic.MaxBatch)
            {
                return RuleProblem(StatusCodes.Status422UnprocessableEntity, "Invalid tasks", "Send between 1 and 50 tasks");
            }
            var header = Request.Headers["Idempotency-Key"].ToString();
            request.Key = string.IsNullOrEmpty(header) ? request.Key : header;
            return _noteLogic.AddBatch(UserId, UserName, request);
        }
        [HttpPut("{id:int}")]
        public ActionResult<TaskDto> Update(int id, [FromBody] TaskInput input)
        {
            if (!HasBearer)
            {
                return NeedsBearer();
            }
            var ifMatch = Request.Headers.IfMatch.ToString();
            if (string.IsNullOrWhiteSpace(ifMatch))
            {
                return Problem(statusCode: StatusCodes.Status428PreconditionRequired, title: "If-Match required", detail: "Send the version of the task you changed in If-Match.");
            }
            return Answer(_taskLogic.Update(UserId, UserName, id, input, tag => FinanceApiRules.IfMatchAccepts(ifMatch, tag)));
        }
        /// <summary>Moves the task to the bin, where it stays 30 days. Deleting twice is harmless.</summary>
        [HttpDelete("{id:int}")]
        public IActionResult Delete(int id)
        {
            if (!HasBearer)
            {
                return NeedsBearer();
            }
            var result = _taskLogic.SetDeleted(UserId, UserName, id, true);
            return result.Success ? NoContent() : Answer(result).Result!;
        }
        [HttpPost("{id:int}/restore")]
        public ActionResult<TaskDto> Restore(int id)
        {
            return HasBearer ? Answer(_taskLogic.SetDeleted(UserId, UserName, id, false)) : NeedsBearer();
        }
        /// <summary>Finishes the named occurrence. A repeating task answers with its next due date.</summary>
        [HttpPost("{id:int}/complete")]
        public ActionResult<TaskDto> Complete(int id, [FromBody] TaskOccurrenceRequest request)
        {
            return HasBearer ? Answer(_taskLogic.Complete(UserId, UserName, id, request.Occurrence)) : NeedsBearer();
        }
        /// <summary>Undoes the newest completion.</summary>
        [HttpPost("{id:int}/reopen")]
        public ActionResult<TaskDto> Reopen(int id, [FromBody] TaskOccurrenceRequest request)
        {
            return HasBearer ? Answer(_taskLogic.Reopen(UserId, UserName, id, request.Occurrence)) : NeedsBearer();
        }
        /// <summary>Chooses where the caller gets reminders at the exact time: "app" or "ha".</summary>
        [HttpPut("settings")]
        public IActionResult SaveSettings([FromBody] TaskSettingsDto settings)
        {
            if (!HasBearer)
            {
                return NeedsBearer();
            }
            return _taskLogic.SaveSettings(UserId, settings.ReminderChannel) ? NoContent() : RuleProblem(StatusCodes.Status422UnprocessableEntity, "Invalid settings", "Choose app or ha");
        }
    }
}
