using CarCareTracker.Logic;
using CarCareTracker.Models.Api;
using Xunit;

namespace CarCareTracker.Tests
{
    public class TaskNoteTests
    {
        private static readonly DateOnly Today = new(2027, 1, 1);
        private static readonly List<TaskMemberDto> Members = new()
        {
            new TaskMemberDto { Id = -1, Name = "thanhtu" },
            new TaskMemberDto { Id = 2, Name = "Giang Hà" }
        };
        private static TaskNoteLogic.ModelItem Item(string title, string assignee = "", string date = "", string time = "") =>
            new() { title = title, assignee = assignee, date = date, time = time };
        private static List<TaskDraftDto> Run(params TaskNoteLogic.ModelItem[] items) =>
            TaskNoteLogic.Normalize(new TaskNoteLogic.ModelNote { is_todo_note = true, items = items.ToList() }, Members, Today, new[] { "Mua sữa" });

        [Fact]
        public void NamesMatchIgnoringCaseAndAccentsAndUnknownNamesFallBackToBoth()
        {
            var drafts = Run(Item("Đón con", "giang ha"), Item("Đổ rác", "THANHTU"), Item("Rửa xe", "Bố"), Item("Nấu cơm", "cả hai"));
            Assert.Equal(2, drafts[0].AssigneeId);
            Assert.Equal(-1, drafts[1].AssigneeId);
            Assert.Equal(0, drafts[2].AssigneeId);
            Assert.Contains(drafts[2].Warnings, x => x.Contains("Bố"));
            Assert.Equal(0, drafts[3].AssigneeId);
            Assert.Empty(drafts[3].Warnings);
        }
        [Fact]
        public void BadDatesAndTimesAreClearedWithAWarningAndNothingIsGuessed()
        {
            var drafts = Run(Item("A", date: "ngày mai"), Item("B", date: "2027-01-05", time: "17:30"), Item("C", time: "09:00"), Item("D", date: "2020-01-05"), Item("E", date: "2027-02-30"));
            Assert.Equal(string.Empty, drafts[0].DueDate);
            Assert.NotEmpty(drafts[0].Warnings);
            Assert.Equal("2027-01-05", drafts[1].DueDate);
            Assert.Equal("17:30", drafts[1].DueTime);
            Assert.Equal(string.Empty, drafts[2].DueTime);
            Assert.Equal(string.Empty, drafts[3].DueDate);
            Assert.Equal(string.Empty, drafts[4].DueDate);
        }
        [Fact]
        public void PastDatesAreKeptButFlaggedAndDuplicatesAreMarked()
        {
            var drafts = Run(Item("Gọi điện", date: "2026-12-30"), Item("mua SỮA"), Item("  gọi   điện "));
            Assert.Equal("2026-12-30", drafts[0].DueDate);
            Assert.Contains("The date is in the past", drafts[0].Warnings);
            Assert.True(drafts[1].Duplicate);
            Assert.Equal(2, drafts.Count);
        }
        [Fact]
        public void EmptyTitlesAreDroppedAndTheListIsCapped()
        {
            var items = Enumerable.Range(0, 40).Select(i => Item($"Việc {i}")).Append(Item("   ")).ToArray();
            Assert.Equal(TaskNoteLogic.MaxItems, Run(items).Count);
            Assert.Empty(TaskNoteLogic.Normalize(null, Members, Today, Array.Empty<string>()));
        }
        [Fact]
        public void PromptCarriesTodayAndTheMemberNamesAndTheSchemaIsStrict()
        {
            var prompt = TaskNoteLogic.BuildPrompt(Today, new List<string> { "thanhtu", "Giang Hà" });
            Assert.Contains("2027-01-01", prompt);
            Assert.Contains("Giang Hà", prompt);
            var schema = TaskNoteLogic.BuildSchema().ToJsonString();
            Assert.Contains("is_todo_note", schema);
            Assert.Contains("\"additionalProperties\":false", schema);
        }
    }
}
