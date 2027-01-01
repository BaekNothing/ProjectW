using System;
using UnityEngine.UIElements;

namespace ProjectW.MilestonePrototype
{
    // Preview generation never advances the campaign's simulation streams.
    internal sealed class FoundingPlan
    {
        public const int Freelance = 1, Product = 2, Technical = 3;
        public static int DefaultPurpose(int seed) => Freelance + (seed & int.MaxValue) % 3;
        public readonly int Purpose, Age;
        public readonly string Title;
        public static string Label(int purpose) => purpose == Freelance ? "대학 시절 외주" :
            purpose == Product ? "꿈꾸던 서비스" : "퇴직 후 기술 창업";
        public static string Focus(int direction) => direction == Freelance ? "외주" :
            direction == Product ? "서비스" : direction == Technical ? "기술" : "탐색";
        public static string Benefit(int direction) => direction == Freelance ? "외부 제안 가중치 +50%" :
            direction == Product ? "내부 기획 가중치 +50% · 출시 가능 시 서비스 85%" :
            direction == Technical ? "내부 기획 가중치 +50% · 출시 가능 시 연구 65%" : "기본 제안 비중";
        public readonly string[] Roles;
        public readonly int Capital, Share, Field, Boom, Slump, Technology, Clients;

        public FoundingPlan(int seed, int size, int fields, int purpose)
        {
            var world = new CompanyRandom(seed);
            Boom = world.Next(10007) % fields;
            Slump = (Boom + 1 + world.Next(10009) % Math.Max(1, fields - 1)) % fields;
            var team = new CompanyRandom(unchecked(seed + size * 1907));
            Field = (world.Next(10037) + size) % fields;
            Share = size == 1 ? 100 : size == 2 ? 60 : 40;
            Purpose = purpose >= Freelance && purpose <= Technical ? purpose : DefaultPurpose(seed);
            if (Purpose == Freelance)
            {
                Title = size == 1 ? "수업 사이에 맡던 홈페이지 제작" : size == 2 ? "단골이 생긴 과 동기 둘" : "외주로 독립한 개발 동아리";
                Roles = size == 1 ? new[] { "개발" } : size == 2 ? new[] { "개발", "영업" } : new[] { "개발", "개발", "디자인" };
                Age = 23;
                Capital = 100 * size + team.Next(81);
                Clients = 2;
            }
            else if (Purpose == Product)
            {
                Title = size == 1 ? "혼자 만든 앱의 첫 사업화" : size == 2 ? "제품을 꿈꾸는 두 사람" : "사이드 프로젝트의 독립";
                Roles = size == 1 ? new[] { "개발" } : size == 2 ? new[] { "기획", "개발" } : new[] { "기획", "개발", "디자인" };
                Age = 30;
                Capital = 140 * size + team.Next(151);
                Technology = 1;
            }
            else
            {
                Title = size == 1 ? "퇴직금으로 시작한 개발자" : size == 2 ? "전 직장 연구 동료의 제안" : "베테랑들의 재도전";
                Roles = size == 1 ? new[] { "개발" } : size == 2 ? new[] { "연구", "개발" } : new[] { "연구", "개발", "영업" };
                Age = 45;
                Capital = 200 * size + team.Next(401);
                Technology = 2;
            }
        }

        public string Summary
        {
            get
            {
                string team = Roles[0];
                for (int i = 1; i < Roles.Length; i++) team += " / " + Roles[i];
                return Title + " · " + Label(Purpose) + " · " + team + " · 대표 지분 " + Share + "%";
            }
        }
    }

    public sealed partial class MilestoneSimulation
    {
        public void PrepareFoundingPolicy()
        {
            Company.ChoosingPolicy = true;
            if (Company.FoundingPurpose != 0)
            {
                bool freelance = Company.FoundingPurpose == FoundingPlan.Freelance;
                Company.DefaultEffort = freelance ? 100 : Company.FoundingPurpose == FoundingPlan.Product ? 120 : 140;
                Company.SalesMode = freelance ? 1 : 0;
                Company.SalesChannel = 0;
                Company.SalesTarget = 0;
                return;
            }
            var choices = new CompanyRandom(Company.Seed ^ 0x34d72);
            Company.DefaultEffort = 100 + choices.Next(17) * 10;
            int mode = choices.Next(5);
            Company.SalesMode = mode < 2 ? mode : mode == 2 ? 7 : mode == 3 ? 14 : 30;
            Company.SalesChannel = choices.Next(3);
            Company.SalesTarget = choices.Next(3);
        }

        public int FirstResearchField => Company.PrimaryIndustry > 0 ? Company.PrimaryIndustry - 1 : 0;

