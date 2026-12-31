using System;
using UnityEngine.UIElements;

namespace ProjectW.MilestonePrototype
{
    public sealed partial class MilestoneSimulation
    {
        public CriticalEventDefinition[] CompanyStories => criticalEvents;

        private int SelectCompanyTemplate(WorkRole specialty)
        {
            int count = 0;
            foreach (CrewMember member in baseCrew)
                if (member.Specialty == specialty) count++;
            if (count == 0) return random.Next(baseCrew.Length);
            int pick = random.Next(count);
            for (int i = 0; i < baseCrew.Length; i++)
                if (baseCrew[i].Specialty == specialty && pick-- == 0) return i;
            return FindBaselineCrewIndex(specialty);
        }

        public int CompanyYears => GameCalendar.YearsBetween(1, Day, CalendarOffset);

        public int BusinessPhase
        {
            get
            {
                if (!HasPortfolio) return 0;
                int years = CompanyYears;
                if (years >= 10) return 4;
                if (years < 1) return 1;
                int deliveries = 0;
                foreach (ResearchAsset product in Company.Research) deliveries += product.Contracts;
                bool live = MeetsStoryCondition("Service");
                if (years >= 2 && (deliveries >= 2 || live)) return 3;
                return years >= 2 || deliveries > 0 || live ? 2 : 1;
            }
        }

        public static string PhaseName(int phase) => phase == 0 ? "탐색" : phase == 1 ? "포트폴리오" :
            phase == 2 ? "운영" : phase == 3 ? "확장" : "장기 경영";

        // Older sheets lack MinPhase and used Work for delivery checks.
        public static int MinimumPhase(CriticalEventDefinition story)
        {
            string id = story.Id;
            int minimum = id == "succession" ? 4 :
                id == "merger" || id == "archive" || id == "security" ? 3 :
                id == "outage" || id == "scout" || id == "press" || id == "lease" || id == "summit" ? 2 :
                id == "demo" || id == "audit" || id == "rush" || id == "license" || id == "fair" ||
                story.Condition == "Client" || story.Condition == "Tech" || story.Condition == "Service" ||
                story.Condition == "Contract" ? 1 : 0;
            return Math.Max(story.MinPhase, minimum);
        }

        public static string StoryConditionLabel(string condition)
        {
            if (string.IsNullOrEmpty(condition) || condition == "Any") return "제한 없음";
            if (condition == "Team") return "재직 2명 이상";
            if (condition == "Work") return "진행할 업무 보유";
            if (condition == "Contract") return "진행 중인 외주 계약";
            if (condition == "Idea") return "연구 가능한 새 분야";
            if (condition == "Cofounder") return "재직 공동창업자";
            if (condition == "Client") return "거래처 보유";
            if (condition == "Debt") return "대출 보유";
            if (condition == "Tech") return "기술 보유";
            if (condition == "Service") return "서비스 운영 중";
            if (condition == "Office") return "사무실 입주";
            if (condition == "Tired") return "피로 55 이상 직원";
            return null;
        }

        private bool MeetsStoryCondition(string condition)
        {
            if (string.IsNullOrEmpty(condition) || condition == "Any") return true;
            if (condition == "Team") return ActiveEmployees >= 2;
            if (condition == "Contract") return MarketWorkActive(CompanyOpportunityKind.Contract);
            if (condition == "Idea") return DiscoveryCandidate() >= 0;
            if (condition == "Cofounder") return CofounderIndex >= 0;
            if (condition == "Debt") return Company.Debt > 0;
            if (condition == "Office") return Company.Office > 0;
            if (condition == "Client" || condition == "Tech")
                foreach (int amount in condition == "Client" ? Company.Clients : Company.Technology)
                    if (amount > 0) return true;
            if (condition == "Service")
                foreach (CompanyService service in Company.Services)
                    if (service.Stage != CompanyServiceStage.Closed) return true;
            if (condition == "Tired")
                foreach (CrewMember member in Crew)
                    if (!member.Departed && member.Fatigue >= 55) return true;
            if (condition == "Work")
                foreach (WorkGroup group in Groups)
                    if (group.State == WorkState.Available || group.State == WorkState.InProgress) return true;
            return false;
        }

