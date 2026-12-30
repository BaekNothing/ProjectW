using System;

namespace ProjectW.MilestonePrototype
{
    public sealed class CashOutlook
    {
        public int Payroll, Rent, Interest, Principal, ServiceNet, Contracts, Profit, Balance;
        public int ShortfallDay, PayrollGap, DebtGap;
    }

    public sealed partial class MilestoneSimulation
    {
        public bool LoanAvailable => IsCompany && !IsLost && Company.LoanBalances[2] == 0 &&
            Company.Debt + CompanyRules.LoanAmount <= CompanyRules.LoanAmount * 3;

        private void AddLoan()
        {
            int slot = 0;
            while (Company.LoanBalances[slot] > 0) slot++;
            Company.LoanDates[slot] = Day + 90;
            Company.LoanBalances[slot] = CompanyRules.LoanAmount;
            Company.Debt += CompanyRules.LoanAmount;
        }

        private void PayPrincipal(int amount)
        {
            int remaining = amount;
            while (remaining > 0 && Company.LoanBalances[0] > 0)
            {
                int paid = Math.Min(remaining, Company.LoanBalances[0]);
                remaining -= paid;
                Company.LoanBalances[0] -= paid;
                Company.Debt -= paid;
                if (Company.LoanBalances[0] > 0) break;
                for (int i = 0; i < 2; i++)
                {
                    Company.LoanBalances[i] = Company.LoanBalances[i + 1];
                    Company.LoanDates[i] = Company.LoanDates[i + 1];
                }
                Company.LoanBalances[2] = Company.LoanDates[2] = 0;
            }
            ChangeFunds(remaining - amount, "대출 상환");
            if (Company.Debt == 0 && Company.Payable == 0)
                PublishNews("빚 없는 회사", "대출 원금을 모두 상환했습니다.");
        }

        private void PublishNews(string headline, string detail, bool risk = false)
        {
            Company.BulletinRisk |= risk;
            RecordCompanyEvent("경영 뉴스 · " + headline + " · " + detail);
            if (Company.FirstUnreadNews == 0) Company.FirstUnreadNews = Company.History.Count;
            CompanyHistoryEntry article = Company.History[Company.History.Count - 1];
            article.Headline = headline;
            article.NewsDetail = detail;
            article.NewsRisk = risk;
        }

        public void AcknowledgeNews()
        {
            Company.FirstUnreadNews = 0;
            Company.BulletinRisk = false;
        }

        public void PeriodResults(int from, int to, out int revenue, out int costs)
        {
            revenue = costs = 0;
            for (int i = Company.Ledger.Count - 1; i >= 0; i--)
            {
                CompanyLedgerEntry entry = Company.Ledger[i];
                if (entry.Day < from) break;
                if (entry.Day > to) continue;
                if (entry.Amount > 0 && (entry.Category.StartsWith("서비스 매출", StringComparison.Ordinal) ||
                    entry.Category.StartsWith("업무 완료 수입", StringComparison.Ordinal))) revenue += entry.Amount;
                if (entry.Amount < 0 && entry.Category != "대출 상환" && entry.Category != "미지급액 상환")
                    costs -= entry.Amount;
            }
        }