        private void FoundCompany(FoundingPlan plan)
        {
            Resources = plan.Capital;
            Company.FoundingPurpose = Company.Direction = plan.Purpose;
            if (plan.Purpose == FoundingPlan.Product) Company.Research[plan.Field].Commercial = 1;
            Company.FounderShare = plan.Share;
            Company.PrimaryIndustry = plan.Field + 1;
            Company.Experience[plan.Field] = 1;
            Company.Technology[plan.Field] = plan.Technology;
            Company.Clients[plan.Field] = plan.Clients;
            RestoreClients();
            Company.NextOpportunityDay = Day + 14;
            Company.NextRivalDay = Day + 28;
            Company.FoundingStory = plan.Summary + " · " + CompanyRules.Industries[plan.Field].Name + " · " + Woon(Resources);
            for (int i = 0; i < plan.Roles.Length; i++)
            {
                string role = plan.Roles[i];
                WorkRole specialty = role == "개발" ? WorkRole.Tech : role == "디자인" ? WorkRole.Adaptation :
                    role == "연구" ? WorkRole.Analysis : WorkRole.Management;
                // Prefer distinct authored employees who already match the role.
                CrewMember template = null;
                foreach (CrewMember candidate in baseCrew)
                {
                    if (EmployeeIndex(candidate.Id) >= 0) continue;
                    if (template == null) template = candidate;
                    if (candidate.Specialty == specialty) { template = candidate; break; }
                }
                var member = CloneCrewDefinition(template ?? baseCrew[i % baseCrew.Length]);
                if (template == null) member.Id = "founder-" + i;
                member.Specialty = specialty;
                member.FoundingMember = true;
                member.EntryAge = plan.Age + i;
                member.Representative = i == 0;
                member.Memo = (i == 0 ? "대표" : "공동창업자") + " · " + role;
                member.Competencies[(int)specialty] = Math.Max(6, member.Competencies[(int)specialty]);
                if (role == "영업") { member.Competencies[5] = 7; member.Competencies[2] = 5; }
                if (role == "기획") { member.Competencies[2] = 7; member.Competencies[1] = 6; member.Competencies[5] = 5; }
                Crew.Add(member);
            }
        }

        private void RecordDirection(int direction)
        {
            if (Company.Direction == direction)
            {
                Company.DirectionStreak = 0;
                return;
            }
            Company.DirectionStreak = Company.RecentDirection == direction ? Company.DirectionStreak + 1 : 1;
            Company.RecentDirection = direction;
            if (Company.DirectionStreak < 3) return;
            Company.Direction = direction;
            Company.DirectionStreak = 0;
            RecordCompanyEvent("기업 경향 전환 · " + FoundingPlan.Focus(direction) + " 중심");
        }

        public bool MarketWorkActive(CompanyOpportunityKind kind)
        {
            foreach (WorkGroup group in Groups)
                if (group.CompanyKind == kind && group.State != WorkState.Failed && group.State != WorkState.Complete)
                    return true;
            return false;
        }

        private void AddMarketTask(WorkGroup group, string taskName, int competency, int effort)
        {
            group.Required = false;
            group.CompanyOpportunityId = group.Id;
            group.PredecessorIds = Array.Empty<string>();
            group.Priority = Groups.Count;
            group.State = WorkState.Available;
            group.SoftDeadline = group.HardDeadline;
            Groups.Add(group);
            Tasks.Add(new WorkTask { Id = group.Id + "-task", GroupId = group.Id, Name = taskName,
                Required = true, RequiredRole = competency == 0 ? WorkRole.Tech : WorkRole.Management,
                RequiredCompetencies = new[] { competency }, MinimumCompetencies = new[] { 3 },
                RequiredWork = effort, Deadline = group.HardDeadline, State = TaskState.Available, Difficulty = 1 });
            RefreshStates();
            RecordCompanyEvent(group.Name + " 착수");
        }

        public bool StartProspecting(int field, int channel)
        {
            if (!IsCompany || IsLost || Company.ChoosingTeam || HasPendingCriticalChoice || Company.Pending != null ||
                field < 0 || field >= Company.Market.Length || channel < 0 || channel > 2 ||
                MarketWorkActive(CompanyOpportunityKind.Prospecting)) return false;
            if (!CanSell(field) || Company.ChoosingPolicy || Company.ChoosingResearch) return false;
            int cost = channel == 1 ? 2 : 0;
            if (Resources < cost || (channel == 2 && Company.Clients[field] == 0 && Company.Connections == 0)) return false;
            string activity = channel == 0 ? "외주 플랫폼 탐색" : channel == 1 ? "기업 방문" : "거래처 소개 요청";
            if (cost > 0) ChangeFunds(-cost, "영업비 · " + activity);
            AddMarketTask(new WorkGroup { Id = "sales-" + (++Company.OpportunitySequence),
                Name = CompanyRules.Industries[field].Name + " · " + activity, SalesChannel = channel,
                CompanyIndustry = field, CompanyKind = CompanyOpportunityKind.Prospecting, HardDeadline = Day + 14 },
                activity, 5, channel == 1 ? 3 : channel == 2 ? 2 : 1);
            return true;
        }

