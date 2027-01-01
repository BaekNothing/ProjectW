using System;

namespace ProjectW.MilestonePrototype
{
    public enum ResearchPath { Foundation, Stability, Productivity, Commercial, Performance, Innovation, Generation }

    [Serializable]
    public sealed class ResearchAsset
    {
        public int Revision, Generation, Stability, Productivity, Commercial, Performance;
        public int Innovation, Hype, Spent, Contracts, LastSuccess, FundedRevision;
        public int TrustPenalty;
        public bool Retry;
        public int CraftBonus;
        public int Quality => Math.Min(100, 30 + CraftBonus + Stability * 12 + Productivity * 8 + Performance * 8 + Generation * 10);
        public int Marketability => Math.Min(100, 15 + Commercial * 20 + Productivity * 5 + Stability * 5);
        public string Grade => Generation >= 3 ? "S" : Revision >= 5 ? "A" : Revision >= 3 ? "B" : "C";
    }

    public sealed partial class MilestoneSimulation
    {
        public static readonly string[] ResearchLabels = { "기초 연구", "안정성 개선", "생산성 개선", "상용화 연구", "성능 고도화", "혁신 기술 연구", "차세대 연구" };
        private static readonly string[] ProductNames = {
            "주문 관리 시스템", "개인화 추천 엔진", "AI 자율 구매 플랫폼",
            "배송 추적 시스템", "경로 최적화 엔진", "자율 물류 관제 시스템",
            "2D 게임 프레임워크", "실시간 멀티플레이 엔진", "대규모 가상세계 엔진",
            "이미지 편집 도구", "실시간 렌더링 기술", "생성형 그래픽 엔진"
        };

        private void RestoreBusiness()
        {
            int fields = Company.Market.Length;
            var old = Company.Research;
            var assets = new ResearchAsset[fields];
            for (int i = 0; i < fields; i++)
            {
                if (old != null && i < old.Length && old[i] != null) { assets[i] = old[i]; continue; }
                var asset = new ResearchAsset();
                assets[i] = asset;
                int level = Company.Technology[i];
                int history = Company.Portfolio[i];
                if (history == 0 && level == 0) continue;
                asset.Revision = Math.Max(1, level);
                asset.Generation = Math.Min(3, 1 + level / 3);
                asset.Innovation = Math.Min(100, 20 + level * 8);
                asset.Hype = Math.Min(70, 20 + level * 5);
                asset.LastSuccess = Day;
                foreach (WorkGroup work in Groups)
                    if (work.CompanyIndustry == i && work.CompanyKind == CompanyOpportunityKind.Contract && work.RewardClaimed)
                        asset.Contracts++;
                foreach (CompanyService service in Company.Services)
                    if (service.Industry == i) asset.Commercial = 1;
            }
            Company.Research = assets;
            if (Company.LastClose == 0)
            {
                for (int date = 2; date <= Day; date++)
                {
                    if (GameCalendar.CalendarDay(date, CalendarOffset) != 1) continue;
                    PeriodResults(Company.LastClose + 1, date - 1, out int revenue, out int costs);
                    Company.LastProfit = revenue - costs;
                    Company.BestProfit = Math.Max(Company.BestProfit, Company.LastProfit);
                    Company.LastClose = date - 1;
                }
            }
            if (Company.LoanDates == null || Company.LoanDates.Length != 3 ||
                Company.LoanBalances == null || Company.LoanBalances.Length != 3)
            {
                Company.LoanDates = new int[3];
                Company.LoanBalances = new int[3];
                if (Company.Debt > 0) { Company.LoanDates[0] = Day + 90; Company.LoanBalances[0] = Company.Debt; }
            }
        }

        public bool CanSell(int field) => IsCompany && field >= 0 && field < Company.Research.Length &&
            Company.Research[field].Revision > 0;
        public bool HasPortfolio
        {
            get
            {
                if (IsCompany) foreach (ResearchAsset asset in Company.Research) if (asset.Revision > 0) return true;
                return false;
            }
        }

