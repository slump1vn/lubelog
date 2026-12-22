using CarCareTracker.Models;

namespace CarCareTracker.External.Interfaces
{
    /// <summary>Shared to-do list (one list per household) and each member's reminder settings.</summary>
    public interface ITaskDataAccess
    {
        /// <summary>Stores a new task and returns its id; 0 on failure.</summary>
        int AddTask(HouseholdTask task);
        bool UpdateTask(HouseholdTask task);
        HouseholdTask? GetTask(int householdId, int id);
        /// <summary>Every task of the household, finished and deleted ones included.</summary>
        List<HouseholdTask> GetTasks(int householdId);
        /// <summary>Removes the task for good.</summary>
        bool RemoveTask(int householdId, int id);
        TaskSettings? GetSettings(int userId);
        bool SaveSettings(TaskSettings settings);
    }
}