        public void RunSalesPolicy()
        {
            if (!IsCompany || !HasPortfolio || !CanAdvanceDay || Company.Ended || Company.SalesMode == 0 ||
                Day < Company.NextSalesDay || MarketWorkActive(CompanyOpportunityKind.Prospecting)) return;
            if (Company.SalesMode == 1)
                foreach (WorkGroup work in Groups)
                    if (work.State != WorkState.Complete && work.State != WorkState.Failed && IsWorkVisible(work)) return;

            int field = Company.SalesTarget == 0 ? Company.PrimaryIndustry - 1 : -1;
            if (Company.SalesTarget == 2) field = Company.SalesCursor % Company.Market.Length;
            field = SalesField(field);
            int channel = Company.SalesChannel;
            if (channel == 1 && Resources < 2)
            {
                if (!Company.VisitDeferred)
                {
                    const string notice = "기업 방문 보류 · 영업비 200,000 WN이 확보되면 재시도합니다.";
                    SalesResult(notice);
                    Log(notice);
                    Company.VisitDeferred = true;
                }
                return;
            }
            bool fallback = channel == 2 && Company.Clients[field] == 0 && Company.Connections == 0;
            if (!StartProspecting(field, fallback ? 0 : channel)) return;
            Company.VisitDeferred = false;
            if (Company.SalesTarget == 2) Company.SalesCursor = (field + 1) % Company.Market.Length;
            Company.NextSalesDay = Day + Company.SalesMode;
            SalesResult(CompanyRules.Industries[field].Name +
                (fallback ? " · 소개처가 없어 무료 플랫폼 탐색 시작" : " · 자동 영업 시작"));
        }

        private void PrepareBid(WorkGroup group)
        {
            int field = group.CompanyIndustry;
            CompanyIndustry industry = CompanyRules.Industries[field];
            int skill = 0;
            foreach (WorkTask task in Tasks)
                if (task.GroupId == group.Id && task.LastWorker >= 0 && task.LastWorker < Crew.Count)
                    skill = Crew[task.LastWorker].Competencies[5];
            int channel = group.SalesChannel;
            int chance = 30 + (RepresentativeIndex >= 0 && Crew[RepresentativeIndex].ManagementOnly ? 10 : 0) + skill * 5 + Math.Min(15, Company.Portfolio[field] * 3 + Company.Clients[field] * 4)
                + (channel == 2 ? 20 : channel == 1 ? 12 : 0) + (100 - Company.Competition[field]) / 4 + Math.Min(10, Company.Connections * 2);
            int demand = Math.Max(60, Math.Min(200, Company.Market[field]));
            Company.Pending = new CompanyOpportunity { Id = "lead-" + (++Company.OpportunitySequence),
                Industry = field, Source = CompanyOpportunitySource.Outbound, Kind = CompanyOpportunityKind.Contract,
                Expires = Day + 5, RequiredCapacity = industry.ContractCapacity, MarketDemand = Company.Market[field],
                PlannedDurationDays = ProjectDurationDays(1, industry.WorkDays, Company.Next(100)),
                Reward = Math.Max(1, industry.ContractReward * demand / 100 * (channel == 1 ? 120 : 100) / 100),
                BidChance = Math.Max(20, Math.Min(90, chance)) };
            if (channel == 0 && Company.Next(100) < 60)
            {
                Company.Pending.SoloJob = true;
                Company.Pending.RequiredCapacity = 1;
                Company.Pending.PlannedDurationDays = 10;
                Company.Pending.Reward = 30 + 10 * Company.Next(4);
            }
            IdentifyClient(Company.Pending);
            SalesResult(group.Name + " 완료 · 담당 영업 역량 " + skill + " · " + CompanyOpportunityName(Company.Pending));
        }

        public int QuoteChance(int tier) => Math.Max(5, Math.Min(98, Company.Pending.BidChance - tier * 18 - Company.Research[Company.Pending.Industry].TrustPenalty));
        public int QuotePrice(int tier) => Math.Max(1, Company.Pending.Reward * (100 + tier * 20) / 100);

        public bool SubmitQuote(int tier)
        {
            if (!IsCompany || IsLost || Company.Pending == null || Company.Pending.Source != CompanyOpportunitySource.Outbound ||
                tier < -1 || tier > 1) return false;
            CompanyOpportunity bid = Company.Pending;
            int chance = QuoteChance(tier);
            int price = QuotePrice(tier);
            Company.Pending = null;
            string name = CompanyOpportunityName(bid);
            bool won = Company.Next(100) < chance;
            if (won)
            {
                bid.Reward = price;
                CreateCompanyWork(bid, name);
            }
            SalesResult((won ? "수주 성공 · " : "경쟁사 수주 · ") + name + " · 제시액 " + Woon(price) + " · 확률 " + chance + "%");
            return true;
        }

        private void SalesResult(string result)
        {
            Company.SalesReport = result;
            RecordCompanyEvent(result);
        }

        public const int DefenseDays = 10;
        public const int DefenseWork = 5;

