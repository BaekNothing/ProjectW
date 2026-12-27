using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace ProjectW.MilestonePrototype
{
    public sealed partial class ProjectWUiController
    {
        private CompanyMetaProfile companyProfile;
        private VisualElement companySpeedMenu;
        private float companyPlayClock;
        private bool companyAppPaused;
        private string companyOverviewSection = "dashboard";

        private void InitializeCompanyProfile()
        {
            if (!game.IsCompany) return;
            companyProfile = ProjectWSaveStore.LoadCompanyMeta();
            companyPlayClock = Time.unscaledTime;
            if (companyProfile.PendingRunId > 0)
            {
                if (game.Company.RunId != companyProfile.PendingRunId) RestorePendingCompanyStart();
                else ClearPendingCompanyStart();
            }
            if (game.Company.RunId == 0)
            {
                game.Company.RunId = companyProfile.NextRunId++;
                game.Company.Seed = game.Company.RunId * 731;
                game.Company.RandomState = game.Company.Seed;
                ProjectWSaveStore.SaveCompanyMeta(companyProfile);
                ProjectWSaveStore.SaveCampaign(CampaignSaveKey, game.CreateSnapshot());
            }
        }

        private void BuildCompanyTitleActions()
        {
            if (!game.IsCompany) return;
            VisualElement titleCard = titleScreen.Q<VisualElement>(className: "title-card");
            if (titleCard == null || titleCard.Q<VisualElement>("company-title-actions") != null) return;
            var actions = Box("title-meta-actions");
            actions.name = "company-title-actions";
            Button fate = ActionButton("운명", "secondary");
            fate.clicked += ShowFateCollection;
            Button hall = ActionButton("명예의 전당", "secondary");
            hall.clicked += ShowCompanyHall;
            actions.Add(fate);
            actions.Add(hall);
            titleCard.Add(actions);
        }

        private void BuildCompanySpeedMenu(VisualElement commandBar)
        {
            companySpeedMenu = Box("company-speed-menu");
            companySpeedMenu.style.display = DisplayStyle.None;
            commandBar.Add(companySpeedMenu);
            root.RegisterCallback<PointerDownEvent>(evt =>
            {
                VisualElement target = evt.target as VisualElement;
                if (target != null && !companySpeedMenu.Contains(target) && !nextDayButton.Contains(target))
                    companySpeedMenu.style.display = DisplayStyle.None;
            });
        }

        private void ToggleCompanySpeedMenu()
        {
            if (companySpeedMenu.style.display == DisplayStyle.Flex)
            { companySpeedMenu.style.display = DisplayStyle.None; return; }
            companySpeedMenu.Clear();
            foreach (int speed in new[] { 1, 2, 4, 8, 0 })
            {
                int selectedSpeed = speed;
                bool selected = speed == 0 ? simulationPaused : !simulationPaused && simulationSpeed == speed;
                Button choice = ActionButton((selected ? "✓ " : "") + (speed == 0 ? "일시정지" : speed + "×"), "secondary");
                choice.clicked += () =>
                {
                    simulationPaused = selectedSpeed == 0;
                    if (selectedSpeed != 0) simulationSpeed = selectedSpeed;
                    lastAutomationUpdateAt = Time.unscaledTime;
                    lastCountdownSecond = -1;
                    companySpeedMenu.style.display = DisplayStyle.None;
                    RefreshChrome();
                };
                companySpeedMenu.Add(choice);
            }
            companySpeedMenu.style.display = DisplayStyle.Flex;
        }

        private void CompanyAction(VisualElement parent, string text, Action action, bool enabled = true)
        {
            Button button = ActionButton(text, "secondary");
            button.SetEnabled(enabled);
            button.clicked += action;
            parent.Add(button);
        }

        private void BuildCompanyOverview()
        {
            CompanyState company = game.Company;
            SetPageHeader("MANAGEMENT CONTROL", company.Name + " · 경영관리");
            pageContent.Add(BuildCompanySectionNavigation());
            if (companyOverviewSection == "finance") BuildCompanyFinance();
            else if (companyOverviewSection == "operations") BuildCompanyOperations();
            else if (companyOverviewSection == "history") BuildCompanyHistory();
            else BuildCompanyDashboard();
        }

        private VisualElement BuildCompanySectionNavigation()
        {
            var navigation = Box("company-section-tabs");
            AddCompanySectionTab(navigation, "dashboard", "경영 대시보드");
            AddCompanySectionTab(navigation, "finance", "재무 · 원장");
            AddCompanySectionTab(navigation, "operations", "사업 운영");
            AddCompanySectionTab(navigation, "history", "연대기 · 종료");
            return navigation;
        }

        private void AddCompanySectionTab(VisualElement navigation, string section, string label)
        {
            Button tab = ActionButton(label, companyOverviewSection == section ? "primary" : "secondary");
            tab.clicked += () =>
            {
                companyOverviewSection = section;
                Navigate("overview");
            };
            navigation.Add(tab);
        }

        private void BuildCompanyDashboard()
        {
            CompanyState company = game.Company;
            CompanyFinanceSnapshot(out int income, out int spending, out int fixedCost, out int expectedBalance);
            int operatingProfit = income - spending;
            int runwayDays = fixedCost > 0 ? Math.Max(0, game.Resources * 30 / fixedCost) : 999;

            if (company.Payable > 0)
            {
                var alert = Box("management-alert");
                alert.Add(Badge("지급불능", "error"));
                alert.Add(Text($"미지급 {MilestoneSimulation.Woon(company.Payable)} · 금융 조달 또는 비용 축소가 필요합니다.", "body"));
                pageContent.Add(alert);
            }

            pageContent.Add(Text("현재 경영상태", "section-title"));
            var grid = Box("metric-grid");
            grid.Add(Metric("현금", MilestoneSimulation.Woon(game.Resources), "CASH"));
            grid.Add(Metric("이달 영업손익", MilestoneSimulation.Woon(operatingProfit), $"수입 {MilestoneSimulation.Woon(income)} · 비용 {MilestoneSimulation.Woon(spending)}"));
            grid.Add(Metric("월 고정비", MilestoneSimulation.Woon(fixedCost), "급여 + 임대료 + 이자"));
            grid.Add(Metric("현금 버팀기간", runwayDays >= 999 ? "충분" : runwayDays + "일", "현재 현금 ÷ 월 고정비"));
            grid.Add(Metric("채무 / 미지급", MilestoneSimulation.Woon(company.Debt + company.Payable), "LIABILITIES"));
            grid.Add(Metric("예상 계약 잔금", MilestoneSimulation.Woon(expectedBalance), "이번 달 · 미확정"));
            pageContent.Add(grid);
            pageContent.Add(BuildCompanyForecast());

            var panels = Box("card-grid");
            var position = Section("재무 포지션", "유동성과 기업가치를 한눈에 확인합니다.");
            position.Add(DashboardBar("부채 부담", company.Debt * 100 / Math.Max(1, game.Resources + company.Debt), MilestoneSimulation.Woon(company.Debt), company.Debt > game.Resources ? "warning" : "neutral"));
            position.Add(Text($"기업가치  {MilestoneSimulation.Woon(game.CompanyValue)}", "summary-title"));
            position.Add(Text($"창업자 지분  {company.FounderShare}% · 예상 귀속가치 {MilestoneSimulation.Woon(game.CompanyValue * company.FounderShare / 100)}", "muted"));
            panels.Add(position);

            var capacity = Section("운영 여력", "인력 수용력과 서비스 운영 상태입니다.");
            capacity.Add(DashboardBar("사업장 수용률", game.ActiveEmployees * 100 / Math.Max(1, game.CompanyCapacity), $"{game.ActiveEmployees} / {game.CompanyCapacity}명", game.ActiveEmployees >= game.CompanyCapacity ? "warning" : "accent"));
            int activeServices = 0;
            foreach (CompanyService service in company.Services) if (service.Stage != CompanyServiceStage.Closed) activeServices++;
            capacity.Add(Text($"{game.CompanyRules.Offices[company.Office].Name} · 운영 서비스 {activeServices}개", "summary-title"));
            capacity.Add(Text(company.MovingTo >= 0 ? $"D{company.MoveCompleteDay} 사업장 이전 완료 예정" : "진행 중인 사업장 이전 없음", "muted"));
            panels.Add(capacity);
            pageContent.Add(panels);

            pageContent.Add(BuildFinancialTrend());

            var decisions = Section("주요 의사결정", "상세 기능은 상단의 재무·원장 및 사업 운영 탭에서 관리합니다.");
            var actionRow = Box("management-actions");
            CompanyAction(actionRow, "재무 상세 보기", () => { companyOverviewSection = "finance"; Navigate("overview"); });
            CompanyAction(actionRow, "사업 운영 보기", () => { companyOverviewSection = "operations"; Navigate("overview"); });
            if (company.Pending != null) actionRow.Add(Badge("새 사업 기회 검토 필요", "warning"));
            decisions.Add(actionRow);
            pageContent.Add(decisions);
        }

        private VisualElement BuildCompanyForecast()
        {
            CompanyState company = game.Company;
            int payroll = game.TotalPayroll();
            int rent = game.CompanyRules.Offices[company.Office].Rent;
            int interest = company.Debt > 0 ? Math.Max(1, company.Debt / 20) : 0;
            int nextPayrollDay = game.NextPayrollDay;
            int nextRentDay = game.Day % 30 == 0 ? game.Day + 30 : (game.Day / 30 + 1) * 30;
            CompanyFinanceSnapshot(out _, out _, out _, out int expectedBalance);
            int cashAfterFixedCosts = game.Resources - payroll - rent - interest;

            var forecast = Section("향후 30일 자금 일정", "확정 지출과 미확정 유입을 구분한 단순 전망입니다.");
            var timeline = Box("forecast-grid");
            timeline.Add(ForecastCard("현재", $"D{game.Day}", MilestoneSimulation.Woon(game.Resources), "보유 현금", "accent"));
            timeline.Add(ForecastCard("급여 지급", $"D{nextPayrollDay}", "-" + MilestoneSimulation.Woon(payroll), $"재직 {game.ActiveEmployees}명", "error"));
            timeline.Add(ForecastCard("임대료 · 이자", $"D{nextRentDay}", "-" + MilestoneSimulation.Woon(rent + interest), $"임대료 {MilestoneSimulation.Woon(rent)} · 이자 {MilestoneSimulation.Woon(interest)}", "warning"));
            timeline.Add(ForecastCard("확정비용 반영 후", "30일 전망", MilestoneSimulation.Woon(cashAfterFixedCosts), "신규 매출 제외", cashAfterFixedCosts >= 0 ? "neutral" : "error"));
            timeline.Add(ForecastCard("계약 잔금 포함 시", "미확정", MilestoneSimulation.Woon(cashAfterFixedCosts + expectedBalance), $"예상 유입 +{MilestoneSimulation.Woon(expectedBalance)}", "success"));
            forecast.Add(timeline);

            var upcoming = Box("upcoming-list");
            if (company.Pending != null)
                upcoming.Add(UpcomingRow($"D{company.Pending.Expires}", "사업 기회 응답 기한", game.CompanyOpportunityName(company.Pending), "warning"));
            if (company.MovingTo >= 0)
                upcoming.Add(UpcomingRow($"D{company.MoveCompleteDay}", "사업장 이전 완료", game.CompanyRules.Offices[company.MovingTo].Name, "accent"));

            WorkGroup nearest = null;
            foreach (WorkGroup group in game.Groups)
                if (group != null && !string.IsNullOrEmpty(group.CompanyOpportunityId) &&
                    group.State != WorkState.Complete && group.State != WorkState.Failed &&
                    (nearest == null || group.HardDeadline < nearest.HardDeadline)) nearest = group;
            if (nearest != null)
                upcoming.Add(UpcomingRow($"D{nearest.HardDeadline}", "가장 가까운 업무 마감", nearest.Name + " · 잔금 " + MilestoneSimulation.Woon(Math.Max(0, nearest.RewardCredits)), "neutral"));

            upcoming.Add(UpcomingRow($"D{Math.Max(game.Day, company.NextOpportunityDay)} 이후", "시장 기회 판정", "조건 충족 시 신규 제안 · 발생 보장 없음", "neutral"));
            forecast.Add(Text("다가오는 운영 일정", "eyebrow"));
            forecast.Add(upcoming);
            return forecast;
        }

        private static VisualElement ForecastCard(string title, string timing, string value, string detail, string intent)
        {
            var card = Box("forecast-card");
            card.Add(Badge(timing, intent));
            card.Add(Text(value, "forecast-value"));
            card.Add(Text(title, "summary-title"));
            card.Add(Text(detail, "caption"));
            return card;
        }

        private static VisualElement UpcomingRow(string timing, string title, string detail, string intent)
        {
            var row = Box("upcoming-row");
            row.Add(Badge(timing, intent));
            var copy = Box("upcoming-copy");
            copy.Add(Text(title, "summary-title"));
            copy.Add(Text(detail, "muted"));
            row.Add(copy);
            return row;
        }

        private void BuildCompanyFinance()
        {
            CompanyState company = game.Company;
            var summary = Section("월간 재무 요약", "확정 실적과 미확정 계약 잔금을 분리했습니다.");
            AddMonthlyFinanceSummary(summary);
            pageContent.Add(summary);
            pageContent.Add(BuildCompanyForecast());

            var funding = Section("자금 조달 및 상환", $"현재 채무 {MilestoneSimulation.Woon(company.Debt)} · 미지급 {MilestoneSimulation.Woon(company.Payable)}");
            var actions = Box("management-actions");
            CompanyAction(actions, "대출 조달", () => { if (game.CompanyLoan()) SaveAndRefresh("overview"); }, company.Debt < game.CompanyRules.LoanAmount * 3);
            CompanyAction(actions, "대출 상환", () => { if (game.RepayCompanyLoan()) SaveAndRefresh("overview"); }, company.Debt > 0 && game.Resources > 0);
            funding.Add(actions);
            pageContent.Add(funding);
            pageContent.Add(BuildFinancialTrend());

            var ledger = Section("최근 거래 원장", "수입·지출과 거래 후 현금 잔액을 분리해 표시합니다.");
            var header = Box("ledger-row");
            Label headerDescription = Text("일자 / 구분", "eyebrow");
            Label headerAmount = Text("거래 금액", "eyebrow");
            Label headerBalance = Text("현금 잔액", "eyebrow");
            headerDescription.AddToClassList("ledger-description");
            headerAmount.AddToClassList("ledger-amount");
            headerBalance.AddToClassList("ledger-balance");
            header.Add(headerDescription);
            header.Add(headerAmount);
            header.Add(headerBalance);
            ledger.Add(header);
            for (int i = company.Ledger.Count - 1; i >= Math.Max(0, company.Ledger.Count - 16); i--)
            {
                CompanyLedgerEntry entry = company.Ledger[i];
                var row = Box("ledger-row");
                Label description = Text($"D{entry.Day} · {entry.Category}", "body");
                Label amount = Text((entry.Amount > 0 ? "+" : string.Empty) + MilestoneSimulation.Woon(entry.Amount), entry.Amount >= 0 ? "success-text" : "error-text");
                Label balance = Text(MilestoneSimulation.Woon(entry.Cash), "body");
                description.AddToClassList("ledger-description");
                amount.AddToClassList("ledger-amount");
                balance.AddToClassList("ledger-balance");
                row.Add(description);
                row.Add(amount);
                row.Add(balance);
                ledger.Add(row);
            }
            if (company.Ledger.Count == 0) ledger.Add(Empty("아직 기록된 거래가 없습니다."));
            pageContent.Add(ledger);
        }

        private void BuildCompanyOperations()
        {
            CompanyState company = game.Company;
            CompanyOffice currentOffice = game.CompanyRules.Offices[company.Office];
            var office = Section("사업장 · 고정비", $"현재 {currentOffice.Name} · {game.ActiveEmployees}/{currentOffice.Capacity}명 · 월 {MilestoneSimulation.Woon(currentOffice.Rent)}");
            for (int i = 0; i < game.CompanyRules.Offices.Length; i++)
            {
                int target = i;
                CompanyOffice definition = game.CompanyRules.Offices[i];
                var row = Box("management-option-row");
                var copy = Box("management-option-copy");
                copy.Add(Text(definition.Name, "summary-title"));
                copy.Add(Text($"수용 {definition.Capacity}명 · 월세 {MilestoneSimulation.Woon(definition.Rent)} · 이전비 {MilestoneSimulation.Woon(definition.MoveCost)} · {definition.MoveDays}일", "muted"));
                row.Add(copy);
                Button move = ActionButton(i == company.Office ? "현재 사업장" : company.MovingTo == i ? $"D{company.MoveCompleteDay} 이전 예정" : "이전하기", i == company.Office ? "primary" : "secondary");
                move.SetEnabled(i != company.Office && company.MovingTo < 0 && game.Resources >= definition.MoveCost && game.ActiveEmployees <= definition.Capacity);
                move.clicked += () => { if (game.MoveCompanyOffice(target)) SaveAndRefresh("overview"); };
                row.Add(move);
                office.Add(row);
            }
            pageContent.Add(office);

            var training = Section("조직 · 직원 교육", $"재직 {game.ActiveEmployees}명 · 월 급여 {MilestoneSimulation.Woon(game.TotalPayroll())} · 교육비 {MilestoneSimulation.Woon(game.CompanyRules.TrainingCost)}");
            foreach (CrewMember member in game.Crew)
                if (!member.Departed)
                {
                    CrewMember selected = member;
                    var row = Box("management-option-row");
                    var copy = Box("management-option-copy");
                    copy.Add(Text(member.Name + " · " + RoleLabel(member.Specialty), "summary-title"));
                    copy.Add(Text($"월 급여 {MilestoneSimulation.Woon(game.CurrentBaseSalary(member))} · 숙련 {member.Skill} · 경험 {member.Experience}", "muted"));
                    row.Add(copy);
                    Button educate = ActionButton("교육 시작", "secondary");
                    educate.SetEnabled(game.Resources >= game.CompanyRules.TrainingCost);
                    educate.clicked += () => { if (game.TrainEmployee(selected.Id)) SaveAndRefresh("overview"); };
                    row.Add(educate);
                    training.Add(row);
                }
            pageContent.Add(training);

            pageContent.Add(Text("서비스 포트폴리오", "section-title"));
            var portfolio = Box("card-grid");
            foreach (CompanyService service in company.Services)
            {
                CompanyService selected = service;
                CompanyIndustry industry = game.CompanyRules.Industries[service.Industry];
                int nextWeeklyDay = game.Day % 7 == 0 ? game.Day + 7 : (game.Day / 7 + 1) * 7;
                string stageForecast = service.Stage == CompanyServiceStage.Growth ? $"D{service.LaunchDay + 60} 이후 성숙 검토" :
                    service.Stage == CompanyServiceStage.Mature ? $"D{service.LaunchDay + 180} 이후 쇠퇴 검토" :
                    service.Stage == CompanyServiceStage.Decline ? "쇠퇴 · 종료 또는 개선 판단 필요" : "운영 종료";
                var card = Section(industry.Service, $"{industry.BusinessModel} · {service.Stage} · 다음 결산 D{nextWeeklyDay}");
                card.Add(Text($"고객 {service.Customers} · 이탈 {service.Churn} · 품질 {service.Quality}% · 브랜드 {service.Brand}", "body"));
                card.Add(Text($"주간 매출 {MilestoneSimulation.Woon(service.Revenue)} · 비용 {MilestoneSimulation.Woon(service.Costs)} · 손익 {MilestoneSimulation.Woon(service.Revenue - service.Costs)}", "summary-title"));
                card.Add(Text(stageForecast, "muted"));
                var actions = Box("management-actions");
                CompanyAction(actions, "품질 개선 · " + MilestoneSimulation.Woon(game.CompanyRules.MaintenanceCost), () => { if (game.MaintainCompanyService(selected.Id)) SaveAndRefresh("overview"); }, service.Stage != CompanyServiceStage.Closed && game.Resources >= game.CompanyRules.MaintenanceCost);
                CompanyAction(actions, "마케팅 · " + MilestoneSimulation.Woon(game.CompanyRules.MarketingCost), () => { if (game.MarketCompanyService(selected.Id)) SaveAndRefresh("overview"); }, service.Stage != CompanyServiceStage.Closed && game.Resources >= game.CompanyRules.MarketingCost && service.Brand < 50);
                CompanyAction(actions, "서비스 종료", () => { if (game.CloseCompanyService(selected.Id)) SaveAndRefresh("overview"); }, service.Stage != CompanyServiceStage.Closed);
                card.Add(actions);
                portfolio.Add(card);
            }
            if (company.Services.Count == 0) portfolio.Add(Empty("운영 중인 서비스가 없습니다. 시장 기회에서 자체 서비스 개발 기회를 확보하세요."));
            pageContent.Add(portfolio);
        }

        private void BuildCompanyHistory()
        {
            CompanyState company = game.Company;
            var history = Section("기업 연대기", "경영 사건 및 주간 실적");
            for (int i = company.History.Count - 1; i >= Math.Max(0, company.History.Count - 8); i--)
            {
                CompanyHistoryEntry entry = company.History[i];
                history.Add(Text($"D{entry.Day} · {entry.Description} · {MilestoneSimulation.Woon(entry.Value)} · {entry.Employees}명", "body"));
            }
            CompanyAction(history, "기업 매각 (엑싯)", () => ConfirmCompanyEnd("엑싯"));
            CompanyAction(history, "자발적 청산", () => ConfirmCompanyEnd("청산"));
            pageContent.Add(history);
        }

        private VisualElement BuildFinancialTrend()
        {
            int periods = Math.Max(1, Math.Min(8, (game.Day - 1) / 7 + 1));
            int firstDay = Math.Max(1, game.Day - periods * 7 + 1);
            var revenue = new int[periods];
            var costs = new int[periods];
            var closingCash = new int[periods];
            var hasCash = new bool[periods];
            foreach (CompanyLedgerEntry entry in game.Company.Ledger)
            {
                if (entry.Day < firstDay || entry.Day > game.Day) continue;
                int period = Math.Max(0, Math.Min(periods - 1, (entry.Day - firstDay) / 7));
                if (entry.Amount > 0 && (entry.Category.StartsWith("서비스 매출", StringComparison.Ordinal) ||
                    entry.Category.StartsWith("업무 완료 수입", StringComparison.Ordinal)))
                    revenue[period] += entry.Amount;
                else if (entry.Amount < 0 && entry.Category != "대출 상환" && entry.Category != "미지급액 상환")
                    costs[period] -= entry.Amount;
                closingCash[period] = entry.Cash;
                hasCash[period] = true;
            }
            int previousCash = game.Company.Ledger.Count > 0 ? game.Company.Ledger[0].Cash : game.Resources;
            int maximum = 1;
            int maximumCash = 1;
            for (int i = 0; i < periods; i++)
            {
                if (!hasCash[i]) closingCash[i] = previousCash;
                previousCash = closingCash[i];
                maximum = Math.Max(maximum, Math.Max(revenue[i], costs[i]));
                maximumCash = Math.Max(maximumCash, Math.Max(0, closingCash[i]));
            }
            closingCash[periods - 1] = game.Resources;
            maximumCash = Math.Max(maximumCash, Math.Max(0, game.Resources));

            var chart = Section("최근 8주 재무 추이", "막대는 주간 영업 매출·비용, 아래 차트는 주말 현금 잔액입니다. 두 차트는 서로 다른 축을 사용합니다.");
            var legend = Box("finance-chart-legend");
            legend.Add(Badge("매출", "success"));
            legend.Add(Badge("비용", "warning"));
            chart.Add(legend);

            var flowChart = Box("finance-column-chart");
            for (int i = 0; i < periods; i++)
            {
                int start = firstDay + i * 7;
                int end = Math.Min(game.Day, start + 6);
                var column = Box("finance-week-column");
                var values = Box("finance-week-values");
                values.Add(Text(MilestoneSimulation.Woon(revenue[i]), "finance-value-success"));
                values.Add(Text(MilestoneSimulation.Woon(costs[i]), "finance-value-warning"));
                column.Add(values);
                var bars = Box("finance-column-bars");
                var revenueBar = Box("finance-column-bar");
                revenueBar.AddToClassList("is-revenue");
                revenueBar.style.height = Math.Max(4, revenue[i] * 112 / maximum);
                var costBar = Box("finance-column-bar");
                costBar.AddToClassList("is-cost");
                costBar.style.height = Math.Max(4, costs[i] * 112 / maximum);
                bars.Add(revenueBar);
                bars.Add(costBar);
                column.Add(bars);
                column.Add(Text($"D{start}–{end}", "finance-axis-label"));
                flowChart.Add(column);
            }
            chart.Add(flowChart);

            chart.Add(Text("주말 현금 잔액", "eyebrow"));
            var cashChart = Box("finance-cash-chart");
            for (int i = 0; i < periods; i++)
            {
                int start = firstDay + i * 7;
                int end = Math.Min(game.Day, start + 6);
                var column = Box("finance-cash-column");
                column.Add(Text(MilestoneSimulation.Woon(closingCash[i]), "finance-cash-value"));
                var cashBar = Box("finance-cash-bar");
                cashBar.style.height = Math.Max(4, Math.Max(0, closingCash[i]) * 68 / maximumCash);
                column.Add(cashBar);
                column.Add(Text($"D{start}–{end}", "finance-axis-label"));
                cashChart.Add(column);
            }
            chart.Add(cashChart);
            return chart;
        }

        private void AddMonthlyFinanceSummary(VisualElement finance)
        {
            int monthStart = (game.Day - 1) / 30 * 30 + 1;
            CompanyFinanceSnapshot(out int income, out int spending, out int fixedCost, out int expectedBalance);

            var metrics = Box("metric-grid");
            metrics.Add(Metric("이번 달 확정 수입", MilestoneSimulation.Woon(income), $"D{monthStart}–{game.Day}"));
            metrics.Add(Metric("이번 달 발생 비용", MilestoneSimulation.Woon(spending), $"D{monthStart}–{game.Day}"));
            metrics.Add(Metric("월 고정비", MilestoneSimulation.Woon(fixedCost), "급여 + 임대료 + 이자"));
            metrics.Add(Metric("이번 달 예상 잔금", MilestoneSimulation.Woon(expectedBalance), "진행 중 계약 · 미확정"));
            finance.Add(metrics);
        }

        private void CompanyFinanceSnapshot(out int income, out int spending, out int fixedCost, out int expectedBalance)
        {
            int monthStart = (game.Day - 1) / 30 * 30 + 1;
            int monthEnd = monthStart + 29;
            income = 0;
            spending = 0;
            foreach (CompanyLedgerEntry entry in game.Company.Ledger)
            {
                if (entry.Day < monthStart || entry.Day > game.Day) continue;
                if (entry.Amount > 0 && (entry.Category.StartsWith("서비스 매출", StringComparison.Ordinal) ||
                    entry.Category.StartsWith("업무 완료 수입", StringComparison.Ordinal))) income += entry.Amount;
                if (entry.Amount < 0 && entry.Category != "대출 상환" && entry.Category != "미지급액 상환") spending -= entry.Amount;
            }

            int payroll = 0;
            foreach (CrewMember employee in game.Crew)
                if (!employee.Departed) payroll += game.CurrentBaseSalary(employee);
            fixedCost = game.CompanyRules.Offices[game.Company.Office].Rent + payroll +
                (game.Company.Debt > 0 ? Math.Max(1, game.Company.Debt / 20) : 0);

            expectedBalance = 0;
            foreach (WorkGroup group in game.Groups)
                if (group != null && !string.IsNullOrEmpty(group.CompanyOpportunityId) &&
                    !group.RewardClaimed && group.State != WorkState.Complete && group.State != WorkState.Failed &&
                    group.HardDeadline <= monthEnd)
                    expectedBalance += Math.Max(0, group.RewardCredits);
        }

        private void ShowCompanyOpportunity()
        {
            CompanyOpportunity opportunity = game.Company.Pending;
            string popupName = "opportunity-" + opportunity.Id;
            if (modalHost.Q<VisualElement>(popupName) != null || HasOpenPopup()) return;
            if (companySpeedMenu != null) companySpeedMenu.style.display = DisplayStyle.None;
            var overlay = Box("modal-overlay");
            overlay.name = popupName;
            var dialog = Section("사업 기회", game.CompanyOpportunityName(opportunity));
            string source = opportunity.Source == CompanyOpportunitySource.InternalPlan ? "내부 기획" : "외부 제안";
            string projectTerms = opportunity.PlannedDurationDays > 0
                ? $" · 규모 {opportunity.Scale}단계 · 예상 {opportunity.PlannedDurationDays}일 · 요구 생산력 {opportunity.RequiredCapacity}"
                : string.Empty;
            dialog.Add(Text($"{source} · {game.CompanyRules.Industries[opportunity.Industry].Name} · 시장 수요 {opportunity.MarketDemand}{projectTerms} · 비용 {MilestoneSimulation.Woon(opportunity.Cost)} · 보상/조달 {MilestoneSimulation.Woon(opportunity.Reward)}", "body"));
            if (!string.IsNullOrEmpty(opportunity.SponsorAttribution)) dialog.Add(Text("협업 콘텐츠 · " + opportunity.SponsorAttribution, "caption"));
            if (opportunity.Kind == CompanyOpportunityKind.Investment) dialog.Add(Text("투자 수락 시 창업자 지분 20% 상대 희석", "body"));
            CompanyAction(dialog, "수락", () => { if (game.DecideCompanyOpportunity(true)) { ClosePopup(overlay); SaveAndRefresh(activePage); } },
                game.Resources >= opportunity.Cost && (opportunity.Kind != CompanyOpportunityKind.Loan || game.Company.Debt < game.CompanyRules.LoanAmount * 3));
            CompanyAction(dialog, "거절", () => { game.DecideCompanyOpportunity(false); ClosePopup(overlay); SaveAndRefresh(activePage); });
            ShowModal(overlay, dialog);
        }

        private void BuildCompanyOpportunities()
        {
            SetPageHeader("MARKET OPPORTUNITIES", "시장과 사업 기회");
            CompanyState company = game.Company;
            var timing = Section("기회 일정", "기회는 시장·경쟁·기업 역량 조건을 다시 판정하므로 발생이 보장되지 않습니다.");
            timing.Add(UpcomingRow($"D{Math.Max(game.Day, company.NextOpportunityDay)} 이후", "다음 시장 기회 판정", company.Pending == null ? "신규 제안 조건 확인 예정" : "현재 제안 응답 후 다음 판정", "neutral"));
            if (company.Pending != null)
                timing.Add(UpcomingRow($"D{company.Pending.Expires}", "현재 제안 응답 기한", game.CompanyOpportunityName(company.Pending) + " · 예상 " + MilestoneSimulation.Woon(company.Pending.Reward), "warning"));
            pageContent.Add(timing);

            pageContent.Add(Text("산업 · 기술 현황", "section-title"));
            var markets = Box("card-grid");
            for (int i = 0; i < game.CompanyRules.Industries.Length; i++)
            {
                CompanyIndustry industry = game.CompanyRules.Industries[i];
                string phase = company.EconomyDirection[i] > 0 ? "확장" : "수축";
                int nextMarketSize = company.MarketSize[i] + Math.Max(1, company.MarketSize[i] * industry.WeeklyGrowthPermille / 1000);
                var market = Section(industry.Name, $"현재 {phase} 국면 · 경기 {company.Economy[i]} · 경쟁 {company.Competition[i]}");
                market.Add(Text($"수요 {company.Market[i]} · 장기시장 {company.MarketSize[i]} · 다음 주 기준 {nextMarketSize} (+{nextMarketSize - company.MarketSize[i]})", "summary-title"));
                market.Add(Text("경기 충격과 경쟁 변화는 전망에서 제외", "caption"));
                market.Add(DashboardBar("산업 경험", Math.Min(100, company.Experience[i] * 10), company.Experience[i].ToString(), "success"));
                market.Add(DashboardBar("완료 포트폴리오", Math.Min(100, company.Portfolio[i] * 10), company.Portfolio[i].ToString(), "success"));
                market.Add(DashboardBar(industry.Technology, Math.Min(100, company.Technology[i] * 10), company.Technology[i].ToString(), "accent"));
                market.Add(Text($"기회 상대지수  외부 {game.CompanyOpportunityFieldWeight(i, CompanyOpportunitySource.ExternalOffer)} · 내부 기획 {game.CompanyOpportunityFieldWeight(i, CompanyOpportunitySource.InternalPlan)}", "caption"));
                market.Add(Text($"외주  {industry.Contract}", "body"));
                market.Add(Text($"서비스  {industry.Service} · {industry.BusinessModel}", "body"));
                market.Add(Text($"연구  {industry.Technology}", "body"));
                markets.Add(market);
            }
            pageContent.Add(markets);
        }

        private void ConfirmCompanyEnd(string reason)
        {
            var overlay = Box("modal-overlay");
            var dialog = Section("기업 운영 종료", reason + " 후 회차 기록을 남깁니다.");
            CompanyAction(dialog, "확정", () => { game.EndCompany(reason); ClosePopup(overlay); SaveAndRefresh("overview"); });
            CompanyAction(dialog, "취소", () => ClosePopup(overlay));
            ShowModal(overlay, dialog);
        }

        private CompanyRunRecord SaveCompanyRecord()
        {
            CompanyState company = game.Company;
            foreach (CompanyRunRecord previous in companyProfile.Records) if (previous.RunId == company.RunId) return previous;
            var record = new CompanyRunRecord { RunId = company.RunId, Name = company.Name,
                Title = company.Name + " #" + company.RunId, Days = game.Day, EndReason = company.EndReason,
                Value = game.CompanyValue, Cash = game.Resources, Debt = company.Debt + company.Payable,
                ExitProceeds = company.ExitProceeds, FounderShare = company.FounderShare, PeakEmployees = company.PeakEmployees,
                Seed = company.Seed, UsedCard = company.UsedCard, History = company.History };
            record.PlaySeconds = company.PlaySeconds;
            companyProfile.Records.Add(record);
            companyProfile.LifetimePlaySeconds += record.PlaySeconds;
            if (company.EndReason != "중단")
            {
                companyProfile.Currency++;
                companyProfile.FirstClientCards++;
                foreach (int technology in company.Technology) if (technology > 0) { companyProfile.ResearchCards++; break; }
            }
            ProjectWSaveStore.SaveCompanyMeta(companyProfile);
            return record;
        }

        private void ShowCompanyEnd()
        {
            if (modalHost.Q<VisualElement>("company-end") != null) return;
            CompanyRunRecord record = SaveCompanyRecord();
            modalHost.Clear();
            var overlay = Box("modal-overlay");
            overlay.name = "company-end";
            var dialog = Section("기업 운영 종료 · " + record.EndReason, $"{record.Days}일 · 기업가치 {MilestoneSimulation.Woon(record.Value)} · 창업자 수령액 {MilestoneSimulation.Woon(record.ExitProceeds)}");
            CompanyAction(dialog, record.Displayed ? "전시 해제" : "명예의 전당에 전시", () =>
            { record.Displayed = !record.Displayed; ProjectWSaveStore.SaveCompanyMeta(companyProfile); ClosePopup(overlay); ShowCompanyEnd(); });
            CompanyAction(dialog, "새 기업 창업", () => StartNextCompany(null));
            CompanyAction(dialog, "첫 거래처 운명으로 창업", () => StartNextCompany("첫 거래처"), companyProfile.FirstClientCards > 0 && companyProfile.Currency > 0);
            CompanyAction(dialog, "연구실의 운명으로 창업", () => StartNextCompany("연구실의 인연"), companyProfile.ResearchCards > 0 && companyProfile.Currency > 0);
            ShowModal(overlay, dialog);
        }

        private void StartNextCompany(string card)
        {
            if (companyProfile.PendingRunId > 0) return;
            if (card == "첫 거래처" && (companyProfile.FirstClientCards <= 0 || companyProfile.Currency <= 0)) return;
            if (card == "연구실의 인연" && (companyProfile.ResearchCards <= 0 || companyProfile.Currency <= 0)) return;
            companyProfile.PendingRunId = companyProfile.NextRunId++;
            companyProfile.PendingCard = card;
            if (card == "첫 거래처") { companyProfile.FirstClientCards--; companyProfile.Currency--; }
            if (card == "연구실의 인연") { companyProfile.ResearchCards--; companyProfile.Currency--; }
            if (!ProjectWSaveStore.SaveCompanyMeta(companyProfile)) { companyProfile = ProjectWSaveStore.LoadCompanyMeta(); return; }
            RestorePendingCompanyStart();
            simulationPaused = false;
            simulationSpeed = 1;
            simulatedDayElapsed = 0;
            lastAutomationUpdateAt = Time.unscaledTime;
            modalHost.Clear();
            notifications.Clear();
            ResetNotificationTracking();
            game.SetAutomaticOperations(true);
            SaveAndRefresh("overview");
        }

        private void RestorePendingCompanyStart()
        {
            int runId = companyProfile.PendingRunId;
            string card = companyProfile.PendingCard;
            game = new MilestoneSimulation(runId * 731);
            game.Company.RunId = runId;
            game.Company.Name = "W Studio " + game.Company.RunId;
            game.Company.UsedCard = card;
            if (card == "첫 거래처") game.GrantFirstClientOpportunity();
            if (card == "연구실의 인연") game.Company.Technology[0] = 1;
            if (ProjectWSaveStore.SaveCampaign(CampaignSaveKey, game.CreateSnapshot())) ClearPendingCompanyStart();
        }

        private void ClearPendingCompanyStart()
        {
            companyProfile.PendingRunId = 0;
            companyProfile.PendingCard = null;
            ProjectWSaveStore.SaveCompanyMeta(companyProfile);
        }

        private void ShowCompanyHall()
        {
            var overlay = Box("modal-overlay");
            var dialog = Section("명예의 전당", $"회차 {companyProfile.Records.Count} · 누적 {companyProfile.LifetimePlaySeconds / 60:0}분 · 메타 재화 {companyProfile.Currency} · 첫 거래처 {companyProfile.FirstClientCards} · 연구실 {companyProfile.ResearchCards}");
            var scroll = new ScrollView(ScrollViewMode.Vertical);
            foreach (CompanyRunRecord record in companyProfile.Records)
            {
                CompanyRunRecord selected = record;
                scroll.Add(Text($"{record.Title} · {record.EndReason} · {record.Days}일 · 실제 {record.PlaySeconds / 60:0}분 · {MilestoneSimulation.Woon(record.Value)}", "body"));
                CompanyAction(scroll, record.Displayed ? "전시 해제" : "전시", () => { selected.Displayed = !selected.Displayed; ProjectWSaveStore.SaveCompanyMeta(companyProfile); ClosePopup(overlay); ShowCompanyHall(); });
                if (record.Displayed)
                {
                    var title = new TextField("전시 제목") { value = record.Title };
                    var description = new TextField("전시 설명") { value = record.Description ?? string.Empty };
                    scroll.Add(title);
                    scroll.Add(description);
                    CompanyAction(scroll, "전시 정보 저장", () =>
                    { selected.Title = string.IsNullOrWhiteSpace(title.value) ? selected.Name : title.value; selected.Description = description.value; ProjectWSaveStore.SaveCompanyMeta(companyProfile); });
                    CompanyAction(scroll, "전시 순서 위로", () =>
                    {
                        int index = companyProfile.Records.IndexOf(selected);
                        if (index <= 0) return;
                        companyProfile.Records[index] = companyProfile.Records[index - 1];
                        companyProfile.Records[index - 1] = selected;
                        ProjectWSaveStore.SaveCompanyMeta(companyProfile);
                        ClosePopup(overlay); ShowCompanyHall();
                    });
                }
                foreach (CompanyHistoryEntry entry in record.History)
                    if (record.Displayed) scroll.Add(Text($"D{entry.Day} · {entry.Description} · 현금 {MilestoneSimulation.Woon(entry.Cash)} · 매출 {MilestoneSimulation.Woon(entry.Revenue)} · 비용 {MilestoneSimulation.Woon(entry.Costs)} · {entry.Employees}명", "muted"));
            }
            dialog.Add(scroll);
            CompanyAction(dialog, "닫기", () => ClosePopup(overlay));
            ShowModal(overlay, dialog);
        }

        private void ShowFateCollection()
        {
            var overlay = Box("modal-overlay");
            string current = string.IsNullOrEmpty(game.Company.UsedCard) ? "없음" :
                game.Company.UsedCard == "첫 거래처" ? "첫 거래처 운명" :
                game.Company.UsedCard == "연구실의 인연" ? "연구실의 운명" : game.Company.UsedCard;
            var dialog = Section("운명", $"이번 창업에 적용된 운명: {current} · 운명 재화 {companyProfile.Currency}");
            var scroll = new ScrollView(ScrollViewMode.Vertical);
            scroll.Add(Text("운명은 회차를 마치며 발견하고, 다음 기업을 창업할 때 한 번 소비하는 시작 조건입니다.", "body"));

            var firstClient = Box("summary-row");
            firstClient.Add(Text("첫 거래처", "summary-title"));
            firstClient.Add(Badge(companyProfile.FirstClientCards > 0 ? $"{companyProfile.FirstClientCards}장" : "미보유", companyProfile.FirstClientCards > 0 ? "success" : "neutral"));
            firstClient.Add(Text("새 기업이 첫 외주 계약 기회를 보유한 상태로 시작합니다.", "muted"));
            scroll.Add(firstClient);

            var laboratory = Box("summary-row");
            laboratory.Add(Text("연구실의 운명", "summary-title"));
            laboratory.Add(Badge(companyProfile.ResearchCards > 0 ? $"{companyProfile.ResearchCards}장" : "미보유", companyProfile.ResearchCards > 0 ? "success" : "neutral"));
            laboratory.Add(Text("새 기업이 커머스 기술 1단계를 보유한 상태로 시작합니다.", "muted"));
            scroll.Add(laboratory);

            if (game.Company.Ended)
            {
                CompanyAction(scroll, "첫 거래처 운명으로 창업", () => StartNextCompany("첫 거래처"), companyProfile.FirstClientCards > 0 && companyProfile.Currency > 0);
                CompanyAction(scroll, "연구실의 운명으로 창업", () => StartNextCompany("연구실의 인연"), companyProfile.ResearchCards > 0 && companyProfile.Currency > 0);
            }
            else scroll.Add(Text("현재 회차가 끝나면 보유한 운명을 다음 창업에 사용할 수 있습니다.", "caption"));

            dialog.Add(scroll);
            CompanyAction(dialog, "닫기", () => ClosePopup(overlay));
            ShowModal(overlay, dialog);
        }

        private void TrackCompanyPlayTime(float now)
        {
            float elapsed = Math.Max(0, now - companyPlayClock);
            companyPlayClock = now;
            if (game != null && game.IsCompany && !game.IsLost && !companyAppPaused && desktopScreen != null && desktopScreen.style.display == DisplayStyle.Flex && elapsed <= 2f)
                game.Company.PlaySeconds += elapsed;
        }

        private void OnApplicationPause(bool paused)
        {
            companyAppPaused = paused;
            companyPlayClock = Time.unscaledTime;
            if (paused && game != null && game.IsCompany) ProjectWSaveStore.SaveCampaign(CampaignSaveKey, game.CreateSnapshot());
        }
    }
}
