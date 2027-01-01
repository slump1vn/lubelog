using CarCareTracker.Helper;
using CarCareTracker.Logic;
using CarCareTracker.Models;
using CarCareTracker.Models.Api;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;

namespace CarCareTracker.Controllers
{
    /// <summary>The "Việc nhà" tab. Writes take JSON bodies, so a cross-site form cannot submit them.</summary>
    [Authorize]
    public class TaskController : Controller
    {
        private readonly ITaskLogic _taskLogic;
        private readonly ITaskNoteLogic _noteLogic;
        private readonly IConfigHelper _config;
        private readonly ITranslationHelper _translator;
        public TaskController(ITaskLogic taskLogic, ITaskNoteLogic noteLogic, IConfigHelper config, ITranslationHelper translator)
        {
            _taskLogic = taskLogic;
            _noteLogic = noteLogic;
            _config = config;
            _translator = translator;
        }
        private int UserId => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "0");
        private string UserName => User.Identity?.Name ?? string.Empty;
        private string T(string text) => _translator.Translate(_config.GetUserConfig(User).UserLanguage, text);
        private IActionResult Answer(TaskResult result, string message)
        {
            return Json(result.Success ? OperationResponse.Succeed(T(message)) : OperationResponse.Failed(result.Message.Length > 0 ? T(result.Message) : string.Empty));
        }

        [HttpGet]
        public IActionResult Index()
        {
            return PartialView("_Tasks", _taskLogic.GetList(UserId));
        }
        /// <summary>The "Việc cần làm" widget of the overview: the open tasks of both of us.</summary>
        [HttpGet]
        public IActionResult Widget()
        {
            return PartialView("_TaskWidget", _taskLogic.GetList(UserId));
        }
        /// <summary>The form to add (id 0) or change a task.</summary>
        [HttpGet]
        public IActionResult Form(int id)
        {
            var list = _taskLogic.GetList(UserId);
            var task = list.Open.FirstOrDefault(x => x.Id == id);
            if (id != 0 && task == null)
            {
                return NotFound();
            }
            return PartialView("_TaskForm", new TaskFormViewModel { Task = task, MyId = list.MyId, Today = list.Today, Members = list.Members });
        }
        [HttpPost]
        public IActionResult Save([FromBody] TaskSaveRequest request)
        {
            if (request?.Task == null)
            {
                return BadRequest();
            }
            if (request.Id == 0)
            {
                var key = FinanceApiRules.IsWellFormedIdempotencyKey(request.Key) ? request.Key : null;
                return Answer(_taskLogic.Add(UserId, UserName, request.Task, key), "Task added");
            }
            var version = $"\"{request.Version}\"";
            return Answer(_taskLogic.Update(UserId, UserName, request.Id, request.Task, tag => tag == version), "Task saved");
        }
        /// <summary>
        /// Reads photos of a handwritten note into draft tasks, which the person checks before anything is saved.
        /// Multipart, so it also needs the X-Requested-With header that only same-site scripts can send. The photos are not stored.
        /// </summary>
        [HttpPost]
        [RequestSizeLimit(TaskNoteLogic.MaxImages * FoodLogic.MaxImageBytes + 64 * 1024)]
        public async Task<IActionResult> ReadNote(List<IFormFile> files)
        {
            if (Request.Headers["X-Requested-With"] != "XMLHttpRequest")
            {
                return BadRequest();
            }
            if (files == null || !files.Any(x => x != null && x.Length > 0))
            {
                return Json(new TaskNoteReadResult { Message = T("Take a photo of the note first") });
            }
            var (images, error) = await FoodImages.Load(files.Take(TaskNoteLogic.MaxImages + 1).ToList(), HttpContext.RequestAborted);
            if (!string.IsNullOrEmpty(error))
            {
                return Json(new TaskNoteReadResult { Message = T(error) });
            }
            var result = await _noteLogic.Read(UserId, images);
            result.Message = T(result.Message);
            foreach (var item in result.Items)
            {
                item.Warnings = item.Warnings.Select(T).ToList();
            }
            return Json(result);
        }
        /// <summary>Adds the tasks the person confirmed after a reading.</summary>
        [HttpPost]
        public IActionResult AddBatch([FromBody] TaskBatchRequest request)
        {
            if (request == null)
            {
                return BadRequest();
            }
            var result = _noteLogic.AddBatch(UserId, UserName, request);
            foreach (var failure in result.Failed)
            {
                failure.Message = T(failure.Message);
            }
            return Json(result);
        }
        [HttpPost]
        public IActionResult Complete([FromBody] TaskActionRequest request)
        {
            return request == null ? BadRequest() : Answer(_taskLogic.Complete(UserId, UserName, request.Id, request.Occurrence), "Task done");
        }
        [HttpPost]
        public IActionResult Reopen([FromBody] TaskActionRequest request)
        {
            return request == null ? BadRequest() : Answer(_taskLogic.Reopen(UserId, UserName, request.Id, request.Occurrence), "Task put back");
        }
        [HttpPost]
        public IActionResult Delete([FromBody] TaskActionRequest request)
        {
            return request == null ? BadRequest() : Answer(_taskLogic.SetDeleted(UserId, UserName, request.Id, true), "Task moved to the bin");
        }
        [HttpPost]
        public IActionResult Restore([FromBody] TaskActionRequest request)
        {
            return request == null ? BadRequest() : Answer(_taskLogic.SetDeleted(UserId, UserName, request.Id, false), "Task put back");
        }
        [HttpPost]
        public IActionResult Settings([FromBody] TaskSettingsDto settings)
        {
            return Json(settings != null && _taskLogic.SaveSettings(UserId, settings.ReminderChannel) ? OperationResponse.Succeed(T("Saved")) : OperationResponse.Failed());
        }
    }
}
