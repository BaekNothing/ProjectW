using System;
using System.Linq;

namespace ProjectW.MilestonePrototype
{
    public sealed partial class MilestoneSimulation
    {
        public const int FateUsesPerRun = 1;

        public CompanySettings CompanyRules { get; private set; }
        public CompanyState Company { get; private set; }
        public bool IsCompany => Company != null;
        public int ActiveEmployees
        {
            get { int count = 0; foreach (CrewMember employee in Crew) if (!employee.Departed) count++; return count; }
        }

        public static string Woon(int amount) => $"{(long)amount * 100000:N0} WN";

        private string EmployeeId(int index) => index >= 0 && index < Crew.Count ? Crew[index].Id : null;

        private int EmployeeIndex(string id)
        {
            if (string.IsNullOrEmpty(id)) return -1;
            for (int i = 0; i < Crew.Count; i++) if (Crew[i].Id == id) return i;
            return -1;
        }

        private void SaveEmployeeReferences()
        {
            foreach (WorkTask task in Tasks)
            {
                task.AssignedEmployeeId = EmployeeId(task.AssignedCharacter);
                task.ScheduledEmployeeId = EmployeeId(task.ScheduledWorker);
                task.PlannedEmployeeId = EmployeeId(task.PlannedCharacter);
            }
        }

        private void RestoreEmployeeReferences()
        {
            foreach (WorkTask task in Tasks)
            {
                task.AssignedCharacter = EmployeeIndex(task.AssignedEmployeeId);
                task.ScheduledWorker = EmployeeIndex(task.ScheduledEmployeeId);
                task.PlannedCharacter = EmployeeIndex(task.PlannedEmployeeId);
            }
        }

        private void InitializeCompany(CompanySettings settings, int seed)
        {
            CompanyRules = settings;
            if (settings == null) return;
            Company = new CompanyState { Seed = seed, RandomState = seed, CalendarOffset = GameCalendar.StartOffset(seed),
                Market = new int[settings.Industries.Length], Experience = new int[settings.Industries.Length],
                Portfolio = new int[settings.Industries.Length], Technology = new int[settings.Industries.Length] };
            EnsureCompanyMarketState();
            RestoreBusiness();
        }

        private void EnsureCompanyMarketState()
        {
            if (!IsCompany || CompanyRules == null) return;
            int count = CompanyRules.Industries.Length;
            if (Company.Market == null || Company.Market.Length != count) Company.Market = new int[count];
            if (Company.MarketSize == null || Company.MarketSize.Length != count) Company.MarketSize = new int[count];
            if (Company.Economy == null || Company.Economy.Length != count) Company.Economy = new int[count];
            if (Company.Competition == null || Company.Competition.Length != count) Company.Competition = new int[count];
            if (Company.EconomyDirection == null || Company.EconomyDirection.Length != count) Company.EconomyDirection = new int[count];
            if (Company.EconomyPhaseUntil == null || Company.EconomyPhaseUntil.Length != count) Company.EconomyPhaseUntil = new int[count];
            if (Company.Clients == null || Company.Clients.Length != count) Company.Clients = new int[count];
            if (Company.Portfolio == null || Company.Portfolio.Length != count) Company.Portfolio = new int[count];
            if (Company.Experience == null || Company.Experience.Length != count) Company.Experience = new int[count];
            if (Company.Technology == null || Company.Technology.Length != count) Company.Technology = new int[count];
            for (int i = 0; i < count; i++)
            {
                CompanyIndustry industry = CompanyRules.Industries[i];
                if (Company.MarketSize[i] <= 0) Company.MarketSize[i] = Company.Market[i] > 0 ? Company.Market[i] : 100;
                if (Company.MarketCycleOffset == 0)
                    Company.MarketCycleOffset = 1 + new CompanyRandom(Company.Seed ^ 0x5d37).Next(120);
                if (Company.Economy[i] <= 0) Company.Economy[i] = MarketCycleIndex(i, 1);
                if (Company.Competition[i] <= 0) Company.Competition[i] = Math.Max(1, industry.CompetitionSupply);
                RefreshMarketIndex(i);
            }
        }

        public int MarketCycleIndex(int field, int day)
        {
            int month = GameCalendar.MonthIndex(day, CalendarOffset) - GameCalendar.MonthIndex(1, CalendarOffset);
            int phase = (Company.MarketCycleOffset - 1 + field * 120 / Company.Market.Length + month) % 120;
            int wave = phase <= 60 ? phase - 30 : 90 - phase;
            return 100 + CompanyRules.Industries[field].CycleAmplitude * wave / 30;
        }

        private void RefreshMarketIndex(int industry)
        {
            long demand = (long)Company.MarketSize[industry] * Company.Economy[industry];
            Company.Market[industry] = (int)Math.Max(1L, Math.Min(int.MaxValue, demand / Math.Max(1, Company.Competition[industry])));
        }

        public int CompanyValue => IsCompany ? OperatingValue + ExpectationValue : Resources;
        public int OperatingValue
        {
            get
            {
                if (!IsCompany) return Resources;
                int value = Resources - Company.Debt - Company.Payable;
                PeriodResults(Day - 29, Day, out int revenue, out int costs);
                value += Math.Max(0, revenue - costs) * 4;
                foreach (int clients in Company.Clients) value += clients * 15;
                foreach (CompanyService service in Company.Services)
                    if (service.Stage != CompanyServiceStage.Closed) value += Math.Max(0, service.Revenue - service.Costs) * 12;
                return Math.Max(0, value);
            }
        }

        public void RecordCompanyEvent(string description)
        {
            if (!IsCompany) return;
            PeriodResults(Day - 6, Day, out int revenue, out int costs);
            Company.History.Add(new CompanyHistoryEntry { Day = Day, Description = description,
                Cash = Resources, Debt = Company.Debt + Company.Payable, Employees = ActiveEmployees,
                Value = CompanyValue, Revenue = revenue, Costs = costs });
        }

