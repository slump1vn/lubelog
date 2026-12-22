using CarCareTracker.External.Interfaces;
using CarCareTracker.Logic;
using CarCareTracker.Models;
using CarCareTracker.Models.Api;
using Xunit;

namespace CarCareTracker.Tests
{
    public class TaskRulesTests
    {
        private static DateOnly D(string text) => TaskRules.ParseDate(text)!.Value;
        //a moment given in Vietnam time.
        private static DateTime Vn(string text) => DateTime.SpecifyKind(DateTime.Parse(text, System.Globalization.CultureInfo.InvariantCulture).AddHours(-7), DateTimeKind.Utc);
        private static HouseholdTask Make(TaskInput input)
        {
            var task = new HouseholdTask { Id = 7, HouseholdId = -1 };
            Assert.Equal(string.Empty, TaskRules.Apply(task, input, new[] { -1, 2, 3 }));
            return task;
        }
        private static List<string> Series(string rule, string start, int count)
        {
            var first = D(start);
            var repeat = TaskRepeat.Parse(rule, first)!;
            var dates = new List<string>();
            for (var date = repeat.FirstFrom(first, first); date.HasValue && dates.Count < count; date = repeat.FirstFrom(date.Value.AddDays(1), first))
            {
                dates.Add(TaskRules.Text(date));
            }
            return dates;
        }

        [Theory]
        [InlineData("FREQ=DAILY;INTERVAL=3", "2026-12-30", "2026-12-30,2027-01-02,2027-01-05")]
        [InlineData("FREQ=WEEKLY;BYDAY=TH,MO", "2026-12-22", "2026-12-24,2026-12-28,2026-12-31")]
        [InlineData("FREQ=WEEKLY", "2026-12-22", "2026-12-22,2026-12-29,2027-01-05")]
        [InlineData("FREQ=WEEKLY;INTERVAL=2;BYDAY=MO,SU", "2026-12-21", "2026-12-21,2026-12-27,2027-01-04")]
        [InlineData("FREQ=MONTHLY;BYMONTHDAY=10", "2026-12-10", "2026-12-10,2027-01-10,2027-02-10")]
        [InlineData("FREQ=MONTHLY;BYMONTHDAY=-1", "2027-01-31", "2027-01-31,2027-02-28,2027-03-31")]
        [InlineData("FREQ=MONTHLY;BYMONTHDAY=31", "2027-01-31", "2027-01-31,2027-02-28,2027-03-31")]
        [InlineData("FREQ=MONTHLY;BYMONTHDAY=28,29,30;BYSETPOS=-1", "2027-01-30", "2027-01-30,2027-02-28,2027-03-30")]
        [InlineData("FREQ=MONTHLY;INTERVAL=3", "2026-11-29", "2026-11-29,2027-02-28,2027-05-29")]
        [InlineData("FREQ=YEARLY", "2026-03-08", "2026-03-08,2027-03-08,2028-03-08")]
        [InlineData("FREQ=YEARLY", "2028-02-29", "2028-02-29,2029-02-28,2030-02-28")]
        [InlineData("RRULE:FREQ=DAILY;UNTIL=20261223T165959Z", "2026-12-22", "2026-12-22,2026-12-23")]
        public void SeriesGivesTheRightDates(string rule, string start, string expected)
        {
            var dates = expected.Split(',');
            Assert.Equal(dates, Series(rule, start, 3));
            //the stored form gives the same dates.
            Assert.Equal(dates, Series(TaskRepeat.Parse(rule, D(start))!.ToString(), start, 3));
        }
        [Theory]
        [InlineData("FREQ=HOURLY")]
        [InlineData("FREQ=DAILY;INTERVAL=0")]
        [InlineData("FREQ=DAILY;COUNT=3")]
        [InlineData("FREQ=WEEKLY;BYDAY=1MO")]
        [InlineData("FREQ=MONTHLY;BYDAY=MO")]
        [InlineData("FREQ=MONTHLY;BYMONTHDAY=0")]
        [InlineData("FREQ=MONTHLY;BYMONTHDAY=1,15")]
        [InlineData("FREQ=DAILY;FREQ=DAILY")]
        [InlineData("nonsense")]
        public void UnsupportedRulesAreRefused(string rule) => Assert.Null(TaskRepeat.Parse(rule, D("2026-12-22")));

