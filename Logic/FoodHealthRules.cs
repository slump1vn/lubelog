using CarCareTracker.Models;
using System.Globalization;
using System.Text.RegularExpressions;

namespace CarCareTracker.Logic
{
    /// <summary>
    /// Personal advice on a checked label for each household member: BMI by the WHO cut-offs for Asian adults,
    /// daily energy need (Mifflin-St Jeor x FAO/WHO/UNU activity level), and what one portion means against that
    /// person's own WHO limits. Deterministic, computed when shown, never stored with a scan, never sent to the AI.
    /// </summary>
    public static class FoodHealthRules
    {
        public const int MaxMembers = 6;
        private static readonly CultureInfo Vietnamese = new CultureInfo("vi-VN");

        /// <summary>Validates and tidies the members a user entered; null when any entry is out of range.</summary>
        public static List<FoodMember>? CleanMembers(IEnumerable<FoodMember>? members, int currentYear)
        {
            var cleaned = new List<FoodMember>();
            foreach (var member in (members ?? Enumerable.Empty<FoodMember>()).Take(MaxMembers + 1))
            {
                var name = Regex.Replace(member.Name ?? string.Empty, @"\s+", " ").Trim();
                if (name.Length > 40)
                {
                    name = name.Substring(0, 40);
                }
                bool emptyRow = name.Length == 0 && member.HeightCm == 0 && member.WeightKg == 0;
                if (emptyRow)
                {
                    continue;
                }
                if (name.Length == 0 || member.HeightCm < 100 || member.HeightCm > 230 || member.WeightKg < 25 || member.WeightKg > 300
                    || !Enum.IsDefined(member.Sex) || !Enum.IsDefined(member.Activity)
                    || (member.BirthYear.HasValue && (member.BirthYear.Value < currentYear - 110 || member.BirthYear.Value > currentYear - 18)))
                {
                    return null;
                }
                cleaned.Add(new FoodMember
                {
                    Id = (member.Id ?? string.Empty).Trim(),
                    Name = name,
                    Sex = member.Sex,
                    BirthYear = member.BirthYear,
                    HeightCm = Math.Round(member.HeightCm, 1),
                    WeightKg = Math.Round(member.WeightKg, 1),
                    Activity = member.Activity
                });
            }
            return cleaned.Count > MaxMembers ? null : cleaned;
        }

        public static decimal Bmi(FoodMember member)
        {
            var metres = member.HeightCm / 100m;
            return metres <= 0 ? 0 : Math.Round(member.WeightKg / (metres * metres), 1);
        }
        public static string BmiClass(decimal bmi) => bmi < FoodReference.BmiUnderweightBelow ? "underweight"
            : bmi < FoodReference.BmiOverweightFrom ? "normal"
            : bmi < FoodReference.BmiObeseFrom ? "overweight" : "obese";

        /// <summary>Energy to keep the current weight: Mifflin-St Jeor resting energy x the activity factor, rounded to 10 kcal.</summary>
        public static decimal EnergyNeed(FoodMember member, int age)
        {
            var resting = 10m * member.WeightKg + 6.25m * member.HeightCm - 5m * age + (member.Sex == FoodSex.Male ? 5m : -161m);
            return Math.Round(resting * FoodReference.ActivityFactor[member.Activity] / 10m, 0) * 10m;
        }

        private static string Number(decimal value) => value.ToString(value == Math.Round(value) ? "0" : "0.#", Vietnamese);
        private static string NutrientVi(string key) => key switch
        {
            "fat" => "chất béo",
            "saturates" => "chất béo bão hòa",
            "sugars" => "đường",
            "salt" => "muối",
            _ => "năng lượng"
        };
        private static string NutrientEn(string key) => key switch
        {
            "fat" => "fat",
            "saturates" => "saturated fat",
            "sugars" => "sugars",
            "salt" => "salt",
            _ => "energy"
        };