        private void ChangeFunds(int delta, string category)
        {
            if (!IsCompany) { Resources = Math.Max(0, Resources + delta); return; }
            if (delta < 0 && Resources + delta < 0)
            {
                Company.Payable += -(Resources + delta);
                Resources = 0;
            }
            else Resources += delta;
            Company.Ledger.Add(new CompanyLedgerEntry { Day = Day, Category = category,
                Amount = delta, Cash = Resources, Payable = Company.Payable });
            if (Resources > 0 && Company.Payable > 0)
            {
                int paid = Math.Min(Resources, Company.Payable);
                Resources -= paid;
                Company.Payable -= paid;
                Company.Ledger.Add(new CompanyLedgerEntry { Day = Day, Category = "미지급액 상환",
                    Amount = -paid, Cash = Resources, Payable = Company.Payable });
            }
            if (Company.Payable == 0) Company.InsolventSince = 0;
            else if (Company.InsolventSince == 0)
            {
                Company.InsolventSince = Day;
                Log($"지급 불능: 미지급액 {Woon(Company.Payable)} · {category}");
            }
        }

        public int CompanyCapacity => IsCompany ? CompanyRules.Offices[Company.Office].Capacity : int.MaxValue;

        public bool MoveCompanyOffice(int target)
        {
            if (!IsCompany || IsLost || target < 0 || target >= CompanyRules.Offices.Length ||
                target == Company.Office || Company.MovingTo >= 0) return false;
            CompanyOffice office = CompanyRules.Offices[target];
            int reserved = ActiveEmployees;
            foreach (RecruitmentRequest request in Recruitments) if (!request.Completed) reserved++;
            if (office.Capacity < reserved || Resources < office.MoveCost) return false;
            ChangeFunds(-office.MoveCost, "사업장 이전");
            Company.MovingTo = target;
            Company.MoveCompleteDay = Day + office.MoveDays;
            RecordCompanyEvent("이전 시작 · " + office.Name);
            return true;
        }

        public bool CompanyLoan()
        {
            if (!LoanAvailable) return false;
            AddLoan();
            ChangeFunds(CompanyRules.LoanAmount, "대출 조달");
            RecordCompanyEvent("대출 조달");
            return true;
        }

        public bool RepayCompanyLoan()
        {
            if (!IsCompany || IsLost || Company.Debt <= 0 || Resources <= 0) return false;
            int repayment = Math.Min(Company.Debt, Resources);
            PayPrincipal(repayment);
            RecordCompanyEvent("대출 상환");
            return true;
        }

        public bool TrainEmployee(string employeeId)
        {
            int index = EmployeeIndex(employeeId);
            if (!IsCompany || IsLost || index < 0 || Crew[index].Departed || Resources < CompanyRules.TrainingCost) return false;
            foreach (WorkGroup existing in Groups)
                if (existing.TrainingEmployeeId == employeeId && existing.State != WorkState.Complete && existing.State != WorkState.Failed) return false;
            string id = "training-" + (++Company.OpportunitySequence);
            var group = new WorkGroup { Id = id, Name = Crew[index].Name + " 직무 교육", CompanyOpportunityId = id,
                CompanyKind = CompanyOpportunityKind.Training, TrainingEmployeeId = employeeId, CompanyIndustry = -1,
                PredecessorIds = Array.Empty<string>(), Required = false, SoftDeadline = Day + 15, HardDeadline = Day + 25,
                State = WorkState.Available, Priority = Groups.Count };
            Groups.Add(group);
            Tasks.Add(new WorkTask { Id = id + "-task", Name = "직무 교육 및 실습", GroupId = id, Required = true,
                RequiredRole = Crew[index].Specialty, RequiredCompetencies = new[] { 0 }, MinimumCompetencies = new[] { 2 },
                RequiredWork = 3, Deadline = group.HardDeadline, State = TaskState.Available, Difficulty = 1 });
            ChangeFunds(-CompanyRules.TrainingCost, "직무 교육비");
            RecordCompanyEvent(group.Name + " 시작");
            return true;
        }

