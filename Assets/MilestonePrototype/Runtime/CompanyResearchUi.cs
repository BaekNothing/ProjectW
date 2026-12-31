using UnityEngine.UIElements;

namespace ProjectW.MilestonePrototype
{
    public sealed partial class ProjectWUiController
    {
        private static readonly string[] ResearchBenefits = {
            "완료한 분야에서 외주와 투자 설명회 시작", "납품 마감 여유 +2일",
            "외주 단계별 공수 최대 1인일 절감", "자체 서비스 개발 해금 · 매출 +15%",
            "시장과 인력 조건 충족 시 계약 규모 상한 +1", "혁신성 +25 · 기대감 +35",
            "다음 세대 제품과 기대가치 배수 상승"
        };

        private void ShowResearchSelection()
        {
            if (HasOpenPopup()) return;
            var overlay = Box("modal-overlay");
            var dialog = CreatePopupLayout("첫 연구 주제 선택", "시제품 완성 전에는 영업과 투자 유치가 잠겨 있습니다.",
                out ScrollView scroll, out VisualElement footer);
            int field = game.FirstResearchField;
            var effort = new EffortSelection { Value = game.Company.ProjectEffort };
            var fields = Box("company-section-tabs");
            var product = Text("", "summary-title");
            var budget = Text("", "body");
            scroll.Add(fields);
            scroll.Add(product);
            scroll.Add(Text("빠른 포트폴리오는 영업을 일찍 열고, 집중 연구는 완성도의 최저점을 높입니다. 연구비는 같고 시간이 길어질수록 월 고정비 부담이 커집니다.", "body"));
            AddEffortPicker(scroll, effort, Refresh);
            scroll.Add(budget);
            scroll.Add(Text("연구 자체에는 매출이 없습니다. 실패 후 같은 분야 재시도는 무료입니다.", "muted"));
            void Refresh()
            {
                fields.Clear();
                for (int i = 0; i < game.Company.Research.Length; i++)
                {
                    int index = i;
                    string name = game.CompanyRules.Industries[i].Name + (game.Company.PrimaryIndustry == i + 1 ? " · 주력" : "");
                    PolicyChoice(fields, name, field == i, () => { field = index; Refresh(); });
                }
                product.text = game.ProductName(field, 1) + " · 시장 수요 " + game.Company.Market[field] +
                    " · 다음 세대 " + game.ProductName(field, 2);
                budget.text = ResearchBudget(field, ResearchPath.Foundation, effort.Value);
                footer.Clear();
                footer.Add(Text("보유 현금  " + MilestoneSimulation.Woon(game.Resources), "body"));
                int cost = game.ResearchCost(field, ResearchPath.Foundation);
                CompanyAction(footer, "연구 시작 · " + MilestoneSimulation.Woon(cost), () =>
                {
                    if (!game.StartResearch(field, ResearchPath.Foundation, effort.Value)) return;
                    ClosePopup(overlay);
                    SaveAndRefresh("schedule");
                }, game.CanResearch(field, ResearchPath.Foundation) && game.Resources >= cost);
            }
            Refresh();
            ShowModal(overlay, dialog);
        }

        private string ResearchBudget(int field, ResearchPath path, int effort)
        {
            float work = game.ResearchWork(field, path) * effort / 100f;
            int days = (game.ResearchDuration(path) * effort + 99) / 100;
            return $"투입 {effort}% · 총 {work:0.#}인일 · 목표 {days}일 · 성공률 {game.ResearchOdds(field, path)}%";
        }

        private void ResearchButton(VisualElement parent, int field, ResearchPath path, VisualElement overlay)
        {
            int cost = game.ResearchCost(field, path);
            parent.Add(Text(ResearchBudget(field, path, game.Company.ProjectEffort), "body"));
            CompanyAction(parent, "연구 시작 · " + MilestoneSimulation.Woon(cost), () =>
            {
                if (!game.StartResearch(field, path)) return;
                if (overlay != null) ClosePopup(overlay);
                SaveAndRefresh("schedule");
            }, game.CanResearch(field, path) && game.Resources >= cost);
        }

