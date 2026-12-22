using CarCareTracker.Models;
using CarCareTracker.Models.Api;
using System.Globalization;

namespace CarCareTracker.Logic
{
    public enum TaskChange { Done, Unchanged, Conflict }

    /// <summary>Rules of the shared to-do list as pure functions: validation, finishing and undoing, sorting and reminders.</summary>
    public static class TaskRules
    {
        public const int MaxTitle = 200;
        public const int MaxNotes = 2000;
        public const int MaxOpenTasks = 500;
        public const int MaxReminders = 5;
        /// <summary>Four weeks.</summary>
        public const int MaxReminderMinutes = 40320;
        public const int MaxCompletions = 50;
        public const int MaxUpcomingReminders = 10;
        public const int ReminderHorizonDays = 60;
        public static readonly TimeOnly AllDayReminderTime = new TimeOnly(8, 0);
        public static readonly TimeSpan KeepDeleted = TimeSpan.FromDays(30);
        /// <summary>Finished tasks that do not repeat are removed after a year.</summary>
        public static readonly TimeSpan KeepDone = TimeSpan.FromDays(365);
        public static readonly TimeSpan ShowDone = TimeSpan.FromDays(30);
        public const int MaxDoneShown = 50;
        /// <summary>Vietnam has one time zone and no daylight saving time.</summary>
        public static readonly TimeSpan VietnamOffset = TimeSpan.FromHours(7);