        public bool StorySeen(string id, bool resolvedOnly)
        {
            foreach (MailEvent mail in Mail)
                if (mail.IsCritical && mail.CriticalEventId == id && (!resolvedOnly || mail.Resolved)) return true;
            return false;
        }

        private CriticalEventDefinition FindStoryFate(string fate)
        {
            if (!string.IsNullOrEmpty(fate))
                foreach (CriticalEventDefinition story in criticalEvents)
                    if (story.FateName == fate) return story;
            return null;
        }

        private bool StoryAvailable(CriticalEventDefinition story) =>
            Company.Pending == null && !HasPendingPersonnelDecision && !HasPendingIncidentDecision &&
            !StorySeen(story.Id, false) && BusinessPhase >= MinimumPhase(story) &&
            MeetsStoryCondition(story.Id == "audit" ? "Contract" : story.Condition);

        private bool StoryDue => Company.LastStoryDay == 0 || Day - Company.LastStoryDay >= 7;
        private bool MajorDue => Company.LastMajorDay == 0 || Day - Company.LastMajorDay >= 30;

        private static bool MajorStory(string id) =>
            id == "succession" || id == "outage" || id == "summit" || id == "merger" || id == "security" || id == "archive";

        private void ScheduleCompanyStory()
        {
            if (Company.ChoosingTeam || Company.Pending != null || HasPendingPersonnelDecision ||
                Day < 10 || !StoryDue || MarketWorkActive(CompanyOpportunityKind.Defense)) return;
            bool allowMajor = MajorDue;
            foreach (MailEvent mail in Mail)
            {
                if (!mail.IsCritical) continue;
                if (Day - mail.ArrivalDay < 7) return;
                if (MajorStory(mail.CriticalEventId) && Day - mail.ArrivalDay < 30) allowMajor = false;
            }
            // Give an eligible crisis a slot before filling the week with ordinary stories.
            if (allowMajor)
            {
                CheckRival();
                if (Company.Pending != null) return;
            }
            if (allowMajor && BusinessPhase == 4 && Day >= Company.NextFounderReview && CofounderIndex >= 0 &&
                !StorySeen("succession", false))
            {
                Company.NextFounderReview = Day + 90;
                if (Company.Next(100) < 25)
                    foreach (var story in criticalEvents)
                        if (story.Id == "succession" && Day >= story.StartDay && StartCompanyStory(story)) return;
            }
            bool Natural(CriticalEventDefinition story) => story.Id != "succession" &&
                story.StartDay <= Day && StoryAvailable(story);
            // Put discovery and runway decisions ahead of routine office incidents.
            if (BusinessPhase <= 1)
                foreach (var story in criticalEvents)
                    if ((story.Id == "discovery" || story.Id == "network" || story.Id == "incubator") &&
                        Natural(story) && StartCompanyStory(story)) return;
            bool majorSlot = false;
            if (allowMajor)
                foreach (CriticalEventDefinition story in criticalEvents)
                    if (MajorStory(story.Id) && Natural(story))
                    {
                        majorSlot = true;
                        break;
                    }
            bool Eligible(CriticalEventDefinition story) => MajorStory(story.Id) == majorSlot && Natural(story);
            int count = 0;
            foreach (CriticalEventDefinition story in criticalEvents)
                if (Eligible(story)) count++;
            if (count == 0) return;
            int pick = Company.Next(count);
            foreach (CriticalEventDefinition story in criticalEvents)
                if (Eligible(story) && pick-- == 0)
                {
                    StartCompanyStory(story);
                    return;
                }
        }

        public int DiscoveryCandidate()
        {
            int best = -1;
            for (int i = 0; i < Company.Market.Length; i++)
            {
                if (i + 1 == Company.PrimaryIndustry || CanSell(i) || ResearchInProgress(i)) continue;
                if (best < 0 || Company.Market[i] > Company.Market[best]) best = i;
            }
            return best;
        }

        public string DiscoveryDescription
        {
            get
            {
                int field = Company.DiscoveredField - 1;
                if (field < 0 || field >= Company.Market.Length) return "새 분야를 찾지 못했습니다.";
                return CompanyRules.Industries[field].Name + " · " + ProductName(field, 1) +
                    " · 시장 " + Company.Market[field] + " · 연구비 " + Woon(ResearchCost(field, ResearchPath.Foundation));
            }
        }