        [Fact]
        public void InputIsChecked()
        {
            string Error(TaskInput input) => TaskRules.Apply(new HouseholdTask(), input, new[] { 2 });
            Assert.Equal("Enter what needs to be done", Error(new TaskInput { Title = "  " }));
            Assert.Equal("The text is too long", Error(new TaskInput { Title = new string('a', 201) }));
            Assert.Equal("Choose a family member", Error(new TaskInput { Title = "a", AssigneeId = 9 }));
            Assert.Equal("Check the date", Error(new TaskInput { Title = "a", DueDate = "2026-02-30" }));
            Assert.Equal("Check the time", Error(new TaskInput { Title = "a", DueDate = "2026-12-22", DueTime = "25:00" }));
            Assert.Equal("Choose a date first", Error(new TaskInput { Title = "a", DueTime = "10:00" }));
            Assert.Equal("Choose a date first", Error(new TaskInput { Title = "a", ReminderMinutes = new() { 0 } }));
            Assert.Equal("Choose a date first", Error(new TaskInput { Title = "a", Repeat = "FREQ=DAILY" }));
            Assert.Equal("Check the reminders", Error(new TaskInput { Title = "a", DueDate = "2026-12-22", ReminderMinutes = new() { -5 } }));
            Assert.Equal("The repeat ends before it starts", Error(new TaskInput { Title = "a", DueDate = "2026-12-22", Repeat = "FREQ=DAILY;UNTIL=20261201" }));
        }
        [Fact]
        public void PressingDoneTwiceDoesNotSkipAnOccurrence()
        {
            var task = Make(new TaskInput { Title = "Đóng tiền điện", DueDate = "2026-12-10", Repeat = "FREQ=MONTHLY" });
            var now = Vn("2026-12-10 09:00");
            Assert.Equal(TaskChange.Done, TaskRules.Complete(task, "2026-12-10", 2, "Sói", now));
            Assert.Equal("2027-01-10", task.DueDate);
            Assert.Equal(TaskChange.Unchanged, TaskRules.Complete(task, "2026-12-10", 3, "Thỏ", now));
            Assert.Equal("2027-01-10", task.DueDate);
            Assert.Single(task.Completions);
            Assert.False(task.Done);
        }
        [Theory]
        [InlineData("2026-12-22 08:00", "2026-12-22")] //yesterday's is done today: today's is still to do
        [InlineData("2026-12-21 23:30", "2026-12-22")]
        [InlineData("2026-12-20 10:00", "2026-12-22")] //done a day early
        [InlineData("2026-12-28 10:00", "2026-12-28")] //missed days do not pile up
        public void TheNextDateIsNeverInThePast(string doneAt, string next)
        {
            var task = Make(new TaskInput { Title = "Tưới cây", DueDate = "2026-12-21", Repeat = "FREQ=DAILY" });
            TaskRules.Complete(task, "2026-12-21", 2, "Sói", Vn(doneAt));
            Assert.Equal(next, task.DueDate);
        }
        [Fact]
        public void CountingFromCompletionUsesTheDayItWasDone()
        {
            var task = Make(new TaskInput { Title = "Thay lõi lọc nước", DueDate = "2026-12-01", Repeat = "FREQ=MONTHLY;INTERVAL=6", RepeatFromCompletion = true });
            TaskRules.Complete(task, "2026-12-01", 2, "Sói", Vn("2026-12-20 10:00"));
            Assert.Equal("2027-06-20", task.DueDate);
        }
        [Fact]
        public void ALaterReminderCanBeAnsweredFirst()
        {
            var task = Make(new TaskInput { Title = "Uống thuốc", DueDate = "2026-12-20", Repeat = "FREQ=DAILY" });
            Assert.Equal(TaskChange.Done, TaskRules.Complete(task, "2026-12-22", 2, "Sói", Vn("2026-12-22 09:00")));
            Assert.Equal("2026-12-23", task.DueDate);
            Assert.Equal(TaskChange.Conflict, TaskRules.Complete(task, "2026-12-21", 2, "Sói", Vn("2026-12-22 09:00")));
            Assert.Equal(TaskChange.Done, TaskRules.Reopen(task, "2026-12-22"));
            Assert.Equal("2026-12-20", task.DueDate);
        }
        [Fact]
        public void UndoPutsTheTaskBack()
        {
            var once = Make(new TaskInput { Title = "Mua quà" });
            Assert.Equal(TaskChange.Done, TaskRules.Complete(once, "", 2, "Sói", Vn("2026-12-22 09:00")));
            Assert.True(once.Done);
            Assert.Equal(TaskChange.Done, TaskRules.Reopen(once, ""));
            Assert.False(once.Done);
            Assert.Equal(TaskChange.Unchanged, TaskRules.Reopen(once, ""));
            Assert.Equal(TaskChange.Conflict, TaskRules.Reopen(once, "2026-12-01"));
        }
        [Fact]
        public void TheLastOccurrenceEndsTheSeries()
        {
            var task = Make(new TaskInput { Title = "Tập", DueDate = "2026-12-22", Repeat = "FREQ=DAILY;UNTIL=20261222" });
            TaskRules.Complete(task, "2026-12-22", 2, "Sói", Vn("2026-12-22 09:00"));
            Assert.True(task.Done);
        }
        [Fact]
        public void EditingTheTitleKeepsEverySecondWeek()
        {
            var task = Make(new TaskInput { Title = "Đổ rác tái chế", DueDate = "2026-12-21", Repeat = "FREQ=WEEKLY;INTERVAL=2;BYDAY=MO,TH" });
            TaskRules.Complete(task, "2026-12-21", 2, "Sói", Vn("2026-12-21 09:00"));
            Assert.Equal("2026-12-24", task.DueDate);
            TaskRules.Apply(task, new TaskInput { Title = "Rác", DueDate = task.DueDate, Repeat = task.Repeat }, Array.Empty<int>());
            Assert.Equal("2026-12-21", task.RepeatStart);
            TaskRules.Complete(task, "2026-12-24", 2, "Sói", Vn("2026-12-24 09:00"));
            Assert.Equal("2027-01-04", task.DueDate);
        }
        [Fact]
        public void RemindersAreInVietnamTime()
        {
            var task = Make(new TaskInput { Title = "Đón con", DueDate = "2026-12-23", DueTime = "17:00", ReminderMinutes = new() { 60, 0, 1440 } });
            var reminders = TaskRules.Reminders(task, Vn("2026-12-22 18:00"));
            Assert.Equal(new[] { Vn("2026-12-23 16:00"), Vn("2026-12-23 17:00") }, reminders.Select(x => x.At.UtcDateTime));
            var allDay = Make(new TaskInput { Title = "Sinh nhật mẹ", DueDate = "2026-12-23", ReminderMinutes = new() { 0 } });
            Assert.Equal(Vn("2026-12-23 08:00"), TaskRules.Reminders(allDay, Vn("2026-12-22 18:00")).Single().At.UtcDateTime);
        }
        [Fact]
        public void ARepeatingTaskKeepsRemindingAheadOfTime()
        {
            var task = Make(new TaskInput { Title = "Uống thuốc", DueDate = "2026-12-20", DueTime = "21:00", ReminderMinutes = new() { 0 }, Repeat = "FREQ=DAILY" });
            var reminders = TaskRules.Reminders(task, Vn("2026-12-22 12:00"));
            Assert.Equal(TaskRules.MaxUpcomingReminders, reminders.Count);
            Assert.Equal(D("2026-12-22"), reminders[0].Due);
        }
        [Theory]
        [InlineData("2026-12-21", "", "overdue")]
        [InlineData("2026-12-22", "", "today")]
        [InlineData("2026-12-22", "09:00", "overdue")]
        [InlineData("2026-12-22", "11:00", "today")]
        [InlineData("2026-12-29", "", "week")]
        [InlineData("2026-12-30", "", "later")]
        [InlineData("", "", "none")]
        public void TasksAreGrouped(string date, string time, string bucket)
        {
            Assert.Equal(bucket, TaskRules.Bucket(Make(new TaskInput { Title = "a", DueDate = date, DueTime = time }), Vn("2026-12-22 10:00")));
        }
        [Fact]
        public void TodayIsTheVietnameseDay() => Assert.Equal(D("2026-12-23"), TaskRules.Today(new DateTime(2026, 12, 22, 17, 5, 0, DateTimeKind.Utc)));