        private void GenerateCompanyOpportunity()
        {
            if (!HasPortfolio || Company.Pending != null || HasPendingCriticalChoice ||
                Day < Company.NextOpportunityDay || IsLost || Company.FirstUnreadNews > 0) return;
            // Keep room for deliberate exploration and player-initiated sales between offers.
            int interval = Math.Max(CompanyRules.OpportunityInterval, BusinessPhase <= 1 ? 28 : 14);
            long marketTotal = 0;
            for (int i = 0; i < Company.Market.Length; i++) marketTotal += Company.Market[i];
            int averageMarket = (int)Math.Min(int.MaxValue,
                marketTotal / Math.Max(1, Company.Market.Length));
            int marketChance = Math.Max(10, Math.Min(95,
                CompanyRules.OpportunityChancePercent * averageMarket / 100));
            bool guaranteedFirst = string.IsNullOrEmpty(Company.FoundingStory) && Company.OpportunitySequence == 0;
            if (!string.IsNullOrEmpty(Company.FoundingStory))
            {
                int trackRecord = 0;
                foreach (int completed in Company.Portfolio) trackRecord += completed;
                marketChance = marketChance * Math.Min(100, 35 + trackRecord * 15) / 100;
            }
            if (!guaranteedFirst && Company.Next(100) >= marketChance)
            { Company.NextOpportunityDay = Day + interval; return; }

            CompanyOpportunitySource source = CompanyOpportunitySource.ExternalOffer;
            int externalTotal = 0, internalTotal = 0;
            for (int i = 0; i < CompanyRules.Industries.Length; i++)
            {
                externalTotal += CompanyOpportunityFieldWeight(i, CompanyOpportunitySource.ExternalOffer);
                internalTotal += CompanyOpportunityFieldWeight(i, CompanyOpportunitySource.InternalPlan);
            }
            if (Company.Direction == FoundingPlan.Freelance) externalTotal += externalTotal / 2;
            else if (Company.Direction == FoundingPlan.Technical || Company.Direction == FoundingPlan.Product)
                internalTotal += internalTotal / 2;
            if (!guaranteedFirst && Company.Next(Math.Max(1, externalTotal + internalTotal)) >= externalTotal)
                source = CompanyOpportunitySource.InternalPlan;
            int industry = ChooseOpportunityIndustry(source);
            CompanyIndustry definition = CompanyRules.Industries[industry];
            var kind = CompanyOpportunityKind.Contract;
            int roll = Company.Next(100);
            if (guaranteedFirst) kind = CompanyOpportunityKind.Contract;
            else if (source == CompanyOpportunitySource.InternalPlan)
            {
                bool serviceReady = ServiceReady(industry);
                int serviceChance = Company.Direction == FoundingPlan.Product ? 85 :
                    Company.Direction == FoundingPlan.Technical ? 35 : 65;
                kind = serviceReady && roll < serviceChance ? CompanyOpportunityKind.Service : CompanyOpportunityKind.Research;
            }
            else if (roll > 90) kind = CompanyOpportunityKind.Grant;
            else if (roll > 75) kind = CompanyOpportunityKind.Loan;
            if (kind == CompanyOpportunityKind.Research)
            {
                if (ResearchInProgress(industry)) { Company.NextOpportunityDay = Day + interval; return; }
                ResearchPath path = Company.Research[industry].Revision == 0
                    ? ResearchPath.Foundation : ResearchPath.Innovation;
                if (CanResearch(industry, path)) Company.Pending = ResearchOffer(industry, path);
                Company.NextOpportunityDay = Day + interval;
                return;
            }
            int availableCapacity = ActiveEmployees + Company.Experience[industry] + Company.Technology[industry] * 2;
            int marketScale = Math.Max(1, Math.Min(3, (Company.Market[industry] + 49) / 100));
            int maximumScale = Math.Max(1, Math.Min(marketScale,
                availableCapacity / Math.Max(1, definition.ContractCapacity)));
            if (kind == CompanyOpportunityKind.Contract)
                maximumScale = Math.Min(3, 1 + Company.Research[industry].Performance);
            int accessibleScale = ProjectScaleFromRoll(Company.Next(100), maximumScale);
            int plannedDuration = ProjectDurationDays(accessibleScale, definition.WorkDays, Company.Next(100));
            if (kind == CompanyOpportunityKind.Service) plannedDuration = Math.Max(45, plannedDuration);
            bool createsWork = kind == CompanyOpportunityKind.Contract || kind == CompanyOpportunityKind.Service ||
                kind == CompanyOpportunityKind.Grant;
            if (!createsWork) { accessibleScale = 1; plannedDuration = 0; }
            int rewardMultiplier = accessibleScale == 3 ? 10 : accessibleScale == 2 ? 4 : 1;
            int reward = kind == CompanyOpportunityKind.Contract
                ? Math.Max(1, definition.ContractReward * rewardMultiplier * Company.Market[industry] / 100) : 0;
            if (kind == CompanyOpportunityKind.Grant) reward = definition.ContractReward * rewardMultiplier;
            if (kind == CompanyOpportunityKind.Loan) reward = CompanyRules.LoanAmount;
            Company.Pending = new CompanyOpportunity { Id = "company-" + (++Company.OpportunitySequence),
                Kind = kind, Source = source, Industry = industry, Expires = Day + 5, Reward = reward,
                Scale = accessibleScale, PlannedDurationDays = plannedDuration,
                RequiredCapacity = createsWork ? definition.ContractCapacity * accessibleScale : 0,
                MarketDemand = Company.Market[industry],
                Cost = kind == CompanyOpportunityKind.Service
                    ? Math.Max(1, definition.DevelopmentCost * rewardMultiplier - Company.Technology[industry]) : 0 };
            if (kind == CompanyOpportunityKind.Contract && CompanyRules.Collaborations != null)
                foreach (CompanyCollaboration collaboration in CompanyRules.Collaborations)
                    if (collaboration != null && collaboration.Approved && collaboration.Active && collaboration.Industry == industry &&
                        !string.IsNullOrEmpty(collaboration.ApprovedContractName) && !string.IsNullOrEmpty(collaboration.Attribution))
                    {
                        Company.Pending.SponsoredName = collaboration.ApprovedContractName;
                        Company.Pending.SponsorAttribution = collaboration.Attribution;
                        break;
                    }
            IdentifyClient(Company.Pending);
            Company.NextOpportunityDay = Day + interval + Company.Next(4);
        }

        public int CompanyOpportunityFieldWeight(int industry, CompanyOpportunitySource source)
        {
            if (!IsCompany || industry < 0 || industry >= CompanyRules.Industries.Length) return 0;
            int market = Math.Max(10, Math.Min(300, Company.Market[industry]));
            if (source == CompanyOpportunitySource.ExternalOffer && !CanSell(industry)) return 0;
            int portfolioBonus = Math.Min(300, Company.Portfolio[industry] * 35);
            int primaryMultiplier = Company.PrimaryIndustry == industry + 1 ? 150 : 100;
            if (source == CompanyOpportunitySource.ExternalOffer)
                return Math.Max(1, market * (100 + portfolioBonus) / 100 * primaryMultiplier / 100);
            int capability = 45 + Company.Experience[industry] * 12 + Company.Technology[industry] * 18;
            return Math.Max(1, market * (capability + portfolioBonus / 2) / 100 * primaryMultiplier / 100);
        }

        public bool SetCompanyPrimaryIndustry(int industry)
        {
            if (!IsCompany || industry < -1 || industry >= CompanyRules.Industries.Length) return false;
            Company.PrimaryIndustry = industry + 1;
            RecordCompanyEvent(industry < 0
                ? "주력 분야 지정 해제"
                : "주력 분야 변경 · " + CompanyRules.Industries[industry].Name);
            return true;
        }

        private int ChooseOpportunityIndustry(CompanyOpportunitySource source)
        {
            int total = 0;
            for (int i = 0; i < CompanyRules.Industries.Length; i++)
                total += CompanyOpportunityFieldWeight(i, source);
            int roll = Company.Next(Math.Max(1, total));
            for (int i = 0; i < CompanyRules.Industries.Length; i++)
            {
                roll -= CompanyOpportunityFieldWeight(i, source);
                if (roll < 0) return i;
            }
            return CompanyRules.Industries.Length - 1;
        }

        public static int ProjectScaleFromRoll(int roll, int maximumScale)
        {
            int scale = roll < 74 ? 1 : roll < 95 ? 2 : 3;
            return Math.Max(1, Math.Min(Math.Max(1, maximumScale), scale));
        }

        public static int ProjectDurationDays(int scale, int baseWorkDays, int roll)
        {
            int clampedRoll = Math.Max(0, Math.Min(99, roll));
            int complexity = Math.Max(0, Math.Min(3, baseWorkDays - 6));
            if (scale >= 3) return 120 + complexity * 5 + 46 * clampedRoll / 100;
            if (scale == 2) return 60 + complexity * 3 + 22 * clampedRoll / 100;
            return 36 + complexity + 7 * clampedRoll / 100;
        }