        private void CheckRival()
        {
            if (!HasPortfolio || IsLost || HasPendingCriticalChoice || HasPendingPersonnelDecision || Company.Pending != null || Day < Company.NextRivalDay || !StoryDue || !MajorDue ||
                MarketWorkActive(CompanyOpportunityKind.Defense)) return;
            foreach (CompanyService service in Company.Services)
                if (service.Stage != CompanyServiceStage.Closed && service.Customers >= 15 && Day - service.LaunchDay >= 28 &&
                    RollNaturalStory(ServiceRival))
                {
                    OpenRival(service.Industry, service.Id, service.Customers / 3);
                    return;
                }
            for (int i = 0; i < Company.Clients.Length; i++)
                if (Company.Clients[i] >= 3 && RollNaturalStory(ClientRival))
                {
                    OpenRival(i, null, Company.Clients[i] / 2);
                    return;
                }
        }

        private void OpenRival(int field, string serviceId, int risk)
        {
            Company.Pending = new CompanyOpportunity { Id = "rival-" + (++Company.OpportunitySequence),
                Kind = CompanyOpportunityKind.Rival, Industry = field, Expires = Day + 5,
                TargetServiceId = serviceId, ClientsAtRisk = risk, Cost = CompanyRules.MarketingCost };
            if (string.IsNullOrEmpty(serviceId)) Company.Pending.RiskClientIds = ActiveClients(field, risk);
            Company.LastStoryDay = Company.LastMajorDay = Day;
            Company.NextRivalDay = Day + 56;
            RecordCompanyEvent(CompanyOpportunityName(Company.Pending));
        }

        public bool ResolveRival(int choice)
        {
            if (!IsCompany || IsLost || Company.Pending == null || Company.Pending.Kind != CompanyOpportunityKind.Rival ||
                choice < 0 || choice > 2) return false;
            CompanyOpportunity offer = Company.Pending;
            if (choice == 0 && Resources < offer.Cost) return false;
            Company.Pending = null;
            string name = CompanyOpportunityName(offer);
            if (choice == 0)
            {
                ChangeFunds(-offer.Cost, "고객 유지 프로모션");
                SalesResult(name + " · 프로모션으로 방어");
            }
            else if (choice == 1)
            {
                bool service = !string.IsNullOrEmpty(offer.TargetServiceId);
                string task = service ? "차별화 기능 개발" : "고객사 재계약 협상";
                AddMarketTask(new WorkGroup { Id = offer.Id, CompanyIndustry = offer.Industry,
                    CompanyKind = CompanyOpportunityKind.Defense, DefenseServiceId = offer.TargetServiceId, RiskClientIds = offer.RiskClientIds,
                    Name = CompanyRules.Industries[offer.Industry].Name + " · " + task,
                    HardDeadline = Day + DefenseDays, ClientsAtRisk = offer.ClientsAtRisk, Urgent = true, Required = false },
                    task, service ? 0 : 5, DefenseWork);
            }
            else LoseClients(offer.Industry, offer.TargetServiceId, offer.ClientsAtRisk, name, offer.RiskClientIds);
            return true;
        }

        private void LoseClients(int field, string serviceId, int risk, string reason, int[] targets = null)
        {
            if (string.IsNullOrEmpty(serviceId))
            {
                int lost = 0;
                string names = "";
                foreach (int id in targets ?? ActiveClients(field, risk))
                {
                    ClientAccount account = Client(id);
                    if (account == null || !account.Active) continue;
                    account.Active = false;
                    names += (lost == 0 ? "" : ", ") + account.Name;
                    lost++;
                }
                Company.Clients[field] -= lost;
                SalesResult(reason + " · 거래처 " + lost + "곳 이탈 " + names);
                return;
            }
            foreach (CompanyService service in Company.Services)
                if (service.Id == serviceId && service.Stage != CompanyServiceStage.Closed)
                {
                    int lost = Math.Min(service.Customers, risk);
                    service.Customers -= lost;
                    if (service.Customers == 0) service.Stage = CompanyServiceStage.Closed;
                    SalesResult(reason + " · 서비스 고객 " + lost + "명 이탈");
                    return;
                }
            SalesResult(reason + " · 이미 종료된 서비스");
        }

        private void FailMarketWork(WorkGroup group)
        {
            if (string.IsNullOrEmpty(group.CompanyOpportunityId)) return;
            if (group.CompanyKind == CompanyOpportunityKind.Research) FinishResearch(group, true);
            if (group.CompanyKind == CompanyOpportunityKind.Defense)
                LoseClients(group.CompanyIndustry, group.DefenseServiceId, group.ClientsAtRisk, group.Name + " 기한 초과", group.RiskClientIds);
            if (group.CompanyKind == CompanyOpportunityKind.Contract && Company.Clients[group.CompanyIndustry] > 0)
                LoseClients(group.CompanyIndustry, null, 1, group.Name + " 납품 실패",
                    Client(group.ClientId)?.Active == true ? new[] { group.ClientId } : null);
            if (group.CompanyKind == CompanyOpportunityKind.Prospecting)
                SalesResult(group.Name + " · 기한 내 상담 실패");
        }
    }

