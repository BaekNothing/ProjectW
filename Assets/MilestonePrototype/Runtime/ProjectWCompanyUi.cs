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
            SetPageHeader("COMPANY MANAGEMENT", company.Name + " · 기업 경영");
            var grid = Box("metric-grid");
            grid.Add(Metric("현금", MilestoneSimulation.Woon(game.Resources), "CASH"));
            grid.Add(Metric("채무 / 미지급", MilestoneSimulation.Woon(company.Debt + company.Payable), "LIABILITIES"));
            grid.Add(Metric("기업가치", MilestoneSimulation.Woon(game.CompanyValue), "VALUATION"));
            grid.Add(Metric("창업자 지분", company.FounderShare + "%", "EQUITY"));
            grid.Add(Metric("재직 / 수용", game.ActiveEmployees + " / " + game.CompanyCapacity, "EMPLOYEES"));
            grid.Add(Metric("사업장", game.CompanyRules.Offices[company.Office].Name, "OFFICE"));
            pageContent.Add(grid);
            var finance = Section("기업 재무", company.Payable > 0 ? "지급불능 · 금융 조달 또는 비용 축소가 필요합니다." : "모든 금액은 기업 화폐 운입니다.");
            CompanyAction(finance, "대출 조달", () => { if (game.CompanyLoan()) SaveAndRefresh("overview"); }, company.Debt < game.CompanyRules.LoanAmount * 3);
            CompanyAction(finance, "대출 상환", () => { if (game.RepayCompanyLoan()) SaveAndRefresh("overview"); }, company.Debt > 0 && game.Resources > 0);
            for (int i = company.Ledger.Count - 1; i >= Math.Max(0, company.Ledger.Count - 8); i--)
            {
                CompanyLedgerEntry entry = company.Ledger[i];
                finance.Add(Text($"D{entry.Day} · {entry.Category} · {MilestoneSimulation.Woon(entry.Amount)} · 잔액 {MilestoneSimulation.Woon(entry.Cash)}", "body"));
            }
            pageContent.Add(finance);
            var office = Section("사업장", company.MovingTo >= 0 ? $"이전 중 · D{company.MoveCompleteDay} 완료" : "사업 규모에 맞춰 확장하거나 축소하세요.");
            for (int i = 0; i < game.CompanyRules.Offices.Length; i++)
            {
                int target = i;
                CompanyOffice definition = game.CompanyRules.Offices[i];
                CompanyAction(office, $"{definition.Name} · {definition.Capacity}명 · 월 {MilestoneSimulation.Woon(definition.Rent)} · 이전 {MilestoneSimulation.Woon(definition.MoveCost)}",
                    () => { if (game.MoveCompanyOffice(target)) SaveAndRefresh("overview"); },
                    i != company.Office && company.MovingTo < 0 && game.Resources >= definition.MoveCost && game.ActiveEmployees <= definition.Capacity);
            }
            pageContent.Add(office);
            var training = Section("직원 교육", "교육 프로젝트 완료 시 해당 직원의 직무 능력 및 경험이 증가합니다.");
            foreach (CrewMember member in game.Crew)
                if (!member.Departed)
                {
                    CrewMember selected = member;
                    CompanyAction(training, member.Name + " 교육 · " + MilestoneSimulation.Woon(2),
                        () => { if (game.TrainEmployee(selected.Id)) SaveAndRefresh("overview"); }, game.Resources >= 2);
                }
            pageContent.Add(training);
            var markets = Section("시장 및 기술", "산업 경험은 서비스 기회를 열고 기술은 개발 및 운영 비용을 낮춥니다.");
            for (int i = 0; i < company.Market.Length; i++)
            {
                CompanyIndustry industry = game.CompanyRules.Industries[i];
                string phase = company.EconomyDirection[i] > 0 ? "확장" : "수축";
                markets.Add(Text($"{industry.Name} · 수요 {company.Market[i]} · 장기 규모 {company.MarketSize[i]} · 경기 {company.Economy[i]} ({phase}) · 경쟁 공급 {company.Competition[i]} · 산업 경험 {company.Experience[i]} · 기술 {company.Technology[i]}", "body"));
                markets.Add(DashboardBar(industry.Technology, Math.Min(100, company.Technology[i] * 10), company.Technology[i].ToString(), "accent"));
            }
            pageContent.Add(markets);
            var portfolio = Section("사업 포트폴리오", "서비스는 매주 고객과 운영 손익이 갱신됩니다.");
            foreach (CompanyService service in company.Services)
            {
                CompanyService selected = service;
                CompanyIndustry industry = game.CompanyRules.Industries[service.Industry];
                portfolio.Add(Text($"{industry.Service} · {industry.BusinessModel} · {service.Stage} · 고객 {service.Customers} · 이탈 {service.Churn} · 품질 {service.Quality}% · 주간 매출 {MilestoneSimulation.Woon(service.Revenue)} · 비용 {MilestoneSimulation.Woon(service.Costs)}", "body"));
                CompanyAction(portfolio, "품질 개선 프로젝트", () => { if (game.MaintainCompanyService(selected.Id)) SaveAndRefresh("overview"); }, service.Stage != CompanyServiceStage.Closed && game.Resources >= 3);
                CompanyAction(portfolio, "마케팅 · " + MilestoneSimulation.Woon(5), () => { if (game.MarketCompanyService(selected.Id)) SaveAndRefresh("overview"); }, service.Stage != CompanyServiceStage.Closed && game.Resources >= 5 && service.Brand < 50);
                CompanyAction(portfolio, "서비스 종료", () => { if (game.CloseCompanyService(selected.Id)) SaveAndRefresh("overview"); }, service.Stage != CompanyServiceStage.Closed);
            }
            pageContent.Add(portfolio);
            var history = Section("기업 연대기", "경영 사건 및 주간 실적");
            for (int i = company.History.Count - 1; i >= Math.Max(0, company.History.Count - 8); i--)
            {
                CompanyHistoryEntry entry = company.History[i];
                history.Add(Text($"D{entry.Day} · {entry.Description} · {MilestoneSimulation.Woon(entry.Value)} · {entry.Employees}명", "body"));
            }
            CompanyAction(history, "명예의 전당 / 인연", ShowCompanyHall);
            CompanyAction(history, "기업 매각 (엑싯)", () => ConfirmCompanyEnd("엑싯"));
            CompanyAction(history, "자발적 청산", () => ConfirmCompanyEnd("청산"));
            pageContent.Add(history);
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
            dialog.Add(Text($"{game.CompanyRules.Industries[opportunity.Industry].Name} · 시장 수요 {opportunity.MarketDemand} · 규모 {opportunity.Scale}단계 · 요구 생산력 {opportunity.RequiredCapacity} · 비용 {MilestoneSimulation.Woon(opportunity.Cost)} · 보상/조달 {MilestoneSimulation.Woon(opportunity.Reward)}", "body"));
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
            var section = Section("산업별 사업", "시장 상황과 산업 경험에 따라 기회가 발생하며 중요 기회는 선택 팝업으로 알려줍니다.");
            for (int i = 0; i < game.CompanyRules.Industries.Length; i++)
            {
                CompanyIndustry industry = game.CompanyRules.Industries[i];
                section.Add(Text($"{industry.Name} · 수요 {game.Company.Market[i]} · 장기 규모 {game.Company.MarketSize[i]} · 경기 {game.Company.Economy[i]} · 경쟁 {game.Company.Competition[i]} · 경험 {game.Company.Experience[i]}", "section-title"));
                section.Add(Text($"외주: {industry.Contract} · 자체 서비스: {industry.Service} · 연구: {industry.Technology}", "body"));
            }
            pageContent.Add(section);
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
            CompanyAction(dialog, "첫 거래처 인연으로 창업", () => StartNextCompany("첫 거래처"), companyProfile.FirstClientCards > 0 && companyProfile.Currency > 0);
            CompanyAction(dialog, "연구실의 인연으로 창업", () => StartNextCompany("연구실의 인연"), companyProfile.ResearchCards > 0 && companyProfile.Currency > 0);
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
