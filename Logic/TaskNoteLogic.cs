using CarCareTracker.Controllers;
using CarCareTracker.Models;
using CarCareTracker.Models.Api;
using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;

namespace CarCareTracker.Logic
{
    public interface ITaskNoteLogic
    {
        bool ModelConfigured { get; }
        /// <summary>Reads 1 to 3 photos of a handwritten note into draft tasks. Nothing is saved.</summary>
        Task<TaskNoteReadResult> Read(int userId, List<byte[]> images);
        /// <summary>Adds the confirmed tasks one by one; a bad one does not stop the others.</summary>
        TaskBatchResult AddBatch(int userId, string userName, TaskBatchRequest? request);
    }
    /// <summary>
    /// The AI only copies what is written on the note; every check (dates, names, lengths) is done here in code.
    /// The person always sees the list first, because handwriting is easy to misread.
    /// </summary>
    public class TaskNoteLogic : ITaskNoteLogic
    {
        public const int MaxImages = 3;
        public const int MaxItems = 30;
        public const int MaxBatch = 50;
        private readonly IAiLogic _aiLogic;
        private readonly ITaskLogic _taskLogic;
        private readonly TimeProvider _time;
        private readonly ILogger<TaskNoteLogic> _logger;
        public TaskNoteLogic(IAiLogic aiLogic, ITaskLogic taskLogic, TimeProvider time, ILogger<TaskNoteLogic> logger)
        {
            _aiLogic = aiLogic;
            _taskLogic = taskLogic;
            _time = time;
            _logger = logger;
        }
        public bool ModelConfigured => _aiLogic.ModelConfigured;

        public class ModelItem
        {
            public string title { get; set; } = string.Empty;
            public string notes { get; set; } = string.Empty;
            public string assignee { get; set; } = string.Empty;
            public string date { get; set; } = string.Empty;
            public string time { get; set; } = string.Empty;
            public bool important { get; set; }
            public bool unsure { get; set; }
        }
        public class ModelNote
        {
            public bool is_todo_note { get; set; }
            public List<ModelItem> items { get; set; } = new();
        }

        public static string BuildPrompt(DateOnly today, List<string> memberNames)
        {
            var culture = CultureInfo.GetCultureInfo("vi-VN");
            var prompt = new StringBuilder();
            prompt.AppendLine("Bạn đọc ảnh một ghi chép viết tay (giấy note, sổ, bảng trắng) về những việc cần làm của một gia đình và trả về JSON đúng schema. Không thêm chữ nào ngoài JSON.");
            prompt.AppendLine($"Hôm nay là {today.ToString("dddd", culture)}, ngày {today:yyyy-MM-dd}. Dùng ngày này để đổi \"mai\", \"tối nay\", \"thứ 6\", \"cuối tuần\", \"20/1\" ra ngày đầy đủ yyyy-MM-dd. \"Thứ X\" là ngày thứ X sắp tới (không phải ngày đã qua). Ngày không có năm thì lấy lần sắp tới.");
            prompt.AppendLine("is_todo_note = true nếu ảnh có danh sách việc cần làm; false nếu ảnh không phải ghi chép việc cần làm hoặc không đọc được (khi đó items rỗng).");
            prompt.AppendLine("Mỗi việc là một phần tử của items, theo thứ tự trên giấy. Một dòng là một việc; dòng gạch đầu dòng, số thứ tự, ô vuông hay dấu tích đầu dòng chỉ là định dạng. Bỏ qua các dòng đã bị gạch bỏ hoặc đã tích xong.");
            prompt.AppendLine("title = tên việc ngắn gọn, chép theo chữ viết, sửa lỗi chính tả hiển nhiên, không thêm ý. notes = chi tiết đi kèm việc đó trên giấy (số lượng, địa chỉ, ghi chú phụ), chuỗi rỗng nếu không có.");
            prompt.AppendLine("date = ngày hạn (yyyy-MM-dd) chỉ khi giấy có ghi ngày hoặc thứ; time = giờ (HH:mm, 24 giờ) chỉ khi giấy có ghi giờ. Không có thì để chuỗi rỗng. Không được tự đoán ngày giờ.");
            var names = memberNames.Where(x => !string.IsNullOrWhiteSpace(x)).ToList();
            prompt.AppendLine(names.Any()
                ? $"assignee = tên người được giao việc đúng như viết trên giấy (thành viên gia đình: {string.Join(", ", names)}; cũng có thể là tên gọi thân mật hoặc viết tắt). \"cả hai\" hoặc không ghi tên thì để chuỗi rỗng."
                : "assignee = tên người được giao việc đúng như viết trên giấy; không ghi tên thì để chuỗi rỗng.");
            prompt.AppendLine("important = true nếu việc được đánh dấu quan trọng (dấu !, gạch chân, khoanh, sao, chữ \"gấp\").");
            prompt.AppendLine("unsure = true nếu chữ của dòng đó mờ, khó đọc hoặc bạn không chắc đọc đúng.");
            return prompt.ToString();
        }
        public static JsonObject BuildSchema()
        {
            JsonObject Text() => new JsonObject { ["type"] = "string" };
            JsonObject Flag() => new JsonObject { ["type"] = "boolean" };
            var item = new JsonObject
            {
                ["type"] = "object",
                ["properties"] = new JsonObject
                {
                    ["title"] = Text(), ["notes"] = Text(), ["assignee"] = Text(), ["date"] = Text(), ["time"] = Text(),
                    ["important"] = Flag(), ["unsure"] = Flag()
                },
                ["required"] = new JsonArray("title", "notes", "assignee", "date", "time", "important", "unsure"),
                ["additionalProperties"] = false
            };
            return new JsonObject
            {
                ["type"] = "object",
                ["properties"] = new JsonObject
                {
                    ["is_todo_note"] = Flag(),
                    ["items"] = new JsonObject { ["type"] = "array", ["items"] = item }
                },
                ["required"] = new JsonArray("is_todo_note", "items"),
                ["additionalProperties"] = false
            };
        }