    public sealed partial class ProjectWUiController
    {
        private void ShowFounders()
        {
            if (HasOpenPopup()) return;
            var overlay = Box("modal-overlay");
            CompanyIndustry[] fields = game.CompanyRules.Industries;
            int boom = 0, slump = 0;
            for (int i = 1; i < fields.Length; i++)
            {
                if (game.Company.Economy[i] > game.Company.Economy[boom]) boom = i;
                if (game.Company.Economy[i] < game.Company.Economy[slump]) slump = i;
            }
            var dialog = CreatePopupLayout("누구와 창업할까요?", "호황  " + fields[boom].Name +
                (fields.Length > 1 ? "    ·    불황  " + fields[slump].Name : ""),
                out ScrollView scroll, out VisualElement footer);
            scroll.Add(Text("다음 화면에서 함께할 창업자 중 대표를 고릅니다. 창업 멤버는 기본급의 절반을 받습니다. 전문 분야는 경험 1로 시작합니다.", "body"));
            var choices = Box("company-section-tabs");
            var cards = new VisualElement();
            scroll.Add(choices);
            scroll.Add(cards);
            void Preview(int purpose)
            {
                choices.Clear();
                cards.Clear();
                for (int i = FoundingPlan.Freelance; i <= FoundingPlan.Technical; i++)
                {
                    int choice = i;
                    PolicyChoice(choices, FoundingPlan.Label(i), purpose == i, () => Preview(choice));
                }
                string story = purpose == FoundingPlan.Freelance ? "재학 중 만난 단골 두 곳과 독립합니다." :
                    purpose == FoundingPlan.Product ? "전문 분야의 상용화 1단계로 시작해 첫 연구 후 바로 서비스를 개발할 수 있습니다." :
                    "퇴직금과 실무 기술을 바탕으로 연구를 이어갑니다.";
                cards.Add(Text(story + " " + FoundingPlan.Benefit(purpose), "body"));
                for (int size = 1; size <= 3; size++)
                {
                    int selected = size;
                    var plan = new FoundingPlan(game.Company.Seed, size, fields.Length, purpose);
                    var card = Section(size + "인 창업", plan.Summary);
                    card.Add(Text(plan.Age + "세부터 · 자본 " + MilestoneSimulation.Woon(plan.Capital) + " · 월 기본급 합계 " +
                        MilestoneSimulation.Woon(size * (game.InitialBaseSalary / 2)), "body"));
                    card.Add(Text(fields[plan.Field].Name + " 전문 · 기술 " + plan.Technology + "단계 · 거래처 " + plan.Clients + "곳", "body"));
                    CompanyAction(card, size + "인 팀으로 창업", () =>
                    {
                        if (!game.Company.ChoosingTeam) return;
                        var startup = new MilestoneSimulation(TaskSystemDataLoader.Load(), game.Company.Seed, selected, plan.Purpose);
                        startup.Company.RunId = game.Company.RunId;
                        startup.Company.Name = game.Company.Name;
                        startup.PrepareFoundingPolicy();
                        startup.SetAutomaticOperations(automationEnabled);
                        if (!ProjectWSaveStore.SaveCampaign(CampaignSaveKey, startup.CreateSnapshot()))
                        {
                            scroll.Add(Text("저장하지 못했습니다. 저장 공간을 확인하고 다시 선택해 주세요.", "body"));
                            return;
                        }
                        game = startup;
                        ResetNotificationTracking();
                        ClosePopup(overlay);
                        companyOverviewSection = "dashboard";
                        simulatedDayElapsed = 0f;
                        lastAutomationUpdateAt = UnityEngine.Time.unscaledTime;
                        Navigate("codex");
                    });
                    cards.Add(card);
                }
            }
            Preview(FoundingPlan.DefaultPurpose(game.Company.Seed));
            footer.Add(Text("첫 연구를 마친 분야에서 외주와 투자가 열립니다.", "muted"));
            ShowModal(overlay, dialog);
        }

        private static readonly string[] Channels = { "플랫폼 탐색 · 무료", "기업 방문 · 회당 200,000 WN", "거래처 소개 · 무료" };
        private static readonly string[] Targets = { "주력 우선", "시장 유망 분야", "전체 순환" };
        private static readonly int[] Modes = { 0, 1, 7, 14, 30 };
        private static string SalesTiming(int mode) => mode == 0 ? "수동" : mode == 1 ? "일이 없을 때" : mode + "일마다";
        private string PrimaryName(int primary) => primary == 0 ? "미지정" : game.CompanyRules.Industries[primary - 1].Name;

        private void AddPolicySummary()
        {
            CompanyState state = game.Company;
            var row = Box("company-section-tabs");
            CompanyAction(row, "경영 정책  ·  " + PrimaryName(state.PrimaryIndustry) + "  /  " +
                SalesTiming(state.SalesMode) + "  /  " + Channels[state.SalesChannel] + "  /  투입 " + state.ProjectEffort + "%", ShowPolicy);
            pageContent.Add(row);
        }