        public static List<FoodMemberAdvice> Advise(FoodLabelReading input, FoodLabelAnalysis analysis, IEnumerable<FoodMember>? members, int currentYear)
        {
            var result = new List<FoodMemberAdvice>();
            var reading = FoodLabelRules.Clean(input);
            bool hasServing = reading.ServingSize.HasValue && reading.ServingSize.Value > 0;
            decimal? Portion(decimal? per100) => !per100.HasValue ? null : hasServing ? Math.Round(per100.Value * reading.ServingSize!.Value / 100m, 2) : per100;
            //per-serving tables without a serving size cannot be put on a per-100 basis, so their numbers are used as printed.
            bool servingTableOnly = reading.Basis == NutrientBasis.PerServing && !hasServing;
            decimal? Amount(string nutrient)
            {
                if (servingTableOnly)
                {
                    return nutrient switch
                    {
                        "energy" => reading.EnergyKcal,
                        "fat" => reading.Fat,
                        "saturates" => reading.SaturatedFat,
                        "sugars" => reading.Sugars,
                        "salt" => FoodLabelRules.SaltOf(reading),
                        _ => null
                    };
                }
                return nutrient == "energy" ? Portion(analysis.EnergyKcalPer100) : Portion(analysis.Ratings.FirstOrDefault(x => x.Nutrient == nutrient)?.Per100);
            }
            var unit = reading.Kind == FoodKind.Drink ? "ml" : "g";
            foreach (var member in members ?? Enumerable.Empty<FoodMember>())
            {
                if (member.HeightCm <= 0 || member.WeightKg <= 0)
                {
                    continue;
                }
                var ageAssumed = !member.BirthYear.HasValue;
                var age = ageAssumed ? FoodReference.AssumedAge : Math.Clamp(currentYear - member.BirthYear!.Value, 18, 110);
                var bmi = Bmi(member);
                var advice = new FoodMemberAdvice
                {
                    Name = member.Name,
                    Bmi = bmi,
                    BmiClass = BmiClass(bmi),
                    EnergyNeedKcal = EnergyNeed(member, age),
                    AgeAssumed = ageAssumed,
                    PortionSize = hasServing ? reading.ServingSize!.Value : 100m,
                    PortionIs100 = !hasServing && !servingTableOnly
                };
                var limits = new Dictionary<string, decimal>
                {
                    ["energy"] = advice.EnergyNeedKcal,
                    ["fat"] = Math.Round(advice.EnergyNeedKcal * FoodReference.FatEnergyShare / 9m, 0),
                    ["saturates"] = Math.Round(advice.EnergyNeedKcal * FoodReference.SaturatesEnergyShare / 9m, 0),
                    ["sugars"] = Math.Round(advice.EnergyNeedKcal * FoodReference.SugarsEnergyShare / 4m, 0),
                    ["salt"] = FoodReference.DailyLimits["salt"]
                };
                foreach (var (nutrient, limit) in limits)
                {
                    var amount = Amount(nutrient);
                    if (amount.HasValue && limit > 0)
                    {
                        advice.Shares.Add(new FoodLimitShare { Nutrient = nutrient, Amount = Math.Round(amount.Value, 1), DailyLimit = limit, Percent = Math.Round(amount.Value * 100m / limit, 0) });
                    }
                }
                var limited = advice.Shares.Where(x => x.Nutrient != "energy").ToList();
                var top = limited.OrderByDescending(x => x.Percent).FirstOrDefault();
                if (top != null && top.Percent > 0)
                {
                    advice.MaxPortionsPerDay = Math.Floor(1000m / top.Percent) / 10m;
                }
                var portionVi = advice.PortionIs100 ? $"100 {unit}" : "một khẩu phần";
                var portionEn = advice.PortionIs100 ? $"100 {unit}" : "one serving";
                foreach (var share in limited.OrderByDescending(x => x.Percent))
                {
                    var source = FoodReference.DailyLimitSources[share.Nutrient];
                    if (share.Percent >= FoodReference.ShareCaution)
                    {
                        advice.Notes.Add(FoodReference.PersonalNote(FoodNoteLevel.Caution,
                            $"{Capital(portionVi)} đã bằng {Number(share.Percent)}% giới hạn {NutrientVi(share.Nutrient)} cả ngày của {member.Name} ({Number(share.Amount)} / {Number(share.DailyLimit)} g). Nên chia nhỏ, dùng thỉnh thoảng và bớt {NutrientVi(share.Nutrient)} ở các bữa khác trong ngày.",
                            $"{Capital(portionEn)} is {Number(share.Percent)}% of {member.Name}'s daily {NutrientEn(share.Nutrient)} limit ({Number(share.Amount)} / {Number(share.DailyLimit)} g). Share it, have it now and then, and cut {NutrientEn(share.Nutrient)} elsewhere that day.",
                            source));
                    }
                    else if (share.Percent >= FoodReference.ShareNotice)
                    {
                        advice.Notes.Add(FoodReference.PersonalNote(FoodNoteLevel.Info,
                            $"{Capital(portionVi)} bằng khoảng {Number(share.Percent)}% giới hạn {NutrientVi(share.Nutrient)} cả ngày của {member.Name}.",
                            $"{Capital(portionEn)} is about {Number(share.Percent)}% of {member.Name}'s daily {NutrientEn(share.Nutrient)} limit.",
                            source));
                    }
                }
                var energy = advice.Shares.FirstOrDefault(x => x.Nutrient == "energy");
                if (energy != null && energy.Percent >= FoodReference.EnergyMealShare)
                {
                    advice.Notes.Add(FoodReference.PersonalNote(FoodNoteLevel.Info,
                        $"{Capital(portionVi)} cho {Number(energy.Amount)} kcal, bằng {Number(energy.Percent)}% năng lượng cả ngày của {member.Name}, gần bằng một bữa ăn.",
                        $"{Capital(portionEn)} gives {Number(energy.Amount)} kcal, {Number(energy.Percent)}% of {member.Name}'s daily energy, close to a meal.",
                        FoodReference.Sources.FaoEnergy2004));
                }
                bool heavy = advice.BmiClass == "overweight" || advice.BmiClass == "obese";
                if (heavy)
                {
                    var weightVi = advice.BmiClass == "obese" ? "béo phì" : "thừa cân";
                    var weightEn = advice.BmiClass == "obese" ? "obese" : "overweight";
                    if (reading.Kind == FoodKind.Food && analysis.EnergyKcalPer100.HasValue && analysis.EnergyKcalPer100.Value >= FoodReference.EnergyDenseFrom)
                    {
                        advice.Notes.Add(FoodReference.PersonalNote(FoodNoteLevel.Caution,
                            $"Thực phẩm giàu năng lượng ({Number(analysis.EnergyKcalPer100.Value)} kcal/100 g). Với BMI {Number(bmi)} ({weightVi} theo ngưỡng cho người châu Á), {member.Name} nên ăn lượng nhỏ và ưu tiên rau, trái cây, ngũ cốc nguyên hạt.",
                            $"Energy-dense ({Number(analysis.EnergyKcalPer100.Value)} kcal per 100 g). With a BMI of {Number(bmi)} ({weightEn} by the cut-offs for Asian adults), {member.Name} should keep portions small and favour vegetables, fruit and whole grains.",
                            FoodReference.Sources.WcrfFastFoods));
                    }
                    var sugars = analysis.Ratings.FirstOrDefault(x => x.Nutrient == "sugars");
                    if (reading.Kind == FoodKind.Drink && sugars?.Per100 != null && sugars.Light != FoodLight.Green)
                    {
                        advice.Notes.Add(FoodReference.PersonalNote(FoodNoteLevel.Caution,
                            $"Đồ uống có đường ({Number(sugars.Per100.Value)} g/100 ml) dễ làm dư năng lượng mà không no. Với BMI {Number(bmi)} ({weightVi} theo ngưỡng cho người châu Á), {member.Name} nên ưu tiên nước lọc, trà hoặc cà phê không đường.",
                            $"A sugary drink ({Number(sugars.Per100.Value)} g per 100 ml) adds energy without filling you up. With a BMI of {Number(bmi)} ({weightEn} by the cut-offs for Asian adults), {member.Name} is better with water, or tea or coffee without sugar.",
                            FoodReference.Sources.WhoSugars2015));
                    }
                    advice.Notes.Add(FoodReference.PersonalNote(FoodNoteLevel.Info,
                        $"Mức {Number(advice.EnergyNeedKcal)} kcal/ngày là để giữ cân nặng hiện tại. Nếu {member.Name} muốn giảm cân, nhu cầu sẽ thấp hơn; nên hỏi bác sĩ hoặc chuyên gia dinh dưỡng.",
                        $"{Number(advice.EnergyNeedKcal)} kcal a day keeps the current weight. If {member.Name} wants to lose weight the need is lower; ask a doctor or dietitian.",
                        FoodReference.Sources.WhoAsianBmi));
                }
                else if (advice.BmiClass == "underweight")
                {
                    advice.Notes.Add(FoodReference.PersonalNote(FoodNoteLevel.Info,
                        $"BMI {Number(bmi)} thấp hơn mức bình thường. {member.Name} nên ăn đủ bữa, ưu tiên thực phẩm giàu đạm và năng lượng lành mạnh; nên hỏi bác sĩ nếu sụt cân không rõ lý do.",
                        $"A BMI of {Number(bmi)} is below the normal range. {member.Name} should eat regular meals with enough protein and healthy energy, and see a doctor about unexplained weight loss.",
                        FoodReference.Sources.WhoAsianBmi));
                }
                result.Add(advice);
            }
            return result;
        }
        private static string Capital(string text) => text.Length == 0 ? text : char.ToUpperInvariant(text[0]) + text.Substring(1);
    }
}