        public bool CanExplore => IsCompany && CanAdvanceDay && CompanyYears < 2 && Day >= Company.NextExplorationDay;

        public bool ExploreMarket(bool networking)
        {
            if (!CanExplore) return false;
            Company.NextExplorationDay = Day + 90;
            if (networking)
            {
                Company.Connections++;
                RecordCompanyEvent("창업 교류회 참석 · 인맥 +1");
            }
            else
            {
                ChangeFunds(20, "시장 조사 사례비");
                RecordCompanyEvent("시장 인터뷰 · 사례비 " + Woon(20));
            }
            return true;
        }

        public bool CanChooseStoryOption(string id)
        {
            if (ActiveCriticalEventId == "discovery" && (id == "idea-pivot" || id == "idea-parallel"))
            {
                int field = Company.DiscoveredField - 1;
                return field >= 0 && field < Company.Market.Length && !CanSell(field) && !ResearchInProgress(field) &&
                    Company.Pending == null && !HasPendingPersonnelDecision && Resources >= ResearchCost(field, ResearchPath.Foundation);
            }
            if (ActiveCriticalEventId == "succession")
                return id == "partner-stay" ? Resources >= 200 : id != "partner-solo" || Resources >= 50;
            return true;
        }

        private void ResolveStoryOption(string story, string option)
        {
            if (option == "weekend-b" || option == "burnout-b")
            {
                if (option == "weekend-b") Company.RetreatDay = Day;
                else Company.BurnoutRestDay = Day;
                BuildPrioritySchedule();
            }
            if (story == "network" && option == "network-meet") Company.Connections += 2;
            if (story == "incubator" && option == "incubator-mentor") Company.Connections++;
            if (story == "discovery")
            {
                int field = Company.DiscoveredField - 1;
                if (field < 0 || field >= Company.Market.Length) return;
                RecordCompanyEvent("아이템 발견 · " + ProductName(field, 1));
                if (option == "idea-keep" || !StartResearch(field, ResearchPath.Foundation)) return;
                if (option == "idea-pivot")
                {
                    SetCompanyPrimaryIndustry(field);
                    WorkGroup project = Groups[Groups.Count - 1];
                    project.Priority = -1;
                    project.Urgent = true;
                    NormalizeWorkPriorities();
                }
            }
            if (story == "succession" && option != "partner-stay")
            {
                int partner = CofounderIndex;
                if (partner < 0) return;
                int key = KeyEmployee(partner);
                DepartEmployee(partner, "공동창업자 독립");
                if (option == "partner-risk" && key >= 0 && Company.Next(2) == 0)
                    for (int i = 0; i < Crew.Count; i++)
                        if (MayFollowPartner(i, partner, key)) DepartEmployee(i, "분사 기업으로 동반 이직");
            }
        }

        private bool StartCompanyStory(CriticalEventDefinition story)
        {
            if (story == null || HasActiveCriticalEvent || !StoryAvailable(story)) return false;
            if (story.Id == "discovery") Company.DiscoveredField = DiscoveryCandidate() + 1;
            ActiveCriticalEventId = story.Id;
            ActiveCriticalNodeId = story.FirstNodeId;
            ActiveCriticalNodeArrivalDay = Day;
            Company.LastStoryDay = Day;
            if (MajorStory(story.Id)) Company.LastMajorDay = Day;
            AddCriticalMail();
            return HasPendingCriticalChoice;
        }
    }

    public sealed partial class CompanyMetaProfile
    {
        public bool KnowsStory(string id)
        {
            if (DiscoveredEventIds != null)
                foreach (string saved in DiscoveredEventIds)
                    if (saved == id) return true;
            return false;
        }

        public bool CanInvoke(MilestoneSimulation game, string fate)
        {
            if (!game.CanTriggerFate(fate)) return false;
            if (fate == "첫 거래처") return FirstClientCards > 0;
            if (fate == "연구실의 인연") return ResearchCards > 0;
            foreach (CriticalEventDefinition story in game.CompanyStories)
                if (story.FateName == fate) return KnowsStory(story.Id);
            return false;
        }