        private sealed class EffortSelection
        {
            public int Value;
        }

        private void AddEffortPicker(VisualElement parent, EffortSelection choice, Action changed = null,
            WorkTask task = null)
        {
            var controls = Box("company-section-tabs");
            controls.AddToClassList("effort-picker");
            var summary = Text("", "body");
            parent.Add(summary);
            parent.Add(controls);
            void Refresh()
            {
                controls.Clear();
                int value = choice.Value;
                summary.text = $"목표 {value}%  ·  품질 하한 {MilestoneSimulation.QualityFloor(value)}점 ({MilestoneSimulation.QualityGrade(MilestoneSimulation.QualityFloor(value))})  ·  B등급이 평균";
                void Option(string name, int next)
                {
                    var button = ActionButton(name, next == value ? "primary" : "secondary");
                    button.SetEnabled(next >= 100 && next <= 260 && (task == null || game.CanSetEffort(task, next)));
                    button.clicked += () =>
                    {
                        choice.Value = next;
                        Refresh();
                        changed?.Invoke();
                    };
                    controls.Add(button);
                }
                Option("−10%", value - 10);
                Option("속도 100%", 100);
                Option("균형 180%", 180);
                Option("완성도 260%", 260);
                Option("+10%", value + 10);
            }
            Refresh();
        }

        private void ShowPolicy()
        {
            if (HasOpenPopup()) return;
            CompanyState state = game.Company;
            bool initial = state.ChoosingPolicy;
            int primary = state.PrimaryIndustry, mode = state.SalesMode, target = state.SalesTarget, channel = state.SalesChannel;
            var overlay = Box("modal-overlay");
            var dialog = CreatePopupLayout(initial ? "창업 정책 설정" : "경영 정책",
                initial ? "창업 목적에 맞춘 추천 정책입니다. 자유롭게 변경하세요." : "주력 분야의 제안과 내부 기획 가중치 +50%  ·  회사에서 언제든 변경 가능",
                out ScrollView scroll, out VisualElement footer);
            int representative = game.RepresentativeIndex;
            var leaders = Box("company-section-tabs");
            if (initial)
            {
                scroll.Add(Text("내가 맡을 대표 · 만 65세 정년", "summary-title"));
                scroll.Add(leaders);
            }
            var fields = Box("company-section-tabs");
            var times = Box("company-section-tabs");
            var methods = Box("company-section-tabs");
            var targets = Box("company-section-tabs");
            scroll.Add(Text("주력 분야", "summary-title"));
            scroll.Add(fields);
            var effort = new EffortSelection { Value = state.ProjectEffort };
            scroll.Add(Text("신규 프로젝트 기본 투입", "summary-title"));
            AddEffortPicker(scroll, effort);
            scroll.Add(Text("기존 프로젝트는 유지됩니다. 업무 일정에서 단계별로 바꿀 수 있습니다.", "muted"));
            scroll.Add(Text("영업 실행", "summary-title"));
            scroll.Add(times);
            scroll.Add(Text("영업 방식", "summary-title"));
            scroll.Add(methods);
            scroll.Add(Text("영업 대상", "summary-title"));
            scroll.Add(targets);
            scroll.Add(Text("주력 미지정 시 유망 분야를 선택합니다. 거래처와 인맥이 없으면 무료 탐색으로 전환합니다. 영업 업무만 생성하며 견적과 계약은 직접 결정합니다.", "body"));
            void Refresh()
            {
                fields.Clear(); times.Clear(); methods.Clear(); targets.Clear();
                leaders.Clear();
                if (initial)
                    for (int i = 0; i < game.Crew.Count; i++)
                    {
                        int index = i;
                        CrewMember person = game.Crew[i];
                        if (!person.FoundingMember || person.Departed) continue;
                        PolicyChoice(leaders, person.Name + " · " + RoleLabel(person.Specialty) + " · " +
                            game.EmployeeAge(person) + "세", representative == i, () => { representative = index; Refresh(); });
                    }
                for (int i = 0; i <= state.Market.Length; i++)
                {
                    int n = i;
                    PolicyChoice(fields, PrimaryName(n), primary == n, () => { primary = n; Refresh(); });
                }
                foreach (int n in Modes)
                    PolicyChoice(times, SalesTiming(n), mode == n, () => { mode = n; Refresh(); });
                for (int i = 0; i < Channels.Length; i++)
                {
                    int n = i;
                    PolicyChoice(methods, Channels[n], channel == n, () => { channel = n; Refresh(); });
                    PolicyChoice(targets, Targets[n], target == n, () => { target = n; Refresh(); });
                }
            }
            Refresh();
            if (!initial) CompanyAction(footer, "취소", () => ClosePopup(overlay));
            CompanyAction(footer, initial ? "창업하기" : "적용", () =>
            {
                if (primary != state.PrimaryIndustry) game.SetCompanyPrimaryIndustry(primary - 1);
                if (mode != state.SalesMode || initial) state.NextSalesDay = game.Day + (mode > 1 ? mode : 0);
                state.DefaultEffort = effort.Value;
                if (initial) game.ChooseRepresentative(representative);
                state.ChoosingPolicy = false;
                if (initial) state.ChoosingResearch = true;
                state.SalesMode = mode;
                state.SalesChannel = channel;
                state.SalesTarget = target;
                if (channel != 1 || mode == 0) state.VisitDeferred = false;
                game.RunSalesPolicy();
                ClosePopup(overlay);
                SaveAndRefresh(activePage);
            });
            ShowModal(overlay, dialog);
        }