        private void BuildResearchDesk()
        {
            var desk = Section("연구 포트폴리오", "연구로 기술을 높이고, 외주로 실적을 쌓습니다. 연구비는 착수 즉시 지출됩니다.");
            var grid = Box("card-grid");
            for (int i = 0; i < game.Company.Research.Length; i++)
            {
                int field = i;
                ResearchAsset asset = game.Company.Research[i];
                bool busy = game.ResearchInProgress(i);
                var card = Section(game.ProductName(i, asset.Generation), game.CompanyRules.Industries[i].Name +
                    (asset.Revision > 0 ? " · 기술 " + asset.Grade + "등급 · " + asset.Generation + "세대 · 연구 " + asset.Revision + "회" : " · 시제품 준비"));
                if (busy) card.Add(Badge("연구 진행 중", "accent"));
                if (asset.Revision == 0)
                {
                    if (!busy) ResearchButton(card, i, ResearchPath.Foundation, null);
                    else CompanyAction(card, "연구 일정", () => Navigate("schedule"));
                }
                else
                {
                    card.Add(DashboardBar("완성도", asset.Quality, asset.Quality.ToString(), "success"));
                    card.Add(DashboardBar("혁신성", asset.Innovation, asset.Innovation.ToString(), "accent"));
                    card.Add(DashboardBar("상업성", asset.Marketability, asset.Marketability.ToString(), "success"));
                    card.Add(DashboardBar("투자 기대감", asset.Hype, asset.Hype.ToString(), "accent"));
                    card.Add(Text("누적 연구비 " + MilestoneSimulation.Woon(asset.Spent) + " · 활용 계약 " + asset.Contracts + "건", "muted"));
                    CompanyAction(card, "추가 연구", () => ShowImprovements(field), !busy);
                    CompanyAction(card, "외주 탐색 · 무료", () => BeginSales(field, 0),
                        !game.MarketWorkActive(CompanyOpportunityKind.Prospecting));
                    CompanyAction(card, "투자 설명회", () => { if (game.Pitch(field)) SaveAndRefresh("codex"); }, game.CanPitch(i));
                    if (!game.CanPitch(i))
                        card.Add(Text(asset.FundedRevision == asset.Revision ? "후속 투자에는 새 연구 성과가 필요합니다." :
                            game.Company.FounderShare <= 5 ? "창업자 지분 부족" :
                            asset.Hype < 15 ? "기대감 15 이상 필요" : "다음 투자 심사 " + game.Date(game.Company.FundingDay) + " 이후", "caption"));
                    CompanyAction(card, "자체 서비스 기획", () => { if (game.PlanService(field)) SaveAndRefresh("codex"); }, game.ServiceReady(i));
                    if (!game.ServiceReady(i)) card.Add(Text("상용화 연구 또는 산업 경험·기술 필요 · 분야별 하나만 운영", "caption"));
                }
                grid.Add(card);
            }
            desk.Add(grid);
            pageContent.Add(desk);
        }

        private void ShowImprovements(int field)
        {
            var asset = game.Company.Research[field];
            var overlay = Box("modal-overlay");
            var dialog = CreatePopupLayout(game.ProductName(field, asset.Generation), "추가 연구 · 보유 현금 " +
                MilestoneSimulation.Woon(game.Resources), out ScrollView scroll, out VisualElement footer);
            scroll.Add(Text("현재 효과 · 납기 +" + asset.Stability * 2 + "일 · 단계별 공수 -" + asset.Productivity +
                " · 서비스 매출 +" + asset.Commercial * 15 + "% · 계약 규모 상한 " + (1 + asset.Performance), "body"));
            for (int i = 1; i < ResearchBenefits.Length; i++)
            {
                ResearchPath path = (ResearchPath)i;
                var card = Section(MilestoneSimulation.ResearchLabels[i], ResearchBenefits[i]);
                if (path == ResearchPath.Generation && asset.Generation < 3)
                    card.Add(Text(game.ProductName(field, asset.Generation + 1) + " · 혁신성 " + 40 * asset.Generation + " 필요", "muted"));
                if (game.CanResearch(field, path)) ResearchButton(card, field, path, overlay);
                else card.Add(Text(path == ResearchPath.Generation && asset.Generation < 3 ? "선행 연구 필요" : "현재 단계 완료", "caption"));
                scroll.Add(card);
            }
            CompanyAction(footer, "닫기", () => ClosePopup(overlay));
            ShowModal(overlay, dialog);
        }

