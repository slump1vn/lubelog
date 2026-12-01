using CarCareTracker.Models;
using System.Globalization;
using System.Text.RegularExpressions;

namespace CarCareTracker.Logic
{
    /// <summary>
    /// Weight, height and waist history of the household members: validation, the current values used by the
    /// food label advice, and a summary per member (BMI, healthy weight range, 30-day change, waist risk, notes).
    /// Deterministic and sourced, like FoodHealthRules; never sent to the AI.
    /// </summary>
    public static class HealthRules
    {
        public const int MaxMeasurements = 2000;
        private static readonly CultureInfo Vietnamese = new CultureInfo("vi-VN");
        private static readonly Regex IdPattern = new Regex("^[a-z0-9]{1,16}$");
        private static string Number(decimal value) => value.ToString(value == Math.Round(value) ? "0" : "0.#", Vietnamese);

        public static string NewId() => Guid.NewGuid().ToString("N").Substring(0, 10);

        /// <summary>
        /// Keeps each member's id so the history stays attached: a valid id sent back is kept, a member without one
        /// takes the id of an existing member with the same name, otherwise gets a new id.
        /// </summary>
        public static void AssignIds(List<FoodMember> members, IEnumerable<FoodMember> existing)
        {
            var used = new HashSet<string>();
            var known = existing.Where(x => !string.IsNullOrEmpty(x.Id)).ToList();
            foreach (var member in members)
            {
                var id = (member.Id ?? string.Empty).Trim().ToLowerInvariant();
                if (!IdPattern.IsMatch(id) || used.Contains(id))
                {
                    id = known.FirstOrDefault(x => string.Equals(x.Name, member.Name, StringComparison.OrdinalIgnoreCase) && !used.Contains(x.Id))?.Id ?? NewId();
                }
                member.Id = id;
                used.Add(id);
            }
        }

        public static bool TryParseDate(string? text, out DateOnly date) => DateOnly.TryParseExact((text ?? string.Empty).Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out date);

        /// <summary>Validates a measurement; null and an English message key when it is out of range.</summary>
        public static (HealthMeasurement? Measurement, string Error) Clean(HealthMeasurementInput? input, IEnumerable<FoodMember> members, DateOnly today)
        {
            if (input == null || !members.Any(x => x.Id == input.MemberId))
            {
                return (null, "Choose a family member");
            }
            var date = today;
            if (!string.IsNullOrWhiteSpace(input.Date) && !TryParseDate(input.Date, out date))
            {
                return (null, "Check the date");
            }
            if (date > today || date < today.AddYears(-100))
            {
                return (null, "The date cannot be in the future");
            }
            bool Out(decimal? value, decimal min, decimal max) => value.HasValue && (value.Value < min || value.Value > max);
            if (!input.WeightKg.HasValue && !input.HeightCm.HasValue && !input.WaistCm.HasValue)
            {
                return (null, "Enter the weight, height or waist");
            }
            if (Out(input.WeightKg, 25, 300) || Out(input.HeightCm, 100, 230) || Out(input.WaistCm, 40, 200))
            {
                return (null, "Check the numbers: weight 25-300 kg, height 100-230 cm, waist 40-200 cm");
            }
            decimal? Round(decimal? value) => value.HasValue ? Math.Round(value.Value, 1) : null;
            return (new HealthMeasurement
            {
                MemberId = input.MemberId,
                Date = date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                WeightKg = Round(input.WeightKg),
                HeightCm = Round(input.HeightCm),
                WaistCm = Round(input.WaistCm)
            }, string.Empty);
        }

        private static IEnumerable<HealthMeasurement> Newest(IEnumerable<HealthMeasurement> measurements, string memberId) =>
            measurements.Where(x => x.MemberId == memberId).OrderByDescending(x => x.Date, StringComparer.Ordinal).ThenByDescending(x => x.Id);

        /// <summary>The member with the latest measured weight, height and waist in place of the profile values.</summary>
        public static FoodMember Current(FoodMember member, IEnumerable<HealthMeasurement> measurements)
        {
            var mine = Newest(measurements, member.Id).ToList();
            return new FoodMember
            {
                Id = member.Id,
                Name = member.Name,
                Sex = member.Sex,
                BirthYear = member.BirthYear,
                Activity = member.Activity,
                WeightKg = mine.FirstOrDefault(x => x.WeightKg.HasValue)?.WeightKg ?? member.WeightKg,
                HeightCm = mine.FirstOrDefault(x => x.HeightCm.HasValue)?.HeightCm ?? member.HeightCm,
                WaistCm = mine.FirstOrDefault(x => x.WaistCm.HasValue)?.WaistCm ?? member.WaistCm
            };
        }

