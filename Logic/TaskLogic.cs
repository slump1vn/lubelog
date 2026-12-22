using CarCareTracker.External.Interfaces;
using CarCareTracker.Models;
using CarCareTracker.Models.Api;

namespace CarCareTracker.Logic
{
    public enum TaskOutcome { Ok, Created, NotFound, Invalid, Stale, Conflict, Failed }
    public record TaskResult(TaskOutcome Outcome, TaskDto? Task = null, string Message = "")
    {
        public bool Success => Outcome is TaskOutcome.Ok or TaskOutcome.Created;
    }
    public interface ITaskLogic
    {
        TaskListDto GetList(int userId);
        TaskResult Get(int userId, int id);
        /// <summary>Adds a task. The same idempotency key again returns the first one instead of adding another.</summary>
        TaskResult Add(int userId, string userName, TaskInput? input, string? idempotencyKey);
        /// <summary>Changes a task when accepts(its current ETag) is true; otherwise somebody else changed it first.</summary>
        TaskResult Update(int userId, string userName, int id, TaskInput? input, Func<string, bool> accepts);
        TaskResult Complete(int userId, string userName, int id, string? occurrence);
        TaskResult Reopen(int userId, string userName, int id, string? occurrence);
        /// <summary>Moves a task to the bin, or takes it out again.</summary>
        TaskResult SetDeleted(int userId, string userName, int id, bool deleted);
        bool SaveSettings(int userId, string? reminderChannel);
        HaTasksDto GetForHomeAssistant(int userId);
        /// <summary>Finishes or reopens a task from Home Assistant. Tasks hidden from it are not found.</summary>
        TaskResult SetDoneFromHomeAssistant(int userId, int id, string? occurrence, bool done);
    }
    public class TaskLogic : ITaskLogic
    {
        private readonly ITaskDataAccess _taskData;
        private readonly IBudgetLogic _budgetLogic;
        private readonly TimeProvider _time;
        //one server process owns the data, so a lock is enough to keep read-change-write together.
        private readonly object _lock = new object();
        public TaskLogic(ITaskDataAccess taskData, IBudgetLogic budgetLogic, TimeProvider time)
        {
            _taskData = taskData;
            _budgetLogic = budgetLogic;
            _time = time;
        }
        private DateTime Now => _time.GetUtcNow().UtcDateTime;

        private List<TaskMemberDto> Members(int householdId) =>
            _budgetLogic.GetHouseholdMembers(householdId).DistinctBy(x => x.UserId).Select(x => new TaskMemberDto
            {
                Id = x.UserId,
                Name = x.Name,
                ReminderChannel = _taskData.GetSettings(x.UserId)?.ReminderChannel ?? TaskReminderChannel.App
            }).ToList();
        private Dictionary<int, string> Names(int householdId) =>
            _budgetLogic.GetHouseholdMembers(householdId).DistinctBy(x => x.UserId).ToDictionary(x => x.UserId, x => x.Name);
        private TaskResult Result(HouseholdTask task, TaskOutcome outcome = TaskOutcome.Ok, string message = "") =>
            new(outcome, TaskRules.ToDto(task, Names(task.HouseholdId), Now), message);
        private static readonly TaskResult Missing = new(TaskOutcome.NotFound, null, "Task not found");