        public void GrantFirstClientOpportunity()
        {
            if (!IsCompany || Company.Pending != null || IsLost || !HasPortfolio) return;
            int field = SalesField(Company.PrimaryIndustry - 1);
            Company.Pending = new CompanyOpportunity { Id = "company-" + (++Company.OpportunitySequence),
                Kind = CompanyOpportunityKind.Contract, Source = CompanyOpportunitySource.ExternalOffer,
                Industry = field, Expires = Day + 5,
                Reward = CompanyRules.Industries[field].ContractReward, Scale = 1,
                PlannedDurationDays = ProjectDurationDays(1, CompanyRules.Industries[field].WorkDays, 0),
                RequiredCapacity = CompanyRules.Industries[field].ContractCapacity,
                MarketDemand = Company.Market[field] };
            IdentifyClient(Company.Pending);
            Company.NextOpportunityDay = Day + CompanyRules.OpportunityInterval;
        }

        public bool CanTriggerFate(string fate)
        {
            if (!IsCompany || IsLost || Company.Ended || Company.ChoosingTeam || HasActiveCriticalEvent) return false;
            if (fate == "첫 거래처")
                return HasPortfolio && Company.FirstClientFateUses < FateUsesPerRun && Company.Pending == null;
            if (fate == "연구실의 인연")
                return Company.ResearchFateUses < FateUsesPerRun && Company.Technology.Length > 0;
            CriticalEventDefinition story = FindStoryFate(fate);
            return story != null && StoryAvailable(story);
        }

        public bool TriggerFate(string fate)
        {
            if (!CanTriggerFate(fate)) return false;
            if (fate == "첫 거래처")
            {
                GrantFirstClientOpportunity();
                if (Company.Pending == null) return false;
                Company.FirstClientFateUses++;
                AppendUsedFate("첫 거래처");
                RecordCompanyEvent("운명 발동 · 첫 거래처");
                return true;
            }
            if (fate == "연구실의 인연")
            {
                Company.Technology[0]++;
                Company.ResearchFateUses++;
                AppendUsedFate("연구실의 인연");
                RecordCompanyEvent("운명 발동 · 연구실의 인연");
                return true;
            }
            if (!StartCompanyStory(FindStoryFate(fate))) return false;
            AppendUsedFate(fate);
            RecordCompanyEvent("운명 발동 · " + fate);
            return true;
        }

        private void AppendUsedFate(string fate)
        {
            Company.UsedCard = string.IsNullOrEmpty(Company.UsedCard)
                ? fate
                : Company.UsedCard + ", " + fate;
        }

        private static string SoloTaskName(int clientId) => clientId % 3 == 0 ? "데이터 내보내기 기능 추가" :
            clientId % 3 == 1 ? "검색 필터 수정" : "알림 메일 자동화";

        public string CompanyOpportunityName(CompanyOpportunity opportunity)
        {
            if (!string.IsNullOrEmpty(opportunity.SponsoredName)) return opportunity.SponsoredName;
            CompanyIndustry industry = CompanyRules.Industries[opportunity.Industry];
            switch (opportunity.Kind)
            {
                case CompanyOpportunityKind.Rival: return string.IsNullOrEmpty(opportunity.TargetServiceId)
                    ? industry.Name + " · 경쟁사의 단가 인하" : industry.Service + " · 무료 경쟁 제품 출시";
                case CompanyOpportunityKind.Service: return industry.Service + " 개발";
                case CompanyOpportunityKind.Research: return ResearchTitle(opportunity.Industry, opportunity.Research);
                case CompanyOpportunityKind.Grant: return industry.Name + " 지원사업";
                case CompanyOpportunityKind.Investment: return "외부 투자 제안";
                case CompanyOpportunityKind.Loan: return "금융 조달 제안";
                default: return ClientTitle(opportunity.ClientId, opportunity.SoloJob
                    ? industry.Name + " · 1인 단순 작업 · " + SoloTaskName(opportunity.ClientId) : industry.Contract);
            }
        }

        public bool DecideCompanyOpportunity(bool accept)
        {
            if (!IsCompany || IsLost || Company.Pending == null) return false;
            CompanyOpportunity opportunity = Company.Pending;
            if (opportunity.Kind == CompanyOpportunityKind.Rival) return false;
            if (opportunity.Source == CompanyOpportunitySource.Outbound)
            {
                if (accept) return SubmitQuote(0);
                Company.Pending = null;
                MissContract(opportunity);
                SalesResult(CompanyOpportunityName(opportunity) + " · 입찰 포기");
                return true;
            }
            string name = CompanyOpportunityName(opportunity);
            if (!accept || Day > opportunity.Expires)
            {
                Company.Pending = null;
                MissContract(opportunity);
                RecordCompanyEvent(name + " 거절");
                return true;
            }
            if (Resources < opportunity.Cost) return false;
            if (opportunity.Kind == CompanyOpportunityKind.Loan)
            {
                if (!CompanyLoan()) return false;
            }
            else if (opportunity.Kind == CompanyOpportunityKind.Investment)
            {
                Company.FounderShare = ShareAfterFunding(opportunity);
                Company.Raised += opportunity.Reward;
                ResearchAsset asset = Company.Research[opportunity.Industry];
                asset.FundedRevision = opportunity.FundingRevision > 0 ? opportunity.FundingRevision : asset.Revision;
                Company.FundingDay = Day + 30;
                ChangeFunds(opportunity.Reward, "투자금");
                PublishNews("투자 유치 성공", Woon(opportunity.Reward) + " 조달 · 창업자 지분 " + Company.FounderShare + "%");
            }
            else
            {
                if (opportunity.Kind == CompanyOpportunityKind.Research)
                {
                    Company.Research[opportunity.Industry].Spent += opportunity.Cost;
                    ChangeFunds(-opportunity.Cost, "연구비 · " + name);
                }
                else ChangeFunds(-opportunity.Cost, "사업 착수비");
                CreateCompanyWork(opportunity, name);
            }
            Company.Pending = null;
            RecordCompanyEvent(name + " 수락");
            return true;
        }

        private static int StageWork(int duration, int count, int i)
        {
            int span = (i + 1) * duration / count - i * duration / count;
            return duration >= 36 ? Math.Max(3, (span * 5 + 4) / 9) : Math.Max(1, duration / count);
        }

        public int ResearchWork(int field, ResearchPath path)
        {
            string[] stages = CompanyRules.Industries[field].ResearchStages;
            int count = stages == null || stages.Length == 0 ? 4 : stages.Length;
            int total = 0;
            for (int i = 0; i < count; i++) total += StageWork(ResearchDuration(path), count, i);
            return total;
        }

