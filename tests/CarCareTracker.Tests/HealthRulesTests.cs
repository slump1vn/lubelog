using CarCareTracker.Logic;
using CarCareTracker.Models;
using Xunit;

namespace CarCareTracker.Tests
{
    public class HealthRulesTests
    {
        private static readonly DateOnly Today = new DateOnly(2026, 12, 1);
        private static FoodMember Husband() => new FoodMember { Id = "h1", Name = "Chồng", Sex = FoodSex.Male, BirthYear = 1983, HeightCm = 174, WeightKg = 72, Activity = FoodActivity.Light };
        private static FoodMember Wife() => new FoodMember { Id = "w1", Name = "Vợ", Sex = FoodSex.Female, BirthYear = 1989, HeightCm = 156.5m, WeightKg = 52, Activity = FoodActivity.Light };
        private static int nextId = 1;
        private static HealthMeasurement M(string member, string date, decimal? weight = null, decimal? height = null, decimal? waist = null) =>
            new HealthMeasurement { Id = nextId++, MemberId = member, Date = date, WeightKg = weight, HeightCm = height, WaistCm = waist };

        [Fact]
        public void TheLatestMeasurementsReplaceTheProfileValues()
        {
            var history = new List<HealthMeasurement>
            {
                M("h1", "2026-10-01", weight: 74, height: 174),
                M("h1", "2026-11-28", weight: 71.5m),
                M("h1", "2026-11-20", waist: 88),
                M("w1", "2026-11-30", weight: 51)
            };
            var husband = HealthRules.Current(Husband(), history);
            Assert.Equal(71.5m, husband.WeightKg);
            Assert.Equal(174m, husband.HeightCm);
            Assert.Equal(88m, husband.WaistCm);
            Assert.Equal(51m, HealthRules.Current(Wife(), history).WeightKg);
            //no history: the profile values stand.
            Assert.Equal(52m, HealthRules.Current(Wife(), new List<HealthMeasurement>()).WeightKg);
        }

        [Fact]
        public void TheSummaryHasBmiHealthyRangeTrendAndCurve()
        {
            var history = new List<HealthMeasurement>
            {
                M("h1", "2026-10-15", weight: 73.4m),
                M("h1", "2026-10-31", weight: 73),
                M("h1", "2026-11-24", weight: 72.4m),
                M("h1", "2026-11-30", weight: 72),
                M("h1", "2026-11-30", weight: 71.8m)
            };
            var summary = HealthRules.Summarize(Husband(), history, Today);
            Assert.Equal("2026-11-30", summary.LastMeasuredDate);
            Assert.Equal(71.8m, summary.Member.WeightKg);
            Assert.Equal(23.7m, summary.Bmi);
            Assert.Equal("overweight", summary.BmiClass);
            //18.5 and 22.9 x 1.74^2.
            Assert.Equal(56.1m, summary.HealthyWeightMinKg);
            Assert.Equal(69.3m, summary.HealthyWeightMaxKg);
            //71.8 now, 73 on 31/10 (the last weight at least 30 days before 30/11).
            Assert.Equal(-1.2m, summary.Change30DaysKg);
            Assert.Equal(new[] { "2026-10-15", "2026-10-31", "2026-11-24", "2026-11-30" }, summary.Points.Select(x => x.Date));
            Assert.Equal(71.8m, summary.Points.Last().WeightKg);
            Assert.Contains(summary.Notes, x => x.TextVi.Contains("56,1–69,3 kg"));
            Assert.DoesNotContain(summary.Notes, x => x.TextVi.Contains("Lần cân gần nhất"));
            Assert.Equal(FoodHealthRules.EnergyNeed(summary.Member, 43), summary.EnergyNeedKcal);
        }

        [Fact]
        public void AWaistAboveTheAsianCutOffIsFlagged()
        {
            var husband = HealthRules.Summarize(Husband(), new List<HealthMeasurement> { M("h1", "2026-11-30", waist: 90) }, Today);
            Assert.True(husband.WaistHighRisk);
            Assert.Contains(husband.Notes, x => x.Level == FoodNoteLevel.Caution && x.TextVi.Contains("IDF"));
            var wife = HealthRules.Summarize(Wife(), new List<HealthMeasurement> { M("w1", "2026-11-30", waist: 79.5m) }, Today);
            Assert.False(wife.WaistHighRisk);
            Assert.True(HealthRules.Summarize(Wife(), new List<HealthMeasurement> { M("w1", "2026-11-30", waist: 80) }, Today).WaistHighRisk);
        }

        [Fact]
        public void UnintendedLossAndAnOldWeighInGetNotes()
        {
            var history = new List<HealthMeasurement>
            {
                M("w1", "2026-07-01", weight: 55),
                M("w1", "2026-11-01", weight: 52)
            };
            var summary = HealthRules.Summarize(Wife(), history, Today);
            //55 -> 52 is 5.5% within six months.
            Assert.Contains(summary.Notes, x => x.Level == FoodNoteLevel.Caution && x.TextVi.Contains("5,5%"));
            //last weigh-in 30 days ago.
            Assert.Contains(summary.Notes, x => x.TextVi.Contains("30 ngày"));
            var steady = HealthRules.Summarize(Wife(), new List<HealthMeasurement> { M("w1", "2026-07-01", weight: 53), M("w1", "2026-11-28", weight: 52) }, Today);
            Assert.DoesNotContain(steady.Notes, x => x.Level == FoodNoteLevel.Caution);
        }

        [Fact]
        public void MeasurementsAreValidated()
        {
            var members = new[] { Husband(), Wife() };
            var (ok, _) = HealthRules.Clean(new HealthMeasurementInput { MemberId = "h1", WeightKg = 71.84m }, members, Today);
            Assert.Equal("2026-12-01", ok!.Date);
            Assert.Equal(71.8m, ok.WeightKg);
            Assert.Null(HealthRules.Clean(new HealthMeasurementInput { MemberId = "x", WeightKg = 70 }, members, Today).Measurement);
            Assert.Null(HealthRules.Clean(new HealthMeasurementInput { MemberId = "h1" }, members, Today).Measurement);
            Assert.Null(HealthRules.Clean(new HealthMeasurementInput { MemberId = "h1", WeightKg = 10 }, members, Today).Measurement);
            Assert.Null(HealthRules.Clean(new HealthMeasurementInput { MemberId = "h1", WeightKg = 70, Date = "2026-12-02" }, members, Today).Measurement);
            Assert.Null(HealthRules.Clean(new HealthMeasurementInput { MemberId = "h1", WeightKg = 70, Date = "01/12/2026" }, members, Today).Measurement);
            Assert.Equal("2026-11-01", HealthRules.Clean(new HealthMeasurementInput { MemberId = "w1", WaistCm = 70, Date = "2026-11-01" }, members, Today).Measurement!.Date);
        }

        [Fact]
        public void MemberIdsSurviveASaveWithoutThem()
        {
            var existing = new[] { Husband(), Wife() };
            var incoming = new List<FoodMember>
            {
                new FoodMember { Name = "vợ" },
                new FoodMember { Id = "h1", Name = "Chồng" },
                new FoodMember { Id = "BAD ID!", Name = "Con" }
            };
            HealthRules.AssignIds(incoming, existing);
            Assert.Equal("w1", incoming[0].Id);
            Assert.Equal("h1", incoming[1].Id);
            Assert.Matches("^[a-z0-9]{10}$", incoming[2].Id);
        }
    }
}
