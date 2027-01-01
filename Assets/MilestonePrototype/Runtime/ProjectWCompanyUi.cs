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
        private int financeView;
        private int operationsView;
        private string companyOverviewSection = "dashboard";

        private void InitializeCompanyProfile()
        {
            if (!game.IsCompany) return;
            companyProfile = ProjectWSaveStore.LoadCompanyMeta();
            RememberStoryFates();
            companyPlayClock = Time.unscaledTime;
            if (companyProfile.PendingRunId > 0)
            {
                if (game.Company.RunId != companyProfile.PendingRunId) RestorePendingCompanyStart();
                else ClearPendingCompanyStart();
            }
            if (game.Company.RunId == 0)
            {
                game.Company.ChoosingTeam = true;
                game.Company.RunId = companyProfile.NextRunId++;
                game.Company.Seed = game.Company.RunId * 731;
                game.Company.RandomState = game.Company.Seed;
                game.Company.CalendarOffset = GameCalendar.StartOffset(game.Company.Seed);
                game.InitializeStoryPool();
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
            AddBoilingLine(companySpeedMenu, BoilingLineMode.Frame, "boiling-line-frame", 1.35f, 1.5f);
            foreach (int speed in new[] { 1, 2, 4, 8, 0 })
            {
                int selectedSpeed = speed;
                bool selected = speed == 0 ? simulationPaused : !simulationPaused && simulationSpeed == speed;
                Button choice = ActionButton((selected ? "✓ " : "") + (speed == 0 ? "일시정지" : speed + "×"), "secondary");
                choice.clicked += () =>
                {
                    ChangeSimulationSpeed(selectedSpeed == 0 ? simulationSpeed : selectedSpeed, selectedSpeed == 0);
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
            (deskTabs ?? pageContent).Add(BuildCompanySectionNavigation());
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
            tab.clicked += () => OpenManagement(section);
            navigation.Add(tab);
        }

        private void BuildCompanyDashboard()
        {
            AddPolicySummary();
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

            var desk = Box("card-grid");
            var cash = Section(company.Name, game.CompanyRules.Offices[company.Office].Name +
                $" · 재직 {game.ActiveEmployees} / {game.CompanyCapacity}명");
            cash.AddToClassList("studio-office");
            cash.Add(Box("studio-skyline"));
            cash.Add(Text($"{game.CompanyYears + 1}년 차 · {MilestoneSimulation.PhaseName(game.BusinessPhase)} 단계 · 인맥 {company.Connections}명", "body"));
            cash.Add(Text(MilestoneSimulation.Woon(game.Resources), "metric-value"));
            cash.Add(Text($"{game.Date(game.NextPayrollDay)} 급여 · {MilestoneSimulation.Woon(game.TotalPayroll())}", "body"));
            var shortcuts = Box("management-actions");
            CompanyAction(shortcuts, "자금 일정", () => { financeView = 0; OpenManagement("finance"); });
            CompanyAction(shortcuts, "연구 포트폴리오", () => Navigate("codex"));
            CompanyAction(shortcuts, "사업 운영", () => OpenManagement("operations"));
            CompanyAction(shortcuts, "운명 도감", ShowFateCollection);
            cash.Add(shortcuts);
            desk.Add(cash);
            desk.Add(BuildDecisionNote());
            pageContent.Add(desk);
            AddContractDesk();

            pageContent.Add(Text("현재 경영상태", "section-title"));
            var grid = Box("metric-grid");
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
            position.Add(Text("실적 " + MilestoneSimulation.Woon(game.OperatingValue) + " · 기대 " +
                MilestoneSimulation.Woon(game.ExpectationValue) + " · 누적 투자 " + MilestoneSimulation.Woon(company.Raised), "muted"));
            position.Add(Text($"창업자 지분  {company.FounderShare}% · 예상 귀속가치 {MilestoneSimulation.Woon(game.CompanyValue * company.FounderShare / 100)}", "muted"));
            panels.Add(position);

            var capacity = Section("운영 여력", "인력 수용력과 서비스 운영 상태입니다.");
            capacity.Add(DashboardBar("사업장 수용률", game.ActiveEmployees * 100 / Math.Max(1, game.CompanyCapacity), $"{game.ActiveEmployees} / {game.CompanyCapacity}명", game.ActiveEmployees >= game.CompanyCapacity ? "warning" : "accent"));
            int activeServices = 0;
            foreach (CompanyService service in company.Services) if (service.Stage != CompanyServiceStage.Closed) activeServices++;
            capacity.Add(Text($"{game.CompanyRules.Offices[company.Office].Name} · 운영 서비스 {activeServices}개", "summary-title"));
            capacity.Add(Text(company.MovingTo >= 0 ? $"{game.Date(company.MoveCompleteDay)} 사업장 이전 완료 예정" : "진행 중인 사업장 이전 없음", "muted"));
            panels.Add(capacity);
            pageContent.Add(panels);
        }

        private void OpenManagement(string section)
        {
            if (deskScroll != null) deskScroll.scrollOffset = new Vector2(0f, 0f);
            companyOverviewSection = section;
            Navigate("overview");
        }

        private VisualElement BuildDecisionNote()
        {
            CompanyState company = game.Company;
            WorkGroup nearest = ProjectWUiProjection.NearestCompanyWork(game);
            MailEvent urgent = null;
            foreach (MailEvent mail in game.Mail)
                if (game.IsMailVisibleInInbox(mail) && !mail.Read && mail.IsCritical && !mail.Resolved)
                { urgent = mail; break; }

            var note = Section("오늘의 확인 사항", null);
            note.AddToClassList("desk-note");
            if (company.Pending != null)
            {
                note.Add(Badge($"{game.Date(company.Pending.Expires)} 응답 마감", "warning"));
                AddClientMark(note, company.Pending.ClientId);
                note.Add(Text(game.CompanyOpportunityName(company.Pending), "body"));
                CompanyAction(note, "기회 검토", ShowCompanyOpportunity);
            }
            else if (company.Payable > 0)
            {
                note.Add(Badge("미지급 발생", "error"));
                note.Add(Text(MilestoneSimulation.Woon(company.Payable), "body"));
                CompanyAction(note, "조달 검토", () => { financeView = 2; OpenManagement("finance"); });
            }
            else if (urgent != null)
            {
                note.Add(Badge("중요 메일", "warning"));
                note.Add(Text(urgent.Subject, "body"));
                CompanyAction(note, "원문 확인", () => OpenLetter(urgent));
            }
            else if (nearest != null)
            {
                note.Add(Badge($"{game.Date(nearest.HardDeadline)} 업무 마감", DeadlineIntent(nearest)));
                AddClientMark(note, nearest.ClientId);
                note.Add(Text(nearest.Name, "body"));
                CompanyAction(note, "일정 확인", () => Navigate("schedule"));
            }
            else
            {
                note.Add(Text($"{game.Date(game.NextPayrollDay)} 급여 지급 예정", "body"));
                note.Add(Text($"{game.Date(Math.Max(game.Day, company.NextOpportunityDay))} 이후 시장 기회 판정 · 발생 미확정", "muted"));
                CompanyAction(note, "주력 분야 검토", () => Navigate("codex"));
            }
            return note;
        }

        private VisualElement BuildCompanyForecast()
        {
            CompanyState company = game.Company;
            int payroll = game.TotalPayroll();

            int nextPayrollDay = game.NextPayrollDay;
            CashOutlook settlement = game.NextSettlement();
            CashOutlook outlook = game.ForecastCash();
            int expectedBalance = outlook.Contracts;
            int rent = settlement.Rent;
            int interest = settlement.Interest;
            int cashAfterFixedCosts = outlook.Balance - outlook.ServiceNet;

            var forecast = Section("향후 30일 자금 일정", "확정 지출과 미확정 유입을 구분한 단순 전망입니다.");
            var timeline = Box("forecast-grid");
            timeline.Add(ForecastCard("현재", $"{game.Date(game.Day)}", MilestoneSimulation.Woon(game.Resources), "보유 현금", "accent"));
            timeline.Add(ForecastCard("납품 대금", game.Date(nextPayrollDay), MilestoneSimulation.Woon(settlement.Receivables), "납품 완료 · 입금 예정", "success"));
            timeline.Add(ForecastCard("급여 지급", $"{game.Date(nextPayrollDay)}", "-" + MilestoneSimulation.Woon(payroll), $"재직 {game.ActiveEmployees}명", "error"));
            timeline.Add(ForecastCard("임대료 · 이자", $"{game.Date(nextPayrollDay)}", "-" + MilestoneSimulation.Woon(rent + interest), $"임대료 {MilestoneSimulation.Woon(rent)} · 이자 {MilestoneSimulation.Woon(interest)}", "warning"));
            if (outlook.Principal > 0)
                timeline.Add(ForecastCard("대출 원금", game.Date(company.LoanDates[0]), MilestoneSimulation.Woon(outlook.Principal), "30일 내 만기 합계", "warning"));
            timeline.Add(ForecastCard("확정비용 반영 후", "30일 전망", MilestoneSimulation.Woon(cashAfterFixedCosts), "신규 매출 제외", cashAfterFixedCosts >= 0 ? "neutral" : "error"));
            timeline.Add(ForecastCard("영업 전망 반영 후", "미확정", MilestoneSimulation.Woon(outlook.Balance + expectedBalance),
                "잔금 " + MilestoneSimulation.Woon(expectedBalance) + " · 서비스 순수입 " + MilestoneSimulation.Woon(outlook.ServiceNet),
                outlook.Balance + expectedBalance >= 0 ? "success" : "error"));
            forecast.Add(timeline);

            var upcoming = Box("upcoming-list");
            if (company.Pending != null)
                upcoming.Add(UpcomingRow($"{game.Date(company.Pending.Expires)}", "사업 기회 응답 기한", game.CompanyOpportunityName(company.Pending), "warning"));
            if (company.MovingTo >= 0)
                upcoming.Add(UpcomingRow($"{game.Date(company.MoveCompleteDay)}", "사업장 이전 완료", game.CompanyRules.Offices[company.MovingTo].Name, "accent"));

            WorkGroup nearest = ProjectWUiProjection.NearestCompanyWork(game);
            if (nearest != null)
                upcoming.Add(UpcomingRow($"{game.Date(nearest.HardDeadline)}", "가장 가까운 업무 마감", nearest.Name + " · 잔금 " + MilestoneSimulation.Woon(Math.Max(0, nearest.RewardCredits)), "neutral"));

            upcoming.Add(UpcomingRow($"{game.Date(Math.Max(game.Day, company.NextOpportunityDay))} 이후", "시장 기회 판정", "조건 충족 시 신규 제안 · 발생 보장 없음", "neutral"));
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
            var views = Box("desk-views");
            AddViewTab(views, "자금 일정", financeView == 0, () => { financeView = 0; Navigate("overview"); });
            AddViewTab(views, "거래 원장", financeView == 1, () => { financeView = 1; Navigate("overview"); });
            AddViewTab(views, "추이 · 조달", financeView == 2, () => { financeView = 2; Navigate("overview"); });
            pageContent.Add(views);
            if (financeView == 1) { BuildLedger(company); return; }
            if (financeView == 2) { BuildFunding(company); return; }
            var summary = Section("월간 재무 요약", "확정 실적과 미확정 계약 잔금을 분리했습니다.");
            AddMonthlyFinanceSummary(summary);
            pageContent.Add(summary);
            pageContent.Add(BuildCompanyForecast());
        }

        private void BuildFunding(CompanyState company)
        {
            var funding = Section("자금 조달 및 상환", $"현재 채무 {MilestoneSimulation.Woon(company.Debt)} · 미지급 {MilestoneSimulation.Woon(company.Payable)}");
            var actions = Box("management-actions");
            funding.Add(Text("건당 " + MilestoneSimulation.Woon(game.CompanyRules.LoanAmount) +
                " · 90일 만기 일시상환 · 매월 24일 잔여 원금의 5% 이자 · 만기 미납은 미지급 전환", "body"));
            for (int slot = 0; slot < 3; slot++)
                if (company.LoanDates[slot] > 0)
                    funding.Add(Text(game.Date(company.LoanDates[slot]) + " 만기 · " + MilestoneSimulation.Woon(company.LoanBalances[slot]), "body"));
            CompanyAction(actions, "대출 조달", () => { if (game.CompanyLoan()) SaveAndRefresh("overview"); }, game.LoanAvailable);
            CompanyAction(actions, "대출 상환", () => { if (game.RepayCompanyLoan()) SaveAndRefresh("overview"); }, company.Debt > 0 && game.Resources > 0);
            funding.Add(actions);
            pageContent.Add(funding);
            pageContent.Add(BuildFinancialTrend());
        }

        private void BuildLedger(CompanyState company)
        {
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
                Label description = Text($"{game.Date(entry.Day)} · {entry.Category}", "body");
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
            var views = Box("desk-views");
            AddViewTab(views, "사업장", operationsView == 0, () => { operationsView = 0; Navigate("overview"); });
            AddViewTab(views, "직원 교육", operationsView == 1, () => { operationsView = 1; Navigate("overview"); });
            AddViewTab(views, "서비스 포트폴리오", operationsView == 2, () => { operationsView = 2; Navigate("overview"); });
            pageContent.Add(views);
            if (operationsView == 1) { BuildTraining(); return; }
            if (operationsView == 2) { BuildPortfolio(company); return; }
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
                Button move = ActionButton(i == company.Office ? "현재 사업장" : company.MovingTo == i ? $"{game.Date(company.MoveCompleteDay)} 이전 예정" : "이전하기", i == company.Office ? "primary" : "secondary");
                move.SetEnabled(i != company.Office && company.MovingTo < 0 && game.Resources >= definition.MoveCost && game.ActiveEmployees <= definition.Capacity);
                move.clicked += () => { if (game.MoveCompanyOffice(target)) SaveAndRefresh("overview"); };
                row.Add(move);
                office.Add(row);
            }
            pageContent.Add(office);
        }

        private void BuildTraining()
        {
            var training = Section("조직 · 직원 교육", $"재직 {game.ActiveEmployees}명 · 월 급여 {MilestoneSimulation.Woon(game.TotalPayroll())} · 교육비 {MilestoneSimulation.Woon(game.CompanyRules.TrainingCost)}");
            foreach (CrewMember member in game.Crew)
                if (!member.Departed)
                {
                    CrewMember selected = member;
                    var row = Box("management-option-row");
                    var copy = Box("management-option-copy");
                    copy.Add(Text(member.PersonnelName + " · " + RoleLabel(member.Specialty), "summary-title"));
                    copy.Add(Text((member.Representative ? "월 수당 " : "월 급여 ") + $"{MilestoneSimulation.Woon(game.CurrentBaseSalary(member))} · 숙련 {member.Skill} · 경험 {member.Experience}", "muted"));
                    row.Add(copy);
                    Button educate = ActionButton("교육 시작", "secondary");
                    educate.SetEnabled(game.Resources >= game.CompanyRules.TrainingCost);
                    educate.clicked += () => { if (game.TrainEmployee(selected.Id)) SaveAndRefresh("overview"); };
                    row.Add(educate);
                    training.Add(row);
                }
            pageContent.Add(training);
        }

        private void BuildPortfolio(CompanyState company)
        {
            pageContent.Add(Text("서비스 포트폴리오", "section-title"));
            var portfolio = Box("card-grid");
            foreach (CompanyService service in company.Services)
            {
                CompanyService selected = service;
                CompanyIndustry industry = game.CompanyRules.Industries[service.Industry];
                int nextWeeklyDay = game.Day % 7 == 0 ? game.Day + 7 : (game.Day / 7 + 1) * 7;
                string stageForecast = service.Stage == CompanyServiceStage.Growth ? $"{game.Date(service.LaunchDay + 60)} 이후 성숙 검토" :
                    service.Stage == CompanyServiceStage.Mature ? $"{game.Date(service.LaunchDay + 180)} 이후 쇠퇴 검토" :
                    service.Stage == CompanyServiceStage.Decline ? "쇠퇴 · 종료 또는 개선 판단 필요" : "운영 종료";
                var card = Section(industry.Service, $"{industry.BusinessModel} · {service.Stage} · 다음 결산 {game.Date(nextWeeklyDay)}");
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
            CompanyAction(history, "경영 뉴스 모아보기", ShowNewsArchive);
            for (int i = company.History.Count - 1; i >= Math.Max(0, company.History.Count - 8); i--)
            {
                CompanyHistoryEntry entry = company.History[i];
                history.Add(Text($"{game.Date(entry.Day)} · {entry.Description} · {MilestoneSimulation.Woon(entry.Value)} · {entry.Employees}명", "body"));
            }
            var ending = Section("기업의 다음 장", $"창업 {game.CompanyYears}년 경과 · 기업가치 {MilestoneSimulation.Woon(game.CompanyValue)}");
            ending.AddToClassList("desk-note");
            if (game.CanJoinTeam)
            {
                ending.Add(Text("대기업 신사업본부 · 팀 입사 제안", "summary-title"));
                ending.Add(Text($"대표 포함 {game.ActiveEmployees}명 전원이 같은 팀으로 입사합니다. 수락하면 매각 대금 없이 경영을 마칩니다. 만 6년 또는 재직 6명부터 제안이 만료됩니다.", "body"));
                CompanyAction(ending, "전원 입사 검토", () => ConfirmCompanyEnd(MilestoneSimulation.TeamEnding));
                CompanyAction(ending, "거절하고 독립 경영 유지", () =>
                {
                    if (game.DeclineTeamOffer()) SaveAndRefresh("overview");
                });
            }
            ending.Add(Text("만 10년 이후 연구 실적과 미지급금 없는 상태에서 매각 또는 상장을 선택할 수 있습니다. 계속 경영해도 됩니다.", "body"));
            ending.Add(Text($"재직 {game.ActiveEmployees}명 · 매각 5억 WN · 상장 10억 WN 및 회계인 포함 6명", "body"));
            ending.Add(Text("전문 회계인 채용 조건 · 기업가치 5억 WN, 재직 5명 이상, 사무실 빈자리 1개", "muted"));
            CompanyAction(ending, game.HasAccountant ? "전문 회계인 재직" : game.AccountantPending ? "회계인 채용 중" : "전문 회계인 채용",
                () => { if (game.RecruitAccountant()) SaveAndRefresh("overview"); }, game.CanHireAccountant);
            CompanyAction(ending, "기업 매각 (엑싯)", () => ConfirmCompanyEnd("엑싯"), game.CanSellCompany);
            CompanyAction(ending, "주식상장", () => ConfirmCompanyEnd("주식상장"), game.CanListCompany);
            CompanyAction(ending, "자발적 청산", () => ConfirmCompanyEnd("청산"));
            var split = Box("card-grid");
            split.Add(history);
            split.Add(ending);
            pageContent.Add(split);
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

            var chart = Section("최근 8주 재무 추이", "선은 주간 영업 매출·비용과 주말 현금 잔액의 변화를 나타냅니다. 두 차트는 서로 다른 축을 사용합니다.");
            var legend = Box("finance-chart-legend");
            legend.Add(Badge("매출", "success"));
            legend.Add(Badge("비용", "warning"));
            chart.Add(legend);

            var flowValues = Box("finance-line-values");
            for (int i = 0; i < periods; i++)
            {
                int start = firstDay + i * 7;
                int end = Math.Min(game.Day, start + 6);
                var values = Box("finance-line-value-column");
                values.Add(Text(MilestoneSimulation.Woon(revenue[i]), "finance-value-success"));
                values.Add(Text(MilestoneSimulation.Woon(costs[i]), "finance-value-warning"));
                values.Add(Text($"{game.Date(start)}–{game.Date(end)}", "finance-axis-label"));
                flowValues.Add(values);
            }
            chart.Add(flowValues);
            var flowChart = Box("finance-line-chart");
            var revenueLine = new FinancialLineChartElement(revenue, maximum);
            revenueLine.AddToClassList("finance-line-layer");
            revenueLine.AddToClassList("is-revenue");
            var costLine = new FinancialLineChartElement(costs, maximum);
            costLine.AddToClassList("finance-line-layer");
            costLine.AddToClassList("is-cost");
            flowChart.Add(revenueLine);
            flowChart.Add(costLine);
            chart.Add(flowChart);

            chart.Add(Text("주말 현금 잔액", "eyebrow"));
            var cashValues = Box("finance-line-values");
            for (int i = 0; i < periods; i++)
            {
                int start = firstDay + i * 7;
                int end = Math.Min(game.Day, start + 6);
                var column = Box("finance-line-value-column");
                column.Add(Text(MilestoneSimulation.Woon(closingCash[i]), "finance-cash-value"));
                column.Add(Text($"{game.Date(start)}–{game.Date(end)}", "finance-axis-label"));
                cashValues.Add(column);
            }
            chart.Add(cashValues);
            var cashChart = Box("finance-line-chart");
            cashChart.AddToClassList("is-cash");
            var cashLine = new FinancialLineChartElement(closingCash, maximumCash);
            cashLine.AddToClassList("finance-line-layer");
            cashLine.AddToClassList("is-cash");
            cashChart.Add(cashLine);
            chart.Add(cashChart);
            return chart;
        }

        private void AddMonthlyFinanceSummary(VisualElement finance)
        {
            int monthStart = Math.Max(1, game.Day - GameCalendar.CalendarDay(game.Day, game.CalendarOffset) + 1);
            CompanyFinanceSnapshot(out int income, out int spending, out int fixedCost, out int expectedBalance);

            var metrics = Box("metric-grid");
            metrics.Add(Metric("이번 달 확정 수입", MilestoneSimulation.Woon(income), $"{game.Date(monthStart)}–{game.Date(game.Day)}"));
            metrics.Add(Metric("이번 달 발생 비용", MilestoneSimulation.Woon(spending), $"{game.Date(monthStart)}–{game.Date(game.Day)}"));
            metrics.Add(Metric("월 고정비", MilestoneSimulation.Woon(fixedCost), "급여 + 임대료 + 이자"));
            metrics.Add(Metric("이번 달 예상 잔금", MilestoneSimulation.Woon(expectedBalance), "진행 중 계약 · 미확정"));
            finance.Add(metrics);
        }

        private void CompanyFinanceSnapshot(out int income, out int spending, out int fixedCost, out int expectedBalance)
        {
            int monthStart = Math.Max(1, game.Day - GameCalendar.CalendarDay(game.Day, game.CalendarOffset) + 1);
            int monthEnd = game.Day - GameCalendar.CalendarDay(game.Day, game.CalendarOffset) + 24;
            game.PeriodResults(monthStart, game.Day, out income, out spending);
            int payroll = 0;
            foreach (CrewMember employee in game.Crew)
                if (!employee.Departed) payroll += game.CurrentBaseSalary(employee);
            fixedCost = game.CompanyRules.Offices[game.Company.Office].Rent + payroll +
                (game.Company.Debt > 0 ? Math.Max(1, game.Company.Debt / 20) : 0);

            expectedBalance = 0;
            foreach (WorkGroup group in game.Groups)
                if (group != null && !string.IsNullOrEmpty(group.CompanyOpportunityId) &&
                    !group.RewardClaimed && group.State != WorkState.Complete && group.State != WorkState.Failed &&
                    game.Day <= monthEnd && group.CompanyKind == CompanyOpportunityKind.Contract && group.SoftDeadline <= monthEnd)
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
            if (opportunity.Source == CompanyOpportunitySource.Outbound || opportunity.Kind == CompanyOpportunityKind.Rival)
            {
                ShowMarketDecision(opportunity, overlay);
                return;
            }
            var dialog = CreatePopupLayout("사업 기회", game.CompanyOpportunityName(opportunity),
                out ScrollView scroll, out VisualElement footer);
            AddClientBadge(scroll, opportunity.ClientId);
            string source = opportunity.Source == CompanyOpportunitySource.InternalPlan ? "내부 기획" : "외부 제안";
            scroll.Add(Text($"{source} · {game.CompanyRules.Industries[opportunity.Industry].Name} · 시장 수요 {opportunity.MarketDemand}", "body"));
            if (opportunity.PlannedDurationDays > 0)
            {
                scroll.Add(Text($"규모 {opportunity.Scale}단계 · 기본 {opportunity.PlannedDurationDays}일 · 투입 목표 {game.Company.ProjectEffort}%", "body"));
                scroll.Add(Text($"요구 생산력  {opportunity.RequiredCapacity}", "body"));
            }
            if (opportunity.Kind == CompanyOpportunityKind.Contract)
                scroll.Add(Text(game.OfferForecast(opportunity), "body"));
            scroll.Add(Text("비용  " + MilestoneSimulation.Woon(opportunity.Cost), "summary-title"));
            scroll.Add(Text("보상/조달  " + MilestoneSimulation.Woon(opportunity.Reward), "summary-title"));
            if (!string.IsNullOrEmpty(opportunity.SponsorAttribution)) scroll.Add(Text("협업 콘텐츠 · " + opportunity.SponsorAttribution, "caption"));
            if (opportunity.Kind == CompanyOpportunityKind.Investment)
            {
                int valuation = opportunity.PreMoney > 0 ? opportunity.PreMoney : game.CompanyValue;
                scroll.Add(Text(game.CompanyRules.Industries[opportunity.Industry].Name + " 투자 · 기업가치 " +
                    MilestoneSimulation.Woon(valuation) + " → " +
                    MilestoneSimulation.Woon(valuation + opportunity.Reward), "body"));
                scroll.Add(Text("실적가치 " + MilestoneSimulation.Woon(game.OperatingValue) +
                    " · 기대가치 " + MilestoneSimulation.Woon(game.ExpectationValue), "muted"));
                scroll.Add(Text("창업자 지분 " + game.Company.FounderShare + "% → " + game.ShareAfterFunding(opportunity) +
                    "% · 후속 투자는 새 연구 성과가 필요합니다.", "body"));
            }
            if (opportunity.Kind == CompanyOpportunityKind.Loan)
                scroll.Add(Text("90일 뒤 원금 상환 · 매월 24일 잔액의 5% 이자", "body"));
            if (opportunity.Kind == CompanyOpportunityKind.Research)
                scroll.Add(Text("성공률 " + game.ResearchOdds(opportunity.Industry, opportunity.Research) + "% · 연구 매출 없음", "body"));
            CompanyAction(footer, "수락", () => { if (game.DecideCompanyOpportunity(true)) { ClosePopup(overlay); SaveAndRefresh(activePage); } },
                game.Resources >= opportunity.Cost && (opportunity.Kind != CompanyOpportunityKind.Loan || game.LoanAvailable));
            CompanyAction(footer, "거절", () => { game.DecideCompanyOpportunity(false); ClosePopup(overlay); SaveAndRefresh(activePage); });
            ShowModal(overlay, dialog);
        }

        private void BuildCompanyOpportunities()
        {
            SetPageHeader("MARKET OPPORTUNITIES", "시장과 사업 기회");
            CompanyState company = game.Company;
            if (company.DiscoveredField > 0 || game.CompanyYears < 2)
            {
                var explore = Section("시장 탐색", $"인맥 {company.Connections}명 · {MilestoneSimulation.PhaseName(game.BusinessPhase)} 단계");
                if (company.DiscoveredField > 0) explore.Add(Text("발견한 아이템 · " + game.DiscoveryDescription, "body"));
                if (game.CompanyYears < 2)
                {
                    explore.Add(Text("창업 첫 2년은 90일마다 한 번, 자금 확보와 인맥 형성 중 선택하세요. 인맥은 연구 후 소개 영업과 수주에 쓰입니다.", "body"));
                    if (company.NextExplorationDay > game.Day) explore.Add(Text("다음 탐색 " + game.Date(company.NextExplorationDay), "muted"));
                    var actions = Box("management-actions");
                    CompanyAction(actions, "교류회 · 인맥 +1", () => { if (game.ExploreMarket(true)) SaveAndRefresh("codex"); }, game.CanExplore);
                    CompanyAction(actions, "시장 인터뷰 · +2,000,000 WN", () => { if (game.ExploreMarket(false)) SaveAndRefresh("codex"); }, game.CanExplore);
                    explore.Add(actions);
                }
                pageContent.Add(explore);
            }
            BuildResearchDesk();
            BuildSalesDesk();
            var timing = Section("기회 일정", "기회는 시장·경쟁·기업 역량 조건을 다시 판정하므로 발생이 보장되지 않습니다.");
            timing.Add(UpcomingRow($"{game.Date(Math.Max(game.Day, company.NextOpportunityDay))} 이후", "다음 시장 기회 판정", company.Pending == null ? "신규 제안 조건 확인 예정" : "현재 제안 응답 후 다음 판정", "neutral"));
            if (company.Pending != null)
                timing.Add(UpcomingRow($"{game.Date(company.Pending.Expires)}", "현재 제안 응답 기한", game.CompanyOpportunityName(company.Pending) + " · 예상 " + MilestoneSimulation.Woon(company.Pending.Reward), "warning"));
            timing.AddToClassList("desk-note");
            var marketActions = Box("management-actions");
            CompanyAction(marketActions, "가용 자금 확인", () => { financeView = 0; OpenManagement("finance"); });
            CompanyAction(marketActions, "운영 서비스", () => { operationsView = 2; OpenManagement("operations"); });
            timing.Add(marketActions);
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
                market.Add(Text($"거래처 {company.Clients[i]}곳 · 경기 충격과 경쟁 변화는 전망에서 제외", "caption"));
                market.Add(DashboardBar("산업 경험", Math.Min(100, company.Experience[i] * 10), company.Experience[i].ToString(), "success"));
                market.Add(DashboardBar("분야 실적", Math.Min(100, company.Portfolio[i] * 10), company.Portfolio[i].ToString(), "success"));
                market.Add(DashboardBar(industry.Technology, Math.Min(100, company.Technology[i] * 10), company.Technology[i].ToString(), "accent"));
                market.Add(Text($"기회 상대지수  외부 {game.CompanyOpportunityFieldWeight(i, CompanyOpportunitySource.ExternalOffer)} · 내부 기획 {game.CompanyOpportunityFieldWeight(i, CompanyOpportunitySource.InternalPlan)}", "caption"));
                bool isPrimary = company.PrimaryIndustry == i + 1;
                int industryIndex = i;
                CompanyAction(market, isPrimary ? "주력 분야 해제" : "주력 분야로 지정", () =>
                {
                    if (game.SetCompanyPrimaryIndustry(isPrimary ? -1 : industryIndex))
                        SaveAndRefresh(activePage);
                });
                if (isPrimary) market.Add(Badge("현재 주력 분야 · 기회 지수 +50%", "accent"));
                market.Add(Text($"외주  {industry.Contract}", "body"));
                market.Add(Text($"서비스  {industry.Service} · {industry.BusinessModel}", "body"));
                market.Add(Text($"연구  {industry.Technology}", "body"));
                markets.Add(market);
            }
            pageContent.Add(markets);
        }

        private void AddContractDesk()
        {
            var summary = Section("계약과 인력", game.Workload());
            TaskScheduleEstimate[] plan = null;
            summary.Add(Text(game.MissedSummary, "muted"));
            CompanyAction(summary, "인력 채용", ShowRecruitmentPopup);
            pageContent.Add(summary);
            for (int i = 0; i < game.Groups.Count; i++)
            {
                WorkGroup work = game.Groups[i];
                var offer = game.Referral(work);
                if (offer != null)
                {
                    var proposal = Section(work.OffersSupport ? "유상 유지보수 · 30일마다 3회 (회당 금액)" : "추가 개발", work.Name);
                    proposal.Add(Text(game.Date(offer.Expires) + "까지 · " + MilestoneSimulation.Woon(offer.Reward), "summary-title"));
                    proposal.Add(Text(game.OfferForecast(offer), "body"));
                    void Reply(bool accept)
                    {
                        if (game.DecideReferral(work, accept)) SaveAndRefresh("overview");
                    }
                    var actions = Box("button-row");
                    CompanyAction(actions, "수락", () => Reply(true));
                    CompanyAction(actions, "거절", () => Reply(false));
                    proposal.Add(actions);
                    pageContent.Add(proposal);
                }
                if (work.NextSupportDay > game.Day && game.Client(work.ClientId)?.Active == true)
                    summary.Add(Text(work.Name + " · 다음 유지보수 " + game.Date(work.NextSupportDay), "muted"));
                if (!work.InBreach)
                {
                    if (work.RiskReported && work.State != WorkState.Complete && work.State != WorkState.Failed)
                        summary.Add(Text("납기 위험 · " + work.Name + " · " + game.ContractForecast(work, plan ??= game.BuildPrioritySchedule()), "warning-text"));
                    continue;
                }
                var card = Section("계약 불이행 · " + work.LateDays + "일째", work.Name);
                card.Add(Text("누적 지체상금 " + MilestoneSimulation.Woon(work.Damages) +
                    " · 야근 수당 " + MilestoneSimulation.Woon(work.NightPay), "warning-text"));
                card.Add(Text(game.ContractForecast(work, plan ??= game.BuildPrioritySchedule()), "body"));
                card.Add(Text("최우선 · 야근 산출 +30%, 피로 +5, 불만 +3 · 15일째 거래 중단", "muted"));
                foreach (WorkTask task in game.Tasks)
                {
                    if (task.GroupId != work.Id || !game.CrisisActionAvailable(task)) continue;
                    card.Add(Text(task.Name + " · " + RoleLabel(task.RequiredRole) + " · " +
                        (task.AssignedCharacter < 0 ? "미배정" : game.Crew[task.AssignedCharacter].Name) +
                        $" · 잔여 {task.RemainingWork:0.#}인일", "body"));
                    var actions = Box("button-row");
                    CompanyAction(actions, task.SupportDay == game.Day ? "오늘 지원 예약됨" :
                        "외부 지원 1인일 · " + MilestoneSimulation.Woon(game.SupportCost),
                        () => { if (game.OrderSupport(task)) SaveAndRefresh("overview"); },
                        task.SupportDay != game.Day && !game.IsCompanyHoliday(game.Day) && game.Resources >= game.SupportCost);
                    CompanyAction(actions, "즉시 채용 · " + MilestoneSimulation.Woon(game.UrgentHiringCost),
                        () => { if (game.HireImmediately(task)) SaveAndRefresh("overview"); },
                        game.CanHireImmediately(task));
                    card.Add(actions);
                }
                CompanyAction(card, "자금 조달 검토", () => { financeView = 2; OpenManagement("finance"); });
                CompanyAction(card, "배상 해지 검토", () => ConfirmTermination(work));
                pageContent.Add(card);
            }
        }

        private void ConfirmTermination(WorkGroup work)
        {
            var overlay = Box("modal-overlay");
            var dialog = CreatePopupLayout("배상 해지", work.Name, out ScrollView scroll, out VisualElement footer);
            scroll.Add(Text("즉시 " + MilestoneSimulation.Woon(MilestoneSimulation.TerminationFee(work)) +
                "을 추가 배상하고 계약 대금을 포기합니다. 거래가 중단되며 이미 낸 비용은 반환되지 않습니다.", "body"));
            CompanyAction(footer, "해지 확정", () =>
            {
                if (!game.TerminateContract(work)) return;
                ClosePopup(overlay);
                SaveAndRefresh("overview");
            });
            CompanyAction(footer, "취소", () => ClosePopup(overlay));
            ShowModal(overlay, dialog);
        }

        private void ConfirmCompanyEnd(string reason)
        {
            var overlay = Box("modal-overlay");
            var dialog = CreatePopupLayout("기업 운영 종료", reason + " 후 회차 기록을 남깁니다.",
                out _, out VisualElement footer);
            CompanyAction(footer, "확정", () => { game.EndCompany(reason); ClosePopup(overlay); SaveAndRefresh("overview"); });
            CompanyAction(footer, "취소", () => ClosePopup(overlay));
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
                Seed = company.Seed, CalendarOffset = company.CalendarOffset, UsedCard = company.UsedCard, History = company.History };
            record.PlaySeconds = company.PlaySeconds;
            companyProfile.Records.Add(record);
            companyProfile.LifetimePlaySeconds += record.PlaySeconds;
            if (company.EndReason != "중단")
            {
                companyProfile.Currency++;
                companyProfile.FirstClientCards = Math.Max(1, companyProfile.FirstClientCards);
                foreach (int technology in company.Technology)
                    if (technology > 0) { companyProfile.ResearchCards = Math.Max(1, companyProfile.ResearchCards); break; }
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
            var dialog = CreatePopupLayout("기업 운영 종료 · " + record.EndReason, $"{record.Days}일 · 기업가치 {MilestoneSimulation.Woon(record.Value)}" +
                (record.EndReason == "엑싯" ? " · 창업자 수령액 " + MilestoneSimulation.Woon(record.ExitProceeds) :
                $" · 창업자 지분 {record.FounderShare}%"),
                out _, out VisualElement footer);
            CompanyAction(footer, record.Displayed ? "전시 해제" : "명예의 전당에 전시", () =>
            { record.Displayed = !record.Displayed; ProjectWSaveStore.SaveCompanyMeta(companyProfile); ClosePopup(overlay); ShowCompanyEnd(); });
            CompanyAction(footer, "새 기업 창업", StartNextCompany);
            ShowModal(overlay, dialog);
        }

        private void StartNextCompany()
        {
            if (companyProfile.PendingRunId > 0) return;
            companyProfile.PendingRunId = companyProfile.NextRunId++;
            companyProfile.PendingCard = null;
            if (!ProjectWSaveStore.SaveCompanyMeta(companyProfile)) { companyProfile = ProjectWSaveStore.LoadCompanyMeta(); return; }
            RestorePendingCompanyStart();
            modalHost.Clear();
            notifications.Clear();
            ResetNotificationTracking();
            game.SetAutomaticOperations(true);
            SaveAndRefresh("overview");
        }

        private void RestorePendingCompanyStart()
        {
            simulatedDayElapsed = 0f;
            ChangeSimulationSpeed(1, false);
            int runId = companyProfile.PendingRunId;
            game = new MilestoneSimulation(runId * 731);
            game.Company.ChoosingTeam = true;
            game.Company.RunId = runId;
            game.Company.Name = "W Studio " + game.Company.RunId;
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
            var dialog = CreatePopupLayout("명예의 전당", $"회차 {companyProfile.Records.Count} · 누적 {companyProfile.LifetimePlaySeconds / 60:0}분 · 메타 재화 {companyProfile.Currency} · 첫 거래처 {(companyProfile.FirstClientCards > 0 ? "해금" : "미해금")} · 연구실 {(companyProfile.ResearchCards > 0 ? "해금" : "미해금")}",
                out ScrollView scroll, out VisualElement footer);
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
                    if (record.Displayed) scroll.Add(Text($"{GameCalendar.Date(entry.Day, record.CalendarOffset)} · {entry.Description} · 현금 {MilestoneSimulation.Woon(entry.Cash)} · 매출 {MilestoneSimulation.Woon(entry.Revenue)} · 비용 {MilestoneSimulation.Woon(entry.Costs)} · {entry.Employees}명", "muted"));
            }
            CompanyAction(footer, "닫기", () => ClosePopup(overlay));
            ShowModal(overlay, dialog);
        }

        private void ShowFateCollection()
        {
            var overlay = Box("modal-overlay");
            string current = string.IsNullOrEmpty(game.Company.UsedCard) ? "없음" : game.Company.UsedCard;
            var dialog = CreatePopupLayout("운명", $"이번 회차 발동: {current} · 각 운명 회차당 {MilestoneSimulation.FateUsesPerRun}회",
                out ScrollView scroll, out VisualElement footer);
            scroll.Add(Text("사건을 해결하면 다음 회차부터 해당 사건을 앞당길 수 있습니다. 이미 발생한 사건은 다시 부를 수 없습니다.", "body"));

            var firstClient = Box("summary-row");
            firstClient.Add(Text("첫 거래처", "summary-title"));
            bool firstClientUnlocked = companyProfile.FirstClientCards > 0;
            firstClient.Add(Badge(firstClientUnlocked ? $"{game.Company.FirstClientFateUses}/{MilestoneSimulation.FateUsesPerRun}회 사용" : "미해금", firstClientUnlocked ? "success" : "neutral"));
            firstClient.Add(Text("기초 연구 완료 후 제안 대기 중이 아닐 때 해당 분야 외주를 받습니다.", "muted"));
            CompanyAction(firstClient, "발동", () => TriggerFate("첫 거래처", overlay),
                firstClientUnlocked && game.CanTriggerFate("첫 거래처"));
            if (!firstClientUnlocked) firstClient.Add(Text("중단 없이 한 회차 종료", "muted"));
            scroll.Add(firstClient);

            var laboratory = Box("summary-row");
            laboratory.Add(Text("연구실의 인연", "summary-title"));
            bool researchUnlocked = companyProfile.ResearchCards > 0;
            laboratory.Add(Badge(researchUnlocked ? $"{game.Company.ResearchFateUses}/{MilestoneSimulation.FateUsesPerRun}회 사용" : "미해금", researchUnlocked ? "success" : "neutral"));
            laboratory.Add(Text("현재 회차의 커머스 기술을 즉시 1단계 높입니다.", "muted"));
            CompanyAction(laboratory, "발동", () => TriggerFate("연구실의 인연", overlay),
                researchUnlocked && game.CanTriggerFate("연구실의 인연"));
            if (!researchUnlocked) laboratory.Add(Text("기술을 보유한 채 중단 없이 회차 종료", "muted"));
            scroll.Add(laboratory);
            AddStoryFates(scroll, overlay);

            CompanyAction(footer, "닫기", () => ClosePopup(overlay));
            ShowModal(overlay, dialog);
        }

        private void TriggerFate(string fate, VisualElement overlay)
        {
            if (!companyProfile.CanInvoke(game, fate) || !game.TriggerFate(fate)) return;
            ProjectWSaveStore.SaveCampaign(CampaignSaveKey, game.CreateSnapshot());
            ClosePopup(overlay);
            SaveAndRefresh(activePage);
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
            lastAutomationUpdateAt = companyPlayClock;
            if (paused && game != null && game.IsCompany) ProjectWSaveStore.SaveCampaign(CampaignSaveKey, game.CreateSnapshot());
        }
    }
}
