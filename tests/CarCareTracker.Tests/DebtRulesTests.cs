using CarCareTracker.Logic;
using CarCareTracker.Models;
using Xunit;

namespace CarCareTracker.Tests
{
    public class DebtRulesTests
    {
        private static Debt Loan(long balance, long payment, decimal? rate, DateTime asOfUtc, int dueDay = 21) => new Debt
        {
            Key = "loan", Name = "Khoản vay", MonthlyPayment = payment, DueDay = dueDay,
            RemainingBalance = balance, AnnualInterestRate = rate, BalanceAsOfUtc = asOfUtc
        };
        private static readonly DateTime Jan1 = new DateTime(2027, 1, 1, 5, 0, 0, DateTimeKind.Utc);

        [Fact]
        public void NoBalanceMeansNoProjection()
        {
            var debt = new Debt { Key = "a", Name = "A", MonthlyPayment = 1 };
            Assert.Null(DebtRules.GetStatus(debt, new DateOnly(2027, 1, 2)));
        }
        [Fact]
        public void WithoutInterestTheLastPaymentIsBalanceOverPayment()
        {
            var status = DebtRules.GetStatus(Loan(24_000_000, 8_000_000, null, Jan1), new DateOnly(2027, 1, 2))!;
            Assert.Equal(3, status.MonthsLeft);
            Assert.Equal(new DateOnly(2027, 3, 21), status.PayoffDate);
            Assert.Equal(0, status.InterestLeft);
            Assert.Equal("ok", status.Level);
        }
        [Fact]
        public void PaymentsThatFellDueSinceEntryAreCounted()
        {
            //21 Jan and 21 Feb have passed, 21 Mar has not.
            var status = DebtRules.GetStatus(Loan(24_000_000, 8_000_000, null, Jan1), new DateOnly(2027, 2, 25))!;
            Assert.Equal(8_000_000, status.Balance);
            Assert.Equal(24_000_000, status.StartBalance);
            Assert.Equal(1, status.MonthsLeft);
            Assert.Equal(new DateOnly(2027, 3, 21), status.PayoffDate);
        }
        [Fact]
        public void InterestLengthensTheLoanAndIsTotalled()
        {
            var plain = DebtRules.GetStatus(Loan(10_000_000, 1_000_000, null, Jan1), new DateOnly(2027, 1, 2))!;
            var rated = DebtRules.GetStatus(Loan(10_000_000, 1_000_000, 12m, Jan1), new DateOnly(2027, 1, 2))!;
            Assert.Equal(10, plain.MonthsLeft);
            Assert.Equal(11, rated.MonthsLeft);
            Assert.True(rated.InterestLeft > 500_000 && rated.InterestLeft < 700_000, rated.InterestLeft.ToString());
        }
        [Fact]
        public void PaymentBelowTheInterestNeverPaysOff()
        {
            //12% a year on 100 million is 1 million a month.
            var status = DebtRules.GetStatus(Loan(100_000_000, 1_000_000, 12m, Jan1), new DateOnly(2027, 1, 2))!;
            Assert.Equal("never", status.Level);
            Assert.Null(status.MonthsLeft);
            Assert.Null(status.PayoffDate);
        }
        [Fact]
        public void PaidOffDebtIsDone()
        {
            var status = DebtRules.GetStatus(Loan(8_000_000, 8_000_000, null, Jan1), new DateOnly(2027, 1, 22))!;
            Assert.Equal("done", status.Level);
            Assert.Equal(0, status.Balance);
        }
        [Fact]
        public void ShortMonthsUseTheirLastDay()
        {
            Assert.Equal(new DateOnly(2027, 2, 28), DebtRules.NextDue(new DateOnly(2027, 1, 31), 31));
            Assert.Equal(new DateOnly(2027, 1, 31), DebtRules.NextDue(new DateOnly(2027, 1, 5), 31));
        }
        [Fact]
        public void StampKeepsTheDateOfAnUnchangedBalanceAndRenewsAChangedOne()
        {
            var earlier = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);
            var now = new DateTime(2027, 1, 5, 0, 0, 0, DateTimeKind.Utc);
            var before = new BudgetProfile { Debts = { new Debt { Key = "a", RemainingBalance = 5, BalanceAsOfUtc = earlier }, new Debt { Key = "b", RemainingBalance = 7, BalanceAsOfUtc = earlier } } };
            var after = new BudgetProfile { Debts = { new Debt { Key = "a", RemainingBalance = 5 }, new Debt { Key = "b", RemainingBalance = 6 }, new Debt { Key = "c", RemainingBalance = 1 }, new Debt { Key = "d" } } };
            DebtRules.StampBalances(after, before, now);
            Assert.Equal(earlier, after.Debts[0].BalanceAsOfUtc);
            Assert.Equal(now, after.Debts[1].BalanceAsOfUtc);
            Assert.Equal(now, after.Debts[2].BalanceAsOfUtc);
            Assert.Null(after.Debts[3].BalanceAsOfUtc);
        }
    }
}
