using System.Globalization;

namespace CarCareTracker.Logic
{
    public enum TaskFrequency { Daily, Weekly, Monthly, Yearly }

    /// <summary>
    /// The part of the RFC 5545 recurrence rule (section 3.3.10) a household needs: FREQ, INTERVAL, BYDAY (weekly),
    /// BYMONTHDAY (monthly) and UNTIL. RFC 5545 skips dates that do not exist, so "the 31st" is written as the last
    /// day of the month (BYMONTHDAY=-1) and "the 30th" as the last of days 28 to 30, and no month is missed.
    /// </summary>
    public class TaskRepeat
    {
        private static readonly string[] DayCodes = { "SU", "MO", "TU", "WE", "TH", "FR", "SA" };
        private static readonly string[] DayNames = { "CN", "T2", "T3", "T4", "T5", "T6", "T7" };
        private static readonly DayOfWeek[] WeekOrder = { DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday, DayOfWeek.Saturday, DayOfWeek.Sunday };

        public TaskFrequency Frequency { get; private set; }
        public int Interval { get; private set; } = 1;
        public List<DayOfWeek> Days { get; private set; } = new();
        /// <summary>1 to 31 for a monthly rule; 31 is the last day of the month.</summary>
        public int MonthDay { get; private set; }
        /// <summary>A yearly rule for February 29: the last day of February.</summary>
        private bool leapDay;
        public DateOnly? Until { get; private set; }

        private static int MaxInterval(TaskFrequency frequency) => frequency switch
        {
            TaskFrequency.Daily => 365,
            TaskFrequency.Weekly => 52,
            TaskFrequency.Monthly => 60,
            _ => 10
        };