        public bool DiscoverStories(MilestoneSimulation game)
        {
            bool changed = false;
            foreach (CriticalEventDefinition story in game.CompanyStories)
            {
                if (string.IsNullOrEmpty(story.FateName) || KnowsStory(story.Id) ||
                    !game.StorySeen(story.Id, true) || game.ActiveCriticalEventId == story.Id) continue;
                int count = DiscoveredEventIds == null ? 0 : DiscoveredEventIds.Length;
                var next = new string[count + 1];
                for (int i = 0; i < count; i++) next[i] = DiscoveredEventIds[i];
                next[count] = story.Id;
                DiscoveredEventIds = next;
                changed = true;
            }
            return changed;
        }
    }

    public sealed partial class ProjectWUiController
    {
        private void RememberStoryFates()
        {
            if (companyProfile.DiscoverStories(game)) ProjectWSaveStore.SaveCompanyMeta(companyProfile);
        }

        private void AddStoryFates(VisualElement scroll, VisualElement overlay)
        {
            int total = 2;
            int knownCount = (companyProfile.FirstClientCards > 0 ? 1 : 0) + (companyProfile.ResearchCards > 0 ? 1 : 0);
            foreach (CriticalEventDefinition item in game.CompanyStories)
                if (!string.IsNullOrEmpty(item.FateName))
                {
                    total++;
                    if (companyProfile.KnowsStory(item.Id)) knownCount++;
                }
            scroll.Add(Text($"사건 운명  ·  전체 도감 {knownCount}/{total} 해금", "summary-title"));
            foreach (CriticalEventDefinition story in game.CompanyStories)
            {
                if (string.IsNullOrEmpty(story.FateName)) continue;
                string fate = story.FateName;
                bool known = companyProfile.KnowsStory(story.Id);
                bool seen = game.StorySeen(story.Id, false);
                bool ready = companyProfile.CanInvoke(game, fate);
                string subject = "";
                foreach (CriticalEventNode node in story.Nodes)
                    if (node.Id == story.FirstNodeId) subject = node.Subject;
                var card = Section(fate, known ? "사건 호출 · " + subject : "해금 조건 · ‘" + subject + "’ 해결");
                card.Add(Text("최소 단계 · " + MilestoneSimulation.PhaseName(MilestoneSimulation.MinimumPhase(story)) +
                    "  /  " + MilestoneSimulation.StoryConditionLabel(story.Id == "audit" ? "Contract" : story.Condition), "muted"));
                CompanyAction(card, !known ? "미해금" : seen ? "이번 회차 발생" : ready ? "발동" : "조건 미충족",
                    () => TriggerFate(fate, overlay), ready);
                scroll.Add(card);
            }
        }

        private void ShowCompanyStory()
        {
            CriticalEventNode node = game.ActiveCriticalNode();
            if (node == null || HasOpenPopup()) return;
            var overlay = Box("modal-overlay");
            overlay.AddToClassList("crisis-overlay");
            var dialog = CreatePopupLayout("경영 속보   ·   " + game.Date(game.Day) + "   /   일시정지", node.From,
                out ScrollView scroll, out VisualElement footer);
            dialog.AddToClassList("crisis-bulletin");
            if (!usingFallbackUi)
            {
                var art = Box("crisis-art");
                art.AddToClassList(node.From == "영업" || node.From == "거래은행" ? "rival-price" :
                    node.From == "홍보" || node.From == "전시 사무국" || node.From == "창업센터" ? "rival-launch" : "story-office");
                AddTemporaryArtMark(art);
                scroll.Add(art);
            }
            var headline = Text(node.Subject, "summary-title");
            headline.AddToClassList("crisis-headline");
            scroll.Add(headline);
            scroll.Add(Text(node.Body, "body"));
            if (game.ActiveCriticalEventId == "discovery")
                scroll.Add(Text(game.DiscoveryDescription, "summary-title"));
            if (game.ActiveCriticalEventId == "succession")
                scroll.Add(Text(game.DepartureDescription, "summary-title"));
            foreach (CriticalEventChoice choice in node.Choices)
            {
                string id = choice.Id;
                scroll.Add(Text(choice.Text + " · " + choice.Forecast, "muted"));
                CompanyAction(footer, choice.Text, () =>
                {
                    if (!game.ChooseCriticalEvent(id)) return;
                    ClosePopup(overlay);
                    SaveAndRefresh(activePage);
                    RememberStoryFates();
                }, game.CanChooseStoryOption(id));
            }
            ShowModal(overlay, dialog);
        }
    }
}