        private static string Plain(string text)
        {
            var normalized = (text ?? string.Empty).Normalize(NormalizationForm.FormD);
            var builder = new StringBuilder();
            foreach (var c in normalized)
            {
                if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                {
                    builder.Append(c == 'đ' || c == 'Đ' ? 'd' : char.ToLowerInvariant(c));
                }
            }
            return string.Join(' ', builder.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries));
        }
        /// <summary>The member whose name is the written name (ignoring case and accents, or one inside the other); null when nobody.</summary>
        public static int? MatchMember(string written, List<TaskMemberDto> members)
        {
            var name = Plain(written);
            if (name.Length < 2)
            {
                return null;
            }
            var hits = members.Where(x =>
            {
                var member = Plain(x.Name);
                return member.Length >= 2 && (member == name || member.Contains(name) || name.Contains(member));
            }).ToList();
            return hits.Count == 1 ? hits[0].Id : null;
        }
        private static bool IsBoth(string written)
        {
            var text = Plain(written);
            return text is "ca hai" or "2 dua" or "hai dua" or "ca nha" or "ca hai dua" or "both" or "all";
        }

        /// <summary>Turns what the model copied into checked drafts; anything that cannot be trusted is cleared with a warning.</summary>
        public static List<TaskDraftDto> Normalize(ModelNote? note, List<TaskMemberDto> members, DateOnly today, IEnumerable<string> openTitles)
        {
            var drafts = new List<TaskDraftDto>();
            var open = openTitles.Select(Plain).ToHashSet();
            var seen = new HashSet<string>();
            foreach (var item in (note?.items ?? new List<ModelItem>()).Take(MaxItems))
            {
                var title = string.Join(' ', (item.title ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
                if (title.Length == 0 || !seen.Add(Plain(title)))
                {
                    continue;
                }
                var draft = new TaskDraftDto { Unsure = item.unsure, Important = item.important };
                if (title.Length > TaskRules.MaxTitle)
                {
                    title = title[..TaskRules.MaxTitle];
                    draft.Warnings.Add("The title was cut short");
                }
                draft.Title = title;
                var notes = (item.notes ?? string.Empty).Trim();
                draft.Notes = notes.Length > TaskRules.MaxNotes ? notes[..TaskRules.MaxNotes] : notes;
                draft.Duplicate = open.Contains(Plain(title));
                var written = (item.assignee ?? string.Empty).Trim();
                if (written.Length > 0 && !IsBoth(written))
                {
                    var id = MatchMember(written, members);
                    if (id.HasValue)
                    {
                        draft.AssigneeId = id.Value;
                    }
                    else
                    {
                        draft.Warnings.Add($"The name \"{written}\" matches nobody, so the task is for both of you");
                    }
                }
                var date = TaskRules.ParseDate(item.date);
                if (!string.IsNullOrWhiteSpace(item.date) && (date == null || date.Value.Year < today.Year - 1 || date.Value.Year > today.Year + 5))
                {
                    date = null;
                    draft.Warnings.Add("The date was not clear, so it was left empty");
                }
                if (date.HasValue)
                {
                    draft.DueDate = date.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                    if (date.Value < today)
                    {
                        draft.Warnings.Add("The date is in the past");
                    }
                }
                var time = TaskRules.ParseTime(item.time);
                if (time.HasValue && date.HasValue)
                {
                    draft.DueTime = time.Value.ToString("HH:mm", CultureInfo.InvariantCulture);
                }
                else if (!string.IsNullOrWhiteSpace(item.time))
                {
                    draft.Warnings.Add(date.HasValue ? "The time was not clear, so it was left empty" : "A time without a date was left empty");
                }
                if (draft.Duplicate)
                {
                    draft.Warnings.Add("A task with this title is already open");
                }
                drafts.Add(draft);
            }
            return drafts;
        }

        public async Task<TaskNoteReadResult> Read(int userId, List<byte[]> images)
        {
            if (!ModelConfigured)
            {
                return new TaskNoteReadResult { Message = "Reading images needs the home AI, which is not turned on" };
            }
            if (images == null || images.Count == 0)
            {
                return new TaskNoteReadResult { Message = "Take a photo of the note first" };
            }
            var list = _taskLogic.GetList(userId);
            var prompt = BuildPrompt(list.Today, list.Members.Select(x => x.Name).ToList());
            var schema = BuildSchema();
            var merged = new ModelNote();
            var answered = false;
            foreach (var image in images.Take(MaxImages))
            {
                var note = await _aiLogic.AskVision<ModelNote>(prompt, "Đọc ghi chép việc cần làm trong ảnh này.", schema, Convert.ToBase64String(image));
                if (note == null)
                {
                    continue;
                }
                answered = true;
                if (note.is_todo_note)
                {
                    merged.is_todo_note = true;
                    merged.items.AddRange(note.items ?? new List<ModelItem>());
                }
            }
            if (!answered)
            {
                return new TaskNoteReadResult { Message = "The home AI did not answer. Please try again later" };
            }
            var drafts = Normalize(merged, list.Members, list.Today, list.Open.Select(x => x.Title));
            _logger.LogInformation("Read a handwritten note: {Count} tasks found", drafts.Count);
            if (!drafts.Any())
            {
                return new TaskNoteReadResult { Message = "No tasks found. Try a closer, sharper photo of the note" };
            }
            return new TaskNoteReadResult { Success = true, Items = drafts, Today = list.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) };
        }

        public TaskBatchResult AddBatch(int userId, string userName, TaskBatchRequest? request)
        {
            var result = new TaskBatchResult();
            var tasks = (request?.Tasks ?? new List<TaskInput>()).Take(MaxBatch).ToList();
            var key = FinanceApiRules.IsWellFormedIdempotencyKey(request?.Key) ? request!.Key : null;
            for (var i = 0; i < tasks.Count; i++)
            {
                //one key per line, so that saving the same reading twice adds each task once.
                var added = _taskLogic.Add(userId, userName, tasks[i], key == null ? null : $"{key}-{i}");
                if (added.Success)
                {
                    result.Added++;
                }
                else
                {
                    result.Failed.Add(new TaskBatchFailure { Index = i, Title = tasks[i]?.Title ?? string.Empty, Message = added.Message });
                }
            }
            return result;
        }
    }
}