        private WorkGroup CreateCompanyWork(CompanyOpportunity opportunity, string name, bool preview = false)
        {
            CompanyIndustry industry = CompanyRules.Industries[opportunity.Industry];
            string id = opportunity.Id;
            int duration = opportunity.PlannedDurationDays > 0
                ? opportunity.PlannedDurationDays
                : opportunity.Kind == CompanyOpportunityKind.Research ? ResearchDuration(opportunity.Research)
                : opportunity.Kind == CompanyOpportunityKind.Service ? Math.Max(45, industry.WorkDays * 6)
                : ProjectDurationDays(opportunity.Scale, industry.WorkDays, 0);
            ResearchAsset asset = Company.Research[opportunity.Industry];
            bool contract = opportunity.Kind == CompanyOpportunityKind.Contract;
            int buffer = contract ? asset.Stability * 2 : 0;
            var group = new WorkGroup { Id = id, Name = name, CompanyOpportunityId = id,
                Research = opportunity.Research, ResearchChance = ResearchOdds(opportunity.Industry, opportunity.Research),
                CompanyKind = opportunity.Kind, CompanyIndustry = opportunity.Industry, ClientId = opportunity.ClientId,
                CompanyScale = Math.Max(1, opportunity.Scale), CompanyPlannedDurationDays = duration,
                SoftDeadline = Day + duration + buffer, HardDeadline = Day + duration + buffer + Math.Max(7, duration / 2),
                RewardCredits = opportunity.Reward, SoftPenaltyCredits = contract ? 0 : opportunity.Reward / 10,
                HardPenaltyCredits = contract ? 0 : opportunity.Reward / 4, Required = false,
                PredecessorIds = Array.Empty<string>(), State = WorkState.Available, Priority = Groups.Count };
            Groups.Add(group);
            string[] stages = opportunity.Kind == CompanyOpportunityKind.Research ? industry.ResearchStages :
                opportunity.Kind == CompanyOpportunityKind.Service ? industry.ServiceStages : industry.ContractStages;
            int[] roles = opportunity.Kind == CompanyOpportunityKind.Research ? industry.ResearchRoles :
                opportunity.Kind == CompanyOpportunityKind.Service ? industry.ServiceRoles : industry.ContractRoles;
            int[] competencies = opportunity.Kind == CompanyOpportunityKind.Research ? industry.ResearchCompetencies :
                opportunity.Kind == CompanyOpportunityKind.Service ? industry.ServiceCompetencies : industry.ContractCompetencies;
            if (stages == null || stages.Length == 0)
                stages = opportunity.Kind == CompanyOpportunityKind.Research
                    ? new[] { "가설 수립", "실험", "검증", "기술 자산 등록" }
                    : opportunity.Kind == CompanyOpportunityKind.Service
                        ? new[] { "시장·고객 조사", "제품 설계", "개발", "출시 검증" }
                        : new[] { "고객 요구 분석", "구현", "통합 검수" };
            if (opportunity.SoloJob)
            {
                stages = new[] { SoloTaskName(opportunity.ClientId) };
                roles = new[] { (int)WorkRole.Tech };
                competencies = new[] { 0 };
            }
            // Nominal spans budget the work only. Dependencies determine actual start dates.
            int saving = opportunity.Kind == CompanyOpportunityKind.Research ? 0 :
                Company.Technology[opportunity.Industry] / 3 + (contract ? asset.Productivity : 0);
            bool scaled = contract && opportunity.Scale >= 2 && stages.Length >= 3;
            for (int i = 0; i < stages.Length; i++)
            {
                bool middle = i > 0 && i < stages.Length - 1;
                int role = roles != null && i < roles.Length ? roles[i] : (i == 0 ? (int)WorkRole.Management : i == stages.Length - 1 ? (int)WorkRole.Analysis : (int)WorkRole.Tech);
                int competency = competencies != null && i < competencies.Length ? competencies[i] : (role == (int)WorkRole.Tech ? 0 : role == (int)WorkRole.Analysis ? 1 : 5);
                int effort = StageWork(duration, stages.Length, i);
                if (scaled && middle) effort *= opportunity.Scale;
                if (scaled && i == stages.Length - 1 && opportunity.Scale >= 3)
                    Tasks.Add(new WorkTask { Id = id + "-infra", GroupId = id, Name = "인프라 구축",
                        Required = true, RequiredRole = WorkRole.Tech, RequiredCompetencies = new[] { 0 },
                        MinimumCompetencies = new[] { 3 }, TargetEffort = Company.ProjectEffort,
                        StageOpenDay = Day + 1, StageTargetDay = Day + duration * 3 / 4,
                        Deadline = group.HardDeadline, PrerequisiteId = id + "-0",
                        RequiredWork = StageWork(duration, stages.Length, 1) * 2, State = TaskState.Locked });
                Tasks.Add(new WorkTask { Id = id + "-" + i, Name = stages[i],
                    TargetEffort = opportunity.Effort > 0 ? opportunity.Effort : Company.ProjectEffort,
                    StageOpenDay = Day,
                    StageTargetDay = Day + (i + 1) * duration / stages.Length - 1, GroupId = id,
                    Required = true, RequiredRole = (WorkRole)role,
                    RequiredCompetencies = new[] { competency }, MinimumCompetencies = new[] { 3 },
                    RequiredWork = opportunity.SoloJob ? 5 : Math.Max(duration >= 36 ? (effort + 1) / 2 : 1, effort - saving),
                    Deadline = group.HardDeadline,
                    Risk = RiskLevel.Medium, Importance = ImportanceLevel.Medium, Difficulty = 2, State = TaskState.Available });
            }
            if (preview)
                AdvanceCompanyStages(group, Tasks.Where(task => task.GroupId == group.Id).ToList());
            else
            {
                UpdateResearchDeadline(group);
                RefreshStates();
            }
            return group;
        }

