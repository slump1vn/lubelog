using CarCareTracker.Logic;
using CarCareTracker.Models;
using Xunit;

namespace CarCareTracker.Tests
{
    public class FoodHealthRulesTests
    {
        private const int Year = 2026;
        private static FoodMember Husband() => new FoodMember { Name = "Chồng", Sex = FoodSex.Male, HeightCm = 174, WeightKg = 72, Activity = FoodActivity.Light };
        private static FoodMember Wife() => new FoodMember { Name = "Vợ", Sex = FoodSex.Female, HeightCm = 156.5m, WeightKg = 52, Activity = FoodActivity.Light };
        private static List<FoodMemberAdvice> Advise(FoodLabelReading reading) => FoodHealthRules.Advise(reading, FoodLabelRules.Analyze(reading), new[] { Husband(), Wife() }, Year);

        [Fact]
        public void BmiUsesTheAsianCutOffs()
        {
            Assert.Equal(23.8m, FoodHealthRules.Bmi(Husband()));
            Assert.Equal("overweight", FoodHealthRules.BmiClass(23.8m));
            Assert.Equal(21.2m, FoodHealthRules.Bmi(Wife()));
            Assert.Equal("normal", FoodHealthRules.BmiClass(21.2m));
            Assert.Equal("underweight", FoodHealthRules.BmiClass(18.4m));
            Assert.Equal("obese", FoodHealthRules.BmiClass(25m));
        }

        [Fact]
        public void EnergyNeedIsMifflinStJeorTimesActivity()
        {
            //(10*72 + 6.25*174 - 5*35 + 5) * 1.55 = 2538 -> 2540.
            Assert.Equal(2540m, FoodHealthRules.EnergyNeed(Husband(), 35));
            //(10*52 + 6.25*156.5 - 5*35 - 161) * 1.55 = 1801 -> 1800.
            Assert.Equal(1800m, FoodHealthRules.EnergyNeed(Wife(), 35));
            var active = Wife();
            active.Activity = FoodActivity.Moderate;
            Assert.True(FoodHealthRules.EnergyNeed(active, 35) > 1800m);
            //older means less.
            Assert.True(FoodHealthRules.EnergyNeed(Husband(), 50) < 2540m);
        }

        [Fact]
        public void ServingSharesAreAgainstEachPersonsOwnLimits()
        {
            var biscuit = new FoodLabelReading { ProductName = "Biscuit", Kind = FoodKind.Food, Basis = NutrientBasis.Per100, ServingSize = 30, EnergyKcal = 480, Fat = 24, SaturatedFat = 12, Sugars = 30, Salt = 0.8m };
            var advice = Advise(biscuit);
            Assert.Equal(2, advice.Count);
            var husband = advice[0];
            Assert.True(husband.AgeAssumed);
            Assert.False(husband.PortionIs100);
            Assert.Equal(30m, husband.PortionSize);
            var sugars = husband.Shares.Single(x => x.Nutrient == "sugars");
            //30 g serving = 9 g sugars; limit 10% of 2540 kcal / 4 = 64 g.
            Assert.Equal(9m, sugars.Amount);
            Assert.Equal(64m, sugars.DailyLimit);
            Assert.Equal(14m, sugars.Percent);
            var energy = husband.Shares.Single(x => x.Nutrient == "energy");
            Assert.Equal(144m, energy.Amount);
            //energy-dense food and an overweight BMI: a caution for him, none for her.
            Assert.Contains(husband.Notes, x => x.Level == FoodNoteLevel.Caution && x.TextVi.Contains("giàu năng lượng"));
            Assert.Contains(husband.Notes, x => x.TextVi.Contains("muốn giảm cân"));
            var wife = advice[1];
            Assert.Equal("normal", wife.BmiClass);
            Assert.DoesNotContain(wife.Notes, x => x.Level == FoodNoteLevel.Caution);
            //her saturated fat limit is 10% of 1800 / 9 = 20 g; 3.6 g is 18%.
            Assert.Equal(18m, wife.Shares.Single(x => x.Nutrient == "saturates").Percent);
            //sugars come first for her: 9 g of 45 g = 20%, so 5 servings reach the limit.
            Assert.Equal(20m, wife.Shares.Single(x => x.Nutrient == "sugars").Percent);
            Assert.Equal(5m, wife.MaxPortionsPerDay);
        }