        private int SalesField(int preferred)
        {
            if (CanSell(preferred)) return preferred;
            int best = -1;
            for (int i = 0; i < Company.Market.Length; i++)
            {
                int field = preferred >= 0 && Company.SalesTarget == 2 ? (i + preferred) % Company.Market.Length : i;
                if (!CanSell(field)) continue;
                if (preferred >= 0 && Company.SalesTarget == 2) return field;
                if (best < 0 || Company.Market[field] > Company.Market[best]) best = field;
            }
            return best;
        }

        public string ProductName(int field, int generation) => field < 4
            ? ProductNames[field * 3 + Math.Max(0, Math.Min(2, generation - 1))]
            : CompanyRules.Industries[field].Technology;

        private string ResearchTitle(int field, ResearchPath path) =>
            ProductName(field, Company.Research[field].Generation + (path == ResearchPath.Generation ? 1 : 0)) +
            " · " + ResearchLabels[(int)path];

        public bool ResearchInProgress(int field)
        {
            foreach (WorkGroup work in Groups)
                if (work.CompanyIndustry == field && work.CompanyKind == CompanyOpportunityKind.Research &&
                    work.State != WorkState.Failed && work.State != WorkState.Complete) return true;
            return false;
        }

        public bool CanResearch(int field, ResearchPath path)
        {
            if (!IsCompany || IsLost || field < 0 || field >= Company.Research.Length ||
                Company.ChoosingTeam || Company.ChoosingPolicy || Company.Pending != null || HasPendingCriticalChoice ||
                HasPendingPersonnelDecision || ResearchInProgress(field)) return false;
            ResearchAsset asset = Company.Research[field];
            if (asset.Revision == 0) return path == ResearchPath.Foundation;
            switch (path)
            {
                case ResearchPath.Stability: return asset.Stability < 3;
                case ResearchPath.Productivity: return asset.Productivity < 3;
                case ResearchPath.Commercial: return asset.Commercial < 3;
                case ResearchPath.Performance: return asset.Performance < 2;
                case ResearchPath.Innovation: return asset.Innovation < 100 || asset.Hype < 70;
                case ResearchPath.Generation: return asset.Generation < 3 && asset.Innovation >= 40 * asset.Generation;
                default: return false;
            }
        }

        public int ResearchCost(int field, ResearchPath path)
        {
            ResearchAsset asset = Company.Research[field];
            if (path == ResearchPath.Foundation) return asset.Retry ? 0 : 5;
            int basis = CompanyRules.Industries[field].DevelopmentCost;
            return Math.Max(1, basis * (path == ResearchPath.Generation ? 4 : path == ResearchPath.Innovation ? 2 : 1)
                * (4 + asset.Revision) / 20);
        }

        public int ResearchOdds(int field, ResearchPath path)
        {
            if (path == ResearchPath.Foundation) return Company.Research[field].Retry ? 100 : 95;
            int chance = path == ResearchPath.Generation ? 60 : path == ResearchPath.Innovation ? 72 : 90;
            return Math.Min(98, chance + Researchers * 3 - Company.Research[field].Generation * 3);
        }

        private int Researchers
        {
            get
            {
                int count = 0;
                foreach (CrewMember employee in Crew)
                    if (!employee.Departed && employee.Specialty == WorkRole.Analysis) count++;
                return count;
            }
        }

        public int ResearchDuration(ResearchPath path) => path == ResearchPath.Foundation ? 36 :
            path == ResearchPath.Generation ? 90 : path == ResearchPath.Innovation ? 60 : 45;