        public static HealthMemberSummary Summarize(FoodMember profile, IEnumerable<HealthMeasurement> measurements, DateOnly today)
        {
            var member = Current(profile, measurements);
            var mine = Newest(measurements, member.Id).ToList();
            var summary = new HealthMemberSummary { Member = member, LastMeasuredDate = mine.FirstOrDefault()?.Date ?? string.Empty };
            var weights = mine.Where(x => x.WeightKg.HasValue).ToList();
            //one point per day (the last entry of the day), oldest first, for the past year.
            var from = today.AddDays(-365).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            summary.Points = weights.Where(x => string.CompareOrdinal(x.Date, from) >= 0).GroupBy(x => x.Date).Select(x => x.First())
                .OrderBy(x => x.Date, StringComparer.Ordinal).Select(x => new HealthPoint { Date = x.Date, WeightKg = x.WeightKg!.Value }).ToList();
            if (member.HeightCm > 0 && member.WeightKg > 0)
            {
                var bmi = FoodHealthRules.Bmi(member);
                summary.Bmi = bmi;
                summary.BmiClass = FoodHealthRules.BmiClass(bmi);
                var metres2 = member.HeightCm / 100m * (member.HeightCm / 100m);
                summary.HealthyWeightMinKg = Math.Ceiling(FoodReference.BmiUnderweightBelow * metres2 * 10m) / 10m;
                summary.HealthyWeightMaxKg = Math.Floor(FoodReference.BmiHealthyMax * metres2 * 10m) / 10m;
                var age = member.BirthYear.HasValue ? Math.Clamp(today.Year - member.BirthYear.Value, 18, 110) : FoodReference.AssumedAge;
                summary.EnergyNeedKcal = FoodHealthRules.EnergyNeed(member, age);
                if (summary.BmiClass != "normal")
                {
                    var word = summary.BmiClass switch { "underweight" => "thiếu cân", "overweight" => "thừa cân", _ => "béo phì" };
                    var wordEn = summary.BmiClass switch { "underweight" => "underweight", "overweight" => "overweight", _ => "obese" };
                    summary.Notes.Add(FoodReference.PersonalNote(summary.BmiClass == "obese" ? FoodNoteLevel.Caution : FoodNoteLevel.Info,
                        $"BMI {Number(bmi)}: {word} theo ngưỡng cho người châu Á. Cân nặng khỏe mạnh với chiều cao {Number(member.HeightCm)} cm là {Number(summary.HealthyWeightMinKg.Value)}–{Number(summary.HealthyWeightMaxKg.Value)} kg.",
                        $"BMI {Number(bmi)}: {wordEn} by the cut-offs for Asian adults. A healthy weight at {Number(member.HeightCm)} cm is {Number(summary.HealthyWeightMinKg.Value)}-{Number(summary.HealthyWeightMaxKg.Value)} kg.",
                        FoodReference.Sources.WhoAsianBmi));
                }
            }
            var latest = weights.FirstOrDefault();
            if (latest != null && TryParseDate(latest.Date, out var latestDate))
            {
                var before = latestDate.AddDays(-30).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                var earlier = weights.FirstOrDefault(x => string.CompareOrdinal(x.Date, before) <= 0);
                if (earlier != null)
                {
                    summary.Change30DaysKg = Math.Round(latest.WeightKg!.Value - earlier.WeightKg!.Value, 1);
                }
                var window = latestDate.AddDays(-FoodReference.WeightLossDays).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                var highest = weights.Where(x => string.CompareOrdinal(x.Date, window) >= 0).Max(x => x.WeightKg!.Value);
                var loss = highest > 0 ? Math.Round((highest - latest.WeightKg!.Value) * 100m / highest, 1) : 0;
                if (loss >= FoodReference.WeightLossPercent)
                {
                    summary.Notes.Add(FoodReference.PersonalNote(FoodNoteLevel.Caution,
                        $"Cân nặng giảm {Number(loss)}% trong khoảng 6 tháng (từ {Number(highest)} xuống {Number(latest.WeightKg!.Value)} kg). Nếu không chủ ý giảm cân, nên đi khám bác sĩ.",
                        $"Weight fell {Number(loss)}% within about 6 months ({Number(highest)} to {Number(latest.WeightKg!.Value)} kg). If this was not intended, see a doctor.",
                        FoodReference.Sources.NhsWeightLoss));
                }
                var days = today.DayNumber - latestDate.DayNumber;
                if (days > FoodReference.WeighInReminderDays)
                {
                    summary.Notes.Add(FoodReference.PersonalNote(FoodNoteLevel.Info,
                        $"Lần cân gần nhất cách đây {days} ngày. Nên cân mỗi tuần một lần, cùng giờ buổi sáng, trước khi ăn.",
                        $"The last weigh-in was {days} days ago. Weigh once a week, at the same time in the morning, before eating.",
                        FoodReference.Sources.NhsWeighIn));
                }
            }
            if (member.WaistCm.HasValue)
            {
                var limit = member.Sex == FoodSex.Male ? FoodReference.WaistHighMale : FoodReference.WaistHighFemale;
                if (member.WaistCm.Value >= limit)
                {
                    summary.WaistHighRisk = true;
                    summary.Notes.Add(FoodReference.PersonalNote(FoodNoteLevel.Caution,
                        $"Vòng eo {Number(member.WaistCm.Value)} cm, từ {Number(limit)} cm trở lên ({(member.Sex == FoodSex.Male ? "nam" : "nữ")}, ngưỡng IDF cho người châu Á): mỡ bụng làm tăng nguy cơ tiểu đường type 2 và bệnh tim mạch.",
                        $"Waist {Number(member.WaistCm.Value)} cm, at or above {Number(limit)} cm ({(member.Sex == FoodSex.Male ? "men" : "women")}, IDF cut-off for Asians): belly fat raises the risk of type 2 diabetes and heart disease.",
                        FoodReference.Sources.IdfWaist));
                }
            }
            return summary;
        }
    }
}
