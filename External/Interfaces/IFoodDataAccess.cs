using CarCareTracker.Models;

namespace CarCareTracker.External.Interfaces
{
    /// <summary>Food label scans (shared by the household) and allergy profiles (one per user, private) and the members' body measurements (one record per household).</summary>
    public interface IFoodDataAccess
    {
        /// <summary>Stores a new scan and returns its id; 0 on failure.</summary>
        int AddScan(FoodScan scan);
        bool UpdateScan(FoodScan scan);
        FoodScan? GetScan(int householdId, int id);
        /// <summary>Newest first.</summary>
        List<FoodScan> GetScans(int householdId, int limit);
        bool DeleteScan(int householdId, int id);
        FoodProfile? GetProfile(int userId);
        bool SaveProfile(FoodProfile profile);
        bool DeleteProfile(int userId);
        /// <summary>Body measurements for personal advice, one record per household.</summary>
        FoodMemberSet? GetMembers(int householdId);
        bool SaveMembers(FoodMemberSet members);
        bool DeleteMembers(int householdId);
        /// <summary>Stores a measurement and returns its id; 0 on failure.</summary>
        int AddMeasurement(HealthMeasurement measurement);
        /// <summary>The household's measurements, newest day first (then newest entry first).</summary>
        List<HealthMeasurement> GetMeasurements(int householdId);
        bool DeleteMeasurement(int householdId, int id);
        /// <summary>Removes every measurement of the household (when the health details are deleted).</summary>
        bool DeleteMeasurements(int householdId);
    }
}