        public static DateTimeOffset VietnamTime(DateTime utc) => new DateTimeOffset(DateTime.SpecifyKind(utc, DateTimeKind.Utc)).ToOffset(VietnamOffset);
        public static DateOnly Today(DateTime utc) => DateOnly.FromDateTime(VietnamTime(utc).DateTime);
        public static DateOnly? ParseDate(string? text) => DateOnly.TryParseExact((text ?? string.Empty).Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : null;
        public static TimeOnly? ParseTime(string? text) => TimeOnly.TryParseExact((text ?? string.Empty).Trim(), "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var time) ? time : null;
        public static string Text(DateOnly? date) => date?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? string.Empty;
        private static TaskRepeat? RepeatOf(HouseholdTask task) =>
            string.IsNullOrEmpty(task.Repeat) || ParseDate(task.RepeatStart) is not DateOnly start ? null : TaskRepeat.Parse(task.Repeat, start);

        public static string ETag(HouseholdTask task) => $"\"{task.Version}\"";

        /// <summary>Checks the input and writes it into the task. Returns an English message key when something is wrong.</summary>
        public static string Apply(HouseholdTask task, TaskInput? input, IEnumerable<int> memberIds)
        {
            var title = (input?.Title ?? string.Empty).Trim();
            var notes = (input?.Notes ?? string.Empty).Trim();
            if (input == null || title.Length == 0)
            {
                return "Enter what needs to be done";
            }
            if (title.Length > MaxTitle || notes.Length > MaxNotes)
            {
                return "The text is too long";
            }
            if (input.AssigneeId != HouseholdTask.Everyone && !memberIds.Contains(input.AssigneeId))
            {
                return "Choose a family member";
            }
            var due = ParseDate(input.DueDate);
            if (!string.IsNullOrWhiteSpace(input.DueDate) && (due == null || due.Value.Year < 2000 || due.Value.Year > 2100))
            {
                return "Check the date";
            }
            var time = ParseTime(input.DueTime);
            if (!string.IsNullOrWhiteSpace(input.DueTime) && (time == null || due == null))
            {
                return due == null ? "Choose a date first" : "Check the time";
            }
            var reminders = (input.ReminderMinutes ?? new List<int>()).Distinct().OrderBy(x => x).ToList();
            if (reminders.Count > MaxReminders || reminders.Any(x => x < 0 || x > MaxReminderMinutes))
            {
                return "Check the reminders";
            }
            if (reminders.Any() && due == null)
            {
                return "Choose a date first";
            }
            var repeatText = string.Empty;
            var repeatStart = string.Empty;
            if (!string.IsNullOrWhiteSpace(input.Repeat))
            {
                if (due == null)
                {
                    return "Choose a date first";
                }
                var repeat = TaskRepeat.Parse(input.Repeat, due.Value);
                if (repeat == null)
                {
                    return "This repeat rule is not supported";
                }
                repeatText = repeat.ToString();
                //the series keeps its start while the rule and date stay the same, so every second week stays the same weeks.
                repeatStart = repeatText == task.Repeat && Text(due) == task.DueDate && task.RepeatStart.Length > 0 ? task.RepeatStart : Text(due);
                if (!input.RepeatFromCompletion)
                {
                    //a date that is not in the series moves to the first one that is.
                    due = repeat.FirstFrom(due.Value, ParseDate(repeatStart)!.Value);
                }
                else if (repeat.Until.HasValue && due > repeat.Until)
                {
                    due = null;
                }
                if (due == null)
                {
                    return "The repeat ends before it starts";
                }
            }
            task.Title = title;
            task.Notes = notes;
            task.AssigneeId = input.AssigneeId;
            task.DueDate = Text(due);
            task.DueTime = time?.ToString("HH:mm", CultureInfo.InvariantCulture) ?? string.Empty;
            task.Important = input.Important;
            task.ReminderMinutes = reminders;
            task.Repeat = repeatText;
            task.RepeatStart = repeatStart;
            task.RepeatFromCompletion = repeatText.Length > 0 && input.RepeatFromCompletion;
            task.HideFromHomeAssistant = input.HideFromHomeAssistant;
            return string.Empty;
        }

        /// <summary>
        /// Finishes one occurrence. Pressing twice, or both spouses pressing, counts once: the second time the
        /// occurrence is already in the list of completions and nothing changes.
        /// </summary>
        public static TaskChange Complete(HouseholdTask task, string? occurrence, int userId, string userName, DateTime nowUtc)
        {
            var asked = (occurrence ?? string.Empty).Trim();
            var isCurrent = !task.Done && asked == task.DueDate;
            if (!isCurrent && task.Completions.Any(x => x.Occurrence == asked))
            {
                return TaskChange.Unchanged;
            }
            if (task.Done)
            {
                return TaskChange.Conflict;
            }
            var repeat = RepeatOf(task);
            var current = ParseDate(task.DueDate);
            var day = ParseDate(asked);
            if (!isCurrent)
            {
                //a reminder of a later occurrence can be answered while an earlier one is still open.
                var later = repeat != null && !task.RepeatFromCompletion && day > current && repeat.Matches(day!.Value, ParseDate(task.RepeatStart)!.Value);
                if (!later)
                {
                    return TaskChange.Conflict;
                }
            }
            task.Completions.Add(new TaskCompletion { Occurrence = asked, PreviousDueDate = task.DueDate, AtUtc = nowUtc, ById = userId, By = userName });
            if (task.Completions.Count > MaxCompletions)
            {
                task.Completions.RemoveRange(0, task.Completions.Count - MaxCompletions);
            }
            DateOnly? next = null;
            if (repeat != null && day.HasValue)
            {
                var today = Today(nowUtc);
                if (task.RepeatFromCompletion)
                {
                    next = repeat.AfterCompletion(today);
                }
                else
                {
                    //missed days do not pile up: the next one is after this occurrence and not in the past.
                    var from = day.Value.AddDays(1);
                    next = repeat.FirstFrom(from < today ? today : from, ParseDate(task.RepeatStart)!.Value);
                }
            }
            if (next.HasValue)
            {
                task.DueDate = Text(next);
            }
            else
            {
                task.Done = true;
            }
            return TaskChange.Done;
        }
        /// <summary>Undoes the newest completion. Undoing twice changes nothing.</summary>
        public static TaskChange Reopen(HouseholdTask task, string? occurrence)
        {
            var asked = (occurrence ?? string.Empty).Trim();
            var last = task.Completions.LastOrDefault();
            if (last == null || last.Occurrence != asked)
            {
                var open = !task.Done && task.DueDate == asked;
                return open ? TaskChange.Unchanged : TaskChange.Conflict;
            }
            task.Completions.RemoveAt(task.Completions.Count - 1);
            task.DueDate = last.PreviousDueDate;
            task.Done = false;
            return TaskChange.Done;
        }

        public static string Bucket(HouseholdTask task, DateTime nowUtc)
        {
            var now = VietnamTime(nowUtc);
            var today = DateOnly.FromDateTime(now.DateTime);
            if (ParseDate(task.DueDate) is not DateOnly due)
            {
                return "none";
            }
            if (due < today || (due == today && ParseTime(task.DueTime) is TimeOnly time && time < TimeOnly.FromDateTime(now.DateTime)))
            {
                return "overdue";
            }
            return due == today ? "today" : due <= today.AddDays(7) ? "week" : "later";
        }
        public static List<HouseholdTask> Order(IEnumerable<HouseholdTask> tasks) =>
            tasks.OrderBy(x => x.DueDate.Length == 0)
                .ThenBy(x => x.DueDate, StringComparer.Ordinal)
                .ThenBy(x => x.DueTime.Length == 0)
                .ThenBy(x => x.DueTime, StringComparer.Ordinal)
                .ThenByDescending(x => x.Important)
                .ThenBy(x => x.Id)
                .ToList();

        private static DateTimeOffset At(DateOnly date, TimeOnly time) => new DateTimeOffset(date.ToDateTime(time), VietnamOffset);

        /// <summary>
        /// Reminders after the given moment, soonest first, for the open occurrence and the next ones of the series.
        /// Phones schedule them ahead, so a daily task keeps reminding when the app is not opened for some days.
        /// </summary>
        public static List<(DateTimeOffset At, DateOnly Due)> Reminders(HouseholdTask task, DateTime afterUtc)
        {
            var result = new List<(DateTimeOffset At, DateOnly Due)>();
            if (task.Done || task.DeletedAtUtc != null || !task.ReminderMinutes.Any() || ParseDate(task.DueDate) is not DateOnly due)
            {
                return result;
            }
            var after = new DateTimeOffset(DateTime.SpecifyKind(afterUtc, DateTimeKind.Utc));
            var horizon = Today(afterUtc).AddDays(ReminderHorizonDays);
            var time = ParseTime(task.DueTime) ?? AllDayReminderTime;
            var repeat = task.RepeatFromCompletion ? null : RepeatOf(task);
            var start = ParseDate(task.RepeatStart) ?? due;
            for (DateOnly? date = due; date.HasValue; date = repeat?.FirstFrom(date.Value.AddDays(1), start))
            {
                if (date != due && (date > horizon || result.Count >= MaxUpcomingReminders))
                {
                    break;
                }
                result.AddRange(task.ReminderMinutes.Select(x => (At(date.Value, time).AddMinutes(-x), date.Value)).Where(x => x.Item1 > after));
            }
            return result.OrderBy(x => x.At).Take(MaxUpcomingReminders).ToList();
        }

        public static TaskDto ToDto(HouseholdTask task, IReadOnlyDictionary<int, string> names, DateTime nowUtc) => new()
        {
            Id = task.Id,
            Version = task.Version,
            Title = task.Title,
            Notes = task.Notes,
            AssigneeId = task.AssigneeId,
            Assignee = names.GetValueOrDefault(task.AssigneeId, string.Empty),
            DueDate = ParseDate(task.DueDate),
            DueTime = task.DueTime.Length > 0 ? task.DueTime : null,
            Important = task.Important,
            ReminderMinutes = task.ReminderMinutes,
            Repeat = task.Repeat.Length > 0 ? task.Repeat : null,
            RepeatText = RepeatOf(task)?.Describe(task.RepeatFromCompletion, ParseDate(task.RepeatStart)!.Value) ?? string.Empty,
            RepeatFromCompletion = task.RepeatFromCompletion,
            HideFromHomeAssistant = task.HideFromHomeAssistant,
            Done = task.Done,
            Bucket = Bucket(task, nowUtc),
            Reminders = Reminders(task, nowUtc).Select(x => new TaskReminderDto { AtUtc = x.At.UtcDateTime, DueDate = x.Due }).ToList(),
            CreatedBy = task.CreatedBy,
            UpdatedBy = task.UpdatedBy,
            UpdatedAtUtc = DateTime.SpecifyKind(task.UpdatedAtUtc, DateTimeKind.Utc)
        };
        /// <summary>What was finished, one line per occurrence, newest first.</summary>
        public static List<TaskDoneDto> Finished(IEnumerable<HouseholdTask> tasks, DateTime sinceUtc, int limit) =>
            tasks.SelectMany(task => task.Completions.Select((x, i) => new TaskDoneDto
            {
                TaskId = task.Id,
                Title = task.Title,
                Occurrence = ParseDate(x.Occurrence),
                CompletedAtUtc = DateTime.SpecifyKind(x.AtUtc, DateTimeKind.Utc),
                CompletedBy = x.By,
                CanReopen = i == task.Completions.Count - 1
            })).Where(x => x.CompletedAtUtc >= sinceUtc).OrderByDescending(x => x.CompletedAtUtc).Take(limit).ToList();

        public static string Uid(int taskId, string occurrence) => occurrence.Length > 0 ? $"{taskId}:{occurrence}" : taskId.ToString(CultureInfo.InvariantCulture);

        /// <summary>The list for Home Assistant. Reminders of the last hour are kept so that one is not lost between two reads.</summary>
        public static HaTasksDto ToHomeAssistant(IEnumerable<HouseholdTask> all, List<TaskMemberDto> members, DateTime nowUtc)
        {
            var tasks = all.Where(x => !x.HideFromHomeAssistant && x.DeletedAtUtc == null).ToList();
            var names = members.ToDictionary(x => x.Id, x => x.Name);
            var today = Today(nowUtc);
            HaTaskDto Item(HouseholdTask task, string occurrence, TaskCompletion? done) => new()
            {
                Uid = Uid(task.Id, occurrence),
                Id = task.Id,
                Occurrence = ParseDate(occurrence),
                Title = task.Title,
                Notes = task.Notes,
                AssigneeId = task.AssigneeId,
                Assignee = names.GetValueOrDefault(task.AssigneeId, string.Empty),
                DueDate = ParseDate(occurrence),
                DueAt = ParseDate(occurrence) is DateOnly date && ParseTime(task.DueTime) is TimeOnly time ? At(date, time) : null,
                Important = task.Important,
                Repeats = task.Repeat.Length > 0,
                Done = done != null,
                Bucket = done != null ? "done" : Bucket(task, nowUtc),
                CompletedAtUtc = done == null ? null : DateTime.SpecifyKind(done.AtUtc, DateTimeKind.Utc),
                CreatedById = task.CreatedById,
                CreatedBy = task.CreatedBy
            };
            var open = Order(tasks.Where(x => !x.Done));
            var items = open.Select(x => Item(x, x.DueDate, null)).ToList();
            //only the newest completion can be undone, so only that one is listed.
            items.AddRange(tasks.Where(x => x.Completions.Any() && Today(x.Completions[^1].AtUtc) == today)
                .OrderByDescending(x => x.Completions[^1].AtUtc).Select(x => Item(x, x.Completions[^1].Occurrence, x.Completions[^1])));
            var onHa = members.Where(x => x.ReminderChannel == TaskReminderChannel.HomeAssistant).Select(x => x.Id).ToList();
            var reminders = open.SelectMany(task =>
            {
                var who = onHa.Where(x => task.AssigneeId == HouseholdTask.Everyone || task.AssigneeId == x).ToList();
                return who.Count == 0 ? Enumerable.Empty<HaTaskReminderDto>() : Reminders(task, nowUtc.AddHours(-1)).Select(x => new HaTaskReminderDto
                {
                    Key = $"{Uid(task.Id, Text(x.Due))}@{x.At.ToUnixTimeSeconds()}",
                    At = x.At,
                    Uid = Uid(task.Id, Text(x.Due)),
                    Title = task.Title,
                    Text = DueText(x.Due, task.DueTime, DateOnly.FromDateTime(x.At.DateTime)),
                    MemberIds = who
                });
            }).OrderBy(x => x.At).Take(50).ToList();
            return new HaTasksDto
            {
                GeneratedAtUtc = nowUtc,
                Today = today,
                OpenCount = open.Count,
                TodayCount = items.Count(x => x.Bucket == "today"),
                OverdueCount = items.Count(x => x.Bucket == "overdue"),
                Members = members,
                Items = items,
                Reminders = reminders
            };
        }
        /// <summary>When it is due as seen on the day of the reminder, in Vietnamese: "17:00 hôm nay", "ngày mai", "25/12".</summary>
        public static string DueText(DateOnly due, string dueTime, DateOnly seenOn)
        {
            var day = (due.DayNumber - seenOn.DayNumber) switch
            {
                0 => "hôm nay",
                1 => "ngày mai",
                _ => due.ToString("dd/MM", CultureInfo.InvariantCulture)
            };
            return dueTime.Length > 0 ? $"{dueTime} {day}" : day;
        }
    }
}