        [Fact]
        public void ASugaryDrinkWarnsBothAndAddsTheDrinkNoteForTheOverweight()
        {
            var soda = new FoodLabelReading { Kind = FoodKind.Drink, Basis = NutrientBasis.Per100, ServingSize = 330, EnergyKcal = 42, Sugars = 10.6m, Fat = 0, SaturatedFat = 0, Salt = 0 };
            var advice = Advise(soda);
            var husband = advice[0];
            var wife = advice[1];
            //330 ml = 35 g sugars: 55% of his 64 g, 78% of her 45 g.
            Assert.Equal(55m, husband.Shares.Single(x => x.Nutrient == "sugars").Percent);
            Assert.Equal(78m, wife.Shares.Single(x => x.Nutrient == "sugars").Percent);
            Assert.Contains(wife.Notes, x => x.Level == FoodNoteLevel.Caution && x.TextVi.Contains("78%") && x.TextVi.Contains("Vợ"));
            Assert.Contains(husband.Notes, x => x.TextVi.Contains("Đồ uống có đường"));
            Assert.DoesNotContain(wife.Notes, x => x.TextVi.Contains("Đồ uống có đường"));
        }

        [Fact]
        public void WithoutAServingSizeTheSharesArePer100()
        {
            var noodles = new FoodLabelReading { Kind = FoodKind.Food, Basis = NutrientBasis.Per100, EnergyKcal = 450, Fat = 18, SaturatedFat = 8, Sugars = 3, SodiumMg = 1800 };
            var husband = Advise(noodles)[0];
            Assert.True(husband.PortionIs100);
            Assert.Equal(100m, husband.PortionSize);
            //1800 mg sodium = 4.5 g salt = 90% of 5 g.
            Assert.Equal(90m, husband.Shares.Single(x => x.Nutrient == "salt").Percent);
            Assert.Contains(husband.Notes, x => x.Level == FoodNoteLevel.Caution && x.TextVi.StartsWith("100 g"));
        }

        [Fact]
        public void APerServingTableWithoutServingSizeUsesThePrintedNumbers()
        {
            var bar = new FoodLabelReading { Kind = FoodKind.Food, Basis = NutrientBasis.PerServing, EnergyKcal = 200, Sugars = 20 };
            var wife = Advise(bar)[1];
            Assert.False(wife.PortionIs100);
            Assert.Equal(20m, wife.Shares.Single(x => x.Nutrient == "sugars").Amount);
            Assert.Equal(44m, wife.Shares.Single(x => x.Nutrient == "sugars").Percent);
        }

        [Fact]
        public void NoMembersNoAdvice()
        {
            var reading = new FoodLabelReading { EnergyKcal = 100, Sugars = 5 };
            Assert.Empty(FoodHealthRules.Advise(reading, FoodLabelRules.Analyze(reading), null, Year));
        }

        [Fact]
        public void BirthYearIsUsedWhenGiven()
        {
            var husband = Husband();
            husband.BirthYear = 1983;
            var reading = new FoodLabelReading { EnergyKcal = 100 };
            var advice = FoodHealthRules.Advise(reading, FoodLabelRules.Analyze(reading), new[] { husband }, Year).Single();
            Assert.False(advice.AgeAssumed);
            Assert.Equal(FoodHealthRules.EnergyNeed(husband, 43), advice.EnergyNeedKcal);
        }

        [Fact]
        public void MembersAreValidated()
        {
            var cleaned = FoodHealthRules.CleanMembers(new[] { Husband(), new FoodMember(), Wife() }, Year);
            Assert.NotNull(cleaned);
            Assert.Equal(2, cleaned!.Count);
            Assert.Null(FoodHealthRules.CleanMembers(new[] { new FoodMember { Name = "X", HeightCm = 50, WeightKg = 60 } }, Year));
            Assert.Null(FoodHealthRules.CleanMembers(new[] { new FoodMember { HeightCm = 170, WeightKg = 60 } }, Year));
            var child = Wife();
            child.BirthYear = 2015;
            Assert.Null(FoodHealthRules.CleanMembers(new[] { child }, Year));
            Assert.Null(FoodHealthRules.CleanMembers(Enumerable.Range(0, 7).Select(_ => Wife()), Year));
            Assert.Empty(FoodHealthRules.CleanMembers(null, Year)!);
        }

        [Fact]
        public void AnalysisAddsFibreAndProteinSources()
        {
            var oats = new FoodLabelReading { Kind = FoodKind.Food, Basis = NutrientBasis.Per100, EnergyKcal = 380, Protein = 13, Fibre = 10 };
            var analysis = FoodLabelRules.Analyze(oats);
            Assert.Contains(FoodReference.FibreSourceNote, analysis.Flags);
            Assert.Contains(FoodReference.ProteinSourceNote, analysis.Flags);
            var sweets = new FoodLabelReading { Kind = FoodKind.Food, EnergyKcal = 400, Protein = 1, Fibre = 0.5m };
            Assert.DoesNotContain(FoodReference.FibreSourceNote, FoodLabelRules.Analyze(sweets).Flags);
        }
    }
}
