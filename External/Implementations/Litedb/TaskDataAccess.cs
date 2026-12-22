using CarCareTracker.External.Interfaces;
using CarCareTracker.Helper;
using CarCareTracker.Models;
using LiteDB;

namespace CarCareTracker.External.Implementations
{
    public class TaskDataAccess : ITaskDataAccess
    {
        private ILiteDBHelper _liteDB { get; set; }
        private static string taskTable = "household_tasks";
        private static string settingsTable = "household_task_settings";
        public TaskDataAccess(ILiteDBHelper liteDB)
        {
            _liteDB = liteDB;
        }
        private ILiteCollection<HouseholdTask> Tasks()
        {
            var table = _liteDB.GetLiteDB().GetCollection<HouseholdTask>(taskTable);
            table.EnsureIndex(x => x.HouseholdId);
            return table;
        }
        //LiteDB hands dates back as local time and empty text as null: put both right.
        private static HouseholdTask Restore(HouseholdTask task)
        {
            task.Title ??= string.Empty;
            task.Notes ??= string.Empty;
            task.DueDate ??= string.Empty;
            task.DueTime ??= string.Empty;
            task.Repeat ??= string.Empty;
            task.RepeatStart ??= string.Empty;
            task.CreatedBy ??= string.Empty;
            task.UpdatedBy ??= string.Empty;
            task.Fingerprint ??= string.Empty;
            task.CreatedAtUtc = task.CreatedAtUtc.ToUniversalTime();
            task.UpdatedAtUtc = task.UpdatedAtUtc.ToUniversalTime();
            task.DeletedAtUtc = task.DeletedAtUtc?.ToUniversalTime();
            foreach (var completion in task.Completions)
            {
                completion.Occurrence ??= string.Empty;
                completion.PreviousDueDate ??= string.Empty;
                completion.By ??= string.Empty;
                completion.AtUtc = completion.AtUtc.ToUniversalTime();
            }
            return task;
        }
        public int AddTask(HouseholdTask task)
        {
            task.Id = 0;
            Tasks().Insert(task);
            _liteDB.GetLiteDB().Checkpoint();
            return task.Id;
        }
        public bool UpdateTask(HouseholdTask task)
        {
            var updated = Tasks().Update(task);
            _liteDB.GetLiteDB().Checkpoint();
            return updated;
        }
        public HouseholdTask? GetTask(int householdId, int id)
        {
            var task = Tasks().FindById(id);
            return task != null && task.HouseholdId == householdId ? Restore(task) : null;
        }
        public List<HouseholdTask> GetTasks(int householdId)
        {
            return Tasks().Find(x => x.HouseholdId == householdId).Select(Restore).ToList();
        }
        public bool RemoveTask(int householdId, int id)
        {
            if (GetTask(householdId, id) == null)
            {
                return false;
            }
            var deleted = Tasks().Delete(id);
            _liteDB.GetLiteDB().Checkpoint();
            return deleted;
        }
        public TaskSettings? GetSettings(int userId)
        {
            return _liteDB.GetLiteDB().GetCollection<TaskSettings>(settingsTable).FindById(userId);
        }
        public bool SaveSettings(TaskSettings settings)
        {
            _liteDB.GetLiteDB().GetCollection<TaskSettings>(settingsTable).Upsert(settings.Id, settings);
            _liteDB.GetLiteDB().Checkpoint();
            return true;
        }
    }
}