        public TaskListDto GetList(int userId)
        {
            var now = Now;
            var householdId = _budgetLogic.GetHouseholdId(userId);
            var members = Members(householdId);
            var names = members.ToDictionary(x => x.Id, x => x.Name);
            var tasks = _taskData.GetTasks(householdId);
            var kept = tasks.Where(x => x.DeletedAtUtc == null).ToList();
            return new TaskListDto
            {
                Today = TaskRules.Today(now),
                MyId = userId,
                Members = members,
                Open = TaskRules.Order(kept.Where(x => !x.Done)).Select(x => TaskRules.ToDto(x, names, now)).ToList(),
                Done = TaskRules.Finished(kept, now - TaskRules.ShowDone, TaskRules.MaxDoneShown),
                Deleted = tasks.Where(x => x.DeletedAtUtc > now - TaskRules.KeepDeleted).OrderByDescending(x => x.DeletedAtUtc).Select(x => TaskRules.ToDto(x, names, now)).ToList()
            };
        }
        public TaskResult Get(int userId, int id)
        {
            var task = _taskData.GetTask(_budgetLogic.GetHouseholdId(userId), id);
            return task == null || task.DeletedAtUtc != null ? Missing : Result(task);
        }
        public TaskResult Add(int userId, string userName, TaskInput? input, string? idempotencyKey)
        {
            var now = Now;
            var householdId = _budgetLogic.GetHouseholdId(userId);
            var task = new HouseholdTask
            {
                HouseholdId = householdId,
                Version = 1,
                CreatedById = userId,
                CreatedBy = userName,
                CreatedAtUtc = now,
                UpdatedBy = userName,
                UpdatedAtUtc = now,
                Fingerprint = string.IsNullOrEmpty(idempotencyKey) ? string.Empty : FinanceApiRules.ManualFingerprint(householdId, userId, idempotencyKey)
            };
            var error = TaskRules.Apply(task, input, Names(householdId).Keys);
            if (error.Length > 0)
            {
                return new TaskResult(TaskOutcome.Invalid, null, error);
            }
            lock (_lock)
            {
                var tasks = _taskData.GetTasks(householdId);
                var first = task.Fingerprint.Length == 0 ? null : tasks.FirstOrDefault(x => x.Fingerprint == task.Fingerprint);
                if (first != null)
                {
                    return Result(first);
                }
                //old finished and deleted tasks leave here, so that reading the list never writes.
                foreach (var old in tasks.Where(x => x.DeletedAtUtc < now - TaskRules.KeepDeleted || (x.Done && x.UpdatedAtUtc < now - TaskRules.KeepDone)))
                {
                    _taskData.RemoveTask(householdId, old.Id);
                }
                if (tasks.Count(x => !x.Done && x.DeletedAtUtc == null) >= TaskRules.MaxOpenTasks)
                {
                    return new TaskResult(TaskOutcome.Invalid, null, "Too many open tasks. Finish or delete some first");
                }
                return _taskData.AddTask(task) == 0 ? new TaskResult(TaskOutcome.Failed) : Result(task, TaskOutcome.Created);
            }
        }
        private TaskResult Change(int userId, string userName, int id, bool deleted, Func<HouseholdTask, TaskResult?> change)
        {
            var householdId = _budgetLogic.GetHouseholdId(userId);
            lock (_lock)
            {
                var task = _taskData.GetTask(householdId, id);
                if (task == null || (task.DeletedAtUtc != null && !deleted))
                {
                    return Missing;
                }
                var stop = change(task);
                if (stop != null)
                {
                    return stop;
                }
                task.Version++;
                task.UpdatedBy = userName;
                task.UpdatedAtUtc = Now;
                return _taskData.UpdateTask(task) ? Result(task) : new TaskResult(TaskOutcome.Failed);
            }
        }
        public TaskResult Update(int userId, string userName, int id, TaskInput? input, Func<string, bool> accepts)
        {
            return Change(userId, userName, id, false, task =>
            {
                if (!accepts(TaskRules.ETag(task)))
                {
                    return Result(task, TaskOutcome.Stale, "Somebody changed this task in the meantime. Open it again and redo the change");
                }
                if (task.Done)
                {
                    return Result(task, TaskOutcome.Conflict, "The task is already done");
                }
                var error = TaskRules.Apply(task, input, Names(task.HouseholdId).Keys);
                return error.Length > 0 ? new TaskResult(TaskOutcome.Invalid, null, error) : null;
            });
        }
        private TaskResult? Stop(HouseholdTask task, TaskChange change) => change switch
        {
            TaskChange.Unchanged => Result(task),
            TaskChange.Conflict => Result(task, TaskOutcome.Conflict, "The task has moved on. Load the list again"),
            _ => null
        };
        public TaskResult Complete(int userId, string userName, int id, string? occurrence)
        {
            return Change(userId, userName, id, false, task => Stop(task, TaskRules.Complete(task, occurrence, userId, userName, Now)));
        }
        public TaskResult Reopen(int userId, string userName, int id, string? occurrence)
        {
            return Change(userId, userName, id, false, task => Stop(task, TaskRules.Reopen(task, occurrence)));
        }
        public TaskResult SetDeleted(int userId, string userName, int id, bool deleted)
        {
            return Change(userId, userName, id, true, task =>
            {
                if (task.DeletedAtUtc != null == deleted)
                {
                    return Result(task);
                }
                task.DeletedAtUtc = deleted ? Now : null;
                return null;
            });
        }
        public bool SaveSettings(int userId, string? reminderChannel)
        {
            return TaskReminderChannel.IsKnown(reminderChannel) && _taskData.SaveSettings(new TaskSettings { Id = userId, ReminderChannel = reminderChannel! });
        }
        public HaTasksDto GetForHomeAssistant(int userId)
        {
            var householdId = _budgetLogic.GetHouseholdId(userId);
            return TaskRules.ToHomeAssistant(_taskData.GetTasks(householdId), Members(householdId), Now);
        }
        public TaskResult SetDoneFromHomeAssistant(int userId, int id, string? occurrence, bool done)
        {
            var task = _taskData.GetTask(_budgetLogic.GetHouseholdId(userId), id);
            if (task == null || task.HideFromHomeAssistant)
            {
                return Missing;
            }
            //anybody can press the tablet, so the list names Home Assistant and not the owner of the token.
            const string name = "Home Assistant";
            return done ? Complete(userId, name, id, occurrence) : Reopen(userId, name, id, occurrence);
        }
    }
}