        // Remove saved calendar gates too. Keep a one-day handoff and all explicit reservations.
        private static void AdvanceCompanyStages(WorkGroup group, System.Collections.Generic.List<WorkTask> stages)
        {
            bool dependent = group.CompanyKind == CompanyOpportunityKind.Research ||
                group.CompanyKind == CompanyOpportunityKind.Service;
            for (int i = 1; i < stages.Count; i++)
            {
                WorkTask stage = stages[i], previous = stages[i - 1];
                if (stage.StartedDay > 0 || stage.State == TaskState.Complete) continue;
                // The authored order is planning, production stages, then final review.
                stage.IntegrationGate = i == stages.Count - 1;
                stage.PrerequisitePercent = dependent && i > 1 && !stage.IntegrationGate ? 50 : 0;
                if (!stage.IntegrationGate && !dependent) previous = stages[0];
                stage.PrerequisiteId = previous.Id;
                if (stage.IntegrationGate)
                {
                    int last = 0;
                    foreach (WorkTask input in stages)
                        if (input != stage) last = Math.Max(last, Math.Max(input.CompletedDay, input.StageOpenDay));
                    stage.StageOpenDay = last + 1;
                    continue;
                }
                int earliest = stage.PrerequisitePercent > 0 ? previous.StartedDay : previous.CompletedDay;
                stage.StageOpenDay = Math.Max(earliest, previous.StageOpenDay) + 1;
            }
        }

        public static int QualityFloor(int effort) => 25 + (effort - 100) * 60 / 160;

        public static string QualityGrade(int score) => score >= 85 ? "S" : score >= 70 ? "A" :
            score >= 55 ? "B" : score >= 48 ? "C" : score >= 40 ? "D" : score >= 30 ? "E" : "F";

        public bool CanSetEffort(WorkTask task, int effort)
        {
            if (!IsCompany || IsLost || task == null || task.State == TaskState.Failed ||
                task.State == TaskState.Complete || effort < 100 || effort > 260 || effort % 10 != 0 ||
                task.Progress + .001f >= task.RequiredWork * (effort / 100f) + task.ContextCostDays) return false;
            WorkGroup group = ParentWork(task);
            return group != null && group.HasDeliverable && group.State != WorkState.Failed &&
                group.State != WorkState.Complete;
        }

        public bool SetTaskEffort(WorkTask task, int effort)
        {
            if (!CanSetEffort(task, effort)) return false;
            task.TargetEffort = effort;
            task.ReservedThrough = task.ForecastStart = task.ForecastEnd = 0;
            UpdateResearchDeadline(ParentWork(task));
            RefreshStates();
            BuildPrioritySchedule();
            return true;
        }

        private void UpdateResearchDeadline(WorkGroup group)
        {
            if (group.CompanyKind != CompanyOpportunityKind.Research) return;
            float basis = 0, weighted = 0;
            int start = 0;
            foreach (WorkTask task in Tasks)
            {
                if (task.GroupId != group.Id) continue;
                if (start == 0) start = task.StageOpenDay;
                basis += task.RequiredWork;
                weighted += task.RequiredWork * task.EffortPercent;
            }
            if (basis <= 0 || start <= 0) return;
            int days = CeilPositive(group.CompanyPlannedDurationDays * weighted / (100f * basis));
            group.SoftDeadline = start + days;
            group.HardDeadline = group.SoftDeadline + Math.Max(7, days / 2);
            foreach (WorkTask task in Tasks)
                if (task.GroupId == group.Id) task.Deadline = group.HardDeadline;
        }

        private static int StageQuality(WorkTask task) => StageQuality(task, task.EffortPercent);

        private static int StageQuality(WorkTask task, int effort)
        {
            int days = 0, variation = 0;
            if (task.Records != null)
                foreach (TaskRecord record in task.Records)
                {
                    if (record.Kind != RecordKind.Output || record.Outcome == TaskOutcome.None || record.Output <= 0) continue;
                    days++;
                    if (record.Outcome == TaskOutcome.GreatSuccess) variation += 18;
                    if (record.Outcome == TaskOutcome.Failure) variation -= 32;
                }
            int score = 62 + (effort - 100) * 33 / 160 + variation / Math.Max(1, days)
                - (int)(task.ForcedCompletionPenalty * 60);
            return Math.Max(QualityFloor(effort), Math.Min(100, score));
        }

        public WorkGroup PendingDelivery
        {
            get
            {
                foreach (WorkGroup work in Groups)
                    if (!string.IsNullOrEmpty(work.ReviewTaskId)) return work;
                return null;
            }
        }

        private bool OpenDeliveryReviews(TaskScheduleEstimate[] schedule)
        {
            bool opened = false;
            foreach (WorkGroup work in Groups)
            {
                if (work.CompanyKind != CompanyOpportunityKind.Contract || !work.HasDeliverable ||
                    work.HardDeadline != Day || work.DeliveryExtended || work.RewardClaimed ||
                    work.State == WorkState.Locked || work.State == WorkState.Failed || work.State == WorkState.Complete) continue;
                WorkTask last = null;
                foreach (WorkTask task in Tasks)
                {
                    if (task.GroupId != work.Id || !task.Required || task.State == TaskState.Complete) continue;
                    if (last != null || task.State == TaskState.Failed) { last = null; break; }
                    last = task;
                }
                if (last == null) continue;
                work.ReviewTaskId = last.Id;
                var estimate = FindPriorityEstimate(schedule, schedule.Length, last.Id);
                work.ExtensionDay = Math.Max(Day + 14, (estimate?.CompletionDay ?? Day) + 7);
                work.QualityAdjustment = Company.Next(41) - 20;
                EvaluateDeliverable(work, last);
                opened = true;
            }
            return opened;
        }

        public bool ResolveDelivery(WorkGroup work, bool extend)
        {
            if (!IsCompany || IsLost || work == null || PendingDelivery != work) return false;
            WorkTask last = null;
            foreach (WorkTask task in Tasks)
                if (task.Id == work.ReviewTaskId) { last = task; break; }
            if (last == null) return false;
            work.ReviewTaskId = null;
            var report = new DayReport();
            if (extend)
            {
                work.DeliveryExtended = true;
                work.HardDeadline = work.ExtensionDay;
                foreach (WorkTask task in Tasks)
                    if (task.GroupId == work.Id) task.Deadline = work.HardDeadline;
                ChangeDeliveryTrust(work, 10);
                RecordCompanyEvent(work.Name + " · 납기 연장 " + Date(work.HardDeadline) +
                    " · 현재 " + QualityGrade(work.DueQuality) + "등급 · 기대 " + QualityGrade(work.ExpectedQuality) + "등급");
            }
            else
            {
                work.AcceptedPartial = true;
                AddRecord(last, "대표", RecordKind.Output, $"납기일 현 상태로 납품 · 진행률 {last.Completion * 100:0}%");
                last.CompletedDay = Day;
                last.State = TaskState.Complete;
                last.ScheduledDay = 0;
                last.ScheduledWorker = -1;
                RefreshStates();
                TryGrantWorkReward(work, report);
            }
            if (PendingDelivery == null) CloseDay(report);
            else foreach (string line in report.Lines) Log(line);
            return true;
        }