        public CashOutlook ForecastCash()
        {
            var result = new CashOutlook();
            int payroll = TotalPayroll();
            int weekly = 0;
            foreach (CompanyService service in Company.Services)
                if (service.Stage != CompanyServiceStage.Closed) weekly += service.Revenue - service.Costs;
            int cash = Resources - Company.Payable;
            int debt = Company.Debt;
            // Today's payroll is still pending. Other daily entries have already posted on arrival.
            for (int date = Day; date <= Day + 30; date++)
            {
                if (date > Day)
                {
                    if (date % 7 == 0) { result.ServiceNet += weekly; cash += weekly; }
                    if (date % 30 == 0)
                    {
                        int office = Company.MovingTo >= 0 && Company.MoveCompleteDay <= date ? Company.MovingTo : Company.Office;
                        int rent = CompanyRules.Offices[office].Rent;
                        int interest = debt > 0 ? Math.Max(1, debt / 20) : 0;
                        result.Rent += rent;
                        result.Interest += interest;
                        cash -= rent + interest;
                    }
                    for (int slot = 0; slot < 3; slot++)
                    {
                        if (Company.LoanDates[slot] != date) continue;
                        int principal = Company.LoanBalances[slot];
                        debt -= principal;
                        result.Principal += principal;
                        cash -= principal;
                        result.DebtGap = Math.Max(result.DebtGap, -cash);
                    }
                }
                if (date < Day + 30 && date % PayrollIntervalDays == 0)
                {
                    result.Payroll += payroll;
                    cash -= payroll;
                    result.PayrollGap = Math.Max(result.PayrollGap, -cash);
                }
                if (cash <= 0 && result.ShortfallDay == 0) result.ShortfallDay = date;
            }
            foreach (WorkGroup group in Groups)
                if (group.CompanyKind == CompanyOpportunityKind.Contract && !group.RewardClaimed &&
                    group.State != WorkState.Complete && group.State != WorkState.Failed && group.SoftDeadline <= Day + 30)
                    result.Contracts += group.RewardCredits;
            result.Balance = cash;
            result.Profit = result.ServiceNet + result.Contracts - result.Payroll - result.Rent - result.Interest;
            return result;
        }

        private void CloseMonth()
        {
            int end = Day - 1;
            if (end <= 0 || end % 30 != 0 || Company.LastClose >= end) return;
            PeriodResults(end - 29, end, out int revenue, out int costs);
            int profit = revenue - costs;
            string details = Date(end - 29) + "–" + Date(end) + " · 매출 " + Woon(revenue) + " · 영업손익 " + Woon(profit);
            if (profit > 0 && Company.LastProfit < 0) PublishNews("드디어 흑자 전환", details);
            if (profit > Company.BestProfit)
            {
                PublishNews("창업 이래 최대 영업이익", details);
                Company.BestProfit = profit;
            }
            Company.LastProfit = profit;
            Company.LastClose = end;
        }

        private void FinancialNews()
        {
            CloseMonth();
            int value = CompanyValue;
            int milestone = value >= 100000 ? 100000 : value >= 50000 ? 50000 :
                value >= 10000 ? 10000 : value >= 5000 ? 5000 : 0;
            if (milestone > Company.ValueMilestone)
            {
                Company.ValueMilestone = milestone;
                PublishNews("기업가치 " + Woon(milestone) + " 돌파", "실적가치 " + Woon(OperatingValue) +
                    " · 기대가치 " + Woon(ExpectationValue));
            }
            CashOutlook forecast = ForecastCash();
            int flags = 0;
            void Warn(int bit, bool active, string title, string detail)
            {
                if (!active) return;
                flags |= bit;
                if ((Company.FinancialRisks & bit) == 0) PublishNews(title, detail, true);
            }
            Warn(1, Company.Payable > 0, "부도 유예 진입", "미지급 " + Woon(Company.Payable) +
                " · " + Date(Company.InsolventSince + CompanyRules.InsolvencyGraceDays) + "까지 해소 필요");
            Warn(2, forecast.DebtGap > 0, "만기 원금 상환 위기", "예상 부족액 " + Woon(forecast.DebtGap));
            Warn(4, forecast.PayrollGap > 0, "급여 지급에 비상", Date(NextPayrollDay) + " 예상 부족액 " + Woon(forecast.PayrollGap));
            Warn(8, forecast.ShortfallDay > 0, "30일 내 자금 고갈 예상", "미확정 잔금 제외 시 " + Date(forecast.ShortfallDay) + " 현금 소진");
            Warn(16, forecast.Profit < 0 && -forecast.Profit * 10 >= Resources * 3, "심각한 적자 예상",
                "예상 잔금을 포함해도 향후 30일 손실 " + Woon(-forecast.Profit));
            Company.FinancialRisks = flags;
        }
    }
}