        private void PolicyChoice(VisualElement row, string label, bool selected, Action choose)
        {
            Button option = ActionButton(label, selected ? "primary" : "secondary");
            option.clicked += choose;
            row.Add(option);
        }

        private void BuildSalesDesk()
        {
            CompanyState company = game.Company;
            var desk = Section("직접 영업", "아래 산업에서 주력 분야를 바꾸면 영업 대상도 바뀝니다.");
            desk.Add(Text($"인맥 {company.Connections}명 · 수주율 +{Math.Min(10, company.Connections * 2)}%p · 거래처 없이도 인맥으로 소개 가능", "body"));
            if (company.SalesMode > 1)
                desk.Add(Text(SalesTiming(company.SalesMode) + " · 다음 자동 영업 " +
                    game.Date(Math.Max(company.NextSalesDay, game.Day)) + " 이후 · " + Targets[company.SalesTarget], "body"));
            if (!string.IsNullOrEmpty(company.FoundingStory)) desk.Add(Text(company.FoundingStory, "muted"));
            desk.Add(Text("현재 경향 · " + FoundingPlan.Focus(company.Direction) + " · " + FoundingPlan.Benefit(company.Direction), "body"));
            desk.Add(Text("납품은 외주, 출시와 상용화는 서비스, 그 외 개량은 기술 실적입니다. 같은 방향으로 3회 연속 성공하면 경향이 바뀝니다." +
                (company.DirectionStreak > 0 ? " 현재 " + FoundingPlan.Focus(company.RecentDirection) + " " + company.DirectionStreak + "/3" : ""), "muted"));
            if (!string.IsNullOrEmpty(company.SalesReport)) desk.Add(Text(company.SalesReport, "muted"));
            int field = company.PrimaryIndustry - 1;
            if (game.MarketWorkActive(CompanyOpportunityKind.Prospecting))
            {
                desk.Add(Text("영업 진행 중 · 상담을 마치면 견적을 제시할 수 있습니다.", "body"));
                CompanyAction(desk, "업무 일정 확인", () => Navigate("schedule"));
            }
            else if (field >= 0 && !game.CanSell(field))
                desk.Add(Text("주력 분야의 기초 연구를 완료하면 영업할 수 있습니다.", "muted"));
            else if (field >= 0)
            {
                desk.Add(Text(game.CompanyRules.Industries[field].Name + " · 거래처 " + company.Clients[field] +
                    "곳 · 영업도 직원의 근무 시간을 씁니다.", "body"));
                if (company.Research[field].TrustPenalty > 0)
                    desk.Add(Text($"납품 신뢰 하락 · 견적 수주율 −{company.Research[field].TrustPenalty}%p · 정상 납품 시 5%p 회복", "muted"));
                desk.Add(Text("외주 사이트 공고의 60%는 1인 단순 작업입니다. 기본 5인일 · 표준 견적 300만~600만 WN", "muted"));
                CompanyAction(desk, "플랫폼 탐색 · 1인일 · 무료", () => BeginSales(field, 0));
                CompanyAction(desk, "기업 방문 · 3인일 · 200,000 WN", () => BeginSales(field, 1), game.Resources >= 2);
                CompanyAction(desk, "거래처 소개 · 2인일 · 무료", () => BeginSales(field, 2), company.Clients[field] > 0 || company.Connections > 0);
                desk.Add(Text("기업 방문은 기준액 +20%, 수주율 +12%p입니다. 소개는 거래처 또는 인맥이 있으면 가능하며 수주율이 20%p 오릅니다. 표준 견적 수주율 상한은 90%입니다.", "muted"));
            }
            else desk.Add(Text("영업할 산업을 주력 분야로 지정하세요.", "body"));
            CompanyAction(desk, "경영 정책", ShowPolicy);
            CompanyAction(desk, "거래처 명부 · 거래 이력", ShowClients);
            pageContent.Add(desk);
        }

        private void BeginSales(int field, int channel)
        {
            if (game.StartProspecting(field, channel)) SaveAndRefresh("schedule");
        }

        private static void AddTemporaryArtMark(VisualElement art)
        {
            art.AddToClassList("temporary-art");
            var bands = Box("temporary-bands");
            bands.pickingMode = PickingMode.Ignore;
            const string repeat = "TEMPORARY       TEMPORARY       TEMPORARY       TEMPORARY       ";
            for (int i = 0; i < 11; i++)
            {
                var line = Text(repeat + repeat + repeat, "temporary-stripe");
                line.pickingMode = PickingMode.Ignore;
                bands.Add(line);
            }
            art.Add(bands);
        }