        private void ChangeDeliveryTrust(WorkGroup work, int penalty)
        {
            ResearchAsset asset = Company.Research[work.CompanyIndustry];
            asset.TrustPenalty = Math.Max(0, Math.Min(30, asset.TrustPenalty + penalty));
        }

        private void EvaluateDeliverable(WorkGroup group, WorkTask preview = null)
        {
            if (!group.HasDeliverable || group.FinalQuality > 0) return;
            float total = 0, sum = 0, floor = 0;
            string details = "";
            foreach (WorkTask task in Tasks)
            {
                if (task.GroupId != group.Id || !task.Required) continue;
                int effort = task.EffortPercent;
                int quality = task.OutputQuality;
                if (task == preview || (group.AcceptedPartial && task.Progress < task.EffectiveRequiredWork))
                {
                    // Only actual production counts. Below the base workload the unfinished fraction earns no points.
                    effort = Math.Min(effort, (int)(100 * Math.Max(0f, task.Progress - task.ContextCostDays) / Math.Max(.01f, task.RequiredWork)));
                    quality = StageQuality(task, Math.Max(100, effort)) * Math.Min(100, effort) / 100;
                }
                else if (quality == 0) quality = StageQuality(task);
                if (preview == null) task.OutputQuality = quality;
                total += task.RequiredWork;
                sum += task.RequiredWork * quality;
                floor += task.RequiredWork * (effort < 100 ? QualityFloor(100) * effort / 100 : QualityFloor(effort));
                details += $"\n{task.Name} · {effort}% 투입 · {quality}점";
            }
            if (total <= 0) return;
            int average = (int)(sum / total + .5f);
            if (preview == null && !group.AcceptedPartial && !group.DeliveryExtended)
                group.QualityAdjustment = Company.Next(41) - 20;
            int score = Math.Min(100, Math.Max(CeilPositive(floor / total),
                (average * (100 + group.QualityAdjustment) + 50) / 100));
            if (preview != null) { group.DueQuality = score; return; }
            group.BaseQuality = average;
            group.FinalQuality = group.AcceptedPartial ? group.DueQuality : score;
            string grade = QualityGrade(group.FinalQuality);
            string sign = group.QualityAdjustment > 0 ? "+" : "";
            PublishNews($"산출물 {grade}등급 · {group.FinalQuality}점", group.Name +
                $"\n가중 평균 {group.BaseQuality}점 · 보정 {sign}{group.QualityAdjustment}% · 하한 {CeilPositive(floor / total)}점" + details);
        }

        private void CompleteCompanyWork(WorkGroup group)
        {
            if (!IsCompany || string.IsNullOrEmpty(group.CompanyOpportunityId)) return;
            if (group.CompanyKind == CompanyOpportunityKind.Prospecting) { PrepareBid(group); return; }
            if (group.CompanyKind == CompanyOpportunityKind.Defense)
            {
                SalesResult(group.Name + " 성공 · 고객 이탈 방어");
                return;
            }
            if (group.CompanyKind == CompanyOpportunityKind.Training)
            {
                int employee = EmployeeIndex(group.TrainingEmployeeId);
                if (employee >= 0 && !Crew[employee].Departed)
                {
                    Crew[employee].Experience += 5;
                    int competency = (int)Crew[employee].Specialty;
                    Crew[employee].Competencies[competency] = Math.Min(CrewMember.MaximumCompetency, Crew[employee].Competencies[competency] + 1);
                    RecordCompanyEvent(group.Name + " 완료");
                }
                return;
            }
            EvaluateDeliverable(group);
            if (group.CompanyKind == CompanyOpportunityKind.Maintenance)
            {
                foreach (CompanyService service in Company.Services)
                    if (service.Id == group.MaintenanceServiceId && service.Stage != CompanyServiceStage.Closed)
                    { service.Quality = Math.Min(100, service.Quality + group.FinalQuality / 3); RecordCompanyEvent("서비스 품질 개선"); break; }
                return;
            }
            int industry = group.CompanyIndustry;
            int portfolioGain = Math.Max(1, group.CompanyScale);
            if (group.CompanyKind == CompanyOpportunityKind.Contract)
            {
                if (group.AcceptedPartial && group.FinalQuality < group.ExpectedQuality) ChangeDeliveryTrust(group, 15);
                else if (group.LateDays == 0 && (!group.DeliveryExtended || group.FinalQuality >= group.ExpectedQuality)) ChangeDeliveryTrust(group, -5);
                DeliverContract(group);
                ResearchAsset product = Company.Research[industry];
                product.Contracts++;
                RecordDirection(FoundingPlan.Freelance);
                if (product.Contracts == 5) PublishNews("외주업계의 신흥 강자", CompanyRules.Industries[industry].Name + " 분야 5건 납품");
                Company.Experience[industry] += portfolioGain;
                Company.Portfolio[industry] += portfolioGain;
            }
            if (group.CompanyKind == CompanyOpportunityKind.Research)
            {
                FinishResearch(group, false);
                return;
            }
            if (group.CompanyKind == CompanyOpportunityKind.Service)
            {
                RecordDirection(FoundingPlan.Product);
                int quality = group.FinalQuality;
                Company.Services.Add(new CompanyService { Id = group.Id, Industry = industry,
                    LaunchDay = Day, Customers = 10, Quality = Math.Max(20, quality), Stage = CompanyServiceStage.Growth });
                Company.Portfolio[industry] += portfolioGain;
            }
            RecordCompanyEvent(group.Name + " 완료");
        }

        public bool CloseCompanyService(string id)
        {
            if (!IsCompany || IsLost) return false;
            foreach (CompanyService service in Company.Services)
                if (service.Id == id && service.Stage != CompanyServiceStage.Closed)
                { service.Stage = CompanyServiceStage.Closed; RecordCompanyEvent("서비스 종료 · " + CompanyRules.Industries[service.Industry].Service); return true; }
            return false;
        }

