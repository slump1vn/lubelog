using CarCareTracker.Models;

namespace CarCareTracker.Logic
{
    /// <summary>
    /// Debt payoff projection. The household enters the balance from the lender's statement; from then on the
    /// payments that fell due are assumed made on time, and interest is added monthly (annual rate / 12) on the due day.
    /// It is an estimate: entering the balance again resets it to the lender's figure.
    /// </summary>
    public static class DebtRules
    {
        private const int MaxMonths = 600;

        /// <summary>
        /// Sets when each balance was entered: unchanged balances keep their earlier date, new or changed ones get now,
        /// and a cleared balance gets none. The client never supplies this date.
        /// </summary>
        public static void StampBalances(BudgetProfile profile, BudgetProfile? before, DateTime nowUtc)
        {
            foreach (var debt in profile.Debts)
            {
                if (!debt.RemainingBalance.HasValue)
                {
                    debt.BalanceAsOfUtc = null;
                    continue;
                }
                var old = before?.Debts.FirstOrDefault(x => x.Key == debt.Key);
                debt.BalanceAsOfUtc = old != null && old.RemainingBalance == debt.RemainingBalance && old.BalanceAsOfUtc.HasValue
                    ? old.BalanceAsOfUtc
                    : nowUtc;
            }
        }
        public static List<DebtStatus> GetStatuses(BudgetProfile? profile, DateOnly today)
        {
            if (profile == null)
            {
                return new List<DebtStatus>();
            }
            return profile.Debts.Select(x => GetStatus(x, today)).OfType<DebtStatus>().OrderBy(x => x.Level == "never" ? 0 : 1).ThenBy(x => x.PayoffDate ?? DateOnly.MaxValue).ThenBy(x => x.Name, StringComparer.Ordinal).ToList();
        }
        /// <summary>Null when the balance was never entered.</summary>
        public static DebtStatus? GetStatus(Debt debt, DateOnly today)
        {
            if (!debt.RemainingBalance.HasValue)
            {
                return null;
            }
            var asOf = debt.BalanceAsOfUtc.HasValue ? DateOnly.FromDateTime(SepayRules.ToVietnamTime(debt.BalanceAsOfUtc.Value)) : today;
            var monthlyRate = (debt.AnnualInterestRate ?? 0m) / 1200m;
            long balance = Math.Max(debt.RemainingBalance.Value, 0);
            var status = new DebtStatus
            {
                Name = debt.Name,
                StartBalance = balance,
                MonthlyPayment = debt.MonthlyPayment,
                AnnualInterestRate = debt.AnnualInterestRate
            };
            //payments that fell due since the balance was entered.
            var due = NextDue(asOf, debt.DueDay);
            while (due <= today && balance > 0)
            {
                Pay(ref balance, debt.MonthlyPayment, monthlyRate, out _);
                due = NextDue(due, debt.DueDay);
            }
            status.Balance = balance;
            if (balance == 0)
            {
                status.Level = "done";
                status.MonthsLeft = 0;
                return status;
            }
            if (debt.MonthlyPayment <= 0 || debt.MonthlyPayment <= Interest(balance, monthlyRate))
            {
                status.Level = "never";
                return status;
            }
            //due is now the first payment date after today.
            int months = 0;
            long interestLeft = 0;
            var last = due;
            while (balance > 0 && months < MaxMonths)
            {
                Pay(ref balance, debt.MonthlyPayment, monthlyRate, out var interest);
                interestLeft += interest;
                months++;
                last = due;
                due = NextDue(due, debt.DueDay);
            }
            if (balance > 0)
            {
                status.Level = "never";
                return status;
            }
            status.MonthsLeft = months;
            status.PayoffDate = last;
            status.InterestLeft = interestLeft;
            return status;
        }
        private static long Interest(long balance, decimal monthlyRate) => (long)Math.Round(balance * monthlyRate, MidpointRounding.AwayFromZero);
        private static void Pay(ref long balance, long payment, decimal monthlyRate, out long interest)
        {
            interest = Interest(balance, monthlyRate);
            balance += interest;
            balance -= Math.Min(Math.Max(payment, 0), balance);
        }
        /// <summary>The first due date strictly after the given date; a day the month lacks falls on its last day.</summary>
        public static DateOnly NextDue(DateOnly after, int dueDay)
        {
            var thisMonth = Clamp(after.Year, after.Month, dueDay);
            if (thisMonth > after)
            {
                return thisMonth;
            }
            var next = new DateOnly(after.Year, after.Month, 1).AddMonths(1);
            return Clamp(next.Year, next.Month, dueDay);
        }
        private static DateOnly Clamp(int year, int month, int day) => new DateOnly(year, month, Math.Min(Math.Max(day, 1), DateTime.DaysInMonth(year, month)));
    }
}
