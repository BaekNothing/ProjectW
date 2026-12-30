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

        public static string StoryConditionLabel(string condition)
        {
            if (string.IsNullOrEmpty(condition) || condition == "Any") return "제한 없음";
            if (condition == "Team") return "재직 2명 이상";
            if (condition == "Work") return "진행할 업무 보유";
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
            !StorySeen(story.Id, false) && MeetsStoryCondition(story.Condition);

        private bool StoryDue => Company.LastStoryDay == 0 || Day - Company.LastStoryDay >= 7;
        private bool MajorDue => Company.LastMajorDay == 0 || Day - Company.LastMajorDay >= 30;

        private static bool MajorStory(string id) =>
            id == "outage" || id == "summit" || id == "merger" || id == "security" || id == "archive";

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
            bool majorSlot = false;
            if (allowMajor)
                foreach (CriticalEventDefinition story in criticalEvents)
                    if (MajorStory(story.Id) && story.StartDay <= Day && StoryAvailable(story))
                    {
                        majorSlot = true;
                        break;
                    }
            bool Eligible(CriticalEventDefinition story) => story.StartDay <= Day &&
                MajorStory(story.Id) == majorSlot && StoryAvailable(story);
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

        private bool StartCompanyStory(CriticalEventDefinition story)
        {
            if (story == null || HasActiveCriticalEvent || !StoryAvailable(story)) return false;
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
                card.Add(Text("발동 조건 · " + MilestoneSimulation.StoryConditionLabel(story.Condition), "muted"));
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
                });
            }
            ShowModal(overlay, dialog);
        }
    }
}