        public bool MaintainCompanyService(string id)
        {
            if (!IsCompany || IsLost || Resources < CompanyRules.MaintenanceCost) return false;
            foreach (WorkGroup existing in Groups)
                if (existing.MaintenanceServiceId == id && existing.State != WorkState.Complete && existing.State != WorkState.Failed) return false;
            foreach (CompanyService service in Company.Services)
            {
                if (service.Id != id || service.Stage == CompanyServiceStage.Closed) continue;
                string workId = "maintenance-" + (++Company.OpportunitySequence);
                CreateCompanyWork(new CompanyOpportunity { Id = workId, Kind = CompanyOpportunityKind.Maintenance,
                    Industry = service.Industry }, CompanyRules.Industries[service.Industry].Service + " 품질 개선");
                Groups[Groups.Count - 1].MaintenanceServiceId = id;
                ChangeFunds(-CompanyRules.MaintenanceCost, "서비스 개선비");
                return true;
            }
            return false;
        }

        public bool MarketCompanyService(string id)
        {
            if (!IsCompany || IsLost || Resources < CompanyRules.MarketingCost) return false;
            foreach (CompanyService service in Company.Services)
            {
                if (service.Id != id || service.Stage == CompanyServiceStage.Closed || service.Brand >= 50) continue;
                ChangeFunds(-CompanyRules.MarketingCost, "마케팅 비용");
                service.Brand = Math.Min(50, service.Brand + 10);
                RecordCompanyEvent("서비스 마케팅 · " + CompanyRules.Industries[service.Industry].Service);
                return true;
            }
            return false;
        }

        private static int MonthlyInterest(int debt) => debt > 0 ? Math.Max(1, debt / 20) : 0;

        private void SettleCompanyAccounts()
        {
            if (Company.PendingContracts > 0) ChangeFunds(Company.PendingContracts, "업무 완료 수입 · 외주 정산");
            if (Company.PendingServiceRevenue > 0) ChangeFunds(Company.PendingServiceRevenue, "서비스 매출");
            if (Company.PendingServiceCosts > 0) ChangeFunds(-Company.PendingServiceCosts, "서비스 운영비");
            Company.PendingContracts = Company.PendingServiceRevenue = Company.PendingServiceCosts = 0;
            ChangeFunds(-CompanyRules.Offices[Company.Office].Rent, "임대료");
            if (Company.Debt > 0) ChangeFunds(-MonthlyInterest(Company.Debt), "대출 이자");
        }

        private void AdvanceCompanyDay()
        {
            if (!IsCompany) return;
            Company.PeakEmployees = Math.Max(Company.PeakEmployees, ActiveEmployees);
            if (Company.MovingTo >= 0 && Day >= Company.MoveCompleteDay)
            {
                Company.Office = Company.MovingTo;
                Company.MovingTo = -1;
                RecordCompanyEvent("이전 완료 · " + CompanyRules.Offices[Company.Office].Name);
            }
            if (Day % 7 == 0)
            {
                for (int i = 0; i < Company.Market.Length; i++)
                {
                    CompanyIndustry definition = CompanyRules.Industries[i];
                    // Bound long-run demand. Weekly compounding otherwise overwhelms the ten-year cycle.
                    int trend = 100 + Day * definition.WeeklyGrowthPermille / 140;
                    Company.MarketSize[i] = Math.Min(360, Math.Max(Company.MarketSize[i], trend));
                    int shock = Company.Next(100) < 8 ? Company.Next(21) - 10 : 0;
                    Company.Economy[i] = Math.Max(1, MarketCycleIndex(i, Day) + shock);
                    Company.Competition[i] = Math.Max(60, Math.Min(180, Company.Competition[i] + Company.Next(7) - 3));
                    RefreshMarketIndex(i);
                }
                foreach (CompanyService service in Company.Services)
                {
                    if (service.Stage == CompanyServiceStage.Closed) continue;
                    int age = Day - service.LaunchDay;
                    service.Stage = age < 60 ? CompanyServiceStage.Growth : age < 180 ? CompanyServiceStage.Mature : CompanyServiceStage.Decline;
                    int growth = (Company.Market[service.Industry] - 85) / 10 + Company.Technology[service.Industry] + Company.Next(5) - 2 + service.Brand / 10;
                    service.Quality = Math.Max(5, service.Quality - (service.Stage == CompanyServiceStage.Decline ? 3 : 1));
                    service.Churn = Math.Max(0, service.Customers * (100 - service.Quality) / 1000);
                    growth -= service.Churn;
                    if (service.Stage == CompanyServiceStage.Decline) growth -= 6;
                    service.Customers = Math.Max(0, service.Customers + growth);
                    CompanyIndustry industry = CompanyRules.Industries[service.Industry];
                    service.Revenue = service.Customers * industry.ServicePrice *
                        (100 + 15 * Company.Research[service.Industry].Commercial) / 1000;
                    service.Costs = Math.Max(1, industry.ServiceCost + service.Customers / 20 - Company.Technology[service.Industry]);
                    Company.PendingServiceRevenue += service.Revenue;
                    Company.PendingServiceCosts += service.Costs;
                    if (service.Customers == 0)
                    {
                        service.Stage = CompanyServiceStage.Closed;
                        RecordCompanyEvent(industry.Service + " 실패");
                        Log($"서비스 실패: {industry.Service} · 고객 소진으로 서비스 종료");
                    }
                }
                RecordCompanyEvent("주간 경영 현황");
            }
            if (Day % 180 == 0)
                for (int i = 0; i < Company.Technology.Length; i++) Company.Technology[i] = Math.Max(0, Company.Technology[i] - 1);
            while (Company.LoanDates[0] > 0 && Company.LoanDates[0] <= Day)
                PayPrincipal(Company.LoanBalances[0]);
            if (Company.InsolventSince > 0 && Day - Company.InsolventSince >= CompanyRules.InsolvencyGraceDays)
                EndCompany("부도");
            if (IsLost) return;
            AdvanceClientWork();
            ReviewMilestones();
            ReviewFunding();
            FinancialNews();
            CheckRival();
            GenerateCompanyOpportunity();
            RunSalesPolicy();
        }

        public bool EndCompany(string reason)
        {
            if (!IsCompany || Company.Ended) return false;
            if (reason == "엑싯" && !CanSellCompany || reason == "주식상장" && !CanListCompany) return false;
            if (reason == TeamEnding && !CanJoinTeam) return false;
            Company.TeamOfferPending = false;
            Company.EndReason = reason;
            if (reason == "엑싯") Company.ExitProceeds = CompanyValue * Company.FounderShare / 100;
            Company.Pending = null;
            RecordCompanyEvent(reason);
            if (reason == "부도") Log("부도: 지급 불능 상태가 지속되어 기업 운영 종료");
            return true;
        }
    }
}