        private CompanyOpportunity ResearchOffer(int field, ResearchPath path) => new CompanyOpportunity {
            Id = "research-" + (++Company.OpportunitySequence), Kind = CompanyOpportunityKind.Research,
            Source = CompanyOpportunitySource.InternalPlan, Industry = field, Research = path, Expires = Day + 5,
            MarketDemand = Company.Market[field], RequiredCapacity = 1,
            PlannedDurationDays = ResearchDuration(path), Cost = ResearchCost(field, path)
        };

        public bool StartResearch(int field, ResearchPath path, int effort = 0)
        {
            if (!CanResearch(field, path) || Resources < ResearchCost(field, path)) return false;
            if (effort != 0 && (effort < 100 || effort > 260 || effort % 10 != 0)) return false;
            Company.Pending = ResearchOffer(field, path);
            Company.Pending.Effort = effort;
            if (!DecideCompanyOpportunity(true)) return false;
            Company.ChoosingResearch = false;
            return true;
        }

        private void FinishResearch(WorkGroup work, bool overdue)
        {
            int field = work.CompanyIndustry;
            ResearchAsset asset = Company.Research[field];
            int chance = work.ResearchChance > 0 ? work.ResearchChance : 80;
            if (overdue || Company.Next(100) >= chance)
            {
                asset.Retry = asset.Revision == 0;
                asset.Hype = Math.Max(0, asset.Hype - 25);
                Log("연구 실패: " + work.Name);
                PublishNews("연구 목표 달성 실패", work.Name + (asset.Retry ?
                    " · 기초 연구 재시도 비용 면제" : " · 투자 기대감 하락"), true);
                return;
            }
            string grade = asset.Grade;
            int oldHype = asset.Hype;
            asset.CraftBonus = Math.Min(30, asset.CraftBonus + Math.Max(0, work.FinalQuality - 55) / 3);
            if (work.Research != ResearchPath.Foundation)
                RecordDirection(work.Research == ResearchPath.Commercial ? FoundingPlan.Product : FoundingPlan.Technical);
            asset.Revision++;
            asset.LastSuccess = Day;
            asset.Retry = false;
            if (asset.Generation == 0) { asset.Generation = 1; asset.Innovation = 20; }
            switch (work.Research)
            {
                case ResearchPath.Stability: asset.Stability++; break;
                case ResearchPath.Productivity: asset.Productivity++; break;
                case ResearchPath.Commercial: asset.Commercial++; break;
                case ResearchPath.Performance: asset.Performance++; break;
                case ResearchPath.Generation: asset.Generation++; break;
                case ResearchPath.Innovation: asset.Innovation = Math.Min(100, asset.Innovation + 25); break;
            }
            asset.Hype = Math.Min(100, asset.Hype + (work.Research == ResearchPath.Innovation ? 35 :
                work.Research == ResearchPath.Generation ? 30 : asset.Revision == 1 ? 20 : 8));
            Company.Technology[field]++;
            Company.Portfolio[field]++;
            string result = ProductName(field, asset.Generation) + " · 기술 " + asset.Grade + "등급";
            RecordCompanyEvent(work.Name + " 성공");
            if (asset.Revision == 1) PublishNews("첫 시제품 공개 · " + CompanyRules.Industries[field].Name,
                result + " • 외주와 투자 설명회가 열렸습니다. 연구 자체의 매출은 없습니다.");
            if (oldHype < 70 && asset.Hype >= 70) PublishNews("투자업계의 관심 집중", result + " · 기대감 " + asset.Hype);
            if (asset.Grade != grade && (asset.Grade == "A" || asset.Grade == "S"))
                PublishNews("기술력으로 인정받다", result);
            if (asset.Revision > 1 && oldHype + 25 <= asset.Hype && asset.Hype < 70)
                PublishNews("새 연구 성과에 기대감 상승", result + " · 기대감 " + oldHype + " → " + asset.Hype);
        }

