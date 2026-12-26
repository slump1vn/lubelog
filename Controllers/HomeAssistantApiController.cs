using CarCareTracker.External.Interfaces;
using CarCareTracker.Helper;
using CarCareTracker.Logic;
using CarCareTracker.Models;
using CarCareTracker.Models.Api;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;

namespace CarCareTracker.Controllers
{
    /// <summary>
    /// Views for Home Assistant. They answer only to a Home Assistant token (made on the website under
    /// "Thiết bị đang đăng nhập"), which works on /api/v1/ha/* and nowhere else. The only change it can make, when the
    /// person allowed it for that token, is finishing or reopening a shared task. See docs/HOME-ASSISTANT.md.
    /// </summary>
    [ApiController]
    [Authorize(Roles = "IntegrationAuth")]
    [Route("api/v1/ha")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public class HomeAssistantApiController : ControllerBase
    {
        private readonly IBudgetLogic _budgetLogic;
        private readonly ISepayLogic _sepayLogic;
        private readonly IBankTransactionDataAccess _transactionData;
        private readonly IVehicleDataAccess _vehicleData;
        private readonly IReminderRecordDataAccess _reminderData;
        private readonly IVehicleLogic _vehicleLogic;
        private readonly IReminderHelper _reminderHelper;
        private readonly IUserLogic _userLogic;
        private readonly ITaskLogic _taskLogic;
        private readonly ISpendRequestLogic _spendRequestLogic;
        public HomeAssistantApiController(IBudgetLogic budgetLogic, ISepayLogic sepayLogic, IBankTransactionDataAccess transactionData,
            IVehicleDataAccess vehicleData, IReminderRecordDataAccess reminderData, IVehicleLogic vehicleLogic, IReminderHelper reminderHelper, IUserLogic userLogic, ITaskLogic taskLogic, ISpendRequestLogic spendRequestLogic)
        {
            _spendRequestLogic = spendRequestLogic;
            _budgetLogic = budgetLogic;
            _sepayLogic = sepayLogic;
            _transactionData = transactionData;
            _vehicleData = vehicleData;
            _reminderData = reminderData;
            _vehicleLogic = vehicleLogic;
            _reminderHelper = reminderHelper;
            _userLogic = userLogic;
            _taskLogic = taskLogic;
        }
        private int UserId => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "0");

        /// <summary>
        /// Everything the Home Assistant dashboard shows in one call: the joint account for the current budget cycle
        /// and the vehicle reminders. withinDays and withinKm decide which reminders count as needing attention.
        /// </summary>
        [HttpGet("summary")]
        public ActionResult<HaSummaryDto> Summary([FromQuery] int? withinDays, [FromQuery] int? withinKm)
        {
            var (days, distance) = HomeAssistantRules.Thresholds(withinDays, withinKm);
            var householdId = _budgetLogic.GetHouseholdId(UserId);
            var profile = _budgetLogic.GetProfile(UserId);
            var dashboard = _sepayLogic.GetDashboard(householdId);
            var account = dashboard.Account;
            var today = dashboard.Today;
            var cycleStart = account.CycleStart;
            var spending = AssistantRules.Totals(AssistantRules.InRange(
                ReconciliationRules.WithGaps(_transactionData.GetSince(householdId, SepayLogic.HistoryStartUtc)), cycleStart, dashboard.CycleEnd));
            var limits = HomeAssistantRules.Limits(profile, spending.ByCategory);
            return new HaSummaryDto
            {
                GeneratedAtUtc = DateTime.UtcNow,
                Currency = profile?.Currency ?? "VND",
                Finance = new HaFinanceDto
                {
                    Linked = !string.IsNullOrEmpty(account.Account.AccountNumber),
                    Balance = account.Balance,
                    LastSyncUtc = account.LastSync?.LastRunUtc is DateTime run ? DateTime.SpecifyKind(run.ToUniversalTime(), DateTimeKind.Utc) : null,
                    CycleStart = cycleStart,
                    CycleEnd = dashboard.CycleEnd,
                    DaysLeft = Math.Max(dashboard.CycleEnd.DayNumber - today.DayNumber + 1, 0),
                    MoneyIn = account.CycleIn,
                    MoneyOut = account.CycleOut,
                    Net = dashboard.Net,
                    ProjectedOut = dashboard.ProjectedOut,
                    UnrecordedOut = account.CycleUnrecordedOut,
                    Upcoming = dashboard.Upcoming.Take(6).Select(x => new UpcomingDto { Date = x.Date, Name = x.Name, Amount = x.Amount, Direction = x.Direction == TransferDirection.In ? "in" : "out" }).ToList(),
                    Limits = limits,
                    LimitsExceeded = limits.Count(x => x.Percent >= 100)
                },
                Vehicles = HomeAssistantRules.Vehicles(GetReminders(days, distance))
            };
        }

        /// <summary>The reminders of every vehicle this user can see, most urgent first.</summary>
        [HttpGet("reminders")]
        public ActionResult<HaVehiclesDto> Reminders([FromQuery] int? withinDays, [FromQuery] int? withinKm)
        {
            var (days, distance) = HomeAssistantRules.Thresholds(withinDays, withinKm);
            return HomeAssistantRules.Vehicles(GetReminders(days, distance));
        }
        /// <summary>The shared to-do list: open tasks, what was finished today, and the reminders Home Assistant should send.</summary>
        [HttpGet("tasks")]
        public ActionResult<HaTasksDto> Tasks()
        {
            var tasks = _taskLogic.GetForHomeAssistant(UserId);
            tasks.CanComplete = User.IsInRole("IntegrationTasks");
            tasks.SpendRequests = _spendRequestLogic.GetPendingForHomeAssistant(UserId);
            return tasks;
        }
        /// <summary>Finishes one occurrence; pressing twice counts once.</summary>
        [Authorize(Roles = "IntegrationTasks")]
        [HttpPost("tasks/{id:int}/complete")]
        public ActionResult CompleteTask(int id, [FromBody] TaskOccurrenceRequest request)
        {
            return Answer(_taskLogic.SetDoneFromHomeAssistant(UserId, id, request.Occurrence, true));
        }
        /// <summary>Undoes the newest completion.</summary>
        [Authorize(Roles = "IntegrationTasks")]
        [HttpPost("tasks/{id:int}/reopen")]
        public ActionResult ReopenTask(int id, [FromBody] TaskOccurrenceRequest request)
        {
            return Answer(_taskLogic.SetDoneFromHomeAssistant(UserId, id, request.Occurrence, false));
        }
        private ActionResult Answer(TaskResult result) => result.Outcome switch
        {
            TaskOutcome.Ok => NoContent(),
            TaskOutcome.NotFound => Problem(statusCode: StatusCodes.Status404NotFound, title: "Task not found"),
            TaskOutcome.Conflict => Problem(statusCode: StatusCodes.Status409Conflict, title: "Task has moved on", detail: result.Message),
            _ => Problem(statusCode: StatusCodes.Status500InternalServerError, title: "Could not save the task")
        };
        private List<HaReminderDto> GetReminders(int withinDays, int withinDistance)
        {
            var vehicles = _userLogic.FilterUserVehicles(_vehicleData.GetVehicles(), UserId);
            var result = new List<HaReminderDto>();
            foreach (var vehicle in vehicles)
            {
                var mileage = _vehicleLogic.GetMaxMileage(vehicle.Id);
                var reminders = _reminderData.GetReminderRecordsByVehicleId(vehicle.Id);
                var name = string.Join(' ', new[] { vehicle.Year > 0 ? vehicle.Year.ToString() : string.Empty, vehicle.Make, vehicle.Model }.Where(x => !string.IsNullOrWhiteSpace(x)));
                result.AddRange(_reminderHelper.GetReminderRecordViewModels(reminders, mileage, DateTime.Now).Select(x => HomeAssistantRules.ToDto(x, name, withinDays, withinDistance)));
            }
            return result;
        }
    }
}