        [Fact]
        public void HomeAssistantSeesOnlyWhatItShould()
        {
            var now = Vn("2026-12-22 10:00");
            var shared = Make(new TaskInput { Title = "Đi chợ", DueDate = "2026-12-22", DueTime = "17:00", ReminderMinutes = new() { 60 } });
            var hidden = Make(new TaskInput { Title = "Quà bất ngờ", DueDate = "2026-12-22", HideFromHomeAssistant = true, ReminderMinutes = new() { 0 } });
            var forApp = Make(new TaskInput { Title = "Của Thỏ", AssigneeId = 3, DueDate = "2026-12-22", DueTime = "18:00", ReminderMinutes = new() { 0 } });
            var daily = Make(new TaskInput { Title = "Tưới cây", DueDate = "2026-12-22", Repeat = "FREQ=DAILY" });
            TaskRules.Complete(daily, "2026-12-22", 2, "Sói", now);
            var deleted = Make(new TaskInput { Title = "Đã xoá" });
            deleted.DeletedAtUtc = now;
            var members = new List<TaskMemberDto> { new() { Id = 2, Name = "Sói", ReminderChannel = "ha" }, new() { Id = 3, Name = "Thỏ" } };
            var result = TaskRules.ToHomeAssistant(new[] { shared, hidden, forApp, daily, deleted }, members, now);
            Assert.DoesNotContain(result.Items, x => x.Title is "Quà bất ngờ" or "Đã xoá");
            Assert.Equal(3, result.OpenCount);
            Assert.Equal(2, result.TodayCount);
            //the finished occurrence and the next one are two lines with their own ids.
            Assert.Equal(new[] { ("7:2026-12-22", true), ("7:2026-12-23", false) }, result.Items.Where(x => x.Title == "Tưới cây").Select(x => (x.Uid, x.Done)).OrderBy(x => x.Uid));
            var reminder = Assert.Single(result.Reminders);
            Assert.Equal(new[] { 2 }, reminder.MemberIds);
            Assert.Equal("17:00 hôm nay", reminder.Text);
            Assert.Equal(TimeSpan.FromHours(7), reminder.At.Offset);
        }
    }