        private void ShowMarketDecision(CompanyOpportunity offer, VisualElement overlay)
        {
            bool rival = offer.Kind == CompanyOpportunityKind.Rival;
            var dialog = CreatePopupLayout(rival ? "긴급 속보   ·   " + game.Date(game.Day) + "   /   일시정지" : "직접 영업 · 견적 제출",
                rival ? null : game.CompanyOpportunityName(offer), out ScrollView scroll, out VisualElement footer);
            AddClientBadge(scroll, offer.ClientId);
            if (rival)
            {
                overlay.AddToClassList("crisis-overlay");
                dialog.AddToClassList("crisis-bulletin");
                bool launch = !string.IsNullOrEmpty(offer.TargetServiceId);
                CompanyIndustry field = game.CompanyRules.Industries[offer.Industry];
                var illustration = Box("crisis-art");
                illustration.AddToClassList(launch ? "rival-launch" : "rival-price");
                if (!usingFallbackUi) AddTemporaryArtMark(illustration);
                scroll.Add(illustration);

                Label headline = Text(launch ? "경쟁사, 핵심 기능 무료로 공개" : "경쟁사, 재계약 앞두고 단가 인하", "summary-title");
                headline.AddToClassList("crisis-headline");
                scroll.Add(headline);
                scroll.Add(Text(launch
                    ? "경쟁사가 신제품 발표회에서 무료 서비스를 공개했습니다. " + field.Service + " 고객들이 이용료를 비교하며 이전을 검토하고 있습니다."
                    : field.Name + " 분야 거래처에 더 낮은 견적서가 도착했습니다. 계약 갱신을 앞둔 담당자들이 우리 쪽에도 가격 조정을 요청했습니다.", "body"));

                string atRisk = launch ? "고객 " + offer.ClientsAtRisk + "명" : "거래처 " + offer.ClientsAtRisk + "곳";
                Label risk = Text("대응하지 않으면 " + atRisk + " 이탈", "summary-title");
                risk.AddToClassList("crisis-risk");
                scroll.Add(risk);
                if (offer.RiskClientIds != null)
                    foreach (int id in offer.RiskClientIds) AddClientBadge(scroll, id);
                bool affordable = game.Resources >= offer.Cost;
                scroll.Add(Text((affordable ? "프로모션으로 즉시 이탈을 막을 수 있습니다. " : "프로모션 자금이 부족합니다. ") +
                    "직접 대응은 " + MilestoneSimulation.DefenseWork + "인일이 필요하며 기한을 넘기면 이탈합니다.", "muted"));

                CompanyAction(footer, "프로모션\n" + MilestoneSimulation.Woon(offer.Cost), () => FinishRival(overlay, 0), affordable);
                CompanyAction(footer, (launch ? "차별화 기능 개발" : "재계약 협상") + "\n" +
                    game.Date(game.Day + MilestoneSimulation.DefenseDays) + "까지", () => FinishRival(overlay, 1));
                CompanyAction(footer, "이탈 감수\n" + atRisk, () => FinishRival(overlay, 2));
            }
            else
            {
                scroll.Add(Text(game.Company.SalesReport, "body"));
                if (offer.SoloJob) scroll.Add(Text("외주 사이트 · 1인 단순 작업 · 개발 1단계 · 기본 5인일", "body"));
                scroll.Add(Text($"시장 수요 {offer.MarketDemand} · 예상 {offer.PlannedDurationDays}일 · 요구 생산력 {offer.RequiredCapacity}", "body"));
                scroll.Add(Text("표준 견적 기준 · " + game.OfferForecast(offer), "body"));
                scroll.Add(Text("견적은 한 번만 제출합니다. 수주하면 업무 일정에 계약이 추가되며 대금은 납품 후 매월 24일에 받습니다. 투입 목표를 높여도 계약 납기는 그대로입니다.", "body"));
                for (int tier = -1; tier <= 1; tier++)
                {
                    int priceTier = tier;
                    string label = tier == -1 ? "할인" : tier == 0 ? "표준" : "고가";
                    CompanyAction(scroll, label + " · " + MilestoneSimulation.Woon(game.QuotePrice(tier)) +
                        " · " + game.QuoteChance(tier) + "%", () =>
                    {
                        if (!game.SubmitQuote(priceTier)) return;
                        ClosePopup(overlay);
                        SaveAndRefresh("codex");
                    });
                }
                CompanyAction(footer, "입찰 포기", () => { game.DecideCompanyOpportunity(false); ClosePopup(overlay); SaveAndRefresh("codex"); });
            }
            ShowModal(overlay, dialog);
        }

        private void FinishRival(VisualElement overlay, int choice)
        {
            if (!game.ResolveRival(choice)) return;
            ClosePopup(overlay);
            SaveAndRefresh(choice == 1 ? "schedule" : "codex");
        }
    }
}