        /// <summary>Reads a rule. Days left out are taken from the start date. Null when it is not supported.</summary>
        public static TaskRepeat? Parse(string? rule, DateOnly start)
        {
            var text = (rule ?? string.Empty).Trim().ToUpperInvariant();
            if (text.StartsWith("RRULE:", StringComparison.Ordinal))
            {
                text = text["RRULE:".Length..];
            }
            var parts = new Dictionary<string, string>();
            foreach (var part in text.Split(';', StringSplitOptions.RemoveEmptyEntries))
            {
                var pair = part.Split('=', 2);
                if (pair.Length != 2 || pair[1].Length == 0 || !parts.TryAdd(pair[0], pair[1]))
                {
                    return null;
                }
            }
            if (!parts.Remove("FREQ", out var freq))
            {
                return null;
            }
            var result = new TaskRepeat();
            switch (freq)
            {
                case "DAILY": result.Frequency = TaskFrequency.Daily; break;
                case "WEEKLY": result.Frequency = TaskFrequency.Weekly; break;
                case "MONTHLY": result.Frequency = TaskFrequency.Monthly; break;
                case "YEARLY": result.Frequency = TaskFrequency.Yearly; break;
                default: return null;
            }
            if (parts.Remove("INTERVAL", out var interval))
            {
                if (!int.TryParse(interval, NumberStyles.None, CultureInfo.InvariantCulture, out int value) || value < 1 || value > MaxInterval(result.Frequency))
                {
                    return null;
                }
                result.Interval = value;
            }
            if (parts.Remove("UNTIL", out var until))
            {
                if (until.Length < 8 || !DateOnly.TryParseExact(until[..8], "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var last))
                {
                    return null;
                }
                result.Until = last;
            }
            //weeks start on Monday, the default of the standard.
            if (parts.Remove("WKST", out var weekStart) && weekStart != "MO")
            {
                return null;
            }
            if (result.Frequency == TaskFrequency.Weekly)
            {
                if (parts.Remove("BYDAY", out var days))
                {
                    foreach (var day in days.Split(','))
                    {
                        var index = Array.IndexOf(DayCodes, day);
                        if (index < 0)
                        {
                            return null;
                        }
                        result.Days.Add((DayOfWeek)index);
                    }
                }
                else
                {
                    result.Days.Add(start.DayOfWeek);
                }
                result.Days = WeekOrder.Where(result.Days.Contains).ToList();
            }
            else if (result.Frequency == TaskFrequency.Monthly)
            {
                result.MonthDay = start.Day;
                if (parts.Remove("BYMONTHDAY", out var monthDays))
                {
                    var values = new List<int>();
                    foreach (var item in monthDays.Split(','))
                    {
                        if (!int.TryParse(item, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int day))
                        {
                            return null;
                        }
                        values.Add(day);
                    }
                    var lastOf = parts.Remove("BYSETPOS", out var position);
                    if (values.Count == 1 && !lastOf && (values[0] == -1 || values[0] is >= 1 and <= 31))
                    {
                        result.MonthDay = values[0] == -1 ? 31 : values[0];
                    }
                    else if (lastOf && position == "-1" && values[0] == 28 && values.Count is 2 or 3 && values.Select((x, i) => x == 28 + i).All(x => x))
                    {
                        result.MonthDay = values[^1];
                    }
                    else
                    {
                        return null;
                    }
                }
            }
            else if (result.Frequency == TaskFrequency.Yearly)
            {
                result.leapDay = start.Month == 2 && start.Day == 29;
                if (parts.Remove("BYMONTH", out var month) | parts.Remove("BYMONTHDAY", out var monthDay))
                {
                    if (month != "2" || monthDay != "-1")
                    {
                        return null;
                    }
                    result.leapDay = true;
                }
            }
            return parts.Count == 0 ? result : null;
        }

        public override string ToString()
        {
            var parts = new List<string> { "FREQ=" + Frequency.ToString().ToUpperInvariant() };
            if (Interval > 1)
            {
                parts.Add($"INTERVAL={Interval}");
            }
            if (Frequency == TaskFrequency.Weekly)
            {
                parts.Add("BYDAY=" + string.Join(',', Days.Select(x => DayCodes[(int)x])));
            }
            if (Frequency == TaskFrequency.Monthly)
            {
                parts.Add(MonthDay switch
                {
                    31 => "BYMONTHDAY=-1",
                    30 => "BYMONTHDAY=28,29,30;BYSETPOS=-1",
                    29 => "BYMONTHDAY=28,29;BYSETPOS=-1",
                    _ => $"BYMONTHDAY={MonthDay}"
                });
            }
            if (leapDay)
            {
                parts.Add("BYMONTH=2;BYMONTHDAY=-1");
            }
            if (Until.HasValue)
            {
                parts.Add("UNTIL=" + Until.Value.ToString("yyyyMMdd", CultureInfo.InvariantCulture));
            }
            return string.Join(';', parts);
        }

        private static int LastDay(DateOnly date) => DateTime.DaysInMonth(date.Year, date.Month);
        private static int Monday(DateOnly date) => date.DayNumber - ((int)date.DayOfWeek + 6) % 7;

        /// <summary>True when the date is one of the series that starts at the given date.</summary>
        public bool Matches(DateOnly date, DateOnly start)
        {
            if (date < start || (Until.HasValue && date > Until.Value))
            {
                return false;
            }
            switch (Frequency)
            {
                case TaskFrequency.Daily:
                    return (date.DayNumber - start.DayNumber) % Interval == 0;
                case TaskFrequency.Weekly:
                    return Days.Contains(date.DayOfWeek) && (Monday(date) - Monday(start)) / 7 % Interval == 0;
                case TaskFrequency.Monthly:
                    return date.Day == Math.Min(MonthDay, LastDay(date)) && ((date.Year - start.Year) * 12 + date.Month - start.Month) % Interval == 0;
                default:
                    return (date.Year - start.Year) % Interval == 0
                        && (leapDay ? date.Month == 2 && date.Day == LastDay(date) : date.Month == start.Month && date.Day == start.Day);
            }
        }
        /// <summary>The first date of the series on or after the given one; null when the series has ended.</summary>
        public DateOnly? FirstFrom(DateOnly from, DateOnly start)
        {
            var date = from < start ? start : from;
            var limit = Until ?? date.AddYears(11);
            for (; date <= limit; date = date.AddDays(1))
            {
                if (Matches(date, start))
                {
                    return date;
                }
            }
            return null;
        }
        /// <summary>One interval after the day it was done; null when that is past the end.</summary>
        public DateOnly? AfterCompletion(DateOnly done)
        {
            var next = Frequency switch
            {
                TaskFrequency.Daily => done.AddDays(Interval),
                TaskFrequency.Weekly => done.AddDays(7 * Interval),
                TaskFrequency.Monthly => done.AddMonths(Interval),
                _ => done.AddYears(Interval)
            };
            return Until.HasValue && next > Until.Value ? null : next;
        }

        /// <summary>The rule in Vietnamese, e.g. "Mỗi 2 tuần: T2, T5".</summary>
        public string Describe(bool fromCompletion, DateOnly start)
        {
            var unit = Frequency switch { TaskFrequency.Daily => "ngày", TaskFrequency.Weekly => "tuần", TaskFrequency.Monthly => "tháng", _ => "năm" };
            var text = Interval == 1 ? $"Hằng {unit}" : $"Mỗi {Interval} {unit}";
            if (fromCompletion)
            {
                text = $"{Interval} {unit} sau lần làm gần nhất";
            }
            else if (Frequency == TaskFrequency.Weekly)
            {
                text += ": " + string.Join(", ", Days.Select(x => DayNames[(int)x]));
            }
            else if (Frequency == TaskFrequency.Monthly)
            {
                text += MonthDay == 31 ? ", ngày cuối tháng" : $", ngày {MonthDay}";
            }
            else if (Frequency == TaskFrequency.Yearly)
            {
                text += leapDay ? ", ngày cuối tháng 2" : $", ngày {start.Day}/{start.Month}";
            }
            return Until.HasValue ? $"{text}, đến {Until.Value.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)}" : text;
        }
    }
}