        public bool ServiceReady(int field)
        {
            if (!CanSell(field)) return false;
            ResearchAsset asset = Company.Research[field];
            CompanyIndustry industry = CompanyRules.Industries[field];
            if (asset.Commercial == 0 && (Company.Experience[field] < industry.ServiceExperienceRequired ||
                Company.Technology[field] < industry.ServiceTechnologyRequired)) return false;
            foreach (CompanyService service in Company.Services)
                if (service.Industry == field && service.Stage != CompanyServiceStage.Closed) return false;
            foreach (WorkGroup work in Groups)
                if (work.CompanyKind == CompanyOpportunityKind.Service && work.CompanyIndustry == field &&
                    work.State != WorkState.Complete && work.State != WorkState.Failed) return false;
            return true;
        }

        public bool PlanService(int field)
        {
            if (!ServiceReady(field) || !CanAdvanceDay) return false;
            CompanyIndustry industry = CompanyRules.Industries[field];
            Company.Pending = new CompanyOpportunity { Id = "product-" + (++Company.OpportunitySequence),
                Industry = field, Kind = CompanyOpportunityKind.Service, Source = CompanyOpportunitySource.InternalPlan,
                Cost = industry.DevelopmentCost, PlannedDurationDays = Math.Max(45, industry.WorkDays * 6), Expires = Day + 5,
                RequiredCapacity = industry.ContractCapacity, MarketDemand = Company.Market[field] };
            return true;
        }

        public int ExpectationValue
        {
            get
            {
                int total = 0;
                int talent = 10 + Math.Min(10, Researchers);
                for (int i = 0; i < Company.Research.Length; i++)
                {
                    ResearchAsset asset = Company.Research[i];
                    if (asset.Revision == 0) continue;
                    int market = Math.Min(200, Company.Market[i]);
                    total += (asset.Innovation + asset.Quality) * asset.Hype * asset.Generation * market / 100 * talent / 20;
                }
                return total;
            }
        }

        public bool CanPitch(int field) => CanSell(field) && CanAdvanceDay && Day >= Company.FundingDay &&
            Company.FounderShare > 5 && Company.Research[field].Hype >= 15 &&
            Company.Research[field].Revision > Company.Research[field].FundedRevision;

        public bool Pitch(int field)
        {
            if (!CanPitch(field)) return false;
            ResearchAsset asset = Company.Research[field];
            int dilution = asset.Hype >= 70 ? 12 : 20;
            int value = CompanyValue;
            if (value <= 0) return false;
            Company.Pending = new CompanyOpportunity { Id = "fund-" + (++Company.OpportunitySequence),
                Kind = CompanyOpportunityKind.Investment, Industry = field, Expires = Day + 5,
                PreMoney = value, Dilution = dilution, FundingRevision = asset.Revision,
                Reward = Math.Max(1, value * dilution / (100 - dilution)), MarketDemand = Company.Market[field] };
            Company.FundingDay = Day + 14;
            return true;
        }

        public int ShareAfterFunding(CompanyOpportunity offer) =>
            Company.FounderShare * (100 - (offer.Dilution > 0 ? offer.Dilution : 20)) / 100;

        private void ReviewFunding()
        {
            if (Day % 7 != 0) return;
            for (int i = 0; i < Company.Research.Length; i++)
            {
                ResearchAsset asset = Company.Research[i];
                if (asset.Revision == 0) continue;
                if (Day - asset.LastSuccess >= 42)
                {
                    int before = asset.Hype;
                    asset.Hype = Math.Max(0, before - 5);
                    if ((before >= 30 && asset.Hype < 30) || (before >= 15 && asset.Hype < 15)) PublishNews("투자 열기 급속 냉각", ProductName(i, asset.Generation) +
                        " · 6주 이상 새 성과가 없어 기대감이 하락했습니다.", true);
                }
                if (CanPitch(i) && asset.Hype >= 50 && Company.Next(100) < asset.Hype * Math.Min(150, Company.Market[i]) / 300)
                    Pitch(i);
            }
        }
    }
}