    public class TaskLogicTests
    {
        private class MemoryTasks : ITaskDataAccess
        {
            public readonly List<HouseholdTask> Items = new();
            public int AddTask(HouseholdTask task) { task.Id = Items.Count + 1; Items.Add(task); return task.Id; }
            public bool UpdateTask(HouseholdTask task) => true;
            public HouseholdTask? GetTask(int householdId, int id) => Items.FirstOrDefault(x => x.Id == id && x.HouseholdId == householdId);
            public List<HouseholdTask> GetTasks(int householdId) => Items.Where(x => x.HouseholdId == householdId).ToList();
            public bool RemoveTask(int householdId, int id) => Items.RemoveAll(x => x.Id == id) > 0;
            private readonly Dictionary<int, TaskSettings> settings = new();
            public TaskSettings? GetSettings(int userId) => settings.GetValueOrDefault(userId);
            public bool SaveSettings(TaskSettings value) { settings[value.Id] = value; return true; }
        }
        private class TwoHouseholds : IBudgetLogic
        {
            public int GetHouseholdId(int userId) => userId == 9 ? 9 : 2;
            public List<(int UserId, string Name)> GetHouseholdMembers(int householdId) => householdId == 9 ? new() { (9, "Khách") } : new() { (2, "Sói"), (3, "Thỏ") };
            public BudgetProfile? GetProfile(int userId) => null;
            public (bool Success, List<BudgetIssue> Issues) SaveProfile(int userId, BudgetProfile profile) => throw new NotSupportedException();
            public BudgetProfile CreateTemplate(int userId) => throw new NotSupportedException();
            public List<BudgetAuditEntry> GetRecentChanges(int userId, int limit = 20) => new();
        }
        private readonly MemoryTasks data = new();
        private TaskLogic Logic() => new(data, new TwoHouseholds(), TimeProvider.System);