        private void ShowNewsArchive()
        {
            var overlay = Box("modal-overlay");
            var dialog = CreatePopupLayout("경영 뉴스", game.Company.Name, out ScrollView scroll, out VisualElement footer);
            int count = 0;
            for (int i = game.Company.History.Count - 1; i >= 0; i--)
            {
                CompanyHistoryEntry entry = game.Company.History[i];
                if (string.IsNullOrEmpty(entry.Headline)) continue;
                scroll.Add(Badge(game.Date(entry.Day) + " · " + entry.Headline, entry.NewsRisk ? "error" : "success"));
                scroll.Add(Text(entry.NewsDetail, "body"));
                count++;
            }
            if (count == 0) scroll.Add(Text("아직 발행된 소식이 없습니다.", "muted"));
            CompanyAction(footer, "닫기", () => ClosePopup(overlay));
            ShowModal(overlay, dialog);
        }

        private void ShowBusinessNews()
        {
            if (modalHost.Q<VisualElement>("business-news") != null) return;
            var overlay = Box("modal-overlay");
            overlay.name = "business-news";
            overlay.AddToClassList("crisis-overlay");
            var dialog = CreatePopupLayout("경제 속보   ·   " + game.Date(game.Day) + "   /   일시정지", game.Company.Name,
                out ScrollView scroll, out VisualElement footer);
            dialog.AddToClassList("crisis-bulletin");
            bool risk = game.Company.BulletinRisk;
            dialog.AddToClassList(risk ? "business-risk" : "business-growth");
            scroll.Add(Badge(risk ? "경영 주의보" : "기업 동향", risk ? "error" : "success"));
            for (int i = game.Company.FirstUnreadNews - 1; i < game.Company.History.Count; i++)
            {
                CompanyHistoryEntry article = game.Company.History[i];
                if (string.IsNullOrEmpty(article.Headline)) continue;
                Label title = Text(article.Headline, "summary-title");
                title.AddToClassList("crisis-headline");
                title.AddToClassList(article.NewsRisk ? "news-loss" : "news-gain");
                scroll.Add(title);
                scroll.Add(Text(article.NewsDetail, "body"));
            }
            CashOutlook forecast = game.ForecastCash();
            var figures = Box("metric-grid");
            figures.Add(Metric("현금", MilestoneSimulation.Woon(game.Resources), "미지급 " + MilestoneSimulation.Woon(game.Company.Payable)));
            figures.Add(Metric("30일 후 예상 잔액", MilestoneSimulation.Woon(forecast.Balance), "미확정 잔금 제외"));
            figures.Add(Metric("급여 · 임대료 · 이자", MilestoneSimulation.Woon(forecast.Payroll + forecast.Rent + forecast.Interest),
                "만기 원금 별도 " + MilestoneSimulation.Woon(forecast.Principal)));
            figures.Add(Metric("미확정 계약 잔금", MilestoneSimulation.Woon(forecast.Contracts), "향후 30일 목표 납품 기준"));
            scroll.Add(figures);
            scroll.Add(Text("서비스 순수입은 최근 주간 실적이 유지된다고 가정합니다. 대출과 투자 유입은 제외합니다.", "muted"));
            void Read(string page, int view)
            {
                game.AcknowledgeNews();
                ClosePopup(overlay);
                if (view >= 0) { financeView = view; companyOverviewSection = "finance"; }
                SaveAndRefresh(page);
            }
            CompanyAction(footer, "재무", () => Read("overview", 0));
            CompanyAction(footer, "조달", () => Read("overview", 2));
            CompanyAction(footer, "연구", () => Read("codex", -1));
            CompanyAction(footer, "확인", () => Read(activePage, -1));
            ShowModal(overlay, dialog);
        }
    }
}