        private class MemoryDb : Helper.ILiteDBHelper
        {
            private readonly LiteDB.LiteDatabase db = new(new MemoryStream());
            public LiteDB.LiteDatabase GetLiteDB() => db;
            public void DisposeLiteDB() => db.Dispose();
        }
        [Fact]
        public void TheDatabaseGivesBackWhatWasSaved()
        {
            var store = new External.Implementations.TaskDataAccess(new MemoryDb());
            var logic = new TaskLogic(store, new TwoHouseholds(), TimeProvider.System);
            var id = logic.Add(2, "Sói", new TaskInput { Title = "Đi chợ" }, "12345678").Task!.Id;
            Assert.Equal(id, logic.Add(2, "Sói", new TaskInput { Title = "Đi chợ" }, "12345678").Task!.Id);
            Assert.True(logic.Complete(3, "Thỏ", id, "").Success);
            var saved = store.GetTask(2, id)!;
            foreach (var text in typeof(HouseholdTask).GetProperties().Where(x => x.PropertyType == typeof(string)))
            {
                Assert.True(text.GetValue(saved) != null, text.Name);
            }
            Assert.Equal(DateTimeKind.Utc, saved.Completions.Single().AtUtc.Kind);
            Assert.True(logic.Reopen(2, "Sói", id, "").Success);
            Assert.Equal("Đi chợ", logic.GetList(2).Open.Single().Title);
        }
        [Fact]
        public void ARetryAddsOneTask()
        {
            var logic = Logic();
            var input = new TaskInput { Title = "Đi chợ" };
            Assert.Equal(TaskOutcome.Created, logic.Add(2, "Sói", input, "12345678").Outcome);
            Assert.Equal(TaskOutcome.Ok, logic.Add(2, "Sói", input, "12345678").Outcome);
            Assert.Equal(TaskOutcome.Created, logic.Add(3, "Thỏ", input, "12345678").Outcome);
            Assert.Equal(2, data.Items.Count);
        }
        [Fact]
        public void AStaleChangeIsRefused()
        {
            var logic = Logic();
            var task = logic.Add(2, "Sói", new TaskInput { Title = "Đi chợ" }, null).Task!;
            Assert.True(logic.Update(3, "Thỏ", task.Id, new TaskInput { Title = "Đi siêu thị" }, tag => tag == "\"1\"").Success);
            Assert.Equal(TaskOutcome.Stale, logic.Update(2, "Sói", task.Id, new TaskInput { Title = "Khác" }, tag => tag == "\"1\"").Outcome);
            Assert.Equal("Đi siêu thị", logic.Get(2, task.Id).Task!.Title);
        }
        [Fact]
        public void AnotherHouseholdSeesNothing()
        {
            var logic = Logic();
            var id = logic.Add(2, "Sói", new TaskInput { Title = "Đi chợ" }, null).Task!.Id;
            Assert.Empty(logic.GetList(9).Open);
            Assert.Equal(TaskOutcome.NotFound, logic.Get(9, id).Outcome);
            Assert.Equal(TaskOutcome.NotFound, logic.Complete(9, "Khách", id, "").Outcome);
            Assert.Equal(TaskOutcome.NotFound, logic.SetDeleted(9, "Khách", id, true).Outcome);
        }
        [Fact]
        public void HomeAssistantFinishesAndReopensOnlyWhatItSees()
        {
            var logic = Logic();
            var id = logic.Add(2, "Sói", new TaskInput { Title = "Đi chợ" }, null).Task!.Id;
            var hidden = logic.Add(2, "Sói", new TaskInput { Title = "Quà", HideFromHomeAssistant = true }, null).Task!.Id;
            Assert.True(logic.SetDoneFromHomeAssistant(3, id, "", true).Success);
            Assert.True(logic.SetDoneFromHomeAssistant(3, id, "", true).Success);
            Assert.Equal("Home Assistant", Assert.Single(logic.GetList(2).Done).CompletedBy);
            Assert.True(logic.SetDoneFromHomeAssistant(3, id, "", false).Success);
            Assert.Empty(logic.GetList(2).Done);
            Assert.Equal(TaskOutcome.NotFound, logic.SetDoneFromHomeAssistant(3, hidden, "", true).Outcome);
            Assert.Equal(TaskOutcome.NotFound, logic.SetDoneFromHomeAssistant(9, id, "", true).Outcome);
        }
        [Fact]
        public void ADeletedTaskCanBePutBack()
        {
            var logic = Logic();
            var id = logic.Add(2, "Sói", new TaskInput { Title = "Đi chợ" }, null).Task!.Id;
            Assert.True(logic.SetDeleted(2, "Sói", id, true).Success);
            Assert.True(logic.SetDeleted(2, "Sói", id, true).Success);
            Assert.Empty(logic.GetList(3).Open);
            Assert.Single(logic.GetList(3).Deleted);
            Assert.Equal(TaskOutcome.NotFound, logic.Complete(2, "Sói", id, "").Outcome);
            Assert.True(logic.SetDeleted(3, "Thỏ", id, false).Success);
            Assert.Single(logic.GetList(3).Open);
        }
    }
}
