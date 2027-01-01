using System;
using System.Collections.Generic;
using System.Linq;

namespace ProjectW.MilestonePrototype
{
    public sealed partial class MilestoneSimulation
    {
        public const string PlanningWorkId = "internal-planning-office";
        public const string PlanningTaskId = "internal-proposal-development";

        private enum PerkEffect { Fatigue, RestRecovery, WeekendRecovery }

        public const int CriticalResponseWindowDays = 7;
        public const int TeamSize = 12;
        private readonly Random random;
        private readonly Random proposalRandom;
        private readonly TaskSystemBalance balance;
        private readonly string[] crewPortraits;
        private readonly string[] crewPortraitAddresses;
        private readonly string[] crewPersonalities;
        private readonly string[] crewMemos;
        private readonly string[][] crewPerks;
        private readonly int[][] crewCompetencies;
        private readonly WorkRole[] crewSpecialties;
        private readonly int[] crewSkills;
        private readonly float[] crewDailyOutputs;
        private readonly RandomTaskWordPool randomTaskWords;
        private readonly WorkTask[] baseTasks;
        private readonly CrewMember[] baseCrew;
        private readonly CodexEntry[] baseCodex;
        private readonly CriticalEventDefinition[] criticalEvents;
        private readonly PerkDefinition[] perkDefinitions;
        private readonly StakeholderRequestDefinition[] stakeholderRequestDefinitions;
        private readonly PersonalitySocialDefinition[] personalityDefinitions;
        private readonly MailEvent[] baseMail;
        private readonly string[] recruitmentFamilyNames;
        private readonly string[] recruitmentGivenNames;
        private int nextRandomWorkId;
        private int nextReadyProposalId;
        private int nextProposalBatchDay;
        private int nextPersonnelChallengeDay;
        private bool automaticOperationsActive;

        public int Day { get; private set; } = 1;
        public int CampaignEndDay { get; }
        public int MidpointReviewDay { get; }
        public int Resources { get; private set; }
        public float ParallelMaximumRemainingDays => balance.ParallelMaximumRemainingDays;
        public int RegenerationResourceCost => balance.RegenerationResourceCost;
        public int RegenerationAbilityInheritanceCost => balance.RegenerationAbilityInheritanceCost;
        public int RegenerationPerkInheritanceCost => balance.RegenerationPerkInheritanceCost;
        public int RegenerationPersonalityRetentionWeight =>
            balance.RegenerationPersonalityRetentionWeight;
        public int InitialBaseSalary => balance.BaseSalary;
        public int VacationDays => balance.PersonnelVacationDays;
        public int PayrollIntervalDays => balance.PayrollIntervalDays;
        public int NextPayrollDay => IsCompany ? GameCalendar.SettlementDay(Day, CalendarOffset) : ((Day - 1) / balance.PayrollIntervalDays + 1) *
                                     balance.PayrollIntervalDays;
        public float InterruptionAndResumptionCostDays =>
            balance.InterruptionCostDays + balance.ResumptionCostDays;
        public int PlanningHorizonDay => Math.Max(CampaignEndDay, Day + 30);
        public bool IsWon => false;
        public bool IsLost => IsCompany ? Company.Ended : Resources <= 0;
        public List<WorkTask> Tasks { get; private set; } = new List<WorkTask>();
        public List<CrewMember> Crew { get; } = new List<CrewMember>();
        public CrewRelationship[] CrewRelationships { get; private set; } = new CrewRelationship[0];
        public List<WorkGroup> Groups { get; private set; } = new List<WorkGroup>();
        public List<MailEvent> Mail { get; } = new List<MailEvent>();
        private readonly List<MailEvent> pendingWeeklyFieldItems = new List<MailEvent>();
        public List<CodexEntry> Codex { get; } = new List<CodexEntry>();
        public List<string> DiscoveredTaskWordIds { get; } = new List<string>();
        public List<string> DiscoveredCrewTraitIds { get; } = new List<string>();
        public List<string> DiscoveredCrewTraitSources { get; } = new List<string>();
        public List<AssignmentRule> AssignmentRules { get; } = new List<AssignmentRule>();
        public List<ReadyMadeProposal> ReadyMadeProposals { get; } = new List<ReadyMadeProposal>();
        public StakeholderRequestState[] StakeholderRequests { get; private set; } =
            new StakeholderRequestState[0];
        public RecruitmentRequest[] Recruitments { get; private set; } = new RecruitmentRequest[0];
        public int CampaignFitScore
        {
            get
            {
                int total = 0;
                foreach (StakeholderRequestState request in StakeholderRequests)
                    if (request.FitScore >= 0) total += request.FitScore;
                return total;
            }
        }
        public int NextProposalBatchDay => nextProposalBatchDay;
        public WorkTask PlanningTask => Tasks.LastOrDefault(task =>
            IsPlanningPipelineTask(task) && task.State != TaskState.Complete &&
            task.State != TaskState.Failed) ??
            Tasks.LastOrDefault(IsPlanningPipelineTask);
        public CrewMember ActivePlanner
        {
            get
            {
                WorkTask task = PlanningTask;
                return task != null && task.AssignedCharacter >= 0 &&
                       task.AssignedCharacter < Crew.Count
                    ? Crew[task.AssignedCharacter]
                    : null;
            }
        }
        public List<string> SystemLog { get; } = new List<string>();
        public DayReport LastReport { get; private set; } = new DayReport();
        public bool MidpointReviewIssued { get; private set; }
        public bool CompetencyAutoAssignment { get; private set; }
        public StaffingPlan StaffingPlan { get; private set; }
        public int CalendarOffset => Company?.CalendarOffset ?? 0;
        public string Date(int day) => GameCalendar.Date(day, CalendarOffset);
        public Weekday WeekdayOn(int day) => GameCalendar.WeekdayAt(day, CalendarOffset);
        public Weekday CurrentWeekday => WeekdayOn(Day);
        public bool IsCompanyHoliday(int day) => IsCompany && day > 0 &&
            (Company.RetreatDay == day || Company.BurnoutRestDay == day || GameCalendar.IsAnniversary(day, CalendarOffset));
        public bool IsDayOff(int day) => IsCompany ? IsCompanyHoliday(day) || GameCalendar.IsDayOff(day, CalendarOffset) : IsWeekendDay(day);
        public int UnscheduledCheckupResourceCost => balance.UnscheduledCheckupResourceCost;
        public MedicalResult[] PendingMedicalResults { get; private set; } = new MedicalResult[0];
        public string ActiveCriticalEventId { get; private set; }
        public string ActiveCriticalNodeId { get; private set; }
        public int ActiveCriticalNodeArrivalDay { get; private set; }
        public int TaskSuccessChanceModifier { get; private set; }
        public bool HasActiveCriticalEvent => !string.IsNullOrEmpty(ActiveCriticalEventId);
        public bool HasPendingCriticalChoice
        {
            get
            {
                foreach (MailEvent mail in Mail)
                    if (mail.IsCritical && mail.CriticalEventId == ActiveCriticalEventId &&
                        mail.CriticalNodeId == ActiveCriticalNodeId && !mail.Resolved)
                        return true;
                return false;
            }
        }
        public int CriticalResponseDeadlineDay =>
            ActiveCriticalNodeArrivalDay + CriticalResponseWindowDays - 1;
        public bool MustResolveCriticalChoice =>
            HasPendingCriticalChoice && (IsCompany || Day >= CriticalResponseDeadlineDay);
        public bool CanForceCriticalEvent => !IsLost && !HasActiveCriticalEvent && criticalEvents.Length > 0;

        private sealed class DailyCrewTaskResult
        {
            public string TaskId;
            public string GroupId;
            public int CrewIndex;
            public bool Paused;
            public PersonnelRequestKind AbsenceKind;
            public bool Injury;
            public bool MedicalLeave;
            public int FatigueAtStart;
            public float Progress;
            public TaskOutcome Outcome;
        }

        public bool IsWorkVisible(WorkGroup group) => group != null &&
            !group.AwaitingAcceptance && (group.RevealDay <= 0 || Day >= group.RevealDay) &&
            (string.IsNullOrEmpty(group.StakeholderRequestId) ||
             StakeholderState(group.StakeholderRequestId)?.PlanConfirmed == true) &&
            Tasks.Any(task => task.GroupId == group.Id);

        public MailEvent PendingIncidentOffer => Mail.FirstOrDefault(mail =>
            mail.IsBossRequest && !mail.Resolved && mail.ArrivalDay <= Day &&
            Groups.Any(group => group.Id == mail.TargetWorkId && group.AwaitingAcceptance));

        public bool HasPendingIncidentDecision => PendingIncidentOffer != null;
        public MailEvent PendingPersonnelRequest => Mail.FirstOrDefault(mail =>
            mail.IsPersonnelRequest && !mail.Resolved && mail.ArrivalDay <= Day);
        public bool HasPendingPersonnelDecision => PendingPersonnelRequest != null;
        public bool CanAdvanceDay => !IsLost && (!IsCompany || (!Company.ChoosingTeam && !Company.ChoosingPolicy &&
            !Company.ChoosingResearch && PendingDelivery == null && Company.FirstUnreadNews == 0 && string.IsNullOrEmpty(Company.LeaveWarning) && Company.Pending == null)) && !MustResolveCriticalChoice &&
                                     !HasPendingIncidentDecision && !HasPendingPersonnelDecision;

        public int NextEventDay
        {
            get
            {
                int next = 0;
                foreach (StakeholderRequestState request in StakeholderRequests)
                {
                    if (request == null) continue;
                    next = EarlierFutureDay(next, request.PendingClarificationDay, Day);
                    next = EarlierFutureDay(next, request.PendingPlanReviewDay, Day);
                }
                foreach (MailEvent mail in Mail)
                {
                    if (mail == null) continue;
                    next = EarlierFutureDay(next, mail.ArrivalDay, Day);
                }
                foreach (WorkTask task in Tasks)
                {
                    if (task == null) continue;
                    next = EarlierFutureDay(next, task.ScheduledDay, Day);
                }
                foreach (RecruitmentRequest recruitment in Recruitments)
                    if (recruitment != null && !recruitment.Completed)
                        next = EarlierFutureDay(next, recruitment.CompletionDay, Day);
                foreach (WorkGroup group in Groups)
                {
                    if (group == null) continue;
                    bool requestDeadline = !string.IsNullOrEmpty(group.StakeholderRequestId);
                    if ((!IsWorkVisible(group) && !requestDeadline) || group.State == WorkState.Complete ||
                        group.State == WorkState.Failed) continue;
                    next = EarlierFutureDay(next, group.SoftDeadline, Day);
                    next = EarlierFutureDay(next, group.HardDeadline, Day);
                }
                foreach (WorkTask task in Tasks)
                {
                    if (task == null || task.AssignedCharacter < 0 ||
                        task.State == TaskState.Complete || task.State == TaskState.Failed) continue;
                    TaskScheduleEstimate estimate = EstimateSchedule(task.Id, task.AssignedCharacter);
                    if (estimate == null) continue;
                    next = EarlierFutureDay(next, estimate.CompletionDay + 1, Day);
                }
                if (!MidpointReviewIssued)
                    next = EarlierFutureDay(next, MidpointReviewDay, Day);
                foreach (WorkGroup group in Groups)
                {
                    if (group == null) continue;
                    next = EarlierFutureDay(next, group.RevealDay, Day);
                }
                return next > 0 ? next : Day + 1;
            }
        }

        public string NextEventSummary
        {
            get
            {
                int eventDay = NextEventDay;
                foreach (StakeholderRequestState request in StakeholderRequests)
                {
                    if (request != null && request.PendingClarificationDay == eventDay) return "추가 정보";
                    if (request != null && request.PendingPlanReviewDay == eventDay) return "계획 검토";
                }
                foreach (WorkTask task in Tasks)
                {
                    if (task == null || task.AssignedCharacter < 0) continue;
                    TaskScheduleEstimate estimate = EstimateSchedule(task.Id, task.AssignedCharacter);
                    if (estimate != null && estimate.CompletionDay + 1 == eventDay)
                        return "작업 완료 예상";
                }
                foreach (WorkGroup group in Groups)
                    if (group != null && (IsWorkVisible(group) ||
                        !string.IsNullOrEmpty(group.StakeholderRequestId)) &&
                        (group.SoftDeadline == eventDay ||
                        group.HardDeadline == eventDay)) return "마감";
                foreach (MailEvent mail in Mail)
                    if (mail != null && mail.ArrivalDay == eventDay) return "메일";
                foreach (RecruitmentRequest recruitment in Recruitments)
                    if (recruitment != null && !recruitment.Completed &&
                        recruitment.CompletionDay == eventDay) return "채용 완료";
                if (!MidpointReviewIssued && MidpointReviewDay == eventDay) return "중간평가";
                foreach (WorkGroup group in Groups)
                    if (group != null && group.RevealDay == eventDay) return "작업 공개";
                return "예정 이벤트";
            }
        }

        public int AdvanceToNextEvent()
        {
            if (!CanAdvanceDay) return 0;
            int targetDay = NextEventDay;
            int advanced = 0;
            int completed = Tasks.Count(task => task != null && task.State == TaskState.Complete);
            int failed = Tasks.Count(task => task != null && task.State == TaskState.Failed);
            int arrivedMail = Mail.Count(mail => mail != null && mail.ArrivalDay <= Day);
            int pendingClarifications = StakeholderRequests.Count(request =>
                request != null && !string.IsNullOrEmpty(request.PendingClarificationId));
            while (CanAdvanceDay && Day < targetDay)
            {
                AdvanceDay();
                advanced++;
                if (Tasks.Count(task => task != null && task.State == TaskState.Complete) > completed ||
                    Tasks.Count(task => task != null && task.State == TaskState.Failed) > failed ||
                    Mail.Count(mail => mail != null && mail.ArrivalDay <= Day) > arrivedMail ||
                    StakeholderRequests.Count(request =>
                        request != null && !string.IsNullOrEmpty(request.PendingClarificationId)) < pendingClarifications)
                    break;
            }
            return advanced;
        }

        private static int EarlierFutureDay(int current, int candidate, int today)
        {
            if (candidate <= today) return current;
            return current <= 0 || candidate < current ? candidate : current;
        }

        public bool AcceptIncidentWork(string mailId) => ResolveMail(mailId);

        public int ResolveAutomaticDecisions()
        {
            automaticOperationsActive = true;
            int resolved = 0;
            SetCompetencyAutoAssignment(true);
            OptimizeAutomaticStaffingPlan();
            if (IsCompany) return 0;

            foreach (MailEvent mail in Mail.Where(item => item.ArrivalDay <= Day &&
                         !string.IsNullOrEmpty(item.StakeholderRequestId)).ToList())
            {
                if (StakeholderState(mail.StakeholderRequestId) != null) continue;
                if (OpenStakeholderRequest(mail.Id)) resolved++;
            }

            foreach (StakeholderRequestState request in StakeholderRequests)
            {
                if (request == null || request.PlanConfirmed || request.PlanFailed ||
                    request.FitScore >= 0 || request.PendingPlanReviewDay > 0) continue;
                if (BuildAndSubmitAutomaticStakeholderPlan(request.Id)) resolved++;
            }

            RefreshReadyMadeProposals();
            if (SubmitBestAutomaticProposal()) resolved++;

            MailEvent incident = PendingIncidentOffer;
            if (incident != null && AcceptIncidentWork(incident.Id)) resolved++;

            foreach (MailEvent report in Mail.Where(item => item.IsWeeklyFieldReport &&
                         item.ArrivalDay <= Day && !item.Resolved).ToList())
            {
                if (report.WeeklyFieldItems == null) continue;
                foreach (WeeklyFieldDecisionItem item in report.WeeklyFieldItems)
                {
                    if (item == null || item.Decided) continue;
                    bool approve = item.ResourceDelta >= 0 && item.Risk != RiskLevel.High ||
                                   item.DeadlineDelta > 0;
                    if (DecideWeeklyFieldItem(report.Id, item.SourceMailId, approve)) resolved++;
                }
            }

            foreach (MailEvent mail in Mail.Where(item => item.ArrivalDay <= Day && !item.Resolved &&
                         item.IsProposal && item.ProposalStage == ProposalStage.Question).ToList())
            {
                ProposalPitch pitch = mail.BossPreference == BossPreference.Stability
                    ? ProposalPitch.Stability
                    : mail.BossPreference == BossPreference.Growth
                        ? ProposalPitch.Growth
                        : ProposalPitch.Efficiency;
                if (RespondToProposal(mail.Id, pitch)) resolved++;
            }

            foreach (MailEvent mail in Mail.Where(item => item.ArrivalDay <= Day && !item.Resolved &&
                         !item.IsCritical && !item.IsProposal && !item.IsWeeklyFieldReport &&
                         !item.IsBossRequest && !item.IsPersonnelRequest &&
                         string.IsNullOrEmpty(item.StakeholderRequestId) &&
                         !IsWeeklyFieldIncidentMail(item)).ToList())
                if (ResolveMail(mail.Id)) resolved++;

            if (HasPendingCriticalChoice)
            {
                CriticalEventNode node = ActiveCriticalNode();
                CriticalEventChoice best = BestAutomaticCriticalChoice(node);
                if (best != null && ChooseCriticalEvent(best.Id)) resolved++;
            }

            if (resolved > 0) Log($"완전 자동 운영: {resolved}건의 운영 결정을 처리했습니다.");
            return resolved;
        }

        private void OptimizeAutomaticStaffingPlan()
        {
            bool deadlinePressure = false;
            foreach (WorkGroup group in Groups)
            {
                if (!IsWorkVisible(group) || group.State == WorkState.Complete ||
                    group.State == WorkState.Failed) continue;
                if (group.PortfolioTarget) continue;
                int remaining = group.HardDeadline - Day;
                bool urgent = remaining <= 5;
                bool allOut = remaining <= 2;
                ConfigureWorkFocus(group.Id, urgent, allOut);
                if (urgent) deadlinePressure = true;
            }
            SetOperationsStyle(deadlinePressure ? OperationsStyle.Deadline : OperationsStyle.Balanced);

            for (int crewIndex = 0; crewIndex < Crew.Count; crewIndex++)
            {
                CrewMember member = Crew[crewIndex];
                CrewOperatingPolicy policy = CrewPolicy(crewIndex);
                bool recovery = member.InjuryDays > 0 ||
                                member.Fatigue >= Math.Max(40, policy.FatigueLimit);
                SetCrewOperatingMode(crewIndex,
                    recovery ? CrewOperatingMode.Recovery : CrewOperatingMode.Starter);
            }
        }

        private bool BuildAndSubmitAutomaticStakeholderPlan(string requestId)
        {
            StakeholderRequestState state = StakeholderState(requestId);
            StakeholderRequestDefinition definition = StakeholderDefinition(requestId);
            if (state == null || definition?.Tasks == null || state.PlanConfirmed || state.PlanFailed ||
                state.PendingPlanReviewDay > 0 || !string.IsNullOrEmpty(state.PendingClarificationId))
                return false;
            if (!state.PlanningStarted && !StartStakeholderPlanning(requestId)) return false;

            if (UsesCatalogPlanning(requestId)) BuildAutomaticCatalogPlan(requestId, definition);
            else BuildAutomaticLegacyPlan(requestId, definition);
            AssignAutomaticStakeholderWorkers(requestId);
            return SubmitStakeholderPlan(requestId);
        }

        private void BuildAutomaticCatalogPlan(
            string requestId, StakeholderRequestDefinition definition)
        {
            int selected = 0;
            foreach (StakeholderTaskDefinition taskDefinition in definition.Tasks)
            {
                WorkTask task = AutomaticStakeholderTask(requestId, taskDefinition.Id);
                if (task == null) continue;
                SetStakeholderTaskIncluded(task.Id, taskDefinition.TargetIncluded);
                if (taskDefinition.TargetIncluded) selected++;
            }
            if (selected < definition.MinimumSelectedTasks)
            {
                foreach (StakeholderTaskDefinition taskDefinition in definition.Tasks)
                {
                    if (selected >= definition.MinimumSelectedTasks) break;
                    WorkTask task = AutomaticStakeholderTask(requestId, taskDefinition.Id);
                    if (task == null || task.ScopeIncluded) continue;
                    if (SetStakeholderTaskIncluded(task.Id, true)) selected++;
                }
            }

            foreach (StakeholderTaskDefinition taskDefinition in definition.Tasks)
            {
                WorkTask task = AutomaticStakeholderTask(requestId, taskDefinition.Id);
                if (task == null || !task.ScopeIncluded || taskDefinition.Options == null) continue;
                foreach (StakeholderOptionDefinition option in taskDefinition.Options)
                    SetStakeholderOption(task.Id, option.Id, false);
                foreach (StakeholderOptionDefinition option in taskDefinition.Options)
                    if (option.TargetIncluded) SetStakeholderOption(task.Id, option.Id, true);
            }
        }

        private void BuildAutomaticLegacyPlan(
            string requestId, StakeholderRequestDefinition definition)
        {
            foreach (WorkTask slot in Tasks)
            {
                if (slot.StakeholderRequestId != requestId) continue;
                StakeholderTaskDefinition target = StakeholderTargetTaskDefinition(slot);
                StakeholderTaskDefinition bestDefinition = null;
                StakeholderInterpretationDefinition bestInterpretation = null;
                int bestFit = -1;
                foreach (StakeholderTaskDefinition candidate in definition.Tasks)
                {
                    if (candidate?.Interpretations == null) continue;
                    foreach (StakeholderInterpretationDefinition interpretation in candidate.Interpretations)
                    {
                        if (interpretation == null || IsStakeholderTaskBlockInUse(requestId,
                                candidate.Id, interpretation.Id, slot.Id)) continue;
                        int fit = IntentFit(interpretation.IntentTags, target?.TargetIntentTags);
                        if (fit <= bestFit) continue;
                        bestFit = fit;
                        bestDefinition = candidate;
                        bestInterpretation = interpretation;
                    }
                }
                if (bestDefinition != null && bestInterpretation != null)
                    SelectStakeholderTaskBlock(slot.Id, bestDefinition.Id, bestInterpretation.Id);
            }
        }

        private WorkTask AutomaticStakeholderTask(string requestId, string definitionId)
        {
            string suffix = "-" + definitionId;
            foreach (WorkTask task in Tasks)
                if (task.StakeholderRequestId == requestId && task.Id.EndsWith(suffix)) return task;
            return null;
        }

        private void AssignAutomaticStakeholderWorkers(string requestId)
        {
            var plannedCounts = new int[Crew.Count];
            foreach (WorkTask task in Tasks)
            {
                if (task.StakeholderRequestId != requestId ||
                    UsesCatalogPlanning(requestId) && !task.ScopeIncluded) continue;
                int bestWorker = -1;
                float bestScore = float.MinValue;
                for (int crewIndex = 0; crewIndex < Crew.Count; crewIndex++)
                {
                    if (!string.IsNullOrEmpty(StakeholderAssignmentBlockReason(task.Id, crewIndex)))
                        continue;
                    CrewMember member = Crew[crewIndex];
                    float score = AssignmentEfficiencyMultiplier(task.Id, crewIndex) * 100f -
                                  plannedCounts[crewIndex] * 20f - member.Fatigue * .25f +
                                  RelationshipStaffingPreference(task, crewIndex);
                    if (score <= bestScore) continue;
                    bestScore = score;
                    bestWorker = crewIndex;
                }
                if (bestWorker < 0 || !AssignStakeholderTask(task.Id, bestWorker)) continue;
                plannedCounts[bestWorker]++;
            }
        }

        private bool SubmitBestAutomaticProposal()
        {
            ReadyMadeProposal best = null;
            int bestScore = int.MinValue;
            int reserve = TotalPayroll();
            foreach (ReadyMadeProposal proposal in ReadyMadeProposals)
            {
                if (proposal == null || proposal.ExpiresDay < Day ||
                    Resources - proposal.CostCredits < reserve) continue;
                int score = (proposal.RewardCredits - proposal.CostCredits) * 100 -
                            (int)proposal.Risk * 20 - (int)proposal.TotalWork;
                if (score <= bestScore) continue;
                best = proposal;
                bestScore = score;
            }
            return best != null && SubmitReadyMadeProposal(best.Id);
        }

        private static CriticalEventChoice BestAutomaticCriticalChoice(CriticalEventNode node)
        {
            if (node?.Choices == null) return null;
            CriticalEventChoice best = null;
            long bestScore = long.MinValue;
            foreach (CriticalEventChoice choice in node.Choices)
            {
                if (choice?.Outcomes == null) continue;
                long score = 0;
                int totalWeight = 0;
                foreach (CriticalEventOutcome outcome in choice.Outcomes)
                {
                    int weight = Math.Max(0, outcome.Weight);
                    totalWeight += weight;
                    score += weight * (outcome.ResourceDelta * 100L +
                        outcome.SuccessChanceDelta * 8L - Math.Max(0, outcome.FatigueDelta) * 3L);
                }
                if (totalWeight <= 0 || score <= bestScore) continue;
                best = choice;
                bestScore = score;
            }
            return best;
        }

        public bool DeclineIncidentWork(string mailId)
        {
            MailEvent mail = Mail.FirstOrDefault(item => item.Id == mailId &&
                item.IsBossRequest && !item.Resolved && item.ArrivalDay <= Day);
            WorkGroup work = mail == null
                ? null
                : Groups.FirstOrDefault(group => group.Id == mail.TargetWorkId &&
                    group.AwaitingAcceptance);
            if (mail == null || work == null) return false;
            ChangeFunds(-work.HardPenaltyCredits, "계약 위약금");
            work.State = WorkState.Failed;
            foreach (WorkTask task in Tasks.Where(candidate => candidate.GroupId == work.Id))
            {
                task.State = TaskState.Failed;
                task.AssignedCharacter = -1;
                task.IsParallelAssignment = false;
                task.ScheduledDay = 0;
                task.ScheduledWorker = -1;
            }
            mail.Read = true;
            mail.Resolved = true;
            mail.Instruction = $"거절 완료 · 자원 -{work.HardPenaltyCredits}";
            Log($"돌발임무 거절: {work.Name} / 자원 -{work.HardPenaltyCredits}");
            return true;
        }

        public void SetCompetencyAutoAssignment(bool enabled) =>
            CompetencyAutoAssignment = enabled;

        public void SetAutomaticOperations(bool enabled) =>
            automaticOperationsActive = enabled;

        public bool IsPlanningCapable(int crewIndex)
        {
            if (crewIndex < 0 || crewIndex >= Crew.Count) return false;
            CrewMember member = Crew[crewIndex];
            int command = member.Competencies != null && member.Competencies.Length > 5
                ? member.Competencies[5]
                : CrewMember.MinimumCompetency;
            return member.Specialty == WorkRole.Management || command >= 5 ||
                   HasPerk(member, "일정 조율") || HasPerk(member, "신뢰 형성");
        }

        public float PlanningOutputMultiplier(int crewIndex)
        {
            if (!IsPlanningCapable(crewIndex)) return 0f;
            CrewMember member = Crew[crewIndex];
            float multiplier = 1f;
            if (HasPerk(member, "일정 조율"))
                multiplier *= Math.Max(1f, balance.PlanningPerkOutputMultiplier);
            if (HasPerk(member, "신뢰 형성")) multiplier *= 1.1f;
            return multiplier;
        }

        private static bool HasPerk(CrewMember member, string perkName)
        {
            if (member?.Perks == null) return false;
            foreach (string perk in member.Perks)
                if (perk == perkName) return true;
            return false;
        }

        public void SetOperationsStyle(OperationsStyle style) => StaffingPlan.Style = style;

        public CrewOperatingPolicy CrewPolicy(int crewIndex)
        {
            foreach (CrewOperatingPolicy policy in StaffingPlan.CrewPolicies)
                if (policy.CrewIndex == crewIndex) return policy;
            return null;
        }

        public void SetCrewOperatingMode(int crewIndex, CrewOperatingMode mode)
        {
            if (crewIndex < 0 || crewIndex >= Crew.Count) return;
            CrewPolicy(crewIndex).Mode = mode;
        }

        public void AdjustCrewFatigueLimit(int crewIndex, int delta)
        {
            if (crewIndex < 0 || crewIndex >= Crew.Count) return;
            CrewOperatingPolicy policy = CrewPolicy(crewIndex);
            policy.FatigueLimit = Math.Max(40, Math.Min(95, policy.FatigueLimit + delta));
        }

        public int[] RoleDepthOrder(WorkRole role)
        {
            foreach (RoleDepthChart chart in StaffingPlan.RoleDepthCharts)
                if (chart.Role == role) return chart.CrewOrder;
            return new int[0];
        }

        public bool MoveRoleDepth(WorkRole role, int crewIndex, int direction)
        {
            int[] order = RoleDepthOrder(role);
            int index = IndexOfWorker(order, crewIndex);
            int target = index + direction;
            if (index < 0 || target < 0 || target >= order.Length) return false;
            int swap = order[target];
            order[target] = crewIndex;
            order[index] = swap;
            return true;
        }

        public int StaffingGapCount()
        {
            int count = 0;
            foreach (WorkTask task in Tasks)
            {
                if (!string.IsNullOrEmpty(task.StakeholderRequestId)) continue;
                if (task.AssignedCharacter >= 0 || task.ScheduledDay > 0 ||
                    task.State != TaskState.Available || !AutomaticDependenciesComplete(task)) continue;
                string source;
                if (PreviewAutomaticAssignee(task.Id, out source) < 0) count++;
            }
            return count;
        }

        public bool MoveWorkPriority(string workId, int direction)
        {
            List<WorkGroup> ordered = Groups.Where(IsWorkVisible)
                .Where(group => group.State != WorkState.Complete && group.State != WorkState.Failed)
                .OrderBy(group => group.Priority).ThenBy(group => group.Id).ToList();
            int index = ordered.FindIndex(group => group.Id == workId);
            int otherIndex = index + direction;
            if (index < 0 || otherIndex < 0 || otherIndex >= ordered.Count) return false;
            if (ordered[index].InBreach || ordered[otherIndex].InBreach) return false;
            int priority = ordered[index].Priority;
            ordered[index].Priority = ordered[otherIndex].Priority;
            ordered[otherIndex].Priority = priority;
            if (ordered[index].Priority == ordered[otherIndex].Priority)
            {
                ordered[index].Priority = otherIndex;
                ordered[otherIndex].Priority = index;
            }
            NormalizeWorkPriorities();
            return true;
        }

        public bool ConfigureWorkFocus(string workId, bool urgent, bool allOut)
        {
            WorkGroup work = Groups.FirstOrDefault(group => group.Id == workId && IsWorkVisible(group));
            if (work == null || work.State == WorkState.Complete || work.State == WorkState.Failed) return false;
            if (work.InBreach) return false;
            work.Urgent = urgent;
            work.AllOut = allOut;
            return true;
        }

        public static string WeekdayName(Weekday weekday)
        {
            switch (weekday)
            {
                case Weekday.Monday: return "월";
                case Weekday.Tuesday: return "화";
                case Weekday.Wednesday: return "수";
                case Weekday.Thursday: return "목";
                case Weekday.Friday: return "금";
                case Weekday.Saturday: return "토";
                default: return "일";
            }
        }

        public static bool IsWeekendDay(int day)
        {
            int weekday = (Math.Max(1, day) - 1) % 7;
            return weekday == (int)Weekday.Saturday || weekday == (int)Weekday.Sunday;
        }

        public bool IsRegularCheckupDay(int day) =>
            day >= balance.FirstRegularCheckupDay &&
            (day - balance.FirstRegularCheckupDay) % balance.RegularCheckupIntervalDays < 7 &&
            WeekdayOn(day) == Weekday.Friday;

        public int PreviewAutomaticAssignee(string taskId, out string source)
        {
            source = string.Empty;
            WorkTask task = Tasks.FirstOrDefault(candidate => candidate.Id == taskId);
            if (task == null || task.AssignedCharacter >= 0) return -1;
            if (!string.IsNullOrEmpty(task.StakeholderRequestId)) return -1;
            if (task.ScheduledDay > 0 && task.ScheduledWorker >= 0 && task.ScheduledWorker < Crew.Count)
            {
                source = $"예약 {Date(task.ScheduledDay)}";
                return task.ScheduledWorker;
            }
            if (task.State != TaskState.Available || !AutomaticDependenciesComplete(task)) return -1;
            if (IsPlanningPipelineTask(task) && !automaticOperationsActive) return -1;

            AssignmentRule rule = AssignmentRules.FirstOrDefault(candidate => candidate.Matches(task));
            if (rule != null)
            {
                int learnedWorker = Crew.FindIndex(member => member.Name == rule.CrewName);
                if (WorkerCanTakePrimary(learnedWorker) && IsStaffingCandidate(task, learnedWorker))
                {
                    source = "학습 규칙";
                    return learnedWorker;
                }
            }
            if (!CompetencyAutoAssignment && !Delegated(task.RequiredRole)) return -1;

            int bestWorker = SelectStaffingWorker(task, false);
            if (bestWorker >= 0)
                source = $"조직 {StaffingPlan.Style} · {RoleDepthRank(task.RequiredRole, bestWorker) + 1}순위";
            return bestWorker;
        }

        public static string MedicalGrade(int value) =>
            value >= 70 ? "양호" : value >= 40 ? "주의" : "위험";

        public MilestoneSimulation(int seed = 731) : this(TaskSystemDataLoader.Load(), seed)
        {
        }

        public MilestoneSimulation(TaskSystemData data, int seed = 731, int foundingSize = 0, int purpose = 0)
        {
            TaskSystemDataLoader.Validate(data);
            random = data.Company == null ? new Random(seed) : new CompanyRandom(seed);
            proposalRandom = data.Company == null ? new Random(seed ^ 1597463007) : new CompanyRandom(seed ^ 1597463007);
            balance = data.Balance;
            randomTaskWords = data.RandomTaskWords;
            baseTasks = data.Tasks;
            baseCrew = data.Crew;
            baseCodex = data.Codex ?? new CodexEntry[0];
            criticalEvents = data.CriticalEvents ?? new CriticalEventDefinition[0];
            perkDefinitions = data.PerkDefinitions ?? new PerkDefinition[0];
            stakeholderRequestDefinitions = data.StakeholderRequests ??
                new StakeholderRequestDefinition[0];
            personalityDefinitions = data.PersonalityDefinitions ??
                new PersonalitySocialDefinition[0];
            baseMail = data.Mail ?? new MailEvent[0];
            recruitmentFamilyNames = data.RecruitmentFamilyNames;
            recruitmentGivenNames = data.RecruitmentGivenNames;
            crewPortraits = new string[data.Crew.Length];
            crewPortraitAddresses = new string[data.Crew.Length];
            crewPersonalities = new string[data.Crew.Length];
            crewMemos = new string[data.Crew.Length];
            crewPerks = new string[data.Crew.Length][];
            crewCompetencies = new int[data.Crew.Length][];
            crewSpecialties = new WorkRole[data.Crew.Length];
            crewSkills = new int[data.Crew.Length];
            crewDailyOutputs = new float[data.Crew.Length];
            for (int i = 0; i < data.Crew.Length; i++)
            {
                crewPortraits[i] = data.Crew[i].PortraitLabel;
                crewPortraitAddresses[i] = data.Crew[i].PortraitAddress;
                crewPersonalities[i] = data.Crew[i].Personality;
                crewMemos[i] = data.Crew[i].Memo;
                crewPerks[i] = data.Crew[i].Perks == null
                    ? Array.Empty<string>()
                    : (string[])data.Crew[i].Perks.Clone();
                crewCompetencies[i] = (int[])data.Crew[i].Competencies.Clone();
                crewSpecialties[i] = data.Crew[i].Specialty;
                crewSkills[i] = data.Crew[i].Skill;
                crewDailyOutputs[i] = data.Crew[i].DailyOutput;
            }
            CampaignEndDay = data.CampaignEndDay;
            MidpointReviewDay = data.MidpointReviewDay;
            Resources = data.StartingResources;
            InitializeCompany(data.Company, seed);
            nextPersonnelChallengeDay = Math.Max(2, balance.PersonnelFirstDay);
            CompetencyAutoAssignment = true;
            if (!IsCompany) { Groups.AddRange(data.Works); Tasks.AddRange(data.Tasks); }
            if (!IsCompany) EnsurePlanningPipeline();
            int initialEmployees = IsCompany ? Math.Min(data.Crew.Length, CompanyRules.InitialEmployees) : data.Crew.Length;
            if (IsCompany && foundingSize > 0)
                FoundCompany(new FoundingPlan(seed, foundingSize, Company.Market.Length, purpose));
            else
                for (int i = 0; i < initialEmployees; i++) Crew.Add(CloneCrewDefinition(data.Crew[i]));
            NormalizeCrewIds();
            InitializeCareers();
            EnsureCrewRelationships();
            StaffingPlan = CreateDefaultStaffingPlan();
            foreach (MailEvent mail in baseMail)
                if (!IsCompany || !string.IsNullOrEmpty(mail.StakeholderRequestId)) Mail.Add(mail);
            ExtractWeeklyFieldItemsFromMail();
            Codex.AddRange(baseCodex);
            DiscoverCurrentCrewTraits();
            NormalizeLoadedData();
            RefreshStates();
            LastReport.Lines.Add(IsCompany ? "차고에서 기업을 창업했습니다." : "첫 번째 개척 기지가 가동되었습니다.");
            Log(IsCompany ? "기업 운영을 시작했습니다." : "캠페인을 시작했습니다.");
            if (IsCompany)
            {
                InitializeStoryPool();
                Company.PeakEmployees = ActiveEmployees;
                RecordCompanyEvent(Company.FoundingStory ?? "기업 설립");
            }
            DeliverWeeklyFieldReport();
            TriggerCriticalEvent();
        }

        private void EnsurePlanningPipeline()
        {
            WorkGroup group = Groups.FirstOrDefault(candidate => candidate.Id == PlanningWorkId);
            if (group == null)
            {
                group = new WorkGroup
                {
                    Id = PlanningWorkId,
                    Name = "사업 기획실",
                    SoftDeadline = int.MaxValue,
                    HardDeadline = int.MaxValue,
                    Required = false,
                    PredecessorIds = Array.Empty<string>(),
                    State = WorkState.Available,
                    Priority = Groups.Count
                };
                Groups.Add(group);
            }

            WorkTask task = PlanningTask;
            if (task == null)
            {
                task = CreatePlanningPipelineTask(-1);
                Tasks.Add(task);
            }
            else
            {
                task.RequiredWork = Math.Max(1f, balance.PlanningCycleWork);
                task.GroupId = PlanningWorkId;
                task.Required = false;
            }
            if (nextProposalBatchDay <= 0)
                nextProposalBatchDay = Day + CeilPositive(task.RemainingWork);
        }

        public static bool IsPlanningPipelineTask(WorkTask task) =>
            task != null && task.GroupId == PlanningWorkId;

        private WorkTask CreatePlanningPipelineTask(int assignedCharacter)
        {
            int cycle = Tasks.Count(IsPlanningPipelineTask) + 1;
            string id = cycle == 1 ? PlanningTaskId : $"{PlanningTaskId}-cycle-{cycle:000}";
            while (Tasks.Any(candidate => candidate.Id == id))
            {
                cycle++;
                id = $"{PlanningTaskId}-cycle-{cycle:000}";
            }
            return new WorkTask
            {
                Id = id,
                Name = $"일거리 탐색·제안서 작성 · {cycle}회차",
                Kind = TaskKind.Milestone,
                RequiredRole = WorkRole.Management,
                RequiredCompetencies = new[] { 5, 1 },
                MinimumCompetencies = new[] { 4, 3 },
                RequiredWork = Math.Max(1f, balance.PlanningCycleWork),
                Required = false,
                Deadline = int.MaxValue,
                AssignedCharacter = assignedCharacter,
                State = TaskState.Available,
                GroupId = PlanningWorkId,
                Risk = RiskLevel.Low,
                Importance = ImportanceLevel.Medium,
                Difficulty = 2
            };
        }

        public StakeholderRequestDefinition StakeholderDefinition(string requestId)
        {
            foreach (StakeholderRequestDefinition definition in stakeholderRequestDefinitions)
                if (definition.Id == requestId) return definition;
            return null;
        }

        public StakeholderRequestState StakeholderState(string requestId)
        {
            foreach (StakeholderRequestState state in StakeholderRequests)
                if (state.Id == requestId) return state;
            return null;
        }

        public bool UsesCatalogPlanning(string requestId)
        {
            StakeholderRequestDefinition definition = StakeholderDefinition(requestId);
            if (definition?.Tasks == null) return false;
            foreach (StakeholderTaskDefinition task in definition.Tasks)
                if (task?.Options != null) return true;
            return false;
        }

        public bool OpenStakeholderRequest(string mailId)
        {
            MailEvent mail = Mail.FirstOrDefault(item => item.Id == mailId &&
                item.ArrivalDay <= Day && !string.IsNullOrEmpty(item.StakeholderRequestId));
            if (mail == null) return false;
            StakeholderRequestDefinition definition = StakeholderDefinition(mail.StakeholderRequestId);
            if (definition == null) return false;
            mail.Read = true;
            if (StakeholderState(definition.Id) != null) return true;

            string workId = "stakeholder-" + definition.Id;
            int priority = Groups.Count;
            Groups.Add(new WorkGroup
            {
                Id = workId,
                Name = definition.Stakeholder + " 요청",
                SoftDeadline = mail.ArrivalDay + definition.SoftDeadlineDays,
                HardDeadline = mail.ArrivalDay + definition.HardDeadlineDays,
                Required = false,
                PredecessorIds = new string[0],
                Priority = priority,
                StakeholderRequestId = definition.Id
            });
            bool catalogPlanning = UsesCatalogPlanning(definition.Id);
            for (int taskIndex = 0; taskIndex < definition.Tasks.Length; taskIndex++)
            {
                StakeholderTaskDefinition task = definition.Tasks[taskIndex];
                var runtimeTask = new WorkTask
                {
                    Id = workId + "-" + task.Id,
                    Name = catalogPlanning ? task.Name : $"작업 슬롯 {taskIndex + 1}",
                    Kind = TaskKind.SideMission,
                    RequiredRole = catalogPlanning ? task.RequiredRole : default,
                    RequiredCompetencies = catalogPlanning ? Copy(task.RequiredCompetencies) : new int[0],
                    MinimumCompetencies = catalogPlanning ? Copy(task.MinimumCompetencies) : new int[0],
                    RequiredWork = catalogPlanning && task.DefaultIncluded ? task.RequiredWork : 0f,
                    Deadline = mail.ArrivalDay + definition.HardDeadlineDays,
                    Required = !catalogPlanning || task.DefaultIncluded,
                    GroupId = workId,
                    Risk = RiskLevel.Medium,
                    Importance = ImportanceLevel.High,
                    Difficulty = 2,
                    AssignedCharacter = -1,
                    ScheduledWorker = -1,
                    StakeholderRequestId = definition.Id,
                    ContributionWeight = task.ContributionWeight,
                    ScopeIncluded = catalogPlanning && task.DefaultIncluded,
                    SelectedTaskBlockId = catalogPlanning && task.DefaultIncluded ? task.Id : string.Empty,
                    SelectedInterpretationId = catalogPlanning && task.DefaultIncluded ? "base" : string.Empty,
                    SelectedIntentTags = new string[0],
                    SelectedOptionIds = new string[0]
                };
                Tasks.Add(runtimeTask);
            }
            AddStakeholderState(new StakeholderRequestState
            {
                Id = definition.Id,
                MailId = mail.Id,
                WorkId = workId,
                Clarity = definition.InitialClarity
            });
            RefreshStates();
            Log($"스테이크홀더 요청 열기: {definition.Stakeholder}");
            return true;
        }

        private static int[] Copy(int[] source)
        {
            if (source == null) return new int[0];
            var copy = new int[source.Length];
            for (int i = 0; i < source.Length; i++) copy[i] = source[i];
            return copy;
        }

        private static CrewMember CloneCrewDefinition(CrewMember source)
        {
            return new CrewMember
            {
                Id = source.Id,
                Name = source.Name,
                PortraitLabel = source.PortraitLabel,
                PortraitAddress = source.PortraitAddress,
                PortraitVersion = source.PortraitVersion,
                PortraitSeed = source.PortraitSeed,
                Personality = source.Personality,
                Memo = source.Memo,
                Perks = source.Perks == null ? new string[0] : (string[])source.Perks.Clone(),
                Specialty = source.Specialty,
                Skill = source.Skill,
                Competencies = Copy(source.Competencies),
                Fatigue = source.Fatigue,
                HealthLoss = source.HealthLoss,
                Dissatisfaction = source.Dissatisfaction,
                Experience = source.Experience,
                InjuryDays = source.InjuryDays,
                RegenerationCount = source.RegenerationCount,
                Trust = source.Trust,
                Pride = source.Pride,
                Authority = source.Authority,
                Mental = source.Mental,
                DailyOutput = source.DailyOutput,
                RestScheduled = source.RestScheduled,
                Departed = source.Departed,
                PersonalLeaveDays = source.PersonalLeaveDays,
                ActiveAbsenceKind = source.ActiveAbsenceKind,
                PlannedLeaveStartDay = source.PlannedLeaveStartDay,
                PlannedLeaveDays = source.PlannedLeaveDays,
                AnnualLeaveYear = source.AnnualLeaveYear,
                AnnualLeaveUsed = source.AnnualLeaveUsed,
                SalaryAdjustment = source.SalaryAdjustment,
                LastPersonnelEventDay = source.LastPersonnelEventDay,
                RecruitmentCompletionDay = source.RecruitmentCompletionDay,
                RecruitmentQuality = source.RecruitmentQuality,
                RecruitmentCount = source.RecruitmentCount,
                EmploymentStartDay = source.EmploymentStartDay > 0 ? source.EmploymentStartDay : 1,
                EmploymentEndDay = source.EmploymentEndDay
            };
        }

        private void NormalizeCrewIds()
        {
            for (int index = 0; index < Crew.Count; index++)
            {
                CrewMember member = Crew[index];
                if (!string.IsNullOrEmpty(member.Id)) continue;
                member.Id = index < baseCrew.Length && !string.IsNullOrEmpty(baseCrew[index].Id)
                    ? baseCrew[index].Id
                    : "crew-runtime-" + (index + 1);
            }
        }

        private void EnsureCrewRelationships()
        {
            NormalizeCrewIds();
            for (int first = 0; first < Crew.Count; first++)
                for (int second = first + 1; second < Crew.Count; second++)
                    RelationshipBetween(Crew[first].Id, Crew[second].Id, true);
        }

        private CrewRelationship RelationshipBetween(string firstId, string secondId, bool create)
        {
            if (string.IsNullOrEmpty(firstId) || string.IsNullOrEmpty(secondId) || firstId == secondId)
                return null;
            string crewA = string.CompareOrdinal(firstId, secondId) < 0 ? firstId : secondId;
            string crewB = crewA == firstId ? secondId : firstId;
            foreach (CrewRelationship relationship in CrewRelationships)
                if (relationship != null && relationship.CrewAId == crewA && relationship.CrewBId == crewB)
                    return relationship;
            if (!create) return null;
            var created = new CrewRelationship
            {
                CrewAId = crewA,
                CrewBId = crewB,
                AffinityAToB = ClampGauge(balance.RelationshipInitialAffinity),
                AffinityBToA = ClampGauge(balance.RelationshipInitialAffinity),
                Teamwork = ClampGauge(balance.RelationshipInitialTeamwork)
            };
            var expanded = new CrewRelationship[CrewRelationships.Length + 1];
            for (int index = 0; index < CrewRelationships.Length; index++)
                expanded[index] = CrewRelationships[index];
            expanded[expanded.Length - 1] = created;
            CrewRelationships = expanded;
            return created;
        }

        public CrewRelationship Relationship(int firstCrewIndex, int secondCrewIndex)
        {
            if (firstCrewIndex < 0 || firstCrewIndex >= Crew.Count ||
                secondCrewIndex < 0 || secondCrewIndex >= Crew.Count ||
                firstCrewIndex == secondCrewIndex) return null;
            return RelationshipBetween(Crew[firstCrewIndex].Id, Crew[secondCrewIndex].Id, true);
        }

        public int Affinity(int sourceCrewIndex, int targetCrewIndex)
        {
            CrewRelationship relationship = Relationship(sourceCrewIndex, targetCrewIndex);
            if (relationship == null) return balance.RelationshipInitialAffinity;
            return relationship.CrewAId == Crew[sourceCrewIndex].Id
                ? relationship.AffinityAToB : relationship.AffinityBToA;
        }

        public int Teamwork(int firstCrewIndex, int secondCrewIndex)
        {
            CrewRelationship relationship = Relationship(firstCrewIndex, secondCrewIndex);
            return relationship == null ? balance.RelationshipInitialTeamwork : relationship.Teamwork;
        }

        public string RelationshipSummary(int sourceCrewIndex, int targetCrewIndex)
        {
            int affinity = Affinity(sourceCrewIndex, targetCrewIndex);
            int teamwork = Teamwork(sourceCrewIndex, targetCrewIndex);
            string affinityText = affinity >= 80 ? "매우 좋아함" : affinity >= 60 ? "호의적" :
                affinity >= 40 ? "중립" : affinity >= 20 ? "불편함" : "강한 반감";
            string teamworkText = teamwork >= 80 ? "완벽한 호흡" : teamwork >= 60 ? "잘 맞음" :
                teamwork >= 40 ? "익숙해지는 중" : teamwork >= 20 ? "아직 서툼" : "자주 엇갈림";
            return affinityText + " · " + teamworkText;
        }

        private static int ClampGauge(int value) => Math.Max(0, Math.Min(100, value));

        private void AddStakeholderState(StakeholderRequestState state)
        {
            var next = new StakeholderRequestState[StakeholderRequests.Length + 1];
            for (int i = 0; i < StakeholderRequests.Length; i++) next[i] = StakeholderRequests[i];
            next[next.Length - 1] = state;
            StakeholderRequests = next;
        }

        public StakeholderTaskDefinition StakeholderTargetTaskDefinition(WorkTask task)
        {
            if (task == null || string.IsNullOrEmpty(task.StakeholderRequestId)) return null;
            StakeholderRequestDefinition request = StakeholderDefinition(task.StakeholderRequestId);
            if (request?.Tasks == null) return null;
            string prefix = "stakeholder-" + request.Id + "-";
            string taskId = task.Id.StartsWith(prefix) ? task.Id.Substring(prefix.Length) : task.Id;
            foreach (StakeholderTaskDefinition definition in request.Tasks)
                if (definition.Id == taskId) return definition;
            return null;
        }

        public StakeholderTaskDefinition StakeholderTaskDefinition(WorkTask task)
        {
            if (task == null || string.IsNullOrEmpty(task.SelectedTaskBlockId)) return null;
            StakeholderRequestDefinition request = StakeholderDefinition(task.StakeholderRequestId);
            if (request?.Tasks == null) return null;
            foreach (StakeholderTaskDefinition definition in request.Tasks)
                if (definition.Id == task.SelectedTaskBlockId) return definition;
            return null;
        }

        public StakeholderInterpretationDefinition StakeholderTaskBlock(WorkTask task)
        {
            StakeholderTaskDefinition definition = StakeholderTaskDefinition(task);
            if (definition?.Interpretations == null || string.IsNullOrEmpty(task.SelectedInterpretationId))
                return null;
            foreach (StakeholderInterpretationDefinition interpretation in definition.Interpretations)
                if (interpretation.Id == task.SelectedInterpretationId) return interpretation;
            return null;
        }

        public bool StartStakeholderPlanning(string requestId)
        {
            StakeholderRequestState state = StakeholderState(requestId);
            if (state == null || state.FitScore >= 0 || state.PlanFailed) return false;
            state.PlanningStarted = true;
            Log($"요청 계획 시작: {StakeholderDefinition(requestId)?.Stakeholder}");
            return true;
        }

        public bool SetStakeholderTaskIncluded(string taskId, bool included)
        {
            WorkTask task = Tasks.FirstOrDefault(candidate => candidate.Id == taskId);
            StakeholderRequestState state = task == null ? null : StakeholderState(task.StakeholderRequestId);
            StakeholderTaskDefinition definition = StakeholderTargetTaskDefinition(task);
            if (task == null || state == null || definition == null ||
                !UsesCatalogPlanning(task.StakeholderRequestId) || !state.PlanningStarted ||
                state.PlanConfirmed || state.PlanFailed || state.PendingPlanReviewDay > 0) return false;
            if (task.ScopeIncluded == included) return true;
            if (task.AssignedCharacter >= 0) Detach(task, false);
            task.ScopeIncluded = included;
            task.Required = included;
            task.PlannedCharacter = -1;
            task.AssignedCharacter = -1;
            task.SelectedOptionIds = new string[0];
            task.SelectedTaskBlockId = included ? definition.Id : string.Empty;
            task.SelectedInterpretationId = included ? "base" : string.Empty;
            task.RequiredWork = included ? definition.RequiredWork : 0f;
            task.State = TaskState.Available;
            RefreshStates();
            return true;
        }

        public bool SetStakeholderOption(string taskId, string optionId, bool selected)
        {
            WorkTask task = Tasks.FirstOrDefault(candidate => candidate.Id == taskId);
            StakeholderRequestState state = task == null ? null : StakeholderState(task.StakeholderRequestId);
            StakeholderTaskDefinition definition = StakeholderTargetTaskDefinition(task);
            if (task == null || state == null || definition?.Options == null || !task.ScopeIncluded ||
                !state.PlanningStarted || state.PlanConfirmed || state.PlanFailed ||
                state.PendingPlanReviewDay > 0) return false;
            StakeholderOptionDefinition option = definition.Options.FirstOrDefault(item => item.Id == optionId);
            if (option == null) return false;
            var ids = new List<string>(task.SelectedOptionIds ?? new string[0]);
            bool contains = ids.Contains(optionId);
            if (selected && !contains) ids.Add(optionId);
            if (!selected && contains) ids.Remove(optionId);
            task.SelectedOptionIds = ids.ToArray();
            task.RequiredWork = definition.RequiredWork;
            foreach (StakeholderOptionDefinition candidate in definition.Options)
                if (ids.Contains(candidate.Id)) task.RequiredWork += candidate.AdditionalWork;
            RefreshStates();
            return true;
        }

        public bool IsStakeholderOptionSelected(WorkTask task, string optionId) =>
            task?.SelectedOptionIds != null && task.SelectedOptionIds.Contains(optionId);

        public float StakeholderPlanTotalWork(string requestId)
        {
            float total = 0f;
            foreach (WorkTask task in Tasks)
                if (task.StakeholderRequestId == requestId &&
                    (!UsesCatalogPlanning(requestId) || task.ScopeIncluded)) total += task.RequiredWork;
            return total;
        }

        public bool ChooseStakeholderInterpretation(string taskId, string interpretationId)
        {
            WorkTask task = Tasks.FirstOrDefault(candidate => candidate.Id == taskId);
            StakeholderTaskDefinition target = StakeholderTargetTaskDefinition(task);
            return target != null && SelectStakeholderTaskBlock(taskId, target.Id, interpretationId);
        }

        public bool SelectStakeholderTaskBlock(
            string taskId, string taskBlockId, string interpretationId)
        {
            WorkTask task = Tasks.FirstOrDefault(candidate => candidate.Id == taskId);
            StakeholderRequestState state = task == null
                ? null : StakeholderState(task.StakeholderRequestId);
            StakeholderRequestDefinition request = task == null
                ? null : StakeholderDefinition(task.StakeholderRequestId);
            if (task == null || state == null || request?.Tasks == null ||
                !state.PlanningStarted || state.PlanConfirmed || state.PlanFailed ||
                state.PendingPlanReviewDay > 0) return false;
            if (string.IsNullOrEmpty(taskBlockId) || string.IsNullOrEmpty(interpretationId))
                return ClearStakeholderTaskBlock(task);
            foreach (WorkTask other in Tasks)
                if (other != task && other.StakeholderRequestId == task.StakeholderRequestId &&
                    other.SelectedTaskBlockId == taskBlockId &&
                    other.SelectedInterpretationId == interpretationId)
                    return false;
            foreach (StakeholderTaskDefinition definition in request.Tasks)
            {
                if (definition.Id != taskBlockId || definition.Interpretations == null) continue;
                foreach (StakeholderInterpretationDefinition interpretation in definition.Interpretations)
                {
                    if (interpretation.Id != interpretationId) continue;
                    ApplyStakeholderTaskBlock(task, definition, interpretation);
                    RefreshStates();
                    return true;
                }
            }
            return false;
        }

        public bool IsStakeholderTaskBlockInUse(
            string requestId, string taskBlockId, string interpretationId, string exceptTaskId)
        {
            foreach (WorkTask task in Tasks)
                if (task.Id != exceptTaskId && task.StakeholderRequestId == requestId &&
                    task.SelectedTaskBlockId == taskBlockId &&
                    task.SelectedInterpretationId == interpretationId)
                    return true;
            return false;
        }

        private bool ClearStakeholderTaskBlock(WorkTask task)
        {
            if (task.AssignedCharacter >= 0) Detach(task, false);
            task.PlannedCharacter = -1;
            task.Name = StakeholderSlotName(task);
            task.RequiredRole = default;
            task.RequiredCompetencies = new int[0];
            task.MinimumCompetencies = new int[0];
            task.RequiredWork = 0f;
            task.SelectedTaskBlockId = string.Empty;
            task.SelectedInterpretationId = string.Empty;
            task.SelectedIntentTags = new string[0];
            RefreshStates();
            return true;
        }

        private static void ApplyStakeholderTaskBlock(
            WorkTask task, StakeholderTaskDefinition definition,
            StakeholderInterpretationDefinition interpretation)
        {
            task.Name = interpretation.Name;
            task.RequiredRole = definition.RequiredRole;
            task.RequiredCompetencies = Copy(definition.RequiredCompetencies);
            task.MinimumCompetencies = Copy(definition.MinimumCompetencies);
            task.RequiredWork = definition.RequiredWork;
            task.SelectedTaskBlockId = definition.Id;
            task.SelectedInterpretationId = interpretation.Id;
            task.SelectedIntentTags = interpretation.IntentTags == null
                ? new string[0] : (string[])interpretation.IntentTags.Clone();
        }

        private string StakeholderSlotName(WorkTask task)
        {
            StakeholderRequestDefinition request = StakeholderDefinition(task.StakeholderRequestId);
            if (request?.Tasks == null) return "빈 작업 슬롯";
            for (int index = 0; index < request.Tasks.Length; index++)
                if (task.Id == "stakeholder-" + request.Id + "-" + request.Tasks[index].Id)
                    return $"작업 슬롯 {index + 1}";
            return "빈 작업 슬롯";
        }

        public string StakeholderAssignmentBlockReason(string taskId, int crewIndex)
        {
            WorkTask task = Tasks.FirstOrDefault(candidate => candidate.Id == taskId);
            if (task == null || string.IsNullOrEmpty(task.StakeholderRequestId)) return "요청 작업이 아님";
            StakeholderRequestState state = StakeholderState(task.StakeholderRequestId);
            if (state == null || !state.PlanningStarted) return "계획 시작 전";
            if (state.PlanFailed) return "요청 실패";
            if (string.IsNullOrEmpty(task.SelectedTaskBlockId)) return "작업 블록을 먼저 선택";
            if (crewIndex < 0 || crewIndex >= Crew.Count) return "담당자 없음";
            CrewMember member = Crew[crewIndex];
            if (!member.Available) return member.Departed ? "퇴사" :
                member.PersonalLeaveDays > 0 ? "휴가·병가 중" :
                member.InjuryDays > 0 ? "건강 회복 중" : "휴식 예정";
            return string.Empty;
        }

        public bool AssignStakeholderTask(string taskId, int crewIndex)
        {
            WorkTask task = Tasks.FirstOrDefault(candidate => candidate.Id == taskId);
            if (task == null || string.IsNullOrEmpty(task.StakeholderRequestId)) return false;
            StakeholderRequestState state = StakeholderState(task.StakeholderRequestId);
            if (state == null || !state.PlanningStarted || state.FitScore >= 0 || state.PlanFailed ||
                state.PendingPlanReviewDay > 0)
                return false;
            if (!state.PlanConfirmed)
            {
                if (crewIndex < 0)
                {
                    task.PlannedCharacter = -1;
                    return true;
                }
                if (!string.IsNullOrEmpty(StakeholderAssignmentBlockReason(taskId, crewIndex)))
                    return false;
                task.PlannedCharacter = crewIndex;
                return true;
            }
            if (crewIndex < 0) return AssignPrimary(task, -1);
            if (!string.IsNullOrEmpty(StakeholderAssignmentBlockReason(taskId, crewIndex))) return false;
            if (task.AssignedCharacter == crewIndex) return true;
            bool hasPrimary = Tasks.Any(candidate => candidate != task &&
                candidate.AssignedCharacter == crewIndex && !candidate.IsParallelAssignment &&
                IsOngoingAssignment(candidate));
            if (hasPrimary) return AssignParallel(taskId, crewIndex);
            return AssignPrimary(task, crewIndex);
        }

        public bool ConfirmStakeholderPlan(string requestId)
        {
            return SubmitStakeholderPlan(requestId);
        }

        public bool SubmitStakeholderPlan(string requestId)
        {
            StakeholderRequestState state = StakeholderState(requestId);
            StakeholderRequestDefinition definition = StakeholderDefinition(requestId);
            WorkGroup group = state == null
                ? null : Groups.FirstOrDefault(candidate => candidate.Id == state.WorkId);
            if (state == null || definition == null || group == null ||
                !CanSubmitStakeholderPlan(requestId)) return false;

            state.PlanSubmissionCount++;
            int reviewDays = random.Next(definition.PlanReviewMinDays,
                definition.PlanReviewMaxDays + 1);
            state.PendingPlanReviewDay = Day + reviewDays;
            state.LastPlanProjectedCompletionDay = StakeholderPlanProjectedCompletionDay(
                requestId, state.PendingPlanReviewDay);
            state.LastPlanProjectedFit = StakeholderPlanProjectedFit(requestId);
            state.LastPlanReviewMessage =
                $"계획 검토 중 · {Date(state.PendingPlanReviewDay)} 답변 예정 ({reviewDays}일 소요)";
            Log($"요청 계획 제출: {definition.Stakeholder} · " +
                $"{Date(state.PendingPlanReviewDay)} 검토 예정");
            return true;
        }

        public bool CanConfirmStakeholderPlan(string requestId)
        {
            return CanSubmitStakeholderPlan(requestId);
        }

        public bool CanSubmitStakeholderPlan(string requestId)
        {
            StakeholderRequestState state = StakeholderState(requestId);
            if (state == null || !state.PlanningStarted || state.PlanConfirmed || state.PlanFailed ||
                state.PendingPlanReviewDay > 0 ||
                !string.IsNullOrEmpty(state.PendingClarificationId)) return false;
            WorkGroup group = Groups.FirstOrDefault(candidate => candidate.Id == state.WorkId);
            if (group == null || group.State == WorkState.Failed || Day > group.HardDeadline)
                return false;
            bool catalogPlanning = UsesCatalogPlanning(requestId);
            int taskCount = 0;
            foreach (WorkTask task in Tasks)
            {
                if (task.StakeholderRequestId != requestId) continue;
                if (catalogPlanning && !task.ScopeIncluded) continue;
                taskCount++;
                if (task.PlannedCharacter < 0 || string.IsNullOrEmpty(task.SelectedTaskBlockId) ||
                    string.IsNullOrEmpty(task.SelectedInterpretationId) ||
                    !string.IsNullOrEmpty(StakeholderAssignmentBlockReason(task.Id,
                        task.PlannedCharacter))) return false;
            }
            StakeholderRequestDefinition definition = StakeholderDefinition(requestId);
            return catalogPlanning
                ? definition != null && taskCount >= definition.MinimumSelectedTasks
                : taskCount == 3;
        }

        public int StakeholderPlanProjectedFit(string requestId)
        {
            if (UsesCatalogPlanning(requestId)) return CatalogPlanFit(requestId);
            int taskCount = 0;
            float weightedFit = 0f;
            foreach (WorkTask task in Tasks)
            {
                if (task.StakeholderRequestId != requestId) continue;
                StakeholderTaskDefinition target = StakeholderTargetTaskDefinition(task);
                if (target == null || string.IsNullOrEmpty(task.SelectedInterpretationId)) return 0;
                taskCount++;
                weightedFit += IntentFit(task.SelectedIntentTags, target.TargetIntentTags) *
                               task.ContributionWeight / 100f;
            }
            return taskCount == 3
                ? Math.Max(0, Math.Min(100, (int)(weightedFit + .5f)))
                : 0;
        }

        private int CatalogPlanFit(string requestId)
        {
            StakeholderRequestDefinition request = StakeholderDefinition(requestId);
            if (request?.Tasks == null || request.Tasks.Length == 0) return 0;
            int decisions = 0;
            int matches = 0;
            foreach (StakeholderTaskDefinition definition in request.Tasks)
            {
                WorkTask task = Tasks.FirstOrDefault(candidate =>
                    candidate.StakeholderRequestId == requestId &&
                    candidate.Id.EndsWith("-" + definition.Id));
                bool included = task?.ScopeIncluded == true;
                decisions++;
                if (included == definition.TargetIncluded) matches++;
                if (definition.Options == null) continue;
                foreach (StakeholderOptionDefinition option in definition.Options)
                {
                    decisions++;
                    bool selected = included && IsStakeholderOptionSelected(task, option.Id);
                    if (selected == option.TargetIncluded) matches++;
                }
            }
            return decisions == 0 ? 0 : (int)(matches * 100f / decisions + .5f);
        }

        public int StakeholderPlanProjectedCompletionDay(string requestId)
        {
            StakeholderRequestState state = StakeholderState(requestId);
            int startDay = state != null && state.PendingPlanReviewDay > Day
                ? state.PendingPlanReviewDay : Day;
            return StakeholderPlanProjectedCompletionDay(requestId, startDay);
        }

        private int StakeholderPlanProjectedCompletionDay(string requestId, int startDay)
        {
            bool catalogPlanning = UsesCatalogPlanning(requestId);
            int completionDay = 0;
            int taskCount = 0;
            foreach (WorkTask task in Tasks)
            {
                if (task.StakeholderRequestId != requestId) continue;
                if (catalogPlanning && !task.ScopeIncluded) continue;
                int worker = task.PlannedCharacter >= 0
                    ? task.PlannedCharacter : task.AssignedCharacter;
                if (worker < 0 || worker >= Crew.Count) return 0;
                float output = ExpectedDailyOutput(task, worker);
                int duration = CeilPositive(task.RemainingWork / output);
                completionDay = Math.Max(completionDay, startDay + Math.Max(0, duration - 1));
                taskCount++;
            }
            StakeholderRequestDefinition definition = StakeholderDefinition(requestId);
            return catalogPlanning
                ? definition != null && taskCount >= definition.MinimumSelectedTasks ? completionDay : 0
                : taskCount == 3 ? completionDay : 0;
        }

        private void ActivateStakeholderPlan(string requestId)
        {
            foreach (WorkTask task in Tasks.Where(candidate =>
                         candidate.StakeholderRequestId == requestId))
            {
                if (UsesCatalogPlanning(requestId) && !task.ScopeIncluded)
                {
                    task.Required = false;
                    task.State = TaskState.Complete;
                    continue;
                }
                int worker = task.PlannedCharacter;
                task.PlannedCharacter = -1;
                bool hasPrimary = Tasks.Any(candidate => candidate != task &&
                    candidate.AssignedCharacter == worker && !candidate.IsParallelAssignment &&
                    IsOngoingAssignment(candidate));
                task.AssignedCharacter = worker;
                task.IsParallelAssignment = hasPrimary;
                task.State = TaskState.Available;
                AddAssignmentRecord(task, worker,
                    hasPrimary ? "승인 후 병행 작업 등록" : "승인 후 작업 큐 등록");
            }
        }

        private void FailStakeholderPlan(StakeholderRequestState state, WorkGroup group)
        {
            state.PlanFailed = true;
            state.PendingPlanReviewDay = 0;
            state.LastPlanReviewMessage += " 세 번째 반려로 요청이 실패했습니다.";
            group.State = WorkState.Failed;
            foreach (WorkTask task in Tasks.Where(candidate =>
                         candidate.StakeholderRequestId == state.Id))
            {
                task.PlannedCharacter = -1;
                task.AssignedCharacter = -1;
                task.IsParallelAssignment = false;
                task.State = TaskState.Failed;
            }
            MailEvent source = Mail.FirstOrDefault(item => item.Id == state.MailId);
            if (source != null) source.Resolved = true;
        }

        private void AddStakeholderPlanReviewMail(
            StakeholderRequestState state, StakeholderRequestDefinition definition, bool accepted)
        {
            Mail.Add(new MailEvent
            {
                Id = $"stakeholder-plan-review-{state.Id}-{state.PlanSubmissionCount}",
                ArrivalDay = Day,
                From = definition.Stakeholder,
                Subject = state.PlanFailed
                    ? "계획 검토 종료: 요청 실패"
                    : accepted ? "계획 승인: 작업 진행 요청" : "계획 반려: 수정 요청",
                Body = state.LastPlanReviewMessage,
                Instruction = state.PlanFailed
                    ? "반려 한도를 초과해 요청이 종료되었습니다."
                    : accepted ? "이견이 없어 작업 큐에 등록되었습니다."
                        : $"계획을 수정해 다시 보내세요. 남은 제출 기회 " +
                          $"{Math.Max(0, definition.MaxPlanRejections - state.PlanRejectionCount)}회",
                Resolved = true,
                Read = false,
                StakeholderRequestId = state.Id
            });
        }

        public bool RequestStakeholderClarification(string requestId, string clarificationId)
        {
            StakeholderRequestState state = StakeholderState(requestId);
            StakeholderRequestDefinition definition = StakeholderDefinition(requestId);
            if (state == null || state.PlanConfirmed || state.PlanFailed ||
                state.PendingPlanReviewDay > 0 ||
                definition?.Clarifications == null ||
                state.FitScore >= 0 ||
                !string.IsNullOrEmpty(state.PendingClarificationId)) return false;
            WorkGroup group = Groups.FirstOrDefault(candidate => candidate.Id == state.WorkId);
            if (group == null || group.State == WorkState.Failed) return false;
            foreach (StakeholderClarificationDefinition clarification in definition.Clarifications)
            {
                if (clarification.Id != clarificationId) continue;
                state.PendingClarificationId = clarification.Id;
                state.PendingClarificationDay = Day + clarification.LeadDays;
                Log($"{definition.Stakeholder} {clarification.Name} 예약: {Date(state.PendingClarificationDay)}");
                return true;
            }
            return false;
        }

        private void ResolveDueStakeholderClarifications(DayReport report)
        {
            foreach (StakeholderRequestState state in StakeholderRequests)
            {
                if (string.IsNullOrEmpty(state.PendingClarificationId) ||
                    state.PendingClarificationDay > Day) continue;
                StakeholderRequestDefinition definition = StakeholderDefinition(state.Id);
                StakeholderClarificationDefinition selected = null;
                if (definition?.Clarifications != null)
                    foreach (StakeholderClarificationDefinition clarification in definition.Clarifications)
                        if (clarification.Id == state.PendingClarificationId) selected = clarification;
                if (selected == null) continue;
                state.Clarity = Math.Min(100, state.Clarity + selected.ClarityGain);
                state.PendingClarificationId = string.Empty;
                state.PendingClarificationDay = 0;
                report.Lines.Add($"요청 명확화: {definition.Stakeholder} {selected.Name} · 명확도 {state.Clarity}");
                TryScoreStakeholderRequest(state.Id, report);
            }
        }

        private void ResolveDueStakeholderPlanReviews(DayReport report)
        {
            foreach (StakeholderRequestState state in StakeholderRequests)
            {
                if (state == null || state.PendingPlanReviewDay <= 0 ||
                    state.PendingPlanReviewDay > Day) continue;
                StakeholderRequestDefinition definition = StakeholderDefinition(state.Id);
                WorkGroup group = Groups.FirstOrDefault(candidate => candidate.Id == state.WorkId);
                state.PendingPlanReviewDay = 0;
                if (definition == null || group == null || state.PlanConfirmed || state.PlanFailed)
                    continue;

                bool scheduleAccepted = state.LastPlanProjectedCompletionDay > 0 &&
                                        state.LastPlanProjectedCompletionDay <= group.SoftDeadline;
                bool intentAccepted = state.LastPlanProjectedFit >= definition.PlanAcceptanceScore;
                if (scheduleAccepted && intentAccepted)
                {
                    state.PlanConfirmed = true;
                    state.LastPlanReviewMessage = "일정과 요청 내용에 이견 없음 · 실행 승인";
                    ActivateStakeholderPlan(state.Id);
                    AddStakeholderPlanReviewMail(state, definition, true);
                    report.Lines.Add($"요청 계획 승인: {definition.Stakeholder} · 작업 큐 등록");
                    continue;
                }

                state.PlanRejectionCount++;
                state.LastPlanReviewMessage = !scheduleAccepted && !intentAccepted
                    ? $"예상 완료 {Date(state.LastPlanProjectedCompletionDay)}가 소프트 마감 {Date(group.SoftDeadline)}을 넘고 요청 내용에도 이견이 있습니다."
                    : !scheduleAccepted
                        ? $"예상 완료 {Date(state.LastPlanProjectedCompletionDay)}가 소프트 마감 {Date(group.SoftDeadline)}을 넘습니다."
                        : "요청에서 중시한 내용과 계획 사이에 이견이 있습니다.";
                if (state.PlanRejectionCount >= definition.MaxPlanRejections)
                    FailStakeholderPlan(state, group);
                AddStakeholderPlanReviewMail(state, definition, false);
                report.Lines.Add($"요청 계획 반려 {state.PlanRejectionCount}/" +
                                 $"{definition.MaxPlanRejections}: {definition.Stakeholder}");
            }
        }

        public bool Assign(string taskId, int crewIndex)
        {
            WorkTask task = Tasks.FirstOrDefault(candidate => candidate.Id == taskId);
            if (task != null && !string.IsNullOrEmpty(task.StakeholderRequestId))
                return AssignStakeholderTask(taskId, crewIndex);
            bool assigned = AssignPrimary(task, crewIndex);
            if (assigned && crewIndex >= 0) LearnAssignmentRule(task, crewIndex);
            return assigned;
        }

        private bool AssignPrimary(WorkTask task, int crewIndex)
        {
            if (task == null || task.State != TaskState.Available && task.State != TaskState.Active) return false;
            if (crewIndex < -1 || crewIndex >= Crew.Count) return false;
            if (OnEmergencyDuty(crewIndex) && task.AssignedCharacter != crewIndex) return false;
            if (ParentWork(task)?.InBreach == true && task.AssignedCharacter >= 0 && task.AssignedCharacter != crewIndex) return false;

            if (crewIndex < 0)
            {
                if (task.AssignedCharacter >= 0) Detach(task, true);
                RefreshStates();
                return true;
            }

            if (!Crew[crewIndex].Available) return false;
            if (IsPlanningPipelineTask(task) && !IsPlanningCapable(crewIndex)) return false;
            if (task.AssignedCharacter == crewIndex && !task.IsParallelAssignment) return true;

            WorkTask current = Tasks.FirstOrDefault(candidate =>
                IsOngoingAssignment(candidate) &&
                candidate.AssignedCharacter == crewIndex && !candidate.IsParallelAssignment);
            if (current != null && current != task) Detach(current, true);
            if (task.AssignedCharacter >= 0) Detach(task, true);

            Crew[crewIndex].RestScheduled = false;
            task.AssignedCharacter = crewIndex;
            task.IsParallelAssignment = false;
            task.State = task.StartedDay > 0 ? TaskState.Active : TaskState.Available;
            AddAssignmentRecord(task, crewIndex, "주 작업 배정");
            RefreshStates();
            return true;
        }

        public bool AssignParallel(string taskId, int crewIndex)
        {
            WorkTask task = Tasks.FirstOrDefault(candidate => candidate.Id == taskId);
            if (task == null || task.State != TaskState.Available && task.State != TaskState.Active) return false;
            if (IsPlanningPipelineTask(task) || ParentWork(task)?.InBreach == true || OnEmergencyDuty(crewIndex)) return false;
            if (crewIndex < 0 || crewIndex >= Crew.Count || !Crew[crewIndex].Available) return false;
            if (!Tasks.Any(candidate => IsOngoingAssignment(candidate) &&
                                       candidate.AssignedCharacter == crewIndex && !candidate.IsParallelAssignment))
                return false;
            if (task.AssignedCharacter == crewIndex && !task.IsParallelAssignment) return false;
            if (task.AssignedCharacter == crewIndex && task.IsParallelAssignment) return true;
            if (task.AssignedCharacter >= 0) Detach(task, true);

            task.AssignedCharacter = crewIndex;
            task.IsParallelAssignment = true;
            task.State = task.StartedDay > 0 ? TaskState.Active : TaskState.Available;
            AddAssignmentRecord(task, crewIndex, "병행 작업 배정");
            RefreshStates();
            return true;
        }

        public bool Schedule(string taskId, int crewIndex, int day)
        {
            WorkTask task = Tasks.FirstOrDefault(candidate => candidate.Id == taskId);
            if (task == null || task.State == TaskState.Complete || task.State == TaskState.Failed)
                return false;
            if (!string.IsNullOrEmpty(task.StakeholderRequestId)) return false;
            if (ParentWork(task)?.InBreach == true) return false;
            if (crewIndex < 0 || crewIndex >= Crew.Count || day < Math.Max(Day, task.StageOpenDay)) return false;
            if (IsCompany && (Crew[crewIndex].ManagementOnly || Crew[crewIndex].Departed)) return false;
            if (Tasks.Any(candidate => candidate != task &&
                                      candidate.ScheduledDay == day &&
                                      candidate.ScheduledWorker == crewIndex))
                return false;

            if (task.AssignedCharacter >= 0 &&
                (task.AssignedCharacter != crewIndex || day > Day))
                Detach(task, true);
            task.ScheduledDay = day;
            task.ScheduledWorker = crewIndex;
            AddRecord(task, Crew[crewIndex].Name, RecordKind.Note, $"{Date(day)} 작업 시작 예약");
            Log($"{task.Name} 시작 예약: {Crew[crewIndex].Name}, {Date(day)}");
            RefreshStates();
            return true;
        }

        public bool CancelSchedule(string taskId)
        {
            WorkTask task = Tasks.FirstOrDefault(candidate => candidate.Id == taskId);
            if (task == null || task.ScheduledDay <= 0) return false;
            task.ScheduledDay = 0;
            task.ScheduledWorker = -1;
            AddRecord(task, "SYSTEM", RecordKind.Note, "작업 예약 취소");
            return true;
        }

        public bool Rest(int crewIndex)
        {
            if (crewIndex < 0 || crewIndex >= Crew.Count ||
                !Crew[crewIndex].Available) return false;
            if (OnEmergencyDuty(crewIndex)) return false;
            Crew[crewIndex].RestScheduled = true;
            Crew[crewIndex].History.Add($"{Date(Day)}: 휴식 예약");
            Log($"{Crew[crewIndex].Name} 휴식 예약");
            RefreshStates();
            return true;
        }

        public bool Regenerate(int crewIndex)
        {
            return Regenerate(crewIndex, false, false);
        }

        public int RegenerationCost(bool inheritAbilities, bool inheritPerks)
        {
            return balance.RegenerationResourceCost +
                   (inheritAbilities ? balance.RegenerationAbilityInheritanceCost : 0) +
                   (inheritPerks ? balance.RegenerationPerkInheritanceCost : 0);
        }

        public bool Regenerate(int crewIndex, bool inheritAbilities, bool inheritPerks)
        {
            int cost = RegenerationCost(inheritAbilities, inheritPerks);
            if (crewIndex < 0 || crewIndex >= Crew.Count ||
                Resources < cost) return false;
            CrewMember member = Crew[crewIndex];
            if (member.Departed) return false;
            string previousPersonality = member.Personality;
            ChangeFunds(-cost, "인사 비용");
            if (!inheritAbilities && crewIndex < crewSpecialties.Length)
            {
                member.Specialty = crewSpecialties[crewIndex];
                member.Skill = crewSkills[crewIndex];
                member.Competencies = (int[])crewCompetencies[crewIndex].Clone();
                member.DailyOutput = crewDailyOutputs[crewIndex];
            }
            if (!inheritPerks && crewIndex < crewPerks.Length)
                member.Perks = (string[])crewPerks[crewIndex].Clone();
            member.Fatigue = 0;
            member.Dissatisfaction = 0;
            member.InjuryDays = 0;
            member.RestScheduled = false;
            member.Experience = 0;
            member.Personality = RollRegeneratedPersonality(previousPersonality);
            DiscoverCrewTraits(crewIndex);
            member.RegenerationCount++;
            string inheritance = inheritAbilities && inheritPerks
                ? "능력·퍽 인계"
                : inheritAbilities ? "능력 인계" : inheritPerks ? "퍽 인계" : "인계 없음";
            member.History.Add($"{Date(Day)}: 재생 시술 · {inheritance} · 성격 {member.Personality}");
            Log($"{member.Name} 재생 시술, {inheritance} · 경력 0 · 기본급 {CurrentBaseSalary(member)} · 자원 -{cost}");
            RefreshStates();
            return true;
        }

        private string RollRegeneratedPersonality(string previousPersonality)
        {
            if (!string.IsNullOrEmpty(previousPersonality) &&
                random.Next(100) < balance.RegenerationPersonalityRetentionWeight)
                return previousPersonality;
            int alternatives = 0;
            for (int i = 0; i < crewPersonalities.Length; i++)
                if (!string.IsNullOrEmpty(crewPersonalities[i]) &&
                    crewPersonalities[i] != previousPersonality)
                    alternatives++;
            if (alternatives == 0) return previousPersonality;
            int selected = random.Next(alternatives);
            for (int i = 0; i < crewPersonalities.Length; i++)
            {
                string candidate = crewPersonalities[i];
                if (string.IsNullOrEmpty(candidate) || candidate == previousPersonality) continue;
                if (selected == 0) return candidate;
                selected--;
            }
            return previousPersonality;
        }

        public bool ResolveMail(string mailId)
        {
            MailEvent mail = Mail.FirstOrDefault(item => item.Id == mailId && item.ArrivalDay <= Day);
            if (mail == null || mail.Resolved || mail.IsCritical || mail.IsProposal ||
                mail.IsPersonnelRequest ||
                mail.IsWeeklyFieldReport || IsWeeklyFieldIncidentMail(mail)) return false;
            mail.Read = true;

            if (mail.IsMedicalReport)
            {
                if (mail.MedicalResults != null)
                    foreach (MedicalResult result in mail.MedicalResults)
                    {
                        if (result == null || result.CrewIndex < 0 || result.CrewIndex >= Crew.Count) continue;
                        CrewMember member = Crew[result.CrewIndex];
                        member.MedicalFileUpdatedDay = Day;
                        member.MedicalFileHealth = result.Health;
                        member.MedicalFileFatigue = result.Fatigue;
                        member.MedicalFileMental = result.Mental;
                        member.MedicalFileTrust = result.Trust;
                        member.History.Add($"{Date(Day)}: 검진 파일 갱신");
                    }
                mail.Resolved = true;
                Log($"검진 파일 다운로드: {mail.Subject}");
                return true;
            }

            ApplyStandardMailEffect(mail);
            mail.Resolved = true;
            Log($"메일 처리: {mail.Subject}");
            return true;
        }

        public bool OpenPersonnelInterview(string mailId)
        {
            MailEvent mail = Mail.FirstOrDefault(item => item.Id == mailId &&
                item.IsPersonnelRequest && item.ArrivalDay <= Day && !item.Resolved);
            if (mail == null || mail.PersonnelCrewIndex < 0 ||
                mail.PersonnelCrewIndex >= Crew.Count) return false;
            if (mail.PersonnelInterviewOpened) return true;
            mail.Read = true;
            mail.PersonnelInterviewOpened = true;
            Crew[mail.PersonnelCrewIndex].History.Add(
                $"{Date(Day)}: {PersonnelRequestName(mail.PersonnelKind)} 면담");
            Log($"인사 면담 시작: {Crew[mail.PersonnelCrewIndex].Name} · " +
                PersonnelRequestName(mail.PersonnelKind));
            return true;
        }

        public bool CanApprovePersonnelRequest(MailEvent mail)
        {
            if (mail == null || !mail.IsPersonnelRequest || mail.Resolved ||
                mail.PersonnelCrewIndex < 0 || mail.PersonnelCrewIndex >= Crew.Count) return false;
            if (mail.PersonnelKind == PersonnelRequestKind.JobChange)
                return Resources >= balance.PersonnelRetentionCost;
            if (mail.PersonnelKind == PersonnelRequestKind.Illness)
                return Resources >= balance.UnscheduledCheckupResourceCost;
            return true;
        }

        public bool ResolvePersonnelRequest(string mailId, bool approve)
        {
            MailEvent mail = Mail.FirstOrDefault(item => item.Id == mailId &&
                item.IsPersonnelRequest && item.ArrivalDay <= Day && !item.Resolved);
            if (mail == null || !mail.PersonnelInterviewOpened ||
                mail.PersonnelCrewIndex < 0 || mail.PersonnelCrewIndex >= Crew.Count) return false;
            if (approve && !CanApprovePersonnelRequest(mail)) return false;
            CrewMember member = Crew[mail.PersonnelCrewIndex];
            if (member.Departed || member.Representative) return false;

            if (approve) ApplyApprovedPersonnelRequest(member, mail.PersonnelKind);
            else ApplyRejectedPersonnelRequest(mail.PersonnelCrewIndex, member, mail.PersonnelKind);
            member.Trust = Math.Max(0, Math.Min(100, member.Trust));
            member.Dissatisfaction = Math.Max(0, Math.Min(100, member.Dissatisfaction));
            member.Mental = Math.Max(0, Math.Min(100, member.Mental));
            mail.PersonnelDecisionApproved = approve;
            mail.Resolved = true;
            mail.Read = true;
            mail.Instruction = approve ? "면담 결과: 요청 승인" : "면담 결과: 요청 거절";
            member.History.Add($"{Date(Day)}: {PersonnelRequestName(mail.PersonnelKind)} " +
                               (approve ? "승인" : "거절"));
            Log($"인사 면담 {(approve ? "승인" : "거절")}: {member.Name} · " +
                PersonnelRequestName(mail.PersonnelKind));
            return true;
        }

        private void ApplyApprovedPersonnelRequest(CrewMember member, PersonnelRequestKind kind)
        {
            switch (kind)
            {
                case PersonnelRequestKind.JobChange:
                    ChangeFunds(-balance.PersonnelRetentionCost, "인력 유지 비용");
                    member.SalaryAdjustment += balance.PersonnelSalaryIncrease;
                    member.Trust += 15;
                    member.Dissatisfaction -= 25;
                    break;
                case PersonnelRequestKind.Illness:
                    ChangeFunds(-balance.UnscheduledCheckupResourceCost, "검진 비용");
                    member.PersonalLeaveDays = Math.Max(member.PersonalLeaveDays,
                        balance.PersonnelSickLeaveDays);
                    member.ActiveAbsenceKind = PersonnelRequestKind.Illness;
                    member.Fatigue = Math.Max(0, member.Fatigue - 10);
                    member.Trust += 12;
                    member.Dissatisfaction -= 10;
                    break;
                case PersonnelRequestKind.Vacation:
                    member.PlannedLeaveStartDay = Day + balance.PersonnelVacationLeadDays;
                    member.Trust += 8;
                    member.Dissatisfaction -= 15;
                    break;
                case PersonnelRequestKind.FamilyEvent:
                    member.PersonalLeaveDays = Math.Max(member.PersonalLeaveDays, 3);
                    member.ActiveAbsenceKind = PersonnelRequestKind.FamilyEvent;
                    member.Trust += 8;
                    break;
                case PersonnelRequestKind.SalaryIncrease:
                    member.SalaryAdjustment += balance.PersonnelSalaryIncrease;
                    member.Trust += 10;
                    member.Dissatisfaction -= 15;
                    break;
            }
        }

        private void ApplyRejectedPersonnelRequest(
            int crewIndex, CrewMember member, PersonnelRequestKind kind)
        {
            switch (kind)
            {
                case PersonnelRequestKind.JobChange:
                    member.Departed = true;
                    member.EmploymentEndDay = Day;
                    member.Trust = 0;
                    member.Dissatisfaction = 100;
                    ApplyDepartureHandover(crewIndex);
                    Log($"퇴사: {member.Name} · 담당 업무 인수인계");
                    break;
                case PersonnelRequestKind.Illness:
                    member.InjuryDays = Math.Max(member.InjuryDays,
                        balance.PersonnelSickLeaveDays + 1);
                    member.Trust -= 12;
                    member.Dissatisfaction += 15;
                    member.Mental -= 10;
                    Log($"질병 악화: {member.Name} · {member.InjuryDays}일 건강 회복 필요");
                    break;
                case PersonnelRequestKind.Vacation:
                case PersonnelRequestKind.FamilyEvent:
                    member.Trust -= 10;
                    member.Dissatisfaction += 20;
                    member.Mental -= 8;
                    break;
                case PersonnelRequestKind.SalaryIncrease:
                    member.Trust -= 12;
                    member.Dissatisfaction += 20;
                    break;
            }
        }

        private void ApplyDepartureHandover(int crewIndex)
        {
            var delayedWorkIds = new string[Groups.Count];
            int delayedWorkCount = 0;
            foreach (WorkTask task in Tasks)
            {
                if (task.State == TaskState.Complete || task.State == TaskState.Failed) continue;
                if (task.AssignedCharacter == crewIndex)
                {
                    WorkGroup work = ParentWork(task);
                    int delay = 0;
                    if (work != null && work.Id != PlanningWorkId &&
                        !Contains(delayedWorkIds, delayedWorkCount, work.Id))
                    {
                        delay = random.Next(balance.HandoverMinimumDelayDays,
                            balance.HandoverMaximumDelayDays + 1);
                        delayedWorkIds[delayedWorkCount++] = work.Id;
                        work.SoftDeadline = SafeAdd(work.SoftDeadline, delay);
                        work.HardDeadline = SafeAdd(work.HardDeadline, delay);
                        foreach (WorkTask workTask in Tasks)
                            if (workTask.GroupId == work.Id) workTask.Deadline = work.HardDeadline;
                    }

                    int retention = random.Next(balance.HandoverMinimumRetentionPercent,
                        balance.HandoverMaximumRetentionPercent + 1);
                    task.Progress = Math.Max(0f, task.Progress * retention / 100f);
                    Detach(task, true);
                    int replacement = SelectStaffingWorker(task, true);
                    bool wasBusy = replacement >= 0 && Tasks.Any(candidate =>
                        candidate != task && candidate.AssignedCharacter == replacement &&
                        IsOngoingAssignment(candidate));
                    bool reassigned = replacement >= 0 &&
                        (WorkerCanTakePrimary(replacement)
                            ? AssignPrimary(task, replacement)
                            : AssignParallel(task.Id, replacement));
                    string replacementName = reassigned ? Crew[replacement].Name : "미배정";
                    if (reassigned && wasBusy)
                    {
                        CrewMember overloaded = Crew[replacement];
                        overloaded.Fatigue = Math.Min(100,
                            overloaded.Fatigue + balance.HandoverFatigue);
                        overloaded.Dissatisfaction = Math.Min(100,
                            overloaded.Dissatisfaction + balance.HandoverDissatisfaction);
                        overloaded.History.Add($"{Date(Day)}: 퇴사자 업무 인수 · 과부하");
                    }
                    AddRecord(task, reassigned ? replacementName : "SYSTEM", RecordKind.Issue,
                        $"퇴사 인수인계 · 지식 {retention}% 보존 · 납기 +{delay}일 · {replacementName}",
                        reassigned ? replacement : -1, 0f, TaskOutcome.None, reassigned && wasBusy);
                }
                if (task.PlannedCharacter == crewIndex) task.PlannedCharacter = -1;
                if (task.ScheduledWorker != crewIndex) continue;
                task.ScheduledDay = 0;
                task.ScheduledWorker = -1;
            }
            RefreshStates();
        }

        private static bool Contains(string[] values, int count, string value)
        {
            for (int index = 0; index < count; index++)
                if (values[index] == value) return true;
            return false;
        }

        private static int SafeAdd(int value, int delta) =>
            value >= int.MaxValue - delta ? int.MaxValue : value + delta;

        public bool StartRecruitment() => StartRecruitment(null);

        public bool StartRecruitment(int crewIndex)
        {
            return crewIndex >= 0 && crewIndex < Crew.Count && Crew[crewIndex].Departed
                ? StartRecruitment(Crew[crewIndex].Name)
                : false;
        }

        public bool StartRecruitment(string replacementCrewName) => RecruitForRole(replacementCrewName, -1);

        private bool RecruitForRole(string replacementCrewName, int urgentRole)
        {
            if (IsLost) return false;
            if (IsCompany)
            {
                int reserved = ActiveEmployees;
                foreach (RecruitmentRequest pending in Recruitments) if (!pending.Completed) reserved++;
                int capacity = Company.MovingTo >= 0 ? Math.Min(CompanyCapacity, CompanyRules.Offices[Company.MovingTo].Capacity) : CompanyCapacity;
                if (reserved >= capacity) return false;
            }
            CrewMember former = null;
            if (!string.IsNullOrEmpty(replacementCrewName))
            {
                former = Crew.FirstOrDefault(member => member.Departed &&
                    member.Name == replacementCrewName);
                if (former == null) return false;
                foreach (RecruitmentRequest existing in Recruitments)
                    if (!existing.Completed && existing.ReplacementCrewName == replacementCrewName)
                        return false;
            }
            int minimum = Math.Max(1, balance.RecruitmentMinimumDays);
            int maximum = Math.Max(minimum, balance.RecruitmentMaximumDays);
            WorkRole specialty = urgentRole >= 0 ? (WorkRole)urgentRole : former != null ? former.Specialty : (WorkRole)random.Next(0, 4);
            int baselineIndex = IsCompany ? SelectCompanyTemplate(specialty) : FindBaselineCrewIndex(specialty);
            var request = new RecruitmentRequest
            {
                Id = $"recruitment-{Day}-{Recruitments.Length + 1}",
                RequestedDay = Day,
                CompletionDay = urgentRole >= 0 ? Day : Day + random.Next(minimum, maximum + 1),
                CandidateName = CreateRecruitmentCandidateName(),
                PortraitVersion = CrewPortraitCatalog.CurrentVersion,
                PortraitSeed = CreateRecruitmentPortraitSeed(),
                ReplacementCrewName = former?.Name,
                TargetSpecialty = specialty,
                BaselineCrewIndex = baselineIndex,
                Quality = RecruitmentQualityFromRoll(random.Next(100))
            };
            var next = new RecruitmentRequest[Recruitments.Length + 1];
            for (int index = 0; index < Recruitments.Length; index++) next[index] = Recruitments[index];
            next[next.Length - 1] = request;
            Recruitments = next;
            string condition = former == null ? "추가 인력" : former.Name + " 퇴사자 후임";
            former?.History.Add($"{Date(Day)}: 후임 채용 시작 · {Date(request.CompletionDay)} 예정");
            Log($"채용 시작: {condition} · {Date(request.CompletionDay)} 예정");
            return true;
        }

        private string CreateRecruitmentCandidateName()
        {
            int combinationCount = recruitmentFamilyNames.Length * recruitmentGivenNames.Length;
            int start = random.Next(combinationCount);
            for (int offset = 0; offset < combinationCount; offset++)
            {
                int combination = (start + offset) % combinationCount;
                string name = recruitmentFamilyNames[combination / recruitmentGivenNames.Length] +
                              recruitmentGivenNames[combination % recruitmentGivenNames.Length];
                if (!RecruitmentNameInUse(name)) return name;
            }
            return recruitmentFamilyNames[start / recruitmentGivenNames.Length] +
                   recruitmentGivenNames[start % recruitmentGivenNames.Length] +
                   (Crew.Count + Recruitments.Length + 1);
        }

        private bool RecruitmentNameInUse(string name)
        {
            foreach (CrewMember member in Crew)
                if (member.Name == name) return true;
            foreach (RecruitmentRequest request in Recruitments)
                if (request != null && !request.Completed && request.CandidateName == name)
                    return true;
            return false;
        }

        private int CreateRecruitmentPortraitSeed()
        {
            for (int attempt = 0; attempt < 64; attempt++)
            {
                int seed = random.Next(1, int.MaxValue);
                string signature = CrewPortraitCatalog.Recipe(seed).Signature;
                bool used = Crew.Any(member => CrewPortraitCatalog.Recipe(member.PortraitSeed).Signature == signature) ||
                            Recruitments.Any(request => request != null && !request.Completed &&
                                CrewPortraitCatalog.Recipe(request.PortraitSeed).Signature == signature);
                if (!used) return seed;
            }
            return random.Next(1, int.MaxValue);
        }

        private int FindBaselineCrewIndex(WorkRole specialty)
        {
            for (int index = 0; index < baseCrew.Length; index++)
                if (baseCrew[index].Specialty == specialty) return index;
            return random.Next(baseCrew.Length);
        }

        private void MigrateLegacyRecruitments()
        {
            foreach (CrewMember former in Crew)
            {
                if (!former.Departed || former.RecruitmentCompletionDay <= 0) continue;
                bool exists = false;
                foreach (RecruitmentRequest request in Recruitments)
                    if (request != null && !request.Completed &&
                        request.ReplacementCrewName == former.Name) exists = true;
                if (!exists)
                {
                    var request = new RecruitmentRequest
                    {
                        Id = $"legacy-recruitment-{former.RecruitmentCompletionDay}-{Recruitments.Length + 1}",
                        RequestedDay = Math.Max(1, Day - balance.RecruitmentMinimumDays),
                        CompletionDay = former.RecruitmentCompletionDay,
                        ReplacementCrewName = former.Name,
                        TargetSpecialty = former.Specialty,
                        BaselineCrewIndex = FindBaselineCrewIndex(former.Specialty),
                        Quality = former.RecruitmentQuality == RecruitmentQuality.None
                            ? RecruitmentQuality.Standard : former.RecruitmentQuality
                    };
                    var next = new RecruitmentRequest[Recruitments.Length + 1];
                    for (int index = 0; index < Recruitments.Length; index++)
                        next[index] = Recruitments[index];
                    next[next.Length - 1] = request;
                    Recruitments = next;
                }
                former.RecruitmentCompletionDay = 0;
                former.RecruitmentQuality = RecruitmentQuality.None;
            }
        }

        public int CrewTenureDays(CrewMember member)
        {
            if (member == null) return 0;
            int start = Math.Max(1, member.EmploymentStartDay);
            int end = member.Departed && member.EmploymentEndDay > 0
                ? member.EmploymentEndDay : Day;
            return Math.Max(0, end - start + 1);
        }

        public int AnnualLeaveEntitlement(CrewMember member)
        {
            if (member == null || member.Representative) return 0;
            int elapsed = Math.Max(0, CrewTenureDays(member) - 1);
            int years = elapsed / 365;
            return years == 0 ? Math.Min(11, elapsed / 30) : Math.Min(25, 15 + (years - 1) / 2);
        }

        public int AnnualLeaveRemaining(CrewMember member)
        {
            if (member == null || member.Departed) return 0;
            int year = Math.Max(0, CrewTenureDays(member) - 1) / 365;
            int used = member.AnnualLeaveYear == year ? member.AnnualLeaveUsed : 0;
            return Math.Max(0, AnnualLeaveEntitlement(member) - Math.Max(0, used));
        }

        private static bool CanScheduleLeave(CrewMember member) => !member.Departed && !member.Representative &&
            member.PersonalLeaveDays <= 0 && member.InjuryDays <= 0 && member.PlannedLeaveStartDay <= 0;

        private static bool CanRequestSpecialLeave(CrewMember member) => !member.Departed && !member.Representative &&
            member.PersonalLeaveDays <= 0 && member.InjuryDays <= 0;

        public static bool PrioritizesAnnualLeave(CrewMember member) =>
            member.Personality == "대담함" || HasPerk(member, "칼퇴주의");

        public bool TryScheduleAnnualLeave(int crewIndex)
        {
            if (!IsCompany || crewIndex < 0 || crewIndex >= Crew.Count) return false;
            CrewMember member = Crew[crewIndex];
            if (!CanScheduleLeave(member)) return false;
            int days = Math.Min(balance.PersonnelVacationDays, AnnualLeaveRemaining(member));
            if (days <= 0) return false;
            int start = Day + Math.Max(1, balance.PersonnelVacationLeadDays);
            while (IsDayOff(start)) start++;
            string warning = LeaveImpact(crewIndex, start, days, true, out string firstTask, out bool hard);
            if (!string.IsNullOrEmpty(warning))
            {
                if (!PrioritizesAnnualLeave(member)) return false;
                if (string.IsNullOrEmpty(Company.LeaveWarning)) Company.LeaveTaskId = firstTask;
                Company.LeaveHardRisk |= hard;
                Company.LeaveWarning += member.Name + " · 연차 " + Date(start) + "부터 " + days + "근무일\n" + warning;
            }
            int year = Math.Max(0, CrewTenureDays(member) - 1) / 365;
            if (member.AnnualLeaveYear != year) member.AnnualLeaveUsed = 0;
            member.AnnualLeaveYear = year;
            member.AnnualLeaveUsed += days;
            member.PlannedLeaveDays = days;
            member.PlannedLeaveStartDay = start;
            string notice = $"연차 사용: {member.Name} · {Date(start)}부터 {days}근무일 · 잔여 {AnnualLeaveRemaining(member)}일";
            member.History.Add($"{Date(Day)}: {notice}");
            Log(notice);
            return true;
        }

        public static string AbsenceLabel(PersonnelRequestKind kind)
        {
            if (kind == PersonnelRequestKind.Illness) return "병가";
            if (kind == PersonnelRequestKind.FamilyEvent) return "경조사";
            if (kind == PersonnelRequestKind.Vacation) return "연차";
            return "휴가";
        }

        public static RecruitmentQuality RecruitmentQualityFromRoll(int roll)
        {
            int normalized = Math.Max(0, Math.Min(99, roll));
            if (normalized < 50) return RecruitmentQuality.Developing;
            if (normalized < 80) return RecruitmentQuality.Standard;
            return RecruitmentQuality.Exceptional;
        }

        public static string RecruitmentQualityLabel(RecruitmentQuality quality)
        {
            switch (quality)
            {
                case RecruitmentQuality.Developing: return "성장형 · 초기 인력보다 낮음";
                case RecruitmentQuality.Standard: return "동급형 · 초기 인력 수준";
                case RecruitmentQuality.Exceptional: return "우수형 · 초기 인력보다 높음";
                default: return "미정";
            }
        }

        public static string PersonnelRequestName(PersonnelRequestKind kind)
        {
            switch (kind)
            {
                case PersonnelRequestKind.JobChange: return "이직·잔류 협의";
                case PersonnelRequestKind.Illness: return "질병 치료·병가";
                case PersonnelRequestKind.Vacation: return "휴가 계획";
                case PersonnelRequestKind.FamilyEvent: return "경조사 휴가";
                case PersonnelRequestKind.SalaryIncrease: return "연봉 인상";
                default: return "인사 요청";
            }
        }

        private void ApplyStandardMailEffect(MailEvent mail)
        {
            ApplyStandardMailEffect(mail.TargetWorkId, mail.TargetTaskId, mail.DeadlineDelta,
                mail.ResourceDelta, mail.From, mail.Instruction, mail.ActivatesWork, mail.ArrivalDay);
        }

        private void ApplyStandardMailEffect(string targetWorkId, string targetTaskId,
            int deadlineDelta, int resourceDelta, string from, string instruction,
            bool activatesWork, int arrivalDay)
        {
            WorkGroup targetWork = Groups.FirstOrDefault(group => group.Id == targetWorkId);
            if (targetWork == null && !string.IsNullOrWhiteSpace(targetTaskId))
            {
                WorkTask targetTask = Tasks.FirstOrDefault(task => task.Id == targetTaskId);
                targetWork = targetTask == null ? null : Groups.FirstOrDefault(group => group.Id == targetTask.GroupId);
            }
            if (targetWork != null && deadlineDelta != 0)
            {
                targetWork.SoftDeadline = Math.Max(Day, targetWork.SoftDeadline + deadlineDelta);
                targetWork.HardDeadline = Math.Max(targetWork.SoftDeadline, targetWork.HardDeadline + deadlineDelta);
                foreach (WorkTask task in Tasks.Where(candidate => candidate.GroupId == targetWork.Id))
                {
                    task.Deadline = targetWork.HardDeadline;
                    task.Importance = ImportanceLevel.High;
                    task.Risk = RiskLevel.High;
                    AddRecord(task, from, RecordKind.Issue, instruction);
                }
            }
            if (targetWork != null && activatesWork && targetWork.AwaitingAcceptance)
            {
                int acceptanceDelay = Math.Max(0, Day - arrivalDay);
                targetWork.SoftDeadline += acceptanceDelay;
                targetWork.HardDeadline += acceptanceDelay;
                targetWork.AwaitingAcceptance = false;
                foreach (WorkTask task in Tasks.Where(candidate => candidate.GroupId == targetWork.Id))
                    task.Deadline = targetWork.HardDeadline;
                RefreshStates();
            }
            ChangeFunds(resourceDelta, "운영 결정");
        }

        public bool IsWeeklyFieldIncidentMail(MailEvent mail) => mail != null &&
            mail.DeadlineDelta != 0 && !mail.IsCritical && !mail.IsProposal &&
            !mail.ActivatesWork && !mail.IsBossRequest && !mail.IsWeeklyFieldReport;

        public bool IsMailVisibleInInbox(MailEvent mail) =>
            mail != null && mail.ArrivalDay <= Day && !mail.IsProposal;

        public bool IsProposalVisible(MailEvent mail) =>
            mail != null && mail.ArrivalDay <= Day && mail.IsProposal;

        public int UnreadMailCount() => Mail.Count(mail => IsMailVisibleInInbox(mail) && !mail.Read);

        public int UnreadProposalCount() => Mail.Count(mail => IsProposalVisible(mail) && !mail.Read);

        public bool DecideWeeklyFieldItem(string reportId, string sourceMailId, bool approve)
        {
            MailEvent report = Mail.FirstOrDefault(mail => mail.Id == reportId &&
                mail.IsWeeklyFieldReport && mail.ArrivalDay <= Day);
            if (report == null || report.WeeklyFieldItems == null) return false;
            WeeklyFieldDecisionItem item = null;
            foreach (WeeklyFieldDecisionItem candidate in report.WeeklyFieldItems)
                if (candidate.SourceMailId == sourceMailId) item = candidate;
            if (item == null || item.Decided) return false;
            item.Decided = true;
            item.Approved = approve;
            if (approve)
                ApplyStandardMailEffect(item.TargetWorkId, item.TargetTaskId, item.DeadlineDelta,
                    item.ResourceDelta, item.From, item.Instruction, false, item.ArrivalDay);
            report.Read = true;
            report.Resolved = true;
            foreach (WeeklyFieldDecisionItem candidate in report.WeeklyFieldItems)
                if (!candidate.Decided) report.Resolved = false;
            Log($"주간 현장 안건 {(approve ? "승인" : "무시")}: {item.Subject}");
            return true;
        }

        private void ExtractWeeklyFieldItemsFromMail()
        {
            List<MailEvent> sources = Mail.Where(IsWeeklyFieldIncidentMail).ToList();
            foreach (MailEvent source in sources)
            {
                pendingWeeklyFieldItems.Add(source);
                Mail.Remove(source);
            }
        }

        private void DeliverWeeklyFieldReport()
        {
            if (CurrentWeekday != Weekday.Monday) return;
            List<MailEvent> pending = pendingWeeklyFieldItems
                .Where(item => item.ArrivalDay <= Day).OrderBy(item => item.ArrivalDay).ToList();
            if (pending.Count == 0) return;

            var items = new WeeklyFieldDecisionItem[pending.Count];
            RiskLevel reportRisk = RiskLevel.Low;
            for (int i = 0; i < pending.Count; i++)
            {
                MailEvent source = pending[i];
                if ((int)source.Risk > (int)reportRisk) reportRisk = source.Risk;
                items[i] = new WeeklyFieldDecisionItem
                {
                    SourceMailId = source.Id,
                    ArrivalDay = source.ArrivalDay,
                    From = source.From,
                    Subject = source.Subject,
                    Body = source.Body,
                    Instruction = source.Instruction,
                    TargetTaskId = source.TargetTaskId,
                    TargetWorkId = source.TargetWorkId,
                    DeadlineDelta = source.DeadlineDelta,
                    ResourceDelta = source.ResourceDelta,
                    Risk = source.Risk
                };
                pendingWeeklyFieldItems.Remove(source);
            }
            Mail.Add(new MailEvent
            {
                Id = $"weekly-field-{Day}",
                ArrivalDay = Day,
                From = "현장 운영실",
                Subject = "주간현장 현황공유",
                Body = $"이번 주 일정 변경 검토 안건 {items.Length}건입니다.",
                Instruction = "각 안건을 승인 또는 무시하세요. 승인한 안건만 즉시 일정에 반영됩니다.",
                Risk = reportRisk,
                IsWeeklyFieldReport = true,
                WeeklyFieldItems = items
            });
        }

        public RandomTaskTarget[] ProposalTargets => randomTaskWords.Targets;
        public RandomTaskAction[] ProposalActions => randomTaskWords.Actions;

        public ProposalEstimate EstimateProposal(string targetId, string[] actionIds)
        {
            RandomTaskTarget target = randomTaskWords.Targets.FirstOrDefault(item => item.Id == targetId);
            if (target == null || actionIds == null || actionIds.Length < 2 || actionIds.Length > 4) return null;
            float totalWork = 0f;
            int difficultyTotal = 0;
            RiskLevel risk = RiskLevel.Low;
            foreach (string actionId in actionIds)
            {
                RandomTaskAction action = randomTaskWords.Actions.FirstOrDefault(item => item.Id == actionId);
                if (action == null) return null;
                int difficulty = Math.Max(1, Math.Min(5, target.Difficulty + action.Difficulty));
                totalWork += 2 + difficulty * .5f;
                difficultyTotal += difficulty;
                if (difficulty >= 5) risk = RiskLevel.High;
                else if (difficulty >= 3 && risk == RiskLevel.Low) risk = RiskLevel.Medium;
            }
            int cost = Math.Max(1, CeilPositive(totalWork / 4f) + difficultyTotal / 6);
            int reward = cost + CeilPositive(totalWork * .75f) + actionIds.Length;
            int softDays = 14 + Math.Max(0, actionIds.Length - 2) * 3;
            return new ProposalEstimate
            {
                TaskCount = actionIds.Length,
                TotalWork = totalWork,
                CostCredits = cost,
                RewardCredits = reward,
                SoftDeadlineDay = Day + softDays,
                HardDeadlineDay = Day + softDays + 7,
                SoftDurationDays = softDays,
                HardDurationDays = softDays + 7,
                Risk = risk
            };
        }

        public bool SubmitReadyMadeProposal(string proposalId)
        {
            ReadyMadeProposal proposal = ReadyMadeProposals.FirstOrDefault(item => item.Id == proposalId);
            if (proposal == null || Day > proposal.ExpiresDay) return false;
            if (!SubmitProposal(proposal.TargetId, proposal.ActionIds, proposal.Pitch)) return false;
            ReadyMadeProposals.RemoveAll(item => item.Id == proposal.Id);
            Log($"레디메이드 제안 선택: {proposal.Id}");
            return true;
        }

        private void GenerateReadyMadeProposalBatch(DayReport report, string plannerName)
        {
            int batchId = Day * 1000 + nextReadyProposalId + 1;
            int minimum = Math.Max(1, balance.PlanningProposalMin);
            int maximum = Math.Max(minimum, balance.PlanningProposalMax);
            int count = proposalRandom.Next(minimum, maximum + 1);
            int expiresDay = Day + 7;
            for (int proposalIndex = 0; proposalIndex < count; proposalIndex++)
            {
                RandomTaskTarget target = randomTaskWords.Targets[proposalRandom.Next(randomTaskWords.Targets.Length)];
                int taskCount = proposalRandom.Next(2, 5);
                var actionIds = new string[taskCount];
                for (int taskIndex = 0; taskIndex < taskCount; taskIndex++)
                    actionIds[taskIndex] = randomTaskWords.Actions[proposalRandom.Next(randomTaskWords.Actions.Length)].Id;
                ProposalEstimate estimate = EstimateProposal(target.Id, actionIds);
                ReadyMadeProposals.Add(new ReadyMadeProposal
                {
                    Id = $"ready-proposal-{++nextReadyProposalId}",
                    BatchId = batchId,
                    CreatedDay = Day,
                    ExpiresDay = expiresDay,
                    TargetId = target.Id,
                    ActionIds = actionIds,
                    Pitch = (ProposalPitch)proposalRandom.Next(0, 3),
                    CostCredits = estimate.CostCredits,
                    RewardCredits = estimate.RewardCredits,
                    TotalWork = estimate.TotalWork,
                    Risk = estimate.Risk,
                    SoftDurationDays = estimate.SoftDurationDays,
                    HardDurationDays = estimate.HardDurationDays,
                    PlannerName = plannerName
                });
            }
            Mail.Add(new MailEvent
            {
                Id = $"ready-proposal-notice-{batchId}",
                ArrivalDay = Day,
                From = plannerName,
                Subject = $"{plannerName}의 새 제안 후보 {count}건",
                Body = $"{plannerName}이 일거리 탐색과 제안서 작성을 마쳤습니다. {Date(expiresDay)}까지 후보 {count}건 중 하나를 선택할 수 있습니다.",
                Instruction = "제안서 앱에서 후보를 검토하세요.",
                Risk = RiskLevel.Low,
                IsProposal = true
            });
            report?.Lines.Add($"{plannerName}: 제안 후보 {count}건 생산 · {Date(expiresDay)} 소멸");
        }

        private void RefreshReadyMadeProposals()
        {
            ReadyMadeProposals.RemoveAll(item => Day > item.ExpiresDay);
        }

        public bool SubmitProposal(string targetId, string[] actionIds, ProposalPitch pitch)
        {
            if (pitch == ProposalPitch.Decline) return false;
            int pending = Groups.Count(group => group.Id != null && group.Id.StartsWith("proposal-work-") &&
                group.AwaitingAcceptance && group.State != WorkState.Failed);
            if (pending >= 3) return false;
            RandomTaskTarget target = randomTaskWords.Targets.FirstOrDefault(item => item.Id == targetId);
            ProposalEstimate estimate = EstimateProposal(targetId, actionIds);
            if (target == null || estimate == null || Resources < estimate.CostCredits) return false;

            int id = ++nextRandomWorkId;
            var work = new WorkGroup
            {
                Id = $"proposal-work-{id}",
                Name = $"{target.Text} 개선 제안",
                SoftDeadline = 0,
                HardDeadline = 0,
                Required = false,
                PredecessorIds = Array.Empty<string>(),
                State = WorkState.Locked,
                AwaitingAcceptance = true,
                ProposalCostCredits = estimate.CostCredits,
                ProposalSoftDurationDays = estimate.SoftDurationDays,
                ProposalHardDurationDays = estimate.HardDurationDays,
                Priority = NextWorkPriority(),
                RewardCredits = estimate.RewardCredits,
                SoftPenaltyCredits = balance.RandomWorkSoftPenalty,
                HardPenaltyCredits = Math.Max(balance.RandomWorkHardPenalty, estimate.CostCredits)
            };
            for (int taskIndex = 0; taskIndex < actionIds.Length; taskIndex++)
            {
                RandomTaskAction action = randomTaskWords.Actions.FirstOrDefault(item => item.Id == actionIds[taskIndex]);
                if (action == null) return false;
                int difficulty = Math.Max(1, Math.Min(5, target.Difficulty + action.Difficulty));
                var task = new WorkTask
                {
                    Id = $"proposal-task-{id}-{taskIndex + 1}",
                    Name = $"{target.Text} {action.Text}",
                    Kind = TaskKind.SideMission,
                    RequiredRole = action.Role,
                    RequiredCompetencies = MergeCompetencies(target.RequiredCompetencies, action.RequiredCompetencies),
                    RequiredWork = 2 + difficulty * .5f,
                    Required = true,
                    PrerequisiteId = null,
                    Deadline = work.HardDeadline,
                    State = TaskState.Locked,
                    GroupId = work.Id,
                    Risk = difficulty >= 5 ? RiskLevel.High : difficulty >= 3 ? RiskLevel.Medium : RiskLevel.Low,
                    Importance = difficulty >= 4 ? ImportanceLevel.High : ImportanceLevel.Medium,
                    Difficulty = difficulty,
                    GeneratedTargetId = target.Id,
                    GeneratedActionId = action.Id
                };
                Tasks.Add(task);
            }
            BossPreference preference = (BossPreference)random.Next(0, 3);
            bool approved = (int)pitch == (int)preference;
            Groups.Add(work);
            Mail.Add(new MailEvent
            {
                Id = $"proposal-result-{id}",
                ArrivalDay = Day + 1,
                From = "사장실",
                Subject = approved ? $"제안 승인: {work.Name}" : $"제안 보완 요청: {work.Name}",
                Body = approved
                    ? $"제안이 승인되었습니다. 투자비 자원 {estimate.CostCredits}가 집행되고 프로젝트가 작업 목록에 편입됩니다."
                    : $"제안의 방향은 이해했지만 {BossQuestion(preference)}에 대한 보완 답변이 필요합니다.",
                Instruction = approved ? "승인 결과입니다." : "제안서 앱에서 보완 방향을 선택해 다시 제출하세요.",
                TargetWorkId = work.Id,
                Risk = estimate.Risk,
                IsProposal = true,
                ProposalStage = approved ? ProposalStage.Accepted : ProposalStage.Question,
                BossPreference = preference
            });
            RefreshStates();
            Log($"제안서 제출: {work.Name} / 비용 {estimate.CostCredits} / 보상 {estimate.RewardCredits}");
            return true;
        }

        public bool RespondToProposal(string mailId, ProposalPitch pitch)
        {
            MailEvent mail = Mail.FirstOrDefault(item => item.Id == mailId && item.ArrivalDay <= Day);
            if (mail == null || !mail.IsProposal || mail.Resolved || mail.IsCritical) return false;
            WorkGroup work = Groups.FirstOrDefault(group => group.Id == mail.TargetWorkId);
            if (work == null || !work.AwaitingAcceptance) return false;
            mail.Read = true;

            if (pitch == ProposalPitch.Decline)
            {
                work.State = WorkState.Failed;
                foreach (WorkTask task in Tasks.Where(candidate => candidate.GroupId == work.Id))
                    task.State = TaskState.Failed;
                mail.ProposalStage = ProposalStage.Declined;
                mail.Instruction = "PM 의견: 지금 맡을 일이 아닙니다. 일정과 자원에 반영하지 않았습니다.";
                mail.Resolved = true;
                Log($"제안 보류 의견: {work.Name}");
                return true;
            }

            if (mail.ProposalStage != ProposalStage.Question) return false;
            mail.Resolved = true;
            Mail.Add(new MailEvent
            {
                Id = $"proposal-revision-result-{work.Id}-{Day}-{Mail.Count}",
                ArrivalDay = Day + 1,
                From = "사장실",
                Subject = $"보완 제안 승인: {work.Name}",
                Body = $"보완 답변을 확인했습니다. 투자비 자원 {work.ProposalCostCredits}를 집행하고 프로젝트를 편입합니다.",
                Instruction = "승인 결과입니다.",
                TargetWorkId = work.Id,
                Risk = mail.Risk,
                IsProposal = true,
                ProposalStage = ProposalStage.Accepted,
                BossPreference = mail.BossPreference
            });
            Log($"제안 보완 답변 제출: {work.Name}");
            return true;
        }

        private static string BossQuestion(BossPreference preference)
        {
            if (preference == BossPreference.Stability) return "실패 위험과 안전장치는 무엇인가";
            if (preference == BossPreference.Growth) return "이 일이 장기 성과를 얼마나 키우는가";
            return "투입 자원 대비 효과가 충분한가";
        }

        public void MarkMailRead(string mailId)
        {
            MailEvent mail = Mail.FirstOrDefault(item => item.Id == mailId && item.ArrivalDay <= Day);
            if (mail == null) return;
            mail.Read = true;
            if (mail.IsProposal && mail.ProposalStage == ProposalStage.None &&
                string.IsNullOrEmpty(mail.TargetWorkId))
                mail.Resolved = true;
        }

        public CriticalEventNode ActiveCriticalNode()
        {
            foreach (CriticalEventDefinition definition in criticalEvents)
            {
                if (definition.Id != ActiveCriticalEventId || definition.Nodes == null) continue;
                foreach (CriticalEventNode node in definition.Nodes)
                    if (node.Id == ActiveCriticalNodeId) return node;
            }
            return null;
        }

        public bool ChooseCriticalEvent(string choiceId)
        {
            if (!HasPendingCriticalChoice) return false;
            CriticalEventNode node = ActiveCriticalNode();
            CriticalEventChoice choice = null;
            if (node?.Choices != null)
                foreach (CriticalEventChoice candidate in node.Choices)
                    if (candidate.Id == choiceId)
                    {
                        choice = candidate;
                        break;
                    }
            if (choice?.Outcomes == null || choice.Outcomes.Length == 0) return false;
            if (IsCompany && !CanChooseStoryOption(choiceId)) return false;
            string storyId = ActiveCriticalEventId;
            int totalWeight = 0;
            foreach (CriticalEventOutcome outcome in choice.Outcomes)
                totalWeight += Math.Max(0, outcome.Weight);
            if (totalWeight <= 0) return false;

            int roll = random.Next(totalWeight);
            CriticalEventOutcome selected = choice.Outcomes[choice.Outcomes.Length - 1];
            foreach (CriticalEventOutcome outcome in choice.Outcomes)
            {
                roll -= Math.Max(0, outcome.Weight);
                if (roll < 0)
                {
                    selected = outcome;
                    break;
                }
            }

            ApplyCriticalOutcome(selected);
            if (IsCompany) RecordCompanyEvent(node.Subject + " · " + choice.Text + " · " + selected.Text);
            MailEvent currentMail = Mail.FirstOrDefault(mail => mail.IsCritical &&
                mail.CriticalEventId == ActiveCriticalEventId &&
                mail.CriticalNodeId == ActiveCriticalNodeId && !mail.Resolved);
            if (currentMail != null)
            {
                currentMail.Read = true;
                currentMail.Resolved = true;
                currentMail.Instruction = $"선택: {choice.Text}\n결과: {selected.Text}";
            }
            Log($"중요 선택: {node.Subject} / {choice.Text} / {selected.Text}");

            if (IsLost || string.IsNullOrEmpty(selected.NextNodeId))
            {
                ActiveCriticalEventId = null;
                ActiveCriticalNodeId = null;
                ActiveCriticalNodeArrivalDay = 0;
            }
            else
            {
                ActiveCriticalNodeId = selected.NextNodeId;
                ActiveCriticalNodeArrivalDay = Day + random.Next(2, 4);
                Log($"중요 이벤트 후속 보고 예정: {Date(ActiveCriticalNodeArrivalDay)}");
            }
            if (IsCompany) ResolveStoryOption(storyId, choiceId);
            return true;
        }

        private void ApplyCriticalOutcome(CriticalEventOutcome outcome)
        {
            if (outcome.ResourceDelta != 0) ChangeFunds(outcome.ResourceDelta, "중요 사건");
            if (outcome.CrewIndex >= 0 && outcome.CrewIndex < Crew.Count)
            {
                CrewMember member = Crew[outcome.CrewIndex];
                member.Fatigue = Math.Max(0, Math.Min(100, member.Fatigue + outcome.FatigueDelta));
            }
            else if (outcome.FatigueDelta != 0)
            {
                foreach (CrewMember member in Crew)
                    if (!member.Departed) member.Fatigue = Math.Max(0, Math.Min(100, member.Fatigue + outcome.FatigueDelta));
            }
            TaskSuccessChanceModifier = Math.Max(-50,
                Math.Min(50, TaskSuccessChanceModifier + outcome.SuccessChanceDelta));
        }

        private void TriggerCriticalEvent()
        {
            if (IsLost || HasActiveCriticalEvent) return;
            if (IsCompany) { ScheduleCompanyStory(); return; }
            CriticalEventDefinition definition = null;
            foreach (CriticalEventDefinition candidate in criticalEvents)
            {
                if (candidate.StartDay > Day) continue;
                bool alreadyStarted = false;
                foreach (MailEvent mail in Mail)
                    if (mail.IsCritical && mail.CriticalEventId == candidate.Id)
                    {
                        alreadyStarted = true;
                        break;
                    }
                if (alreadyStarted) continue;
                if (definition == null || candidate.StartDay < definition.StartDay)
                    definition = candidate;
            }
            if (definition == null) return;
            ActiveCriticalEventId = definition.Id;
            ActiveCriticalNodeId = definition.FirstNodeId;
            ActiveCriticalNodeArrivalDay = Day;
            AddCriticalMail();
        }

        public bool ForceCriticalEvent()
        {
            if (!CanForceCriticalEvent) return false;
            if (IsCompany)
            {
                foreach (var story in criticalEvents)
                    if (StoryAvailable(story)) return StartCompanyStory(story);
                return false;
            }
            CriticalEventDefinition definition = criticalEvents[0];
            foreach (CriticalEventDefinition candidate in criticalEvents)
                if (candidate.StartDay < definition.StartDay)
                    definition = candidate;
            ActiveCriticalEventId = definition.Id;
            ActiveCriticalNodeId = definition.FirstNodeId;
            ActiveCriticalNodeArrivalDay = Day;
            AddCriticalMail();
            Log($"디버그 중요 이벤트 강제 발생: {definition.Id}");
            return HasActiveCriticalEvent;
        }

        private void AddCriticalMail()
        {
            if (HasPendingCriticalChoice || ActiveCriticalNodeArrivalDay > Day) return;
            CriticalEventNode node = ActiveCriticalNode();
            if (node == null)
            {
                ActiveCriticalEventId = null;
                ActiveCriticalNodeId = null;
                ActiveCriticalNodeArrivalDay = 0;
                return;
            }
            Mail.Add(new MailEvent
            {
                Id = $"critical-{ActiveCriticalEventId}-{node.Id}-{Day}-{Mail.Count}",
                ArrivalDay = Day,
                From = node.From,
                Subject = $"[!중요!] {node.Subject}",
                Body = node.Body,
                Instruction = IsCompany ? "결정 전까지 시간이 멈춥니다." : $"{Date(CriticalResponseDeadlineDay)}까지 회신해야 합니다.",
                Risk = node.Risk,
                IsCritical = true,
                CriticalEventId = ActiveCriticalEventId,
                CriticalNodeId = node.Id
            });
        }

        private void DeliverScheduledCriticalMail()
        {
            if (!HasActiveCriticalEvent || HasPendingCriticalChoice ||
                ActiveCriticalNodeArrivalDay > Day) return;
            AddCriticalMail();
        }

        public bool AskWorker(int crewIndex, string question)
        {
            if (crewIndex < 0 || crewIndex >= Crew.Count || string.IsNullOrWhiteSpace(question))
                return false;

            CrewMember member = Crew[crewIndex];
            string answer;
            if (question == "status")
            {
                answer = BuildWorkerStatusReply(crewIndex);
                question = "현재 상태는 어때요?";
            }
            else if (question == "work")
            {
                answer = BuildWorkerWorkReply(crewIndex);
                question = "작업 현황을 알려주세요.";
            }
            else
            {
                return false;
            }

            member.History.Add($"{Date(Day)}\n[나] {question}\n[{member.Name}] {answer}");
            Log($"{member.Name}에게 메신저 질문");
            return true;
        }

        public string BuildWorkerStatusReply(int crewIndex)
        {
            if (crewIndex < 0 || crewIndex >= Crew.Count) return string.Empty;
            CrewMember member = Crew[crewIndex];
            string relationship = $"담당자 신뢰도는 {member.Trust}%입니다. {TrustDescription(member.Trust)} ";
            string reply;
            if (member.InjuryDays > 0)
                reply = $"지금은 건강 회복 중입니다. 복귀까지 {member.InjuryDays}일 남았습니다.";
            else if (member.RestScheduled)
                reply = "오늘은 휴식이 예정되어 있습니다. 회복 후 다시 보고드리겠습니다.";
            else if (member.Fatigue >= 80)
                reply = $"피로도가 {member.Fatigue}%라 많이 지쳤습니다. 휴식이 필요합니다.";
            else if (member.Fatigue >= 55)
                reply = $"피로도 {member.Fatigue}%입니다. 계속할 수 있지만 무리가 쌓이고 있습니다.";
            else
                reply = $"괜찮습니다. 현재 피로도는 {member.Fatigue}%이고 바로 대응할 수 있습니다.";
            return ApplyPersonalityVoice(member, relationship + reply);
        }

        public static string TrustDescription(int trust)
        {
            if (trust >= 75) return "당신의 판단을 깊이 신뢰하고 있습니다.";
            if (trust >= 55) return "협력할 만한 담당자로 보고 있습니다.";
            if (trust >= 35) return "아직 당신의 판단과 능력을 지켜보고 있습니다.";
            return "당신의 판단을 경계하고 있습니다.";
        }

        public string BuildWorkerWorkReply(int crewIndex)
        {
            if (crewIndex < 0 || crewIndex >= Crew.Count) return string.Empty;
            CrewMember member = Crew[crewIndex];
            WorkTask primary = Tasks.FirstOrDefault(task =>
                IsOngoingAssignment(task) && task.AssignedCharacter == crewIndex && !task.IsParallelAssignment);
            WorkTask parallel = Tasks.FirstOrDefault(task =>
                IsOngoingAssignment(task) && task.AssignedCharacter == crewIndex && task.IsParallelAssignment);
            if (primary == null && parallel == null)
                return ApplyPersonalityVoice(member, "현재 맡은 작업은 없습니다. 새 지시를 기다리고 있습니다.");

            string reply = primary == null
                ? "주 작업은 없습니다."
                : $"{primary.Name} 작업을 진행 중입니다. 진척도는 {primary.Completion * 100:0}%입니다.";
            if (parallel != null)
                reply += $" 병행 작업은 {parallel.Name}, 진척도 {parallel.Completion * 100:0}%입니다.";
            return ApplyPersonalityVoice(member, reply);
        }

        public static string ApplyPersonalityVoice(CrewMember member, string message)
        {
            if (member == null || string.IsNullOrEmpty(message)) return message ?? string.Empty;
            switch (member.Personality)
            {
                case "원칙적": return "절차에 따라 보고드립니다. " + message;
                case "분석적": return "현재 수치와 정황을 종합하면, " + message;
                case "다정함": return message + " 다른 대원들의 상태도 함께 살펴보겠습니다.";
                case "대담함": return message + " 필요하면 바로 움직이겠습니다.";
                default: return message;
            }
        }

        public DayReport AdvanceDay()
        {
            var report = new DayReport();
            if (IsLost || (IsCompany && !CanAdvanceDay)) return report;

            // Capture the same plan for manual, automatic and multi-day advancement.
            TaskScheduleEstimate[] schedule = IsCompany ? BuildPrioritySchedule() : null;
            bool weekendRest = IsDayOff(Day);
            bool regularFridayCheckup = IsRegularCheckupDay(Day);
            BeginPersonnelAbsences(report);
            ApplyStaffingRecoveryPolicy(report, weekendRest);
            if (!IsCompanyHoliday(Day))
            {
                ApplyScheduledAssignments(report);
                if (IsCompany) MobilizeContracts();
                ApplyPriorityPreemption(report);
                ApplyLearnedAssignments(report);
                ApplyCompetencyAssignments(report);
                ApplyAutomaticParallelSupport(report);
            }
            var pausedCrew = new bool[Crew.Count];
            var pausedConditions = new string[Crew.Count];
            var pausedInjury = new bool[Crew.Count];
            var pausedAbsenceKinds = new PersonnelRequestKind[Crew.Count];
            var pausedMedicalLeave = new bool[Crew.Count];
            var startingFatigue = new int[Crew.Count];
            for (int crewIndex = 0; crewIndex < Crew.Count; crewIndex++)
            {
                CrewMember member = Crew[crewIndex];
                bool allOutAssignment = HasAllOutAssignment(crewIndex);
                bool medicalLeave = member.MedicalLeaveDay == Day;
                pausedInjury[crewIndex] = member.InjuryDays > 0;
                pausedAbsenceKinds[crewIndex] = member.ActiveAbsenceKind;
                pausedMedicalLeave[crewIndex] = medicalLeave;
                startingFatigue[crewIndex] = member.Fatigue;
                bool dayOff = IsCompanyHoliday(Day) || weekendRest && !allOutAssignment && !ExecutiveWeekend(member, Day);
                pausedCrew[crewIndex] = dayOff || member.ManagementOnly ||
                                        medicalLeave && !allOutAssignment ||
                                        member.InjuryDays > 0 || member.PersonalLeaveDays > 0 ||
                                        member.Departed || member.RestScheduled;
                pausedConditions[crewIndex] = member.Condition;
                if (member.Departed) continue;
                if (regularFridayCheckup && !allOutAssignment) RecordMedicalResult(crewIndex);
                if (member.InjuryDays > 0) member.InjuryDays--;
                if (member.PersonalLeaveDays > 0)
                {
                    if (!IsCompany || member.ActiveAbsenceKind != PersonnelRequestKind.Vacation || !weekendRest)
                        member.PersonalLeaveDays--;
                    member.Fatigue = Math.Max(0, member.Fatigue - balance.RestRecovery);
                    member.Mental = Math.Min(100, member.Mental + balance.WeekendMentalRecovery);
                    report.Lines.Add($"{member.Name}: {AbsenceLabel(member.ActiveAbsenceKind)} · 남은 {member.PersonalLeaveDays}일");
                    if (member.PersonalLeaveDays <= 0)
                        member.ActiveAbsenceKind = PersonnelRequestKind.None;
                    continue;
                }
                if (dayOff || member.ManagementOnly)
                {
                    int fatigueRecovery = ScalePerkValue(balance.WeekendFatigueRecovery,
                        PerkMultiplier(member, PerkEffect.WeekendRecovery));
                    member.Fatigue = Math.Max(0, member.Fatigue - fatigueRecovery);
                    member.Dissatisfaction = Math.Max(0,
                        member.Dissatisfaction - balance.WeekendDissatisfactionRecovery);
                    member.Mental = Math.Min(100, member.Mental + balance.WeekendMentalRecovery);
                    if (member.InjuryDays > 0 && random.Next(100) < balance.WeekendInjuryRecoveryChance)
                        member.InjuryDays = 0;
                    report.Lines.Add($"{member.Name}: 휴일 휴식 · 피로 {fatigueRecovery}/멘탈 회복");
                }
                else if (medicalLeave)
                    report.Lines.Add($"{member.Name}: 일정 외 검진으로 당일 작업 중단");
                if (!member.RestScheduled) continue;
                int restRecovery = ScalePerkValue(balance.RestRecovery,
                    PerkMultiplier(member, PerkEffect.RestRecovery));
                member.Fatigue = Math.Max(0, member.Fatigue - restRecovery);
                member.Dissatisfaction = Math.Max(0,
                    member.Dissatisfaction - balance.RestDissatisfactionRecovery);
                member.RestScheduled = false;
                report.Lines.Add($"{member.Name}: 휴식으로 피로 {restRecovery} 회복");
            }

            var dailyTaskResults = new DailyCrewTaskResult[Tasks.Count];
            int dailyTaskResultCount = 0;
            foreach (WorkTask task in Tasks)
                if (task.State != TaskState.Complete && task.State != TaskState.Failed)
                {
                    task.LastOutput = 0f;
                    task.LastOutcome = TaskOutcome.None;
                }
            if (IsCompany && !IsCompanyHoliday(Day)) ApplyExternalSupport(report);
            foreach (WorkTask task in Tasks.Where(candidate =>
                         candidate.AssignedCharacter >= 0 &&
                         candidate.State != TaskState.Complete &&
                         candidate.State != TaskState.Failed)
                         .OrderBy(candidate => candidate.IsParallelAssignment).ToList())
            {
                int worker = task.AssignedCharacter;
                CrewMember member = Crew[worker];
                var dailyResult = new DailyCrewTaskResult
                {
                    TaskId = task.Id,
                    GroupId = task.GroupId,
                    CrewIndex = worker,
                    Paused = pausedCrew[worker],
                    AbsenceKind = pausedAbsenceKinds[worker],
                    Injury = pausedInjury[worker],
                    MedicalLeave = pausedMedicalLeave[worker],
                    FatigueAtStart = startingFatigue[worker]
                };
                if (task.StartedDay > 0 && dailyResult.Paused &&
                    (!IsCompany || !weekendRest || dailyResult.AbsenceKind != PersonnelRequestKind.Vacation) &&
                    (dailyResult.Injury || dailyResult.AbsenceKind == PersonnelRequestKind.Illness ||
                     dailyResult.AbsenceKind == PersonnelRequestKind.Vacation || dailyResult.AbsenceKind == PersonnelRequestKind.FamilyEvent))
                    AddRecord(task, member.Name, RecordKind.Absence, AbsenceReason(dailyResult), worker);
                ProcessTask(task, report, pausedCrew[worker], pausedConditions[worker],
                    !HasAllOutAssignment(worker) &&
                    (regularFridayCheckup || member.MedicalHalfDay == Day) ? .5f : 1f);
                dailyResult.Progress = task.LastOutput;
                dailyResult.Outcome = task.LastOutcome;
                dailyTaskResults[dailyTaskResultCount++] = dailyResult;
            }
            if (!IsCompanyHoliday(Day))
            {
                ApplyGreatSuccessSpillover(dailyTaskResults, dailyTaskResultCount, report);
                ResolveCloseoutPriorityTasks(report, pausedCrew);
                ResolveStalledParallelTasks(report);
            }
            ResolveDailyCrewRelationships(dailyTaskResults, dailyTaskResultCount, report, weekendRest);

            if (IsCompany) UpdateDailyHealth(dailyTaskResults, dailyTaskResultCount, pausedAbsenceKinds);
            // A delivery made at close must still enter today's settlement.
            if (IsCompany && OpenDeliveryReviews(schedule))
            {
                foreach (string line in report.Lines) Log(line);
                LastReport = report;
                return report;
            }
            return CloseDay(report);
        }

        private DayReport CloseDay(DayReport report)
        {
            ApplyPayroll(report);
            Day++;
            if (IsCompany)
            {
                EnsureStoryPeriod();
                ReviewCareers();
                if (IsLost) { LastReport = report; return report; }
            }
            CompleteRecruitments(report);
            DeliverProposalResults(report);
            ResolveDueStakeholderClarifications(report);
            ResolveDueStakeholderPlanReviews(report);
            DeliverWeeklyFieldReport();
            DeliverMedicalResults();
            GeneratePersonnelChallenge(report);
            if (IsCompany) GenerateCompanyAnnualLeave();
            RefreshStates();
            ApplyDeadlineResults(report);
            if (!IsCompany) ApplyMidpointReview(report);
            RefreshStates();
            DeliverScheduledCriticalMail();
            TriggerCriticalEvent();
            AdvanceCompanyDay();
            if (IsCompany)
            {
                MobilizeContracts();
                CheckContractRisk(BuildPrioritySchedule());
            }
            LastReport = report;
            if (report.Lines.Count == 0) report.Lines.Add("특이사항 없이 하루가 지났습니다.");
            foreach (string line in report.Lines) Log(line);
            return report;
        }

        private void BeginPersonnelAbsences(DayReport report)
        {
            foreach (CrewMember member in Crew)
            {
                if (member.Departed || member.PlannedLeaveStartDay <= 0 ||
                    member.PlannedLeaveStartDay > Day) continue;
                if (IsCompany && (IsDayOff(Day) || member.PersonalLeaveDays > 0 || member.InjuryDays > 0)) continue;
                member.PersonalLeaveDays = Math.Max(member.PersonalLeaveDays,
                    member.PlannedLeaveDays > 0 ? member.PlannedLeaveDays : balance.PersonnelVacationDays);
                member.ActiveAbsenceKind = PersonnelRequestKind.Vacation;
                member.PlannedLeaveStartDay = 0;
                member.PlannedLeaveDays = 0;
                string leaveStart = IsCompany ? "연차 시작" : "승인된 휴가 시작";
                member.History.Add($"{Date(Day)}: {leaveStart}");
                report.Lines.Add($"{member.Name}: {leaveStart} · {member.PersonalLeaveDays}일");
            }
        }

        private void CompleteRecruitments(DayReport report)
        {
            foreach (RecruitmentRequest request in Recruitments)
            {
                if (request == null || request.Completed || request.CompletionDay > Day) continue;
                int baselineIndex = Math.Max(0, Math.Min(baseCrew.Length - 1,
                    request.BaselineCrewIndex));
                CrewMember baseline = baseCrew[baselineIndex];
                RecruitmentQuality quality = request.Quality;
                int competencyDelta = quality == RecruitmentQuality.Developing ? -1 :
                    quality == RecruitmentQuality.Exceptional ? 1 : 0;
                float outputMultiplier = quality == RecruitmentQuality.Developing ? .75f :
                    quality == RecruitmentQuality.Exceptional ? 1.15f : 1f;
                var member = CloneCrewDefinition(baseline);
                member.PortraitVersion = request.PortraitVersion > 0
                    ? request.PortraitVersion : CrewPortraitCatalog.CurrentVersion;
                member.PortraitSeed = request.PortraitSeed > 0
                    ? request.PortraitSeed : CreateRecruitmentPortraitSeed();
                member.PortraitAddress = CrewPortraitCatalog.CompleteAddress(member.PortraitSeed);
                member.Name = string.IsNullOrEmpty(request.CandidateName)
                    ? CreateRecruitmentCandidateName()
                    : request.CandidateName;
                member.Id = "crew-hire-" + request.Id;
                request.CandidateName = member.Name;
                member.Memo = string.IsNullOrEmpty(request.ReplacementCrewName)
                    ? "추가 인력 채용으로 합류한 승무원"
                    : request.ReplacementCrewName + " 퇴사자의 후임 승무원";
                member.Skill = Math.Max(1, baseline.Skill + competencyDelta);
                for (int competency = 0; competency < member.Competencies.Length; competency++)
                    member.Competencies[competency] = Math.Max(CrewMember.MinimumCompetency,
                        Math.Min(CrewMember.MaximumCompetency,
                            member.Competencies[competency] + competencyDelta));
                member.DailyOutput = Math.Max(.1f, baseline.DailyOutput * outputMultiplier);
                member.Fatigue = 0;
                member.HealthLoss = 0;
                member.Dissatisfaction = 0;
                member.Experience = 0;
                member.InjuryDays = 0;
                member.RegenerationCount = 0;
                member.Trust = 50;
                member.Pride = baseline.Pride;
                member.Authority = baseline.Authority;
                member.Mental = 70;
                member.RestScheduled = false;
                member.MedicalLeaveDay = 0;
                member.MedicalHalfDay = 0;
                member.MedicalFileUpdatedDay = 0;
                member.MedicalFileHealth = 0;
                member.MedicalFileFatigue = 0;
                member.MedicalFileMental = 0;
                member.MedicalFileTrust = 0;
                member.PersonalLeaveDays = 0;
                member.ActiveAbsenceKind = PersonnelRequestKind.None;
                member.PlannedLeaveStartDay = 0;
                member.PlannedLeaveDays = 0;
                member.AnnualLeaveYear = 0;
                member.AnnualLeaveUsed = 0;
                member.SalaryAdjustment = 0;
                member.LastPersonnelEventDay = Day;
                member.Departed = false;
                member.EmploymentStartDay = Day;
                if (IsCompany)
                {
                    member.EntryAge = 23 + new CompanyRandom(Company.Seed + Day + Crew.Count * 137).Next(20);
                    member.Accountant = request.Accountant;
                    if (member.Accountant) member.Memo = "전문 회계인 · 상장 준비 및 재무 관리";
                }
                member.EmploymentEndDay = 0;
                member.RecruitmentQuality = quality;
                member.History.Add($"{Date(Day)}: {member.Name} 합류 · " +
                                   RecruitmentQualityLabel(quality));
                int crewIndex = Crew.Count;
                Crew.Add(member);
                EnsureCrewRelationships();
                ExtendStaffingPlanForNewCrew(crewIndex);
                request.Completed = true;
                request.HiredCrewIndex = crewIndex;
                report.Lines.Add($"채용 완료: {member.Name} · " + RecruitmentQualityLabel(quality));
                DiscoverCrewTraits(crewIndex);
            }
        }

        private void ExtendStaffingPlanForNewCrew(int crewIndex)
        {
            var policies = new CrewOperatingPolicy[StaffingPlan.CrewPolicies.Length + 1];
            for (int index = 0; index < StaffingPlan.CrewPolicies.Length; index++)
                policies[index] = StaffingPlan.CrewPolicies[index];
            policies[policies.Length - 1] = new CrewOperatingPolicy
            {
                CrewIndex = crewIndex,
                Mode = CrewOperatingMode.Starter,
                FatigueLimit = 70
            };
            StaffingPlan.CrewPolicies = policies;
            foreach (RoleDepthChart chart in StaffingPlan.RoleDepthCharts)
            {
                var order = new int[chart.CrewOrder.Length + 1];
                for (int index = 0; index < chart.CrewOrder.Length; index++)
                    order[index] = chart.CrewOrder[index];
                order[order.Length - 1] = crewIndex;
                chart.CrewOrder = order;
            }
        }

        private const int SickLeaveHealthThreshold = 40;

        private void UpdateDailyHealth(DailyCrewTaskResult[] results, int count, PersonnelRequestKind[] absences)
        {
            var worked = new bool[Crew.Count];
            for (int i = 0; i < count; i++)
                if (results[i].Outcome != TaskOutcome.None) worked[results[i].CrewIndex] = true;

            for (int i = 0; i < Crew.Count; i++)
            {
                CrewMember member = Crew[i];
                if (member.Departed) continue;
                int recovery = absences[i] == PersonnelRequestKind.Illness ? 12 :
                    !worked[i] ? 4 :
                    member.Fatigue >= balance.PersonnelIllnessFatigue ? -5 :
                    member.Fatigue >= balance.PersonnelVacationFatigue ? -3 :
                    member.Fatigue < 30 ? 2 : 0;
                if (member.ManagementOnly) recovery = Math.Max(recovery, 8);
                else if (worked[i] && ExecutiveWeekend(member, Day)) recovery = Math.Min(0, recovery) - 6;
                member.HealthLoss = Math.Max(0, Math.Min(100, member.HealthLoss - recovery));
            }
        }

        private void GeneratePersonnelChallenge(DayReport report)
        {
            if (Day < nextPersonnelChallengeDay || HasPendingPersonnelDecision) return;
            int crewIndex = -1;
            PersonnelRequestKind kind = PersonnelRequestKind.None;
            int selectedSeverity = 0;
            int ties = 0;
            for (int index = 0; index < Crew.Count; index++)
            {
                CrewMember candidate = Crew[index];
                if (candidate.Departed || candidate.LastPersonnelEventDay > 0 &&
                    Day - candidate.LastPersonnelEventDay <
                    balance.PersonnelWorkerCooldownDays) continue;
                PersonnelRequestKind candidateKind = PersonnelTriggerFor(candidate, out int severity);
                if (IsCompany && (candidateKind == PersonnelRequestKind.Vacation ||
                    (candidateKind == PersonnelRequestKind.Illness && balance.PersonnelDailyTriggerChancePercent <= 0))) continue;
                if (candidateKind == PersonnelRequestKind.None || severity < selectedSeverity) continue;
                if (severity > selectedSeverity)
                {
                    selectedSeverity = severity;
                    ties = 1;
                    crewIndex = index;
                    kind = candidateKind;
                }
                else
                {
                    ties++;
                    if (random.Next(ties) != 0) continue;
                    crewIndex = index;
                    kind = candidateKind;
                }
            }
            if (crewIndex < 0)
            {
                if (!IsCompany || Crew.Count == 0 || balance.PersonnelDailyTriggerChancePercent <= 0) return;
                // Family occasions can arise independently of employee condition.
                if (random.Next(100) >= 2) return;
                kind = PersonnelRequestKind.FamilyEvent;
                int first = random.Next(Crew.Count);
                for (int offset = 0; offset < Crew.Count; offset++)
                {
                    int candidateIndex = (first + offset) % Crew.Count;
                    CrewMember candidate = Crew[candidateIndex];
                    if (!CanRequestSpecialLeave(candidate) || candidate.LastPersonnelEventDay > 0 &&
                        Day - candidate.LastPersonnelEventDay < balance.PersonnelWorkerCooldownDays) continue;
                    crewIndex = candidateIndex;
                    break;
                }
                if (crewIndex < 0) return;
            }
            else
            {
                int chance = balance.PersonnelDailyTriggerChancePercent >= 100
                    ? 100
                    : Math.Min(60, balance.PersonnelDailyTriggerChancePercent + selectedSeverity);
                if (random.Next(100) >= chance) return;
            }
            QueuePersonnelRequest(crewIndex, kind, Day, report);
        }

        private void GenerateCompanyAnnualLeave()
        {
            if (balance.PersonnelDailyTriggerChancePercent <= 0) return;
            MailEvent pending = PendingPersonnelRequest;
            for (int index = 0; index < Crew.Count; index++)
            {
                CrewMember member = Crew[index];
                if (!CanScheduleLeave(member) || AnnualLeaveRemaining(member) <= 0 ||
                    pending != null && pending.PersonnelCrewIndex == index) continue;
                PersonnelRequestKind kind = PersonnelTriggerFor(member, out _);
                if (kind == PersonnelRequestKind.JobChange || kind == PersonnelRequestKind.Illness) continue;
                int chance = kind == PersonnelRequestKind.Vacation ? 25 : 5;
                if (random.Next(100) < chance) TryScheduleAnnualLeave(index);
            }
        }

        private void QueuePersonnelRequest(int crewIndex, PersonnelRequestKind kind, int arrivalDay, DayReport report)
        {
            CrewMember member = Crew[crewIndex];
            member.LastPersonnelEventDay = arrivalDay;
            string requestName = PersonnelRequestName(kind);
            bool leaveApproval = IsCompany && (kind == PersonnelRequestKind.Illness || kind == PersonnelRequestKind.FamilyEvent);
            Mail.Add(new MailEvent
            {
                Id = $"personnel-{arrivalDay}-{crewIndex}-{Mail.Count}",
                ArrivalDay = arrivalDay,
                From = member.Name,
                Subject = $"[{(leaveApproval ? "휴가 승인" : "면담 요청")}] {member.Name} · {requestName}",
                Body = PersonnelRequestBody(member, kind),
                Instruction = leaveApproval ? "승인 또는 거절하세요. 결정 전에는 시간이 멈춥니다." : "면담을 연 뒤 승인 또는 거절하세요. 결정 전에는 시간이 멈춥니다.",
                Risk = kind == PersonnelRequestKind.JobChange ? RiskLevel.High : RiskLevel.Medium,
                IsPersonnelRequest = true,
                PersonnelKind = kind,
                PersonnelCrewIndex = crewIndex,
                PersonnelInterviewOpened = leaveApproval
            });
            member.History.Add($"{Date(Day)}: {requestName} 면담 요청");
            report?.Lines.Add($"면담 요청: {member.Name} · {requestName}");
            nextPersonnelChallengeDay = arrivalDay + balance.PersonnelGlobalCooldownDays;
        }

        public PersonnelRequestKind PersonnelTriggerFor(CrewMember member, out int severity)
        {
            severity = 0;
            if (member == null || member.Departed || member.Representative) return PersonnelRequestKind.None;
            PersonnelRequestKind kind = PersonnelRequestKind.None;

            if (member.Dissatisfaction >= balance.PersonnelJobChangeDissatisfaction ||
                member.Trust <= balance.PersonnelJobChangeTrust)
            {
                severity = 10 + Math.Max(
                    member.Dissatisfaction - balance.PersonnelJobChangeDissatisfaction,
                    balance.PersonnelJobChangeTrust - member.Trust);
                kind = PersonnelRequestKind.JobChange;
            }

            int illnessRisk = IsCompany
                ? SickLeaveHealthThreshold - member.Health
                : Math.Max(member.Fatigue - balance.PersonnelIllnessFatigue,
                    balance.PersonnelIllnessMental - member.Mental);
            if (illnessRisk >= 0 && (!IsCompany || CanRequestSpecialLeave(member)))
            {
                int illnessSeverity = 10 + illnessRisk;
                if (illnessSeverity > severity)
                {
                    severity = illnessSeverity;
                    kind = PersonnelRequestKind.Illness;
                }
            }

            bool leaveFree = CanScheduleLeave(member) && (!IsCompany || AnnualLeaveRemaining(member) > 0);
            if (kind == PersonnelRequestKind.None && leaveFree &&
                (member.Fatigue >= balance.PersonnelVacationFatigue ||
                member.Mental <= balance.PersonnelVacationMental))
            {
                int vacationSeverity = 5 + Math.Max(
                    member.Fatigue - balance.PersonnelVacationFatigue,
                    balance.PersonnelVacationMental - member.Mental);
                if (vacationSeverity > severity)
                {
                    severity = vacationSeverity;
                    kind = PersonnelRequestKind.Vacation;
                }
            }

            int salaryIncrease = Math.Max(1, balance.PersonnelSalaryIncrease);
            int salaryMilestone = balance.PersonnelSalaryExperienceStep *
                (1 + Math.Max(0, member.SalaryAdjustment) / salaryIncrease);
            if (kind == PersonnelRequestKind.None && member.Experience >= salaryMilestone)
            {
                int salarySeverity = 5 + (member.Experience - salaryMilestone) / 2;
                if (salarySeverity > severity)
                {
                    severity = salarySeverity;
                    kind = PersonnelRequestKind.SalaryIncrease;
                }
            }
            return kind;
        }

        private static string PersonnelRequestBody(CrewMember member, PersonnelRequestKind kind)
        {
            switch (kind)
            {
                case PersonnelRequestKind.JobChange:
                    return $"{member.Name}이 외부 제안과 현재 근무 조건 사이에서 고민하고 있습니다. " +
                           "잔류 조건을 승인하지 않으면 팀을 떠납니다.";
                case PersonnelRequestKind.Illness:
                    return $"{member.Name}이 건강 악화를 알리고 치료와 병가를 요청했습니다. " +
                           "거절하면 상태가 악화되어 더 긴 업무 공백이 발생합니다.";
                case PersonnelRequestKind.Vacation:
                    return $"{member.Name}이 사전에 휴가 일정을 협의하고 싶어 합니다. " +
                           "승인하면 며칠 뒤 계획된 휴가가 시작됩니다.";
                case PersonnelRequestKind.FamilyEvent:
                    return $"{member.Name}이 가족 경조사(결혼·상례 등)로 3일의 특별휴가를 요청했습니다. 연차 잔여분은 차감하지 않습니다.";
                default:
                    return $"{member.Name}이 성과와 책임 범위를 근거로 연봉 인상을 요청했습니다. " +
                           "승인한 인상분은 다음 급여부터 반영됩니다.";
            }
        }

        private void DeliverProposalResults(DayReport report)
        {
            foreach (MailEvent mail in Mail.Where(item => item.IsProposal &&
                         item.ProposalStage == ProposalStage.Accepted && !item.Resolved &&
                         item.ArrivalDay <= Day).ToList())
            {
                WorkGroup work = Groups.FirstOrDefault(group => group.Id == mail.TargetWorkId);
                if (work == null || !work.AwaitingAcceptance)
                {
                    mail.Resolved = true;
                    continue;
                }
                if (Resources < work.ProposalCostCredits)
                {
                    work.State = WorkState.Failed;
                    foreach (WorkTask task in Tasks.Where(candidate => candidate.GroupId == work.Id))
                        task.State = TaskState.Failed;
                    mail.Subject = $"예산 부족으로 승인 취소: {work.Name}";
                    mail.Body = $"필요 투자비 자원 {work.ProposalCostCredits}를 확보하지 못해 프로젝트 편입이 취소되었습니다.";
                    mail.ProposalStage = ProposalStage.Declined;
                    mail.Resolved = true;
                    report.Lines.Add($"제안 승인 취소: {work.Name} / 예산 부족");
                    continue;
                }
                ChangeFunds(-work.ProposalCostCredits, "프로젝트 착수비");
                work.SoftDeadline = Day + Math.Max(1, work.ProposalSoftDurationDays);
                work.HardDeadline = Day + Math.Max(work.ProposalSoftDurationDays + 1,
                    work.ProposalHardDurationDays);
                work.AwaitingAcceptance = false;
                foreach (WorkTask task in Tasks.Where(candidate => candidate.GroupId == work.Id))
                    task.Deadline = work.HardDeadline;
                mail.Resolved = true;
                report.Lines.Add($"제안 승인 및 편입: {work.Name} / 투자비 -{work.ProposalCostCredits}");
            }
        }

        public bool SendForMedicalCheckup(int crewIndex)
        {
            if (crewIndex < 0 || crewIndex >= Crew.Count || IsLost) return false;
            bool regular = IsRegularCheckupDay(Day);
            CrewMember member = Crew[crewIndex];
            if (member.Departed) return false;
            foreach (MedicalResult result in PendingMedicalResults)
                if (result.CrewIndex == crewIndex && result.ExamDay == Day) return false;
            if (!regular)
            {
                if (Resources < balance.UnscheduledCheckupResourceCost) return false;
                ChangeFunds(-balance.UnscheduledCheckupResourceCost, "검진 비용");
                member.MedicalLeaveDay = Day;
            }
            else member.MedicalHalfDay = Day;
            RecordMedicalResult(crewIndex);
            member.History.Add($"{Date(Day)}: {(regular ? "정기" : "일정 외")} 검진 예약");
            return true;
        }

        public int SendAllForMedicalCheckup()
        {
            int sent = 0;
            for (int i = 0; i < Crew.Count; i++)
                if (SendForMedicalCheckup(i)) sent++;
            return sent;
        }

        private void RecordMedicalResult(int crewIndex)
        {
            foreach (MedicalResult result in PendingMedicalResults)
                if (result.CrewIndex == crewIndex && result.ExamDay == Day) return;
            CrewMember member = Crew[crewIndex];
            var next = new MedicalResult[PendingMedicalResults.Length + 1];
            for (int i = 0; i < PendingMedicalResults.Length; i++) next[i] = PendingMedicalResults[i];
            next[next.Length - 1] = new MedicalResult
            {
                CrewIndex = crewIndex,
                ExamDay = Day,
                DeliveryDay = Day + 7 - (int)CurrentWeekday,
                Health = Math.Max(0, 100 - member.InjuryDays * 20),
                Fatigue = member.Fatigue,
                Mental = member.Mental,
                Trust = member.Trust
            };
            PendingMedicalResults = next;
        }

        private void DeliverMedicalResults()
        {
            int dueCount = 0;
            foreach (MedicalResult result in PendingMedicalResults)
                if (result.DeliveryDay <= Day) dueCount++;
            if (dueCount == 0) return;
            var due = new MedicalResult[dueCount];
            var remaining = new MedicalResult[PendingMedicalResults.Length - dueCount];
            int dueIndex = 0;
            int remainingIndex = 0;
            foreach (MedicalResult result in PendingMedicalResults)
                if (result.DeliveryDay <= Day) due[dueIndex++] = result;
                else remaining[remainingIndex++] = result;
            Mail.Add(new MailEvent
            {
                Id = $"medical-{Day}", ArrivalDay = Day, From = "의료지원실",
                Subject = $"주간 검진 결과 · {Date(Day)}",
                Body = $"작업자 {due.Length}명의 검진 결과가 도착했습니다.",
                Instruction = "검진 파일 다운로드를 눌러 작업자 파일을 갱신하세요.",
                Risk = RiskLevel.Low, IsMedicalReport = true, MedicalResults = due
            });
            PendingMedicalResults = remaining;
        }

        public OperationsReport BuildReport() => new OperationsReport
        {
            Complete = Tasks.Count(task => task.State == TaskState.Complete),
            Active = Tasks.Count(task => task.State == TaskState.Active),
            Available = Tasks.Count(task => task.State == TaskState.Available),
            Locked = Tasks.Count(task => task.State == TaskState.Locked),
            Delayed = Tasks.Count(task => ParentWork(task)?.SoftDeadlineMissed == true &&
                                          task.State != TaskState.Complete),
            HighRisk = Tasks.Count(task => EffectiveRisk(task) == RiskLevel.High &&
                                           task.State != TaskState.Complete),
            OverloadedCrew = Crew.Count(member => member.Fatigue >= 55 || member.InjuryDays > 0)
        };

        public int CurrentBaseSalary(CrewMember member)
        {
            if (member == null || member.Departed) return 0;
            if (IsCompany && member.Representative && Company.AllowanceSet) return Company.RepresentativeAllowance;
            return (member.FoundingMember ? balance.BaseSalary / 2 : balance.BaseSalary) +
                   Math.Max(0, member.Experience) / balance.ExperiencePerSalaryIncrease *
                   balance.SalaryIncrease + Math.Max(0, member.SalaryAdjustment);
        }

        public int TotalPayroll()
        {
            int total = 0;
            foreach (CrewMember member in Crew) total += CurrentBaseSalary(member);
            return total;
        }

        private void ApplyPayroll(DayReport report)
        {
            if (IsCompany)
            {
                if (Day != NextPayrollDay) return;
                if (Company.MissedCount > 0)
                {
                    RecordCompanyEvent(MissedSummary);
                    Company.MissedCount = Company.MissedValue = 0;
                }
                SettleCompanyAccounts();
            }
            else if (Day % balance.PayrollIntervalDays != 0) return;
            int payroll = TotalPayroll();
            ChangeFunds(-payroll, "급여");
            report.Lines.Add(IsCompany ? $"급여 지급: 월 지급액 합계 {Woon(payroll)}" : $"급여 지급: 월 지급액 합계 -{payroll}자원");
            foreach (CrewMember member in Crew)
                if (!member.Departed)
                    member.History.Add(member.Representative
                        ? $"{Date(Day)} 대표 수당 {Woon(CurrentBaseSalary(member))} 지급"
                        : $"{Date(Day)}: 기본급 {CurrentBaseSalary(member)} 지급");
        }

        public RiskLevel EffectiveRisk(WorkTask task)
        {
            WorkGroup work = ParentWork(task);
            if (work?.Id == PlanningWorkId) return task.Risk;
            if (work?.SoftDeadlineMissed == true ||
                work != null && !work.PortfolioTarget && work.HardDeadline - Day <= 2 && task.State != TaskState.Complete)
                return RiskLevel.High;
            if (task.AssignedCharacter >= 0 && Crew[task.AssignedCharacter].Fatigue >= 55)
                return RiskLevel.High;
            return task.Risk;
        }

        public TaskCostPreview BuildCostPreview(WorkTask task, int crewIndex = -1)
        {
            if (task == null) throw new ArgumentNullException(nameof(task));
            bool hasWorker = crewIndex >= 0 && crewIndex < Crew.Count;
            bool matched = hasWorker && Crew[crewIndex].Specialty == task.RequiredRole;
            int primaryFatigue = matched ? balance.MatchingFatigue : balance.MismatchedFatigue;
            if (ParentWork(task)?.InBreach == true) primaryFatigue += 5;
            if (ParentWork(task)?.SoftDeadlineMissed == true)
                primaryFatigue += balance.SoftDeadlineFatigue;
            bool changesActiveOwner = task.AssignedCharacter >= 0 &&
                                      task.AssignedCharacter != crewIndex &&
                                      task.Progress > 0f;
            return new TaskCostPreview
            {
                RemainingDays = task.RemainingWork,
                AdditionalContextDays = changesActiveOwner
                    ? InterruptionAndResumptionCostDays
                    : 0f,
                PrimaryFatigue = primaryFatigue,
                ParallelFatigue = primaryFatigue + balance.ParallelFatigue,
                CanRunInParallel = hasWorker && ParentWork(task)?.InBreach != true && !OnEmergencyDuty(crewIndex),
                CompetencyMultiplier = hasWorker
                    ? AssignmentEfficiencyMultiplier(Crew[crewIndex], task) : 1f
            };
        }

        public TaskScheduleEstimate EstimateSchedule(string taskId, int crewIndex)
        {
            WorkTask task = Tasks.FirstOrDefault(candidate => candidate.Id == taskId);
            if (task == null || crewIndex < 0 || crewIndex >= Crew.Count) return null;

            float expectedOutput = ExpectedDailyOutput(task, crewIndex);
            float handoverWork = task.AssignedCharacter >= 0 &&
                                 task.AssignedCharacter != crewIndex &&
                                 task.Progress > 0f &&
                                 task.State != TaskState.Complete
                ? InterruptionAndResumptionCostDays
                : 0f;
            float estimatedWork = task.RemainingWork + handoverWork;
            int duration = task.State == TaskState.Complete
                ? 0
                : CeilPositive(estimatedWork / expectedOutput);
            int startDay = Math.Max(Day, task.StageOpenDay);
            bool rolling = false;
            bool dependencyDelay = ApplyDependencyStart(task, ref startDay, ref rolling, 0);

            bool workerDelay = false;
            WorkTask current = task.IsParallelAssignment ? null : Tasks.FirstOrDefault(candidate =>
                candidate != task &&
                candidate.AssignedCharacter == crewIndex &&
                !candidate.IsParallelAssignment &&
                candidate.State != TaskState.Complete &&
                candidate.State != TaskState.Failed);
            if (current != null)
            {
                workerDelay = true;
                int currentCompletion = EstimateAssignedCompletion(current, 0);
                if (currentCompletion > 0)
                    startDay = Math.Max(startDay, currentCompletion + 1);
                else
                {
                    startDay = Math.Max(startDay, Day + 1);
                    rolling = true;
                }
            }

            CrewMember worker = Crew[crewIndex];
            if (worker.InjuryDays > 0)
            {
                workerDelay = true;
                startDay = Math.Max(startDay, Day + worker.InjuryDays);
            }
            if (worker.RestScheduled)
            {
                workerDelay = true;
                startDay = Math.Max(startDay, Day + 1);
            }

            string reason = rolling
                ? "막고 있는 일정의 담당자 또는 예상 완료일이 없어 내일로 순연"
                : dependencyDelay && workerDelay
                    ? "선행 일정과 담당자 기존 작업이 모두 끝난 뒤 시작"
                    : dependencyDelay
                        ? "선행 일정이 끝난 뒤 시작"
                        : workerDelay
                            ? "담당자의 기존 일정이 끝난 뒤 시작"
                            : "담당자가 비어 있어 즉시 시작";
            return new TaskScheduleEstimate
            {
                WorkerIndex = crewIndex,
                ExpectedDailyOutput = expectedOutput,
                EstimatedWork = estimatedWork,
                DurationDays = duration,
                StartDay = task.State == TaskState.Complete ? task.CompletedDay : startDay,
                CompletionDay = task.State == TaskState.Complete
                    ? task.CompletedDay
                    : startDay + Math.Max(0, duration - 1),
                RollingStart = rolling,
                StartReason = reason
            };
        }

        public TaskScheduleEstimate EstimatePreviewSchedule(string taskId)
        {
            WorkTask task = Tasks.FirstOrDefault(candidate => candidate.Id == taskId);
            if (task == null) return null;
            if (task.State == TaskState.Complete)
                return new TaskScheduleEstimate
                {
                    WorkerIndex = task.LastWorker,
                    ExpectedDailyOutput = 1f,
                    EstimatedWork = 0f,
                    DurationDays = 0,
                    StartDay = task.StartedDay,
                    CompletionDay = task.CompletedDay,
                    StartReason = "완료된 실제 일정"
                };
            if (task.AssignedCharacter >= 0 && task.AssignedCharacter < Crew.Count)
                return EstimateSchedule(task.Id, task.AssignedCharacter);

            int workerIndex = task.ScheduledWorker >= 0 && task.ScheduledWorker < Crew.Count
                ? task.ScheduledWorker
                : -1;
            float output = workerIndex >= 0 ? ExpectedDailyOutput(task, workerIndex) : 1f;
            int startDay = Math.Max(Math.Max(Day, task.StageOpenDay), task.ScheduledDay);
            bool rolling = false;
            bool dependencyDelay = ApplyPreviewDependencyStart(task, ref startDay, ref rolling, 0);
            if (workerIndex >= 0)
            {
                WorkTask current = Tasks.FirstOrDefault(candidate =>
                    candidate.AssignedCharacter == workerIndex &&
                    !candidate.IsParallelAssignment &&
                    candidate.State != TaskState.Complete &&
                    candidate.State != TaskState.Failed);
                if (current != null)
                {
                    int completion = EstimatePreviewCompletion(current, 1);
                    if (completion > 0) startDay = Math.Max(startDay, completion + 1);
                    else
                    {
                        startDay = Math.Max(startDay, Day + 1);
                        rolling = true;
                    }
                }
            }

            int duration = CeilPositive(task.RemainingWork / output);
            return new TaskScheduleEstimate
            {
                WorkerIndex = workerIndex,
                ExpectedDailyOutput = output,
                EstimatedWork = task.RemainingWork,
                DurationDays = duration,
                StartDay = startDay,
                CompletionDay = startDay + Math.Max(0, duration - 1),
                RollingStart = rolling,
                StartReason = workerIndex >= 0
                    ? dependencyDelay
                        ? "예약 담당자와 선행 일정 기준 미리보기"
                        : "예약 담당자의 시작일 기준 미리보기"
                    : dependencyDelay
                        ? "미배정 · 1일 산출량 기준으로 선행 일정 뒤에 배치"
                        : "미배정 · 1일 산출량 기준 미리보기"
            };
        }

        public string SpecialLeaveImpact(MailEvent request, out bool hard)
        {
            int days = request.PersonnelKind == PersonnelRequestKind.Illness ? balance.PersonnelSickLeaveDays : 3;
            return LeaveImpact(request.PersonnelCrewIndex, Day, days, false, out _, out hard);
        }

        public string LeaveImpact(int worker, int start, int days, bool annual, out string firstTask, out bool hard)
        {
            firstTask = null;
            hard = false;
            if (!IsCompany || worker < 0 || worker >= Crew.Count || days <= 0) return "";
            TaskScheduleEstimate[] before = BuildPrioritySchedule();
            TaskScheduleEstimate[] after = PriorityCalendar(before, worker, start, days, annual);
            string warning = "";
            foreach (WorkGroup work in Groups)
            {
                if (!IsWorkVisible(work) || work.State == WorkState.Complete || work.State == WorkState.Failed ||
                    work.PortfolioTarget || work.SoftDeadline <= 0) continue;
                int previous = 0, projected = 0;
                string critical = null;
                foreach (WorkTask task in Tasks)
                {
                    if (task.GroupId != work.Id || !task.Required || task.State == TaskState.Complete) continue;
                    TaskScheduleEstimate old = FindPriorityEstimate(before, before.Length, task.Id);
                    TaskScheduleEstimate next = FindPriorityEstimate(after, after.Length, task.Id);
                    if (old == null || next == null) continue;
                    previous = Math.Max(previous, old.CompletionDay);
                    if (next.CompletionDay <= projected) continue;
                    projected = next.CompletionDay;
                    critical = task.Id;
                }
                if (projected <= previous || projected <= work.SoftDeadline) continue;
                bool severe = work.HardDeadline > 0 && projected > work.HardDeadline;
                if (firstTask == null || (severe && !hard)) firstTask = critical;
                hard |= severe;
                warning += work.Name + " · " + Date(previous) + " → " + Date(projected) + " (+" + (projected - previous) +
                    "일)\n소프트 마감 " + Date(work.SoftDeadline) + " · " + (projected - work.SoftDeadline) +
                    "일 초과 / 하드 마감 " + Date(work.HardDeadline) +
                    (severe ? " · " + (projected - work.HardDeadline) + "일 초과" : "") + "\n\n";
            }
            return warning;
        }

        private int LeaveEnd(int start, int days, bool annual)
        {
            while (days > 0)
            {
                if (!annual || !IsDayOff(start)) days--;
                start++;
            }
            return start;
        }

        public TaskScheduleEstimate[] BuildPrioritySchedule() => PriorityCalendar(null, -1, 0, 0, false);

        private TaskScheduleEstimate[] PriorityCalendar(TaskScheduleEstimate[] baseline, int leaveWorker,
            int leaveStart, int leaveDays, bool annual, bool preview = false)
        {
            // Compare the same staffing plan twice. Only the worker's calendar changes.
            void ApplyCalendar(WorkTask task, TaskScheduleEstimate estimate)
            {
                if (!IsCompany || estimate.WorkerIndex < 0) return;
                int index = estimate.WorkerIndex;
                CrewMember member = Crew[index];
                int free = Math.Max(Day + member.InjuryDays, LeaveEnd(Day, member.PersonalLeaveDays,
                    member.ActiveAbsenceKind == PersonnelRequestKind.Vacation));
                if (index == leaveWorker && !annual) free = Math.Max(free, leaveStart + leaveDays);
                int start = index == leaveWorker && annual ? leaveStart : member.PlannedLeaveStartDay;
                int length = index == leaveWorker && annual ? leaveDays :
                    member.PlannedLeaveDays > 0 ? member.PlannedLeaveDays : VacationDays;
                if (start > 0)
                {
                    start = Math.Max(free, start);
                    while (IsDayOff(start)) start++;
                }
                int until = start > 0 ? LeaveEnd(start, length, true) : 0;
                int day = Math.Max(estimate.StartDay, free);
                int remaining = Math.Max(1, estimate.DurationDays);
                bool allOut = ParentWork(task)?.AllOut == true;
                while (remaining > 0)
                {
                    bool weekend = IsDayOff(day);
                    if (!IsCompanyHoliday(day) && (!weekend || allOut || ExecutiveWeekend(member, day)) && !(day >= start && day < until))
                    {
                        if (remaining == estimate.DurationDays) estimate.StartDay = day;
                        remaining--;
                    }
                    day++;
                }
                estimate.CompletionDay = day - 1;
            }
            var estimates = new TaskScheduleEstimate[Tasks.Count];
            int estimateCount = 0;
            var workerFreeDay = new int[Crew.Count];
            for (int worker = 0; worker < workerFreeDay.Length; worker++)
                workerFreeDay[worker] = Day;

            foreach (WorkTask task in Tasks.Where(candidate => candidate.State == TaskState.Complete))
                estimates[estimateCount++] = new TaskScheduleEstimate
                {
                    TaskId = task.Id,
                    WorkerIndex = task.LastWorker,
                    StartDay = task.StartedDay,
                    CompletionDay = task.CompletedDay,
                    StartReason = "완료된 실제 일정"
                };

            // A parallel successor may already have an owner before its prerequisite finishes.
            bool WaitsForDependency(WorkTask task)
            {
                if (!IsCompany || !task.IsParallelAssignment) return false;
                string[] predecessors = ParentWork(task)?.PredecessorIds;
                return !string.IsNullOrEmpty(task.PrerequisiteId) ||
                    (predecessors != null && predecessors.Length > 0);
            }
            foreach (WorkTask task in Tasks.Where(candidate => candidate.AssignedCharacter >= 0 &&
                         candidate.State != TaskState.Complete && candidate.State != TaskState.Failed &&
                         !WaitsForDependency(candidate)))
            {
                int worker = task.AssignedCharacter;
                TaskScheduleEstimate estimate = EstimateSchedule(task.Id, worker);
                if (estimate == null) continue;
                estimate.TaskId = task.Id;
                ApplyCalendar(task, estimate);
                // Show the live finish, but release capacity early only on actual completion.
                if (IsCompany)
                {
                    if (!preview && baseline == null)
                    {
                        int actualStart = task.StartedDay > 0 ? task.StartedDay : Day;
                        if (actualStart >= task.ForecastStart)
                            task.ReservedThrough = Math.Max(task.ReservedThrough, task.ForecastEnd);
                        task.ReservedThrough = Math.Max(task.ReservedThrough, estimate.CompletionDay);
                    }
                    estimate.ReservedThrough = task.ReservedThrough;
                }
                estimates[estimateCount++] = estimate;
                if (!task.IsParallelAssignment)
                    workerFreeDay[worker] = Math.Max(workerFreeDay[worker], estimate.SuccessorStart);
            }

            List<WorkTask> pending = Tasks.Where(task => (task.AssignedCharacter < 0 || WaitsForDependency(task)) &&
                    task.State != TaskState.Complete && task.State != TaskState.Failed &&
                    IsWorkVisible(ParentWork(task)))
                .OrderBy(task => ParentWork(task)?.Priority ?? int.MaxValue)
                .ThenBy(task => task.Id).ToList();
            // Allocate today's ready work before reserving capacity for later stages.
            bool readyOnly = IsCompany;
            int safety = pending.Count + 1;
            while (pending.Count > 0 && safety-- > 0)
            {
                bool plannedAny = false;
                foreach (WorkTask task in pending.ToList())
                {
                    if (readyOnly && (task.StageOpenDay > Day || task.ScheduledDay > Day ||
                        !AutomaticDependenciesComplete(task))) continue;
                    int dependencyDay;
                    if (!TryPriorityDependencyDay(task, estimates, estimateCount, out dependencyDay)) continue;
                    int worker = task.AssignedCharacter >= 0 ? task.AssignedCharacter :
                        baseline == null ? PriorityScheduleWorker(task, workerFreeDay)
                        : FindPriorityEstimate(baseline, baseline.Length, task.Id)?.WorkerIndex ?? -1;
                    // Previewing leave must not overwrite the committed staffing forecast.
                    float output;
                    if (IsCompany && worker >= 0 && task.ForecastOutput > 0 &&
                        EmployeeId(worker) == task.ForecastEmployeeId)
                        output = task.ForecastOutput;
                    else
                    {
                        output = worker >= 0 ? ExpectedDailyOutput(task, worker) : 1f;
                        if (!preview && IsCompany && baseline == null)
                        {
                            task.ForecastEmployeeId = EmployeeId(worker);
                            task.ForecastOutput = output;
                        }
                    }
                    int start = Math.Max(Math.Max(Day, task.StageOpenDay), dependencyDay);
                    if (task.ScheduledDay > 0) start = Math.Max(start, task.ScheduledDay);
                    if (worker >= 0 && !task.IsParallelAssignment) start = Math.Max(start, workerFreeDay[worker]);
                    int duration = CeilPositive(task.RemainingWork / output);
                    int completion = start + Math.Max(0, duration - 1);
                    estimates[estimateCount++] = new TaskScheduleEstimate
                    {
                        TaskId = task.Id,
                        WorkerIndex = worker,
                        ExpectedDailyOutput = output,
                        EstimatedWork = task.RemainingWork,
                        DurationDays = duration,
                        StartDay = start,
                        CompletionDay = completion,
                        StartReason = "작업 우선순위와 인력 가용일 기준 예상"
                    };
                    TaskScheduleEstimate planned = estimates[estimateCount - 1];
                    ApplyCalendar(task, planned);
                    // Carry this finish into the first active forecast, unless pulled forward.
                    if (!preview && IsCompany && baseline == null)
                    {
                        task.ForecastStart = planned.StartDay;
                        task.ForecastEnd = planned.CompletionDay;
                    }
                    if (worker >= 0 && !task.IsParallelAssignment) workerFreeDay[worker] = planned.CompletionDay + 1;
                    pending.Remove(task);
                    plannedAny = true;
                }
                if (!readyOnly && !plannedAny) break;
                readyOnly = false;
            }

            foreach (WorkTask task in pending)
            {
                TaskScheduleEstimate fallback = EstimatePreviewSchedule(task.Id);
                if (fallback == null) continue;
                fallback.TaskId = task.Id;
                estimates[estimateCount++] = fallback;
            }
            if (estimateCount == estimates.Length) return estimates;

            var compactEstimates = new TaskScheduleEstimate[estimateCount];
            for (int index = 0; index < estimateCount; index++)
                compactEstimates[index] = estimates[index];
            return compactEstimates;
        }

        private bool TryPriorityDependencyDay(
            WorkTask task, TaskScheduleEstimate[] estimates, int estimateCount, out int dependencyDay)
        {
            dependencyDay = Day;
            if (task.IntegrationGate)
                foreach (WorkTask branch in Tasks)
                {
                    if (branch.GroupId != task.GroupId || branch == task || branch.State == TaskState.Complete) continue;
                    var finish = FindPriorityEstimate(estimates, estimateCount, branch.Id);
                    if (finish == null) return false;
                    dependencyDay = Math.Max(dependencyDay, finish.SuccessorStart);
                }
            if (!string.IsNullOrEmpty(task.PrerequisiteId))
            {
                WorkTask blocker = Tasks.FirstOrDefault(item => item.Id == task.PrerequisiteId);
                if (blocker != null && blocker.State != TaskState.Complete)
                {
                    TaskScheduleEstimate estimate = FindPriorityEstimate(estimates, estimateCount, blocker.Id);
                    if (estimate == null) return false;
                    dependencyDay = Math.Max(dependencyDay, estimate.SuccessorStart);
                }
            }
            WorkGroup group = ParentWork(task);
            if (group?.PredecessorIds == null) return true;
            foreach (string predecessorId in group.PredecessorIds)
            {
                WorkGroup predecessor = Groups.FirstOrDefault(item => item.Id == predecessorId);
                if (predecessor == null || predecessor.State == WorkState.Complete) continue;
                foreach (WorkTask blocker in Tasks.Where(item => item.GroupId == predecessorId &&
                             item.Required && item.State != TaskState.Complete))
                {
                    TaskScheduleEstimate estimate = FindPriorityEstimate(estimates, estimateCount, blocker.Id);
                    if (estimate == null) return false;
                    dependencyDay = Math.Max(dependencyDay, estimate.SuccessorStart);
                }
            }
            return true;
        }

        internal static TaskScheduleEstimate FindPriorityEstimate(
            TaskScheduleEstimate[] estimates, int count, string taskId)
        {
            for (int index = 0; index < count; index++)
                if (estimates[index]?.TaskId == taskId) return estimates[index];
            return null;
        }

        private int PriorityScheduleWorker(WorkTask task, int[] workerFreeDay)
        {
            if (task.ScheduledWorker >= 0 && task.ScheduledWorker < Crew.Count)
                return task.ScheduledWorker;
            int planned = EmployeeIndex(task.ForecastEmployeeId);
            // A ready handoff can use an idle colleague even if the cached forecast
            // still points at someone working on a different project.
            if (IsCompany && planned >= 0 && workerFreeDay[planned] > Day &&
                task.State == TaskState.Available && task.ScheduledDay <= 0 &&
                AutomaticDependenciesComplete(task))
            {
                int available = PreviewAutomaticAssignee(task.Id, out _);
                if (available >= 0 && workerFreeDay[available] <= Day) return available;
            }
            if (IsCompany && planned >= 0 && !Crew[planned].Departed && !Crew[planned].ManagementOnly &&
                CrewPolicy(planned).Mode != CrewOperatingMode.Recovery) return planned;
            AssignmentRule rule = AssignmentRules.FirstOrDefault(candidate => candidate.Matches(task));
            if (rule != null)
            {
                int learned = Crew.FindIndex(member => member.Name == rule.CrewName);
                if (learned >= 0 && learned < Crew.Count && IsStaffingCandidate(task, learned)) return learned;
            }
            if (!CompetencyAutoAssignment && !Delegated(task.RequiredRole) && ParentWork(task)?.InBreach != true) return -1;
            int earliest = int.MaxValue;
            for (int worker = 0; worker < Crew.Count; worker++)
                if (IsStaffingCandidate(task, worker)) earliest = Math.Min(earliest, workerFreeDay[worker]);
            int best = -1;
            float bestScore = float.MinValue;
            for (int worker = 0; worker < Crew.Count; worker++)
            {
                if (!IsStaffingCandidate(task, worker) || workerFreeDay[worker] != earliest) continue;
                float multiplier = CompetencyOutputMultiplier(Crew[worker], task);
                float score = StaffingScore(task, worker, multiplier, ParentWork(task)?.Urgent == true);
                if (score < bestScore - .001f) continue;
                best = worker;
                bestScore = score;
            }
            return best;
        }

        private float ExpectedDailyOutput(WorkTask task, int crewIndex)
        {
            int lowChance;
            int highChance;
            OutputChances(Crew[crewIndex].Fatigue, out lowChance, out highChance);
            ApplySuccessChanceModifier(ref lowChance, highChance);
            float regularChance = 100 - lowChance - highChance;
            float expectedMultiplier =
                lowChance * balance.LowOutputMultiplier / 100f +
                regularChance / 100f +
                highChance * balance.HighOutputMultiplier / 100f;
            float dailyOutput = Crew[crewIndex].DailyOutput > 0f ? Crew[crewIndex].DailyOutput : 1f;
            float output = dailyOutput * balance.PrimaryProgressDays *
                           AssignmentEfficiencyMultiplier(Crew[crewIndex], task) *
                           RelationshipEfficiencyMultiplier(task, crewIndex) * expectedMultiplier;
            if (ParentWork(task)?.InBreach == true) output *= 1.3f;
            return output > .001f ? output : .001f;
        }

        public float AssignmentEfficiencyMultiplier(string taskId, int crewIndex)
        {
            WorkTask task = Tasks.FirstOrDefault(candidate => candidate.Id == taskId);
            return task == null || crewIndex < 0 || crewIndex >= Crew.Count
                ? 0f
                : AssignmentEfficiencyMultiplier(Crew[crewIndex], task);
        }

        public int AssignmentDissatisfactionGain(string taskId, int crewIndex, bool parallel)
        {
            WorkTask task = Tasks.FirstOrDefault(candidate => candidate.Id == taskId);
            return task == null || crewIndex < 0 || crewIndex >= Crew.Count
                ? 0
                : AssignmentDissatisfactionGain(Crew[crewIndex], task, parallel);
        }

        public float RelationshipEfficiencyMultiplier(string taskId, int crewIndex)
        {
            WorkTask task = Tasks.FirstOrDefault(candidate => candidate.Id == taskId);
            return task == null ? 1f : RelationshipEfficiencyMultiplier(task, crewIndex);
        }

        private float RelationshipEfficiencyMultiplier(WorkTask task, int crewIndex)
        {
            if (task == null || crewIndex < 0 || crewIndex >= Crew.Count) return 1f;
            int teamworkTotal = 0;
            int collaboratorCount = 0;
            for (int other = 0; other < Crew.Count; other++)
            {
                if (other == crewIndex || Crew[other].Departed ||
                    !IsCrewCollaboratingOnGroup(task.GroupId, other, task.Id)) continue;
                teamworkTotal += Teamwork(crewIndex, other);
                collaboratorCount++;
            }
            if (collaboratorCount == 0) return 1f;
            float teamwork = teamworkTotal / (float)collaboratorCount;
            if (teamwork <= 50f)
                return 1f - (1f - balance.RelationshipMinimumEfficiency) * (50f - teamwork) / 50f;
            return 1f + (balance.RelationshipMaximumEfficiency - 1f) * (teamwork - 50f) / 50f;
        }

        private bool IsCrewCollaboratingOnGroup(string groupId, int crewIndex, string exceptTaskId)
        {
            if (string.IsNullOrEmpty(groupId)) return false;
            foreach (WorkTask candidate in Tasks)
                if (candidate != null && candidate.Id != exceptTaskId && candidate.GroupId == groupId &&
                    candidate.State != TaskState.Complete && candidate.State != TaskState.Failed &&
                    (candidate.AssignedCharacter == crewIndex || candidate.PlannedCharacter == crewIndex))
                    return true;
            return false;
        }

        private float RelationshipStaffingPreference(WorkTask task, int crewIndex)
        {
            if (task == null || crewIndex < 0 || crewIndex >= Crew.Count) return 0f;
            float total = 0f;
            int count = 0;
            for (int other = 0; other < Crew.Count; other++)
            {
                if (other == crewIndex || !IsCrewCollaboratingOnGroup(task.GroupId, other, task.Id)) continue;
                total += (Affinity(crewIndex, other) - 50f) / 50f * .6f +
                         (Teamwork(crewIndex, other) - 50f) / 50f * .4f;
                count++;
            }
            return count == 0 ? 0f : total / count * balance.RelationshipStaffingScoreWeight;
        }

        private float AssignmentEfficiencyMultiplier(CrewMember member, WorkTask task)
        {
            float specialty = member.Specialty == task.RequiredRole ? 1f : .8f;
            float dissatisfaction = 1f - Math.Min(100, Math.Max(0, member.Dissatisfaction)) / 100f *
                balance.MaximumDissatisfactionEfficiencyPenalty;
            return CompetencyOutputMultiplier(member, task) * specialty * dissatisfaction;
        }

        private int AssignmentDissatisfactionGain(CrewMember member, WorkTask task, bool parallel)
        {
            int gain = member.Specialty == task.RequiredRole
                ? 0 : balance.SpecialtyMismatchDissatisfaction;
            if (task.RequiredCompetencies != null && member.Competencies != null)
                for (int index = 0; index < task.RequiredCompetencies.Length; index++)
                {
                    int competency = task.RequiredCompetencies[index];
                    int required = task.MinimumCompetencies != null &&
                                   index < task.MinimumCompetencies.Length
                        ? task.MinimumCompetencies[index] : 4;
                    int actual = competency >= 0 && competency < member.Competencies.Length
                        ? member.Competencies[competency] : CrewMember.MinimumCompetency;
                    gain += Math.Max(0, required - actual) * balance.CompetencyGapDissatisfaction;
                }
            if (parallel) gain += balance.ParallelDissatisfaction;
            return gain;
        }

        public static float CompetencyOutputMultiplier(CrewMember member, WorkTask task)
        {
            if (member?.Competencies == null || task?.RequiredCompetencies == null ||
                task.RequiredCompetencies.Length == 0) return 1f;
            if (task.MinimumCompetencies != null &&
                task.MinimumCompetencies.Length == task.RequiredCompetencies.Length)
            {
                float ratioTotal = 0f;
                for (int index = 0; index < task.RequiredCompetencies.Length; index++)
                {
                    int competency = task.RequiredCompetencies[index];
                    int score = competency >= 0 && competency < member.Competencies.Length
                        ? member.Competencies[competency] : CrewMember.MinimumCompetency;
                    int required = Math.Max(CrewMember.MinimumCompetency,
                        task.MinimumCompetencies[index]);
                    ratioTotal += score / (float)required;
                }
                return Math.Max(.4f, Math.Min(1.4f,
                    ratioTotal / task.RequiredCompetencies.Length));
            }
            int total = 0;
            bool allBelowStandard = true;
            foreach (int competency in task.RequiredCompetencies)
            {
                int score = competency >= 0 && competency < member.Competencies.Length
                    ? member.Competencies[competency]
                    : 0;
                total += score;
                if (score >= 4) allBelowStandard = false;
            }
            if (allBelowStandard) return .5f;
            return Math.Max(.5f, total / (4f * task.RequiredCompetencies.Length));
        }

        public void OutputChances(int fatigue, out int lowChance, out int highChance)
        {
            int clampedFatigue = Math.Max(0, Math.Min(100, fatigue));
            if (clampedFatigue <= 50)
            {
                lowChance = InterpolateChance(
                    balance.FreshLowOutputChance, balance.LowOutputChance, clampedFatigue, 50);
                highChance = InterpolateChance(
                    balance.FreshHighOutputChance, balance.HighOutputChance, clampedFatigue, 50);
                return;
            }

            int exhaustedWeight = clampedFatigue - 50;
            lowChance = InterpolateChance(
                balance.LowOutputChance, balance.ExhaustedLowOutputChance, exhaustedWeight, 50);
            highChance = InterpolateChance(
                balance.HighOutputChance, balance.ExhaustedHighOutputChance, exhaustedWeight, 50);
        }

        public void TaskOutputChances(
            WorkTask task, int fatigue, out int lowChance, out int highChance)
        {
            OutputChances(fatigue, out lowChance, out highChance);
            ApplySuccessChanceModifier(ref lowChance, highChance);
            if (task == null || string.IsNullOrEmpty(task.PrerequisiteId)) return;
            WorkTask prerequisite = Tasks.FirstOrDefault(candidate =>
                candidate.Id == task.PrerequisiteId);
            if (prerequisite == null || prerequisite.ForcedCompletionPenalty <= 0f) return;
            int shift = CeilPositive(prerequisite.ForcedCompletionPenalty * 100f *
                                     balance.ForcedCompletionOutcomePenaltyScale);
            highChance = Math.Max(0, highChance - shift);
            lowChance = Math.Min(100 - highChance, lowChance + shift);
        }

        private void ApplySuccessChanceModifier(ref int lowChance, int highChance)
        {
            lowChance = Math.Max(0, Math.Min(100 - highChance,
                lowChance - TaskSuccessChanceModifier));
        }

        private static int InterpolateChance(int start, int end, int weight, int range)
        {
            return (start * (range - weight) + end * weight + range / 2) / range;
        }

        private bool ApplyDependencyStart(WorkTask task, ref int startDay, ref bool rolling, int depth)
        {
            if (depth > Tasks.Count) return false;
            bool delayed = false;
            if (task.IntegrationGate)
                foreach (WorkTask other in Tasks)
                    if (other != task && other.GroupId == task.GroupId && other.Id != task.PrerequisiteId &&
                        other.State != TaskState.Complete)
                    {
                        delayed = true;
                        ApplyBlockerCompletion(other, ref startDay, ref rolling, depth + 1);
                    }
            if (!string.IsNullOrEmpty(task.PrerequisiteId))
            {
                WorkTask blocker = Tasks.FirstOrDefault(candidate => candidate.Id == task.PrerequisiteId);
                if (blocker != null && blocker.State != TaskState.Complete)
                {
                    delayed = true;
                    ApplyBlockerCompletion(blocker, ref startDay, ref rolling, depth + 1);
                }
            }

            WorkGroup group = ParentWork(task);
            if (group?.PredecessorIds == null) return delayed;
            foreach (string predecessorId in group.PredecessorIds)
            {
                WorkGroup predecessorGroup = Groups.FirstOrDefault(candidate => candidate.Id == predecessorId);
                if (predecessorGroup == null || predecessorGroup.State == WorkState.Complete) continue;
                delayed = true;
                foreach (WorkTask blocker in Tasks.Where(candidate =>
                             candidate.GroupId == predecessorId && candidate.Required &&
                             candidate.State != TaskState.Complete))
                    ApplyBlockerCompletion(blocker, ref startDay, ref rolling, depth + 1);
            }
            return delayed;
        }

        private void ApplyBlockerCompletion(WorkTask blocker, ref int startDay, ref bool rolling, int depth)
        {
            int completion = EstimatePreviewCompletion(blocker, depth);
            if (completion > 0)
                startDay = Math.Max(startDay, completion + 1);
            else
            {
                startDay = Math.Max(startDay, Day + 1);
                rolling = true;
            }
        }

        private bool ApplyPreviewDependencyStart(
            WorkTask task, ref int startDay, ref bool rolling, int depth)
        {
            if (depth > Tasks.Count)
            {
                rolling = true;
                startDay = Math.Max(startDay, Day + 1);
                return false;
            }

            bool delayed = false;
            if (task.IntegrationGate)
                foreach (WorkTask other in Tasks)
                    if (other != task && other.GroupId == task.GroupId && other.Id != task.PrerequisiteId &&
                        other.State != TaskState.Complete)
                    {
                        delayed = true;
                        ApplyBlockerCompletion(other, ref startDay, ref rolling, depth + 1);
                    }
            if (!string.IsNullOrEmpty(task.PrerequisiteId))
            {
                WorkTask blocker = Tasks.FirstOrDefault(candidate => candidate.Id == task.PrerequisiteId);
                if (blocker != null && blocker.State != TaskState.Complete)
                {
                    delayed = true;
                    int completion = EstimatePreviewCompletion(blocker, depth + 1);
                    if (completion > 0) startDay = Math.Max(startDay, completion + 1);
                    else
                    {
                        rolling = true;
                        startDay = Math.Max(startDay, Day + 1);
                    }
                }
            }

            WorkGroup group = ParentWork(task);
            if (group?.PredecessorIds == null) return delayed;
            foreach (string predecessorId in group.PredecessorIds)
            {
                WorkGroup predecessorGroup = Groups.FirstOrDefault(candidate => candidate.Id == predecessorId);
                if (predecessorGroup == null || predecessorGroup.State == WorkState.Complete) continue;
                delayed = true;
                foreach (WorkTask blocker in Tasks.Where(candidate =>
                             candidate.GroupId == predecessorId && candidate.Required &&
                             candidate.State != TaskState.Complete))
                {
                    int completion = EstimatePreviewCompletion(blocker, depth + 1);
                    if (completion > 0) startDay = Math.Max(startDay, completion + 1);
                    else
                    {
                        rolling = true;
                        startDay = Math.Max(startDay, Day + 1);
                    }
                }
            }
            return delayed;
        }

        private int EstimatePreviewCompletion(WorkTask task, int depth)
        {
            if (task.State == TaskState.Complete) return task.CompletedDay;
            if (depth > Tasks.Count) return 0;
            if (task.AssignedCharacter >= 0 && task.AssignedCharacter < Crew.Count)
                return EstimateAssignedCompletion(task, depth + 1);

            int workerIndex = task.ScheduledWorker >= 0 && task.ScheduledWorker < Crew.Count
                ? task.ScheduledWorker
                : -1;
            float output = workerIndex >= 0 ? ExpectedDailyOutput(task, workerIndex) : 1f;
            int startDay = Math.Max(Math.Max(Day, task.StageOpenDay), task.ScheduledDay);
            bool rolling = false;
            ApplyPreviewDependencyStart(task, ref startDay, ref rolling, depth + 1);
            if (rolling) return 0;
            int duration = CeilPositive(task.RemainingWork / output);
            return startDay + Math.Max(0, duration - 1);
        }

        private int EstimateAssignedCompletion(WorkTask task, int depth)
        {
            if (task.State == TaskState.Complete) return task.CompletedDay;
            if (task.AssignedCharacter < 0 || task.AssignedCharacter >= Crew.Count ||
                depth > Tasks.Count)
                return 0;

            int startDay = Math.Max(Day, task.StageOpenDay);
            bool rolling = false;
            ApplyDependencyStart(task, ref startDay, ref rolling, depth + 1);
            if (rolling) return 0;
            float output = ExpectedDailyOutput(task, task.AssignedCharacter);
            int duration = CeilPositive(task.RemainingWork / output);
            return startDay + Math.Max(0, duration - 1);
        }

        private static int CeilPositive(float value)
        {
            if (value <= 0f) return 0;
            int whole = (int)value;
            return value - whole > .001f ? whole + 1 : Math.Max(1, whole);
        }

        private StaffingPlan CreateDefaultStaffingPlan()
        {
            var charts = new RoleDepthChart[4];
            for (int roleIndex = 0; roleIndex < charts.Length; roleIndex++)
            {
                var order = new int[Crew.Count];
                int next = 0;
                for (int worker = 0; worker < Crew.Count; worker++)
                    if ((int)Crew[worker].Specialty == roleIndex) order[next++] = worker;
                for (int worker = 0; worker < Crew.Count; worker++)
                    if ((int)Crew[worker].Specialty != roleIndex) order[next++] = worker;
                charts[roleIndex] = new RoleDepthChart { Role = (WorkRole)roleIndex, CrewOrder = order };
            }
            var policies = new CrewOperatingPolicy[Crew.Count];
            for (int worker = 0; worker < Crew.Count; worker++)
                policies[worker] = new CrewOperatingPolicy
                {
                    CrewIndex = worker,
                    Mode = CrewOperatingMode.Starter,
                    FatigueLimit = 70
                };
            return new StaffingPlan
            {
                Style = OperationsStyle.Balanced,
                RoleDepthCharts = charts,
                CrewPolicies = policies
            };
        }

        private StaffingPlan NormalizeStaffingPlan(StaffingPlan plan)
        {
            if (plan == null || plan.RoleDepthCharts == null || plan.RoleDepthCharts.Length != 4 ||
                plan.CrewPolicies == null || plan.CrewPolicies.Length != Crew.Count)
                return CreateDefaultStaffingPlan();
            for (int role = 0; role < 4; role++)
            {
                RoleDepthChart chart = null;
                foreach (RoleDepthChart candidate in plan.RoleDepthCharts)
                    if ((int)candidate.Role == role) chart = candidate;
                if (chart == null || chart.CrewOrder == null || chart.CrewOrder.Length != Crew.Count)
                    return CreateDefaultStaffingPlan();
                var seen = new bool[Crew.Count];
                foreach (int worker in chart.CrewOrder)
                {
                    if (worker < 0 || worker >= Crew.Count || seen[worker]) return CreateDefaultStaffingPlan();
                    seen[worker] = true;
                }
            }
            for (int worker = 0; worker < Crew.Count; worker++)
            {
                CrewOperatingPolicy policy = null;
                foreach (CrewOperatingPolicy candidate in plan.CrewPolicies)
                    if (candidate.CrewIndex == worker) policy = candidate;
                if (policy == null) return CreateDefaultStaffingPlan();
                policy.FatigueLimit = Math.Max(40, Math.Min(95, policy.FatigueLimit));
            }
            return plan;
        }

        private void TryScoreStakeholderRequest(string requestId, DayReport report)
        {
            StakeholderRequestState state = StakeholderState(requestId);
            StakeholderRequestDefinition definition = StakeholderDefinition(requestId);
            if (state == null || definition == null || state.FitScore >= 0 ||
                !string.IsNullOrEmpty(state.PendingClarificationId)) return;
            WorkGroup group = Groups.FirstOrDefault(candidate => candidate.Id == state.WorkId);
            if (group == null || Day > group.HardDeadline) return;
            if (UsesCatalogPlanning(requestId))
            {
                foreach (WorkTask catalogTask in Tasks)
                    if (catalogTask.StakeholderRequestId == requestId && catalogTask.ScopeIncluded &&
                        catalogTask.State != TaskState.Complete) return;
                float catalogFit = CatalogPlanFit(requestId) * StakeholderCompletionQuality(requestId);
                if (Day > group.SoftDeadline) catalogFit *= definition.LateScoreMultiplier;
                CompleteStakeholderScore(state, definition, group,
                    Math.Max(0, Math.Min(100, (int)(catalogFit + .5f))),
                    "선택한 작업 범위와 확장 사양의 결과가 합산되었습니다.", report);
                return;
            }
            int taskCount = 0;
            float weightedFit = 0f;
            foreach (WorkTask task in Tasks)
            {
                if (task.StakeholderRequestId != requestId) continue;
                if (task.State != TaskState.Complete) return;
                StakeholderTaskDefinition taskDefinition = StakeholderTargetTaskDefinition(task);
                if (taskDefinition == null) return;
                taskCount++;
                int fit = IntentFit(task.SelectedIntentTags, taskDefinition.TargetIntentTags);
                float quality = 1f - Math.Max(0f, Math.Min(1f,
                    task.ForcedCompletionPenalty));
                weightedFit += fit * task.ContributionWeight / 100f * quality;
            }
            if (taskCount != 3) return;
            if (Day > group.SoftDeadline) weightedFit *= definition.LateScoreMultiplier;
            CompleteStakeholderScore(state, definition, group,
                Math.Max(0, Math.Min(100, (int)(weightedFit + .5f))),
                "가중치 60/30/10의 결과가 합산되었습니다.", report);
        }

        private float StakeholderCompletionQuality(string requestId)
        {
            float totalWeight = 0f;
            float qualityWeight = 0f;
            foreach (WorkTask task in Tasks)
            {
                if (task.StakeholderRequestId != requestId || !task.ScopeIncluded) continue;
                float weight = Math.Max(.001f, task.EffectiveRequiredWork);
                totalWeight += weight;
                qualityWeight += weight * (1f - Math.Max(0f, Math.Min(1f,
                    task.ForcedCompletionPenalty)));
            }
            return totalWeight <= 0f ? 1f : qualityWeight / totalWeight;
        }

        private void CompleteStakeholderScore(
            StakeholderRequestState state, StakeholderRequestDefinition definition,
            WorkGroup group, int score, string explanation, DayReport report)
        {
            state.FitScore = score;
            state.ScoredDay = Day;
            MailEvent source = Mail.FirstOrDefault(item => item.Id == state.MailId);
            if (source != null) source.Resolved = true;
            Mail.Add(new MailEvent
            {
                Id = "stakeholder-result-" + state.Id + "-" + Day,
                ArrivalDay = Day,
                From = definition.Stakeholder,
                Subject = $"납품 평가: {state.FitScore}점",
                Body = $"요청 산출물의 부합도는 {state.FitScore}/100입니다. {explanation}",
                Instruction = Day > group.SoftDeadline ? "소프트 마감 지연 감점 적용" : "기한 내 납품",
                Resolved = true,
                Read = false,
                StakeholderRequestId = state.Id
            });
            report?.Lines.Add($"스테이크홀더 부합도: {definition.Stakeholder} {state.FitScore}점");
            Log($"요청 납품 평가: {definition.Stakeholder} {state.FitScore}점");
            RefreshStates();
        }

        private static int IntentFit(string[] selected, string[] target)
        {
            if (target == null || target.Length == 0 || selected == null) return 0;
            int matches = 0;
            foreach (string expected in target)
            {
                bool matched = false;
                foreach (string actual in selected)
                    if (actual == expected) matched = true;
                if (matched) matches++;
            }
            return Math.Max(0, Math.Min(100, (int)(matches * 100f / target.Length + .5f)));
        }

        public int StakeholderTaskFit(string taskId)
        {
            WorkTask task = Tasks.FirstOrDefault(candidate => candidate.Id == taskId);
            StakeholderTaskDefinition definition = StakeholderTargetTaskDefinition(task);
            return task == null || definition == null
                ? 0 : IntentFit(task.SelectedIntentTags, definition.TargetIntentTags);
        }

        public CampaignSnapshot CreateSnapshot()
        {
            if (IsCompany)
            {
                SaveEmployeeReferences();
                Company.TaskRandomState = ((CompanyRandom)random).State;
                Company.ProposalRandomState = ((CompanyRandom)proposalRandom).State;
            }
            return new CampaignSnapshot
            {
            SchemaVersion = ProjectWSaveStore.CampaignSchema,
            Company = Company,
            Day = Day,
            Resources = Resources,
            Tasks = Tasks.ToArray(),
            Groups = Groups.ToArray(),
            Crew = Crew.ToArray(),
            Mail = Mail.ToArray(),
            PendingWeeklyFieldItems = pendingWeeklyFieldItems.ToArray(),
            Log = SystemLog.ToArray(),
            AssignmentRules = AssignmentRules.ToArray(),
            DiscoveredTaskWordIds = DiscoveredTaskWordIds.ToArray(),
            DiscoveredCrewTraitIds = DiscoveredCrewTraitIds.ToArray(),
            DiscoveredCrewTraitSources = DiscoveredCrewTraitSources.ToArray(),
            MidpointReviewIssued = MidpointReviewIssued,
            CompetencyAutoAssignment = CompetencyAutoAssignment,
            HasAutoAssignmentPreference = true,
            Crunch = false,
            ReadyMadeProposals = ReadyMadeProposals.ToArray(),
            NextProposalBatchDay = nextProposalBatchDay,
            NextReadyProposalId = nextReadyProposalId,
            PendingMedicalResults = PendingMedicalResults,
            ActiveCriticalEventId = ActiveCriticalEventId,
            ActiveCriticalNodeId = ActiveCriticalNodeId,
            ActiveCriticalNodeArrivalDay = ActiveCriticalNodeArrivalDay,
            TaskSuccessChanceModifier = TaskSuccessChanceModifier,
            StaffingPlan = StaffingPlan,
            StakeholderRequests = StakeholderRequests,
            NextPersonnelChallengeDay = nextPersonnelChallengeDay,
            Recruitments = Recruitments,
            CrewRelationships = CrewRelationships
            };
        }

        public bool Restore(CampaignSnapshot snapshot)
        {
            if (snapshot == null || snapshot.SchemaVersion != ProjectWSaveStore.CampaignSchema ||
                snapshot.Tasks == null || snapshot.Groups == null ||
                snapshot.Crew == null || snapshot.Mail == null) return false;
            if (IsCompany && snapshot.Company == null) return false;
            if (IsCompany)
            {
                Company = snapshot.Company;
                EnsureCompanyMarketState();
                // JsonUtility can deserialize a null inline DTO as an empty instance.
                // Only an authored opportunity ID represents an unresolved decision.
                if (Company.Pending != null && string.IsNullOrEmpty(Company.Pending.Id))
                    Company.Pending = null;
                ((CompanyRandom)random).State = Company.TaskRandomState;
                ((CompanyRandom)proposalRandom).State = Company.ProposalRandomState;
            }
            Day = Math.Max(1, snapshot.Day);
            if (IsCompany)
            {
                if (Company.RunStories == null || Company.RunStories.Length == 0) InitializeStoryPool();
                else EnsureStoryPeriod();
            }
            Resources = Math.Max(0, snapshot.Resources);
            Tasks.Clear(); Tasks.AddRange(snapshot.Tasks);
            Groups.Clear(); Groups.AddRange(snapshot.Groups);
            if (IsCompany)
            {
                RestoreClients();
                RestoreBusiness();
            }
            Crew.Clear();
            int restoredCrewCount = snapshot.Crew.Length;
            var restoredCrew = new CrewMember[restoredCrewCount];
            for (int i = 0; i < restoredCrewCount; i++) restoredCrew[i] = snapshot.Crew[i];
            Crew.AddRange(restoredCrew);
            for (int i = restoredCrewCount; !IsCompany && i < baseCrew.Length; i++)
                Crew.Add(CloneCrewDefinition(baseCrew[i]));
            NormalizeCrewIds();
            InitializeCareers();
            if (IsCompany) RestoreEmployeeReferences();
            CrewRelationships = snapshot.CrewRelationships ?? new CrewRelationship[0];
            EnsureCrewRelationships();
            StaffingPlan = NormalizeStaffingPlan(snapshot.StaffingPlan);
            Recruitments = snapshot.Recruitments ?? new RecruitmentRequest[0];
            if (!IsCompany) MigrateLegacyRecruitments();
            Mail.Clear(); Mail.AddRange(snapshot.Mail);
            MergeMissingStakeholderRequestMail();
            pendingWeeklyFieldItems.Clear();
            if (snapshot.PendingWeeklyFieldItems != null)
                pendingWeeklyFieldItems.AddRange(snapshot.PendingWeeklyFieldItems);
            ExtractWeeklyFieldItemsFromMail();
            AssignmentRules.Clear();
            if (snapshot.AssignmentRules != null) AssignmentRules.AddRange(snapshot.AssignmentRules);
            SynchronizeBaseCrewNames(snapshot.DiscoveredCrewTraitSources);
            DiscoveredTaskWordIds.Clear();
            if (snapshot.DiscoveredTaskWordIds != null)
            {
                foreach (string wordId in snapshot.DiscoveredTaskWordIds)
                    UnlockTaskWord(wordId, null);
            }
            RestoreCrewTraitDiscoveries(snapshot.DiscoveredCrewTraitIds,
                snapshot.DiscoveredCrewTraitSources);
            DiscoverCurrentCrewTraits();
            MidpointReviewIssued = snapshot.MidpointReviewIssued;
            CompetencyAutoAssignment = snapshot.HasAutoAssignmentPreference
                ? snapshot.CompetencyAutoAssignment
                : true;
            ReadyMadeProposals.Clear();
            if (snapshot.ReadyMadeProposals != null)
                ReadyMadeProposals.AddRange(snapshot.ReadyMadeProposals);
            nextProposalBatchDay = snapshot.NextProposalBatchDay;
            nextReadyProposalId = snapshot.NextReadyProposalId;
            nextPersonnelChallengeDay = snapshot.NextPersonnelChallengeDay > Day
                ? snapshot.NextPersonnelChallengeDay
                : Day + 1;
            if (!IsCompany) EnsurePlanningPipeline();
            PendingMedicalResults = snapshot.PendingMedicalResults ?? new MedicalResult[0];
            ActiveCriticalEventId = snapshot.ActiveCriticalEventId;
            ActiveCriticalNodeId = snapshot.ActiveCriticalNodeId;
            ActiveCriticalNodeArrivalDay = snapshot.ActiveCriticalNodeArrivalDay;
            TaskSuccessChanceModifier = snapshot.TaskSuccessChanceModifier;
            StakeholderRequests = snapshot.StakeholderRequests ?? new StakeholderRequestState[0];
            foreach (StakeholderRequestState request in StakeholderRequests)
            {
                if (request == null) continue;
                if (request.PlanningStarted || request.PlanConfirmed) request.PlanningStarted = true;
                else request.PlanningStarted = Tasks.Any(task =>
                    task != null && task.StakeholderRequestId == request.Id &&
                    (task.AssignedCharacter >= 0 || !string.IsNullOrEmpty(task.SelectedInterpretationId)));
                foreach (WorkTask task in Tasks)
                {
                    if (task == null || task.StakeholderRequestId != request.Id) continue;
                    if (!request.PlanConfirmed && !request.PlanFailed &&
                        task.PlannedCharacter < 0 && task.AssignedCharacter >= 0)
                    {
                        task.PlannedCharacter = task.AssignedCharacter;
                        task.AssignedCharacter = -1;
                        task.IsParallelAssignment = false;
                    }
                    if (request.PlanConfirmed) task.PlannedCharacter = -1;
                }
            }
            SystemLog.Clear();
            if (snapshot.Log != null) SystemLog.AddRange(snapshot.Log);
            if (!IsCompany) MigrateLegacyGeneratedSideMissions();
            NormalizeLoadedData();
            if (IsCompany)
                foreach (MailEvent mail in Mail)
                {
                    if (!mail.IsPersonnelRequest || mail.Resolved) continue;
                    if (mail.PersonnelCrewIndex >= 0 && mail.PersonnelCrewIndex < Crew.Count && Crew[mail.PersonnelCrewIndex].Representative)
                    {
                        mail.Resolved = mail.Read = true;
                        mail.Instruction = "대표는 직접 수당과 근무 방식을 설정합니다.";
                        continue;
                    }
                    if (mail.PersonnelKind != PersonnelRequestKind.Vacation) continue;
                    bool scheduled = TryScheduleAnnualLeave(mail.PersonnelCrewIndex);
                    mail.Resolved = true;
                    mail.Read = true;
                    mail.PersonnelDecisionApproved = scheduled;
                    mail.Instruction = scheduled ? "잔여 연차에서 자동 예약 완료" : "잔여 연차 또는 예약 가능일 부족으로 요청 종료";
                }
            RefreshStates();
            if (HasActiveCriticalEvent && ActiveCriticalNodeArrivalDay <= 0)
                ActiveCriticalNodeArrivalDay = Day;
            DeliverScheduledCriticalMail();
            DeliverWeeklyFieldReport();
            // Loading cannot roll a new event. A removed override must not lock the clock.
            if (IsCompany && HasActiveCriticalEvent && ActiveCriticalNode() == null)
            {
                foreach (MailEvent mail in Mail)
                    if (mail.IsCritical && mail.CriticalEventId == ActiveCriticalEventId) mail.Resolved = true;
                ActiveCriticalEventId = null;
                ActiveCriticalNodeId = null;
                ActiveCriticalNodeArrivalDay = 0;
            }
            if (!IsCompany && !HasActiveCriticalEvent) TriggerCriticalEvent();
            return true;
        }

        private void SynchronizeBaseCrewNames(string[] discoveredTraitSources)
        {
            var oldNames = new string[baseCrew.Length];
            var newNames = new string[baseCrew.Length];
            int changeCount = 0;
            foreach (CrewMember member in Crew)
            {
                if (member == null || string.IsNullOrEmpty(member.Id)) continue;
                CrewMember definition = null;
                foreach (CrewMember candidate in baseCrew)
                    if (candidate != null && candidate.Id == member.Id)
                    {
                        definition = candidate;
                        break;
                    }
                if (definition == null || member.Name == definition.Name) continue;
                oldNames[changeCount] = member.Name;
                newNames[changeCount] = definition.Name;
                changeCount++;
                member.Name = definition.Name;
                member.PortraitLabel = definition.PortraitLabel;
            }
            if (changeCount == 0) return;

            foreach (WorkTask task in Tasks)
            {
                if (task?.Records == null) continue;
                foreach (TaskRecord record in task.Records)
                    for (int index = 0; index < changeCount; index++)
                        if (record != null && record.Actor == oldNames[index])
                            record.Actor = newNames[index];
            }
            foreach (AssignmentRule rule in AssignmentRules)
                for (int index = 0; index < changeCount; index++)
                    if (rule != null && rule.CrewName == oldNames[index])
                        rule.CrewName = newNames[index];
            foreach (RecruitmentRequest recruitment in Recruitments)
                for (int index = 0; index < changeCount; index++)
                    if (recruitment != null && recruitment.ReplacementCrewName == oldNames[index])
                        recruitment.ReplacementCrewName = newNames[index];
            if (discoveredTraitSources == null) return;
            for (int sourceIndex = 0; sourceIndex < discoveredTraitSources.Length; sourceIndex++)
                for (int index = 0; index < changeCount; index++)
                    if (discoveredTraitSources[sourceIndex] == oldNames[index])
                        discoveredTraitSources[sourceIndex] = newNames[index];
        }

        private void MergeMissingStakeholderRequestMail()
        {
            foreach (MailEvent definition in baseMail)
            {
                if (definition == null || string.IsNullOrEmpty(definition.StakeholderRequestId)) continue;
                bool exists = false;
                foreach (MailEvent current in Mail)
                    if (current.Id == definition.Id) exists = true;
                if (!exists) Mail.Add(definition);
            }
        }

        private void ResolveDailyCrewRelationships(
            DailyCrewTaskResult[] results, int resultCount, DayReport report, bool weekendRest)
        {
            if (weekendRest || results == null || resultCount < 2) return;
            for (int firstCrew = 0; firstCrew < Crew.Count; firstCrew++)
            {
                for (int secondCrew = firstCrew + 1; secondCrew < Crew.Count; secondCrew++)
                {
                    if (Crew[firstCrew].Departed || Crew[secondCrew].Departed) continue;
                    if (!ShareDailyGroup(results, resultCount, firstCrew, secondCrew)) continue;
                    DailyCrewTaskResult first = BestSharedDailyResult(
                        results, resultCount, firstCrew, secondCrew);
                    DailyCrewTaskResult second = BestSharedDailyResult(
                        results, resultCount, secondCrew, firstCrew);
                    if (first == null || second == null) continue;
                    bool firstAbsent = IsRelationshipAbsence(first);
                    bool secondAbsent = IsRelationshipAbsence(second);
                    bool firstWorked = !first.Paused && first.Progress > 0f;
                    bool secondWorked = !second.Paused && second.Progress > 0f;
                    if (firstAbsent && secondWorked)
                    {
                        int loss = AbsenceAffinityLoss(secondCrew);
                        ApplyRelationshipChange(firstCrew, secondCrew, 1, -loss,
                            -balance.RelationshipAbsenceTeamworkLoss,
                            AbsenceReason(first) + " 공백을 " + Crew[secondCrew].Name + "이 부담", report);
                        continue;
                    }
                    if (secondAbsent && firstWorked)
                    {
                        int loss = AbsenceAffinityLoss(firstCrew);
                        ApplyRelationshipChange(firstCrew, secondCrew, -loss, 1,
                            -balance.RelationshipAbsenceTeamworkLoss,
                            AbsenceReason(second) + " 공백을 " + Crew[firstCrew].Name + "이 부담", report);
                        continue;
                    }
                    if (!firstWorked || !secondWorked) continue;

                    bool firstFailed = first.Outcome == TaskOutcome.Failure;
                    bool secondFailed = second.Outcome == TaskOutcome.Failure;
                    if (firstFailed || secondFailed)
                    {
                        int firstToSecond = secondFailed && second.FatigueAtStart < 55
                            ? -balance.RelationshipHealthyFailureAffinityLoss : 0;
                        int secondToFirst = firstFailed && first.FatigueAtStart < 55
                            ? -balance.RelationshipHealthyFailureAffinityLoss : 0;
                        ApplyRelationshipChange(firstCrew, secondCrew, firstToSecond, secondToFirst, -1,
                            "공동 작업의 실패와 지연", report);
                        continue;
                    }

                    int teamworkGain = balance.RelationshipSuccessTeamworkGain;
                    bool firstGreat = first.Outcome == TaskOutcome.GreatSuccess;
                    bool secondGreat = second.Outcome == TaskOutcome.GreatSuccess;
                    if (firstGreat || secondGreat)
                        teamworkGain += balance.RelationshipGreatSuccessTeamworkGain;
                    int firstToSecondGain = secondGreat
                        ? balance.RelationshipGreatSuccessAffinityGain : 0;
                    int secondToFirstGain = firstGreat
                        ? balance.RelationshipGreatSuccessAffinityGain : 0;
                    ApplyRelationshipChange(firstCrew, secondCrew,
                        firstToSecondGain, secondToFirstGain, teamworkGain,
                        firstGreat || secondGreat ? "공동 작업에서 뛰어난 성과" : "공동 작업을 안정적으로 수행", report);
                }
            }
        }

        private static bool ShareDailyGroup(
            DailyCrewTaskResult[] results, int resultCount, int firstCrew, int secondCrew)
        {
            for (int firstIndex = 0; firstIndex < resultCount; firstIndex++)
            {
                DailyCrewTaskResult first = results[firstIndex];
                if (first.CrewIndex != firstCrew || string.IsNullOrEmpty(first.GroupId)) continue;
                for (int secondIndex = 0; secondIndex < resultCount; secondIndex++)
                {
                    DailyCrewTaskResult second = results[secondIndex];
                    if (second.CrewIndex == secondCrew && second.GroupId == first.GroupId) return true;
                }
            }
            return false;
        }

        private static DailyCrewTaskResult BestSharedDailyResult(
            DailyCrewTaskResult[] results, int resultCount, int crewIndex, int otherCrewIndex)
        {
            DailyCrewTaskResult best = null;
            for (int index = 0; index < resultCount; index++)
            {
                DailyCrewTaskResult result = results[index];
                if (result.CrewIndex != crewIndex ||
                    !CrewHasDailyGroup(results, resultCount, otherCrewIndex, result.GroupId)) continue;
                if (best == null || result.Progress > best.Progress ||
                    result.Outcome == TaskOutcome.GreatSuccess) best = result;
            }
            return best;
        }

        private static bool CrewHasDailyGroup(
            DailyCrewTaskResult[] results, int resultCount, int crewIndex, string groupId)
        {
            for (int index = 0; index < resultCount; index++)
            {
                DailyCrewTaskResult result = results[index];
                if (result.CrewIndex == crewIndex && result.GroupId == groupId) return true;
            }
            return false;
        }

        private static bool IsRelationshipAbsence(DailyCrewTaskResult result) =>
            result.Paused && (result.Injury || result.MedicalLeave ||
                              result.AbsenceKind == PersonnelRequestKind.Illness ||
                              result.AbsenceKind == PersonnelRequestKind.Vacation || result.AbsenceKind == PersonnelRequestKind.FamilyEvent);

        private string AbsenceReason(DailyCrewTaskResult result)
        {
            if (result.Injury) return IsCompany ? "건강 회복" : "부상";
            if (result.AbsenceKind == PersonnelRequestKind.Vacation && !IsCompany) return "휴가";
            if (result.AbsenceKind != PersonnelRequestKind.None) return AbsenceLabel(result.AbsenceKind);
            return "검진";
        }

        private int AbsenceAffinityLoss(int observerCrewIndex)
        {
            PersonalitySocialDefinition personality = PersonalityFor(Crew[observerCrewIndex]);
            int loss = balance.RelationshipAbsenceAffinityLoss;
            if (personality != null && personality.Empathy <= -1) loss++;
            return Math.Max(1, loss);
        }

        private PersonalitySocialDefinition PersonalityFor(CrewMember member)
        {
            foreach (PersonalitySocialDefinition definition in personalityDefinitions)
                if (definition != null && definition.Name == member.Personality) return definition;
            return null;
        }

        private float PersonalityCompatibility(int firstCrewIndex, int secondCrewIndex)
        {
            PersonalitySocialDefinition first = PersonalityFor(Crew[firstCrewIndex]);
            PersonalitySocialDefinition second = PersonalityFor(Crew[secondCrewIndex]);
            if (first == null || second == null) return 1f;
            int distance = AbsoluteDifference(first.Pace, second.Pace) +
                           AbsoluteDifference(first.Risk, second.Risk) +
                           AbsoluteDifference(first.Flexibility, second.Flexibility) +
                           AbsoluteDifference(first.Sociability, second.Sociability) +
                           AbsoluteDifference(first.Empathy, second.Empathy);
            return Math.Max(.75f, Math.Min(1.25f, 1.25f - distance * .025f));
        }

        private static int AbsoluteDifference(int first, int second) =>
            first >= second ? first - second : second - first;

        private void ApplyRelationshipChange(int firstCrewIndex, int secondCrewIndex,
            int firstToSecondDelta, int secondToFirstDelta, int teamworkDelta,
            string reason, DayReport report)
        {
            CrewRelationship relationship = Relationship(firstCrewIndex, secondCrewIndex);
            if (relationship == null) return;
            float compatibility = PersonalityCompatibility(firstCrewIndex, secondCrewIndex);
            if (firstToSecondDelta > 0)
                firstToSecondDelta = Math.Max(1, (int)(firstToSecondDelta * compatibility + .5f));
            if (secondToFirstDelta > 0)
                secondToFirstDelta = Math.Max(1, (int)(secondToFirstDelta * compatibility + .5f));
            if (teamworkDelta > 0)
                teamworkDelta = Math.Max(1, (int)(teamworkDelta * compatibility + .5f));
            firstToSecondDelta = Math.Max(-balance.RelationshipDailyAffinityLimit,
                Math.Min(balance.RelationshipDailyAffinityLimit, firstToSecondDelta));
            secondToFirstDelta = Math.Max(-balance.RelationshipDailyAffinityLimit,
                Math.Min(balance.RelationshipDailyAffinityLimit, secondToFirstDelta));
            teamworkDelta = Math.Max(-balance.RelationshipDailyTeamworkLimit,
                Math.Min(balance.RelationshipDailyTeamworkLimit, teamworkDelta));

            bool firstIsA = relationship.CrewAId == Crew[firstCrewIndex].Id;
            if (firstIsA)
            {
                relationship.AffinityAToB = ClampGauge(relationship.AffinityAToB + firstToSecondDelta);
                relationship.AffinityBToA = ClampGauge(relationship.AffinityBToA + secondToFirstDelta);
            }
            else
            {
                relationship.AffinityBToA = ClampGauge(relationship.AffinityBToA + firstToSecondDelta);
                relationship.AffinityAToB = ClampGauge(relationship.AffinityAToB + secondToFirstDelta);
            }
            relationship.Teamwork = ClampGauge(relationship.Teamwork + teamworkDelta);
            relationship.LastChangedDay = Day;
            relationship.LastReason = reason;
            string history = $"{Date(Day)}: {reason} · 호감 {firstToSecondDelta:+#;-#;0}/{secondToFirstDelta:+#;-#;0} · 협업 {teamworkDelta:+#;-#;0}";
            if (relationship.History == null) relationship.History = new List<string>();
            relationship.History.Add(history);
            if (relationship.History.Count > 12) relationship.History.RemoveAt(0);
            report.Lines.Add($"관계: {Crew[firstCrewIndex].Name} ↔ {Crew[secondCrewIndex].Name} · " +
                             $"{reason} (협업 {teamworkDelta:+#;-#;0})");
        }

        private void ProcessTask(WorkTask task, DayReport report, bool pausedByCondition,
            string pausedCondition, float workdayMultiplier = 1f)
        {
            if (task.AssignedCharacter < 0) return;
            if (!string.IsNullOrEmpty(task.StakeholderRequestId))
            {
                StakeholderRequestState request = StakeholderState(task.StakeholderRequestId);
                if (request == null || !request.PlanConfirmed) return;
            }
            bool stakeholderTask = !string.IsNullOrEmpty(task.StakeholderRequestId);
            bool planningTask = IsPlanningPipelineTask(task);
            CrewMember member = Crew[task.AssignedCharacter];
            if (pausedByCondition)
            {
                task.LastOutput = 0f;
                task.LastOutcome = TaskOutcome.None;
                report.Lines.Add($"{member.Name}: {task.Name} 보류 · {pausedCondition}");
                return;
            }

            WorkGroup contract = ParentWork(task);
            bool overtime = contract?.InBreach == true;
            if (overtime)
            {
                int pay = OvertimePay(CurrentBaseSalary(member));
                ChangeFunds(-pay, "야근 수당 · " + contract.Name);
                contract.NightPay += pay;
                workdayMultiplier *= 1.3f;
            }
            if (task.StartedDay <= 0) task.StartedDay = Day;
            task.State = TaskState.Active;
            if (!stakeholderTask && !planningTask)
                TryTriggerIncidentCheckpoint(task, member, 0, report);
            bool matched = member.Specialty == task.RequiredRole;
            float baseOutput = member.DailyOutput > 0f ? member.DailyOutput : 1f;
            baseOutput *= task.IsParallelAssignment
                ? balance.ParallelProgressDays
                : balance.PrimaryProgressDays;
            baseOutput *= AssignmentEfficiencyMultiplier(member, task);
            baseOutput *= RelationshipEfficiencyMultiplier(task, task.AssignedCharacter);
            if (planningTask)
                baseOutput *= PlanningOutputMultiplier(task.AssignedCharacter);
            WorkTask prerequisite = string.IsNullOrEmpty(task.PrerequisiteId)
                ? null
                : Tasks.FirstOrDefault(candidate => candidate.Id == task.PrerequisiteId);
            int lowOutputChance;
            int highOutputChance;
            TaskOutputChances(task, member.Fatigue, out lowOutputChance, out highOutputChance);
            int outputRoll = random.Next(100);
            TaskOutcome outcome = outputRoll < lowOutputChance
                ? TaskOutcome.Failure
                : outputRoll >= 100 - highOutputChance
                    ? TaskOutcome.GreatSuccess
                    : TaskOutcome.Success;
            float outputMultiplier = outcome == TaskOutcome.Failure
                ? balance.LowOutputMultiplier
                : outcome == TaskOutcome.GreatSuccess ? balance.HighOutputMultiplier : 1f;
            float progress = baseOutput * outputMultiplier * workdayMultiplier;
            if (prerequisite != null && prerequisite.State != TaskState.Complete)
            {
                float progressLimit = task.EffectiveRequiredWork * balance.PrerequisiteProgressLimit;
                progress = Math.Max(0f, Math.Min(progress, progressLimit - task.Progress));
            }
            int fatigue = matched ? balance.MatchingFatigue : balance.MismatchedFatigue;
            if (task.IsParallelAssignment) fatigue += balance.ParallelFatigue;
            if (ParentWork(task)?.SoftDeadlineMissed == true) fatigue += balance.SoftDeadlineFatigue;
            if (workdayMultiplier < 1f) fatigue /= 2;
            fatigue = ScalePerkValue(fatigue,
                PerkMultiplier(member, PerkEffect.Fatigue));
            int dissatisfaction = AssignmentDissatisfactionGain(member, task,
                task.IsParallelAssignment);

            if (overtime) { fatigue += 5; dissatisfaction += 3; }
            task.Progress = Math.Min(task.EffectiveRequiredWork, task.Progress + progress);
            task.LastOutput = progress;
            task.LastOutcome = outcome;
            member.Fatigue = Math.Min(100, member.Fatigue + fatigue);
            member.Dissatisfaction = Math.Min(100,
                member.Dissatisfaction + dissatisfaction);
            member.Experience++;
            task.LastWorker = task.AssignedCharacter;
            string outcomeName = OutcomeName(outcome);
            report.Lines.Add($"{member.Name}: {task.Name} {outcomeName} +{progress:0.#}일 " +
                             $"(피로 +{fatigue} / 불만 +{dissatisfaction})");
            AddRecord(task, member.Name, RecordKind.Output, $"{outcomeName} · +{progress:0.#}일 진행",
                task.AssignedCharacter, progress, outcome, task.IsParallelAssignment);

            int accidentChance = member.Fatigue >= 80
                ? balance.HighFatigueAccidentChance
                : member.Fatigue >= 55 ? balance.MediumFatigueAccidentChance : 0;
            if (!matched) accidentChance += balance.MismatchAccidentChance;
            if (!IsCompany && random.Next(100) < accidentChance)
            {
                task.Progress = Math.Max(0f, task.Progress - .5f);
                member.InjuryDays = random.Next(2, 5);
                report.Lines.Add($"사고: {member.Name}가 {member.InjuryDays}일 부상, 담당 유지 · 작업 일부 손실.");
                AddRecord(task, member.Name, RecordKind.Issue, $"{member.InjuryDays}일 부상", task.AssignedCharacter);
            }
            else if (task.Progress + .001f >= task.EffectiveRequiredWork)
            {
                if (planningTask) CompletePlanningCycle(task, member, report);
                else CompleteTask(task, member, report);
            }
            if (!stakeholderTask && !planningTask && task.Completion + .001f >= .5f)
                TryTriggerIncidentCheckpoint(task, member, 50, report);
            if (!stakeholderTask && !planningTask && task.State == TaskState.Complete)
                TryTriggerIncidentCheckpoint(task, member, 100, report);
        }

        private void ApplyGreatSuccessSpillover(
            DailyCrewTaskResult[] results, int resultCount, DayReport report)
        {
            for (int resultIndex = 0; resultIndex < resultCount; resultIndex++)
            {
                DailyCrewTaskResult result = results[resultIndex];
                if (result == null || result.Paused || result.Progress <= .001f ||
                    result.Outcome != TaskOutcome.GreatSuccess) continue;
                WorkTask source = Tasks.FirstOrDefault(task => task.Id == result.TaskId);
                if (source == null || source.State == TaskState.Complete ||
                    source.AssignedCharacter < 0 || source.AssignedCharacter >= Crew.Count ||
                    Crew[source.AssignedCharacter].InjuryDays > 0) continue;
                foreach (WorkTask dependent in Tasks)
                {
                    if (dependent.PrerequisiteId != source.Id || !dependent.IsParallelAssignment ||
                        dependent.AssignedCharacter != source.AssignedCharacter ||
                        dependent.State == TaskState.Complete || dependent.State == TaskState.Failed ||
                        random.Next(100) >= balance.GreatSuccessSpilloverChance) continue;
                    float spillover = Math.Min(balance.GreatSuccessSpilloverProgress,
                        dependent.RemainingWork);
                    if (spillover <= .001f) continue;
                    CrewMember member = Crew[source.AssignedCharacter];
                    if (dependent.StartedDay <= 0) dependent.StartedDay = Day;
                    dependent.State = TaskState.Active;
                    dependent.Progress = Math.Min(dependent.EffectiveRequiredWork,
                        dependent.Progress + spillover);
                    dependent.LastOutput += spillover;
                    dependent.LastOutcome = TaskOutcome.Success;
                    dependent.LastWorker = source.AssignedCharacter;
                    dependent.DelayDays = 0;
                    report.Lines.Add($"여유 작업: {member.Name}이 {source.Name} 대성공 뒤 " +
                                     $"{dependent.Name} +{spillover:0.#}일 지원");
                    AddRecord(dependent, member.Name, RecordKind.Output,
                        $"선행 작업 대성공의 여유 작업 · +{spillover:0.#}일 진행",
                        source.AssignedCharacter, spillover, TaskOutcome.Success, true);
                    if (dependent.Progress + .001f >= dependent.EffectiveRequiredWork)
                        CompleteTask(dependent, member, report);
                }
            }
        }

        private void ResolveCloseoutPriorityTasks(DayReport report, bool[] pausedCrew)
        {
            foreach (WorkTask task in Tasks)
            {
                if (task == null || IsPlanningPipelineTask(task) ||
                    (task.State != TaskState.Available && task.State != TaskState.Active) ||
                    task.RemainingWork <= .001f || task.RemainingWork > .5001f) continue;
                bool waitingAssignee = task.AssignedCharacter >= 0 &&
                                       task.AssignedCharacter < Crew.Count;
                bool closesWork = IsOnlyRequiredTaskRemainingInWork(task);
                if (!waitingAssignee && !closesWork) continue;
                int worker = waitingAssignee
                    ? task.AssignedCharacter
                    : SelectStaffingWorker(task, true);
                if (!waitingAssignee && (OnEmergencyDuty(worker) || ParentWork(task)?.InBreach == true)) continue;
                if (worker < 0 || worker >= Crew.Count ||
                    pausedCrew != null && worker < pausedCrew.Length && pausedCrew[worker]) continue;
                CrewMember member = Crew[worker];
                if (!member.Available || member.InjuryDays > 0 || member.PersonalLeaveDays > 0 ||
                    member.RestScheduled) continue;

                bool newlyAssigned = task.AssignedCharacter < 0;
                if (newlyAssigned)
                {
                    task.AssignedCharacter = worker;
                    task.IsParallelAssignment = true;
                    AddAssignmentRecord(task, worker, "마감 정리 하루 우선 배정");
                }
                float closeout = task.RemainingWork;
                if (task.StartedDay <= 0) task.StartedDay = Day;
                task.State = TaskState.Active;
                task.Progress = task.EffectiveRequiredWork;
                task.LastOutput += closeout;
                task.LastOutcome = TaskOutcome.Success;
                task.LastWorker = worker;
                task.DelayDays = 0;
                if (newlyAssigned)
                {
                    int fatigue = member.Specialty == task.RequiredRole
                        ? balance.MatchingFatigue : balance.MismatchedFatigue;
                    member.Fatigue = Math.Min(100, member.Fatigue + fatigue);
                    member.Experience++;
                }
                report.Lines.Add($"마감 우선 처리: {member.Name}이 {task.Name}의 " +
                                 $"남은 {closeout:0.#}일을 하루 우선순위로 완료");
                AddRecord(task, member.Name, RecordKind.Output,
                    $"마감 정리 우선 처리 · +{closeout:0.#}일 진행",
                    worker, closeout, TaskOutcome.Success, true);
                CompleteTask(task, member, report);
            }
        }

        private bool IsOnlyRequiredTaskRemainingInWork(WorkTask task)
        {
            WorkGroup group = ParentWork(task);
            if (group == null || group.State == WorkState.Failed || !task.Required) return false;
            foreach (WorkTask other in Tasks)
                if (other != task && other.GroupId == task.GroupId && other.Required &&
                    other.State != TaskState.Complete) return false;
            return true;
        }

        private void ResolveStalledParallelTasks(DayReport report)
        {
            foreach (WorkTask task in Tasks)
            {
                if (task == null || IsPlanningPipelineTask(task) || !task.IsParallelAssignment ||
                    (task.State != TaskState.Available && task.State != TaskState.Active) ||
                    task.AssignedCharacter < 0 || task.AssignedCharacter >= Crew.Count)
                {
                    if (task != null && task.State != TaskState.Complete) task.DelayDays = 0;
                    continue;
                }
                if (task.Completion <= balance.StalledParallelCompletionThreshold + .001f ||
                    task.LastOutput > .001f)
                {
                    task.DelayDays = 0;
                    continue;
                }
                task.DelayDays++;
                if (task.DelayDays < balance.StalledParallelForceDays) continue;

                CrewMember member = Crew[task.AssignedCharacter];
                float actualCompletion = task.Completion;
                task.ForcedCompletionPenalty = Math.Max(task.ForcedCompletionPenalty,
                    1f - actualCompletion);
                AddRecord(task, member.Name, RecordKind.Issue,
                    $"장기 정체 {task.DelayDays}일 뒤 제한 마감 · 품질 감점 " +
                    $"{task.ForcedCompletionPenalty * 100f:0}%", task.AssignedCharacter);
                report.Lines.Add($"제한 마감: {task.Name} · {actualCompletion * 100f:0}% 상태에서 " +
                                 $"{task.DelayDays}일 정체로 완료 처리, 품질·후속 판정 감점");
                CompleteTask(task, member, report);
            }
        }

        private void CompletePlanningCycle(WorkTask task, CrewMember planner, DayReport report)
        {
            GenerateReadyMadeProposalBatch(report, planner.Name);
            int plannerIndex = task.AssignedCharacter;
            task.Progress = task.EffectiveRequiredWork;
            task.CompletedDay = Day;
            task.State = TaskState.Complete;
            task.LastWorker = task.AssignedCharacter;
            task.ScheduledDay = 0;
            task.ScheduledWorker = -1;
            AddRecord(task, planner.Name, RecordKind.Output, "제안 후보 묶음 완성",
                task.AssignedCharacter, task.LastOutput, task.LastOutcome, task.IsParallelAssignment);
            planner.History.Add($"{Date(Day)}: {task.Name} 완료");

            WorkTask next = CreatePlanningPipelineTask(plannerIndex);
            Tasks.Add(next);
            nextProposalBatchDay = Day + CeilPositive(next.RequiredWork /
                Math.Max(.1f, planner.DailyOutput * PlanningOutputMultiplier(plannerIndex)));
            AddAssignmentRecord(next, plannerIndex, "이전 기획 완료 후 다음 회차 자동 발급");
            report.Lines.Add($"기획 완료: {planner.Name}이 새 일거리 후보를 만들고 " +
                             $"{next.Name}을 이어서 시작합니다.");
            RefreshStates();
        }

        private void CompleteTask(WorkTask task, CrewMember member, DayReport report)
        {
            task.Progress = task.EffectiveRequiredWork;
            task.CompletedDay = Day;
            task.State = TaskState.Complete;
            task.ScheduledDay = 0;
            task.ScheduledWorker = -1;
            report.Lines.Add($"완료: {task.Name}");
            AddRecord(task, member?.Name ?? "프리랜서", RecordKind.Output, "작업 완료", member == null ? -1 : task.LastWorker);
            member?.History.Add($"{Date(Day)}: {task.Name} 완료");
            UnlockTaskWords(task, report);
            RefreshStates();
            WorkGroup group = ParentWork(task);
            if (group != null)
            {
                if (IsCompany && group.HasDeliverable) task.OutputQuality = StageQuality(task);
                TryGrantWorkReward(group, report);
                if (!string.IsNullOrEmpty(task.StakeholderRequestId))
                    TryScoreStakeholderRequest(task.StakeholderRequestId, report);
            }
        }

        private void UnlockTaskWords(WorkTask task, DayReport report)
        {
            UnlockTaskWord(task.GeneratedAdjectiveId, report);
            UnlockTaskWord(task.GeneratedTargetId, report);
            UnlockTaskWord(task.GeneratedActionId, report);
        }

        private void DiscoverCurrentCrewTraits()
        {
            for (int crewIndex = 0; crewIndex < Crew.Count; crewIndex++)
                DiscoverCrewTraits(crewIndex);
        }

        private void DiscoverCrewTraits(int crewIndex)
        {
            if (crewIndex < 0 || crewIndex >= Crew.Count) return;
            CrewMember member = Crew[crewIndex];
            DiscoverCrewTrait("personality", member.Personality, member.Name);
            if (member.Perks == null) return;
            foreach (string perk in member.Perks)
                DiscoverCrewTrait("perk", perk, member.Name);
        }

        private void DiscoverCrewTrait(string kind, string traitName, string crewName)
        {
            if (string.IsNullOrWhiteSpace(traitName)) return;
            string discoveryId = kind + ":" + traitName;
            for (int i = 0; i < DiscoveredCrewTraitIds.Count; i++)
                if (DiscoveredCrewTraitIds[i] == discoveryId) return;

            DiscoveredCrewTraitIds.Add(discoveryId);
            DiscoveredCrewTraitSources.Add(crewName ?? string.Empty);
            AddCrewTraitCodexEntry(discoveryId, crewName);
        }

        private void AddCrewTraitCodexEntry(string discoveryId, string crewName)
        {
            if (string.IsNullOrEmpty(discoveryId)) return;
            bool personality = discoveryId.Length > 12 && discoveryId[3] == 's';
            int nameStart = personality ? 12 : 5;
            if (discoveryId.Length <= nameStart) return;
            string traitName = discoveryId.Substring(nameStart);
            string entryId = "crew-trait-" + discoveryId;
            for (int i = 0; i < Codex.Count; i++)
                if (Codex[i].Id == entryId) return;

            string source = string.IsNullOrEmpty(crewName) ? "기록 미상 작업자" : crewName;
            string description = personality
                ? $"{source} 작업자에게서 처음 확인된 성격 특성입니다. 성격은 메신저 말투와 관계의 긍정적 성장 속도, 질병·휴가 공백을 받아들이는 반응에 반영됩니다. 재생 시술 뒤 성격이 바뀌더라도 이미 확인한 특성 기록과 기존 관계는 남고 이후 변화 방식만 새 성격을 따릅니다."
                : $"{source} 작업자에게서 처음 확인된 퍽입니다. 퍽은 작업자 상세 정보와 재생 시술의 퍽 인계 대상에 포함됩니다. 이 도감은 발견 사실과 이름을 보존하며, 퍽의 구체적인 작업 보정 수치는 외부 게임 데이터에 명시된 효과만 적용합니다. 작업자가 퍽을 잃거나 재생되더라도 한번 확인한 기록은 도감에 남습니다.";
            Codex.AddRange(new[]
            {
                new CodexEntry
                {
                    Id = entryId,
                    Category = personality ? "작업자 특성 · 성격" : "작업자 특성 · 퍽",
                    Name = traitName,
                    Description = description
                }
            });
        }

        private void RestoreCrewTraitDiscoveries(string[] ids, string[] sources)
        {
            if (ids == null) return;
            for (int i = 0; i < ids.Length; i++)
            {
                string source = sources != null && i < sources.Length ? sources[i] : string.Empty;
                bool known = false;
                for (int existing = 0; existing < DiscoveredCrewTraitIds.Count; existing++)
                    if (DiscoveredCrewTraitIds[existing] == ids[i])
                    {
                        known = true;
                        break;
                    }
                if (known) continue;
                DiscoveredCrewTraitIds.Add(ids[i]);
                DiscoveredCrewTraitSources.Add(source);
                AddCrewTraitCodexEntry(ids[i], source);
            }
        }

        private void UnlockTaskWord(string wordId, DayReport report)
        {
            if (string.IsNullOrEmpty(wordId)) return;
            for (int i = 0; i < DiscoveredTaskWordIds.Count; i++)
            {
                if (DiscoveredTaskWordIds[i] == wordId) return;
            }

            CodexEntry entry = CreateTaskWordCodexEntry(wordId);
            if (entry == null) return;
            DiscoveredTaskWordIds.Add(wordId);
            for (int i = 0; i < Codex.Count; i++)
            {
                if (Codex[i].Id == entry.Id) return;
            }
            Codex.AddRange(new[] { entry });
            if (report != null) report.Lines.Add($"도감 해금: {entry.Name}");
        }

        private CodexEntry CreateTaskWordCodexEntry(string wordId)
        {
            foreach (RandomTaskAdjective word in randomTaskWords.Adjectives)
            {
                if (word.Id != wordId) continue;
                return new CodexEntry
                {
                    Id = $"task-word-{word.Id}",
                    Category = "임무 단어 · 형용사",
                    Name = word.Text,
                    Description = $"역할: 위험도와 난이도 결정\n위험도: {RiskDescription(word.Risk)}\n" +
                                  $"난이도 기여: +{word.Difficulty}\n담당 적성은 대상과 행동의 조합으로 결정됩니다."
                };
            }
            foreach (RandomTaskTarget word in randomTaskWords.Targets)
            {
                if (word.Id != wordId) continue;
                return new CodexEntry
                {
                    Id = $"task-word-{word.Id}",
                    Category = "임무 단어 · 대상",
                    Name = word.Text,
                    Description = $"추천 적성 역할: {RoleDescription(word.Role)}\n" +
                                  $"난이도 기여: +{word.Difficulty}\n같은 적성 역할의 행동과 조합됩니다."
                };
            }
            foreach (RandomTaskAction word in randomTaskWords.Actions)
            {
                if (word.Id != wordId) continue;
                return new CodexEntry
                {
                    Id = $"task-word-{word.Id}",
                    Category = "임무 단어 · 행동",
                    Name = word.Text,
                    Description = $"추천 적성 역할: {RoleDescription(word.Role)}\n" +
                                  $"난이도 기여: +{word.Difficulty}\n임무 담당자의 핵심 적성을 결정합니다."
                };
            }
            return null;
        }

        private static string RoleDescription(WorkRole role) =>
            role == WorkRole.Tech ? "기술" :
            role == WorkRole.Analysis ? "분석" :
            role == WorkRole.Management ? "관리" : "적응";

        private static string RiskDescription(RiskLevel risk) =>
            risk == RiskLevel.High ? "높음" : risk == RiskLevel.Medium ? "보통" : "낮음";

        public static string OutcomeName(TaskOutcome outcome) => outcome == TaskOutcome.Failure
            ? "실패"
            : outcome == TaskOutcome.GreatSuccess ? "대성공" : outcome == TaskOutcome.Success ? "성공" : "없음";

        private void Detach(WorkTask task, bool interrupted)
        {
            if (interrupted && task.Progress > 0f && task.State != TaskState.Complete &&
                task.State != TaskState.Failed)
            {
                task.ContextCostDays += balance.InterruptionCostDays + balance.ResumptionCostDays;
                task.SplitCount++;
                AddRecord(task, task.AssignedCharacter >= 0 ? Crew[task.AssignedCharacter].Name : "SYSTEM",
                    RecordKind.Issue,
                    $"작업 중단: 문맥 비용 +{balance.InterruptionCostDays + balance.ResumptionCostDays:0.#}일");
            }
            if (task.AssignedCharacter >= 0) task.LastWorker = task.AssignedCharacter;
            task.AssignedCharacter = -1;
            task.IsParallelAssignment = false;
            if (task.State != TaskState.Complete && task.State != TaskState.Failed)
                task.State = TaskState.Available;
        }

        private void ApplyDeadlineResults(DayReport report)
        {
            foreach (WorkGroup group in Groups)
            {
                if (group.Id == PlanningWorkId) continue;
                if (group.State == WorkState.Complete || group.State == WorkState.Failed) continue;
                if (group.AwaitingAcceptance || group.RevealDay > Day || group.PortfolioTarget) continue;
                if (IsCompany && group.CompanyKind == CompanyOpportunityKind.Contract && group.HasDeliverable)
                {
                    CheckContractDay(group, report);
                    continue;
                }
                if (Day > group.SoftDeadline && !group.SoftDeadlineMissed)
                {
                    group.SoftDeadlineMissed = true;
                    if (!group.SoftPenaltyApplied)
                    {
                        group.SoftPenaltyApplied = true;
                        ChangeFunds(-group.SoftPenaltyCredits, "계약 지연 비용");
                    }
                    report.Lines.Add($"소프트 마감 초과: {group.Name}");
                }
                if (Day <= group.HardDeadline) continue;
                group.State = WorkState.Failed;
                if (IsCompany && group.Warranty) ChangeDeliveryTrust(group, 10);
                if (IsCompany) FailMarketWork(group);
                if (!string.IsNullOrEmpty(group.StakeholderRequestId))
                {
                    StakeholderRequestState request = StakeholderState(group.StakeholderRequestId);
                    if (request != null && !request.PlanConfirmed)
                    {
                        request.PlanFailed = true;
                        request.PendingPlanReviewDay = 0;
                        request.LastPlanReviewMessage = "하드 마감 전에 승인 가능한 계획을 만들지 못했습니다.";
                    }
                }
                if (!group.HardPenaltyApplied)
                {
                    group.HardPenaltyApplied = true;
                    ChangeFunds(-group.HardPenaltyCredits, "계약 실패 비용");
                }
                foreach (WorkTask task in Tasks.Where(candidate =>
                             candidate.GroupId == group.Id && candidate.State != TaskState.Complete))
                {
                    task.State = TaskState.Failed;
                    task.PlannedCharacter = -1;
                    task.AssignedCharacter = -1;
                    task.IsParallelAssignment = false;
                    task.ScheduledDay = 0;
                    task.ScheduledWorker = -1;
                }
                report.Lines.Add($"하드 마감 실패: {group.Name}");
            }
        }

        private void RefreshStates()
        {
            foreach (WorkGroup group in Groups)
            {
                if (group.State == WorkState.Failed) continue;
                List<WorkTask> workTasks = Tasks.Where(task => task.GroupId == group.Id).ToList();
                bool complete = workTasks.Where(task => task.Required)
                    .All(task => task.State == TaskState.Complete);
                bool stakeholderDelivered = true;
                if (!string.IsNullOrEmpty(group.StakeholderRequestId))
                {
                    StakeholderRequestState stakeholder = StakeholderState(group.StakeholderRequestId);
                    stakeholderDelivered = stakeholder != null && stakeholder.FitScore >= 0;
                }
                if (complete && group.LateDays > 0) group.Urgent = group.AllOut = false;
                if (IsCompany && !complete && group.HasDeliverable)
                    AdvanceCompanyStages(workTasks);
                if (complete && stakeholderDelivered && workTasks.Any(task => task.Required))
                {
                    group.State = WorkState.Complete;
                    continue;
                }
                if (group.AwaitingAcceptance || group.RevealDay > Day)
                {
                    group.State = WorkState.Locked;
                    continue;
                }
                if (!string.IsNullOrEmpty(group.StakeholderRequestId))
                {
                    StakeholderRequestState stakeholder = StakeholderState(group.StakeholderRequestId);
                    if (stakeholder == null || !stakeholder.PlanConfirmed)
                    {
                        group.State = WorkState.Locked;
                        continue;
                    }
                }
                bool predecessorsComplete = group.PredecessorIds == null ||
                    group.PredecessorIds.All(id => Groups.Any(candidate =>
                        candidate.Id == id && candidate.State == WorkState.Complete));
                if (!predecessorsComplete)
                {
                    group.State = WorkState.Locked;
                    continue;
                }
                group.State = workTasks.Any(task => task.StartedDay > 0 || task.Progress > 0f ||
                                             task.AssignedCharacter >= 0)
                    ? WorkState.InProgress
                    : WorkState.Available;
            }

            foreach (WorkTask task in Tasks)
            {
                if (task.State == TaskState.Complete || task.State == TaskState.Failed) continue;
                WorkGroup group = ParentWork(task);
                bool workAvailable = group != null && task.StageOpenDay <= Day &&
                                     group.State != WorkState.Locked &&
                                     group.State != WorkState.Failed;
                if (workAvailable && IsCompany && group.HasDeliverable && task.StartedDay == 0 &&
                    !AutomaticDependenciesComplete(task)) workAvailable = false;
                if (!workAvailable)
                {
                    task.State = TaskState.Locked;
                    continue;
                }
                task.State = task.AssignedCharacter >= 0 && task.StartedDay > 0
                    ? TaskState.Active
                    : TaskState.Available;
            }
        }

        public IncidentChancePreview BuildIncidentChance(CrewMember member, int checkpointPercent)
        {
            float multiplier = 1f;
            string formula = $"기본 {balance.BaseSideMissionChance}%";
            if (member != null && member.Perks != null)
            {
                foreach (string perkName in member.Perks)
                {
                    PerkDefinition definition = FindPerkDefinition(perkName);
                    if (definition == null) continue;
                    float factor = checkpointPercent == 0
                        ? definition.IncidentStartMultiplier
                        : checkpointPercent == 50
                            ? definition.IncidentHalfMultiplier
                            : definition.IncidentCompleteMultiplier;
                    if (Math.Abs(factor - 1f) < .001f) continue;
                    multiplier *= factor;
                    formula += $" × {definition.Name} {factor:0.##}";
                }
            }
            int chanceBasisPoints = (int)(balance.BaseSideMissionChance * 100f * multiplier + .5f);
            chanceBasisPoints = Math.Max(0, Math.Min(10000, chanceBasisPoints));
            return new IncidentChancePreview
            {
                CheckpointPercent = checkpointPercent,
                ChanceBasisPoints = chanceBasisPoints,
                TotalMultiplier = multiplier,
                Formula = formula
            };
        }

        public string PerkDescription(string perkName)
        {
            PerkDefinition definition = FindPerkDefinition(perkName);
            return definition?.Description ?? "효과 정의 없음";
        }

        private void TryTriggerIncidentCheckpoint(
            WorkTask sourceTask, CrewMember member, int checkpointPercent, DayReport report)
        {
            if (IsCompany) return;
            int bit = checkpointPercent == 0 ? 1 : checkpointPercent == 50 ? 2 : 4;
            if ((sourceTask.IncidentCheckpointMask & bit) != 0) return;
            sourceTask.IncidentCheckpointMask |= bit;
            if (AvailableRandomWorkSlots() <= 0) return;

            IncidentChancePreview chance = BuildIncidentChance(member, checkpointPercent);
            if (chance.ChanceBasisPoints <= 0) return;
            if (chance.ChanceBasisPoints < 10000 && random.Next(10000) >= chance.ChanceBasisPoints) return;
            string cause = $"{member.Name} 담당자의 {sourceTask.Name} 작업 {checkpointPercent}% 시점에서 발생 · " +
                           $"현재 배율 ×{chance.TotalMultiplier:0.##} ({chance.Formula}) · " +
                           $"최종 확률 {chance.ChanceBasisPoints / 100f:0.##}%";
            AddRecord(sourceTask, member.Name, RecordKind.Issue, "돌발상황 발생 · " + cause);
            CreateRandomWork(report, cause);
        }

        private int AvailableRandomWorkSlots()
        {
            int generatedWorkCount = Groups.Count(group => group.Id != null &&
                group.Id.StartsWith("random-work-") && group.State != WorkState.Complete &&
                group.State != WorkState.Failed);
            return Math.Max(0, balance.RandomWorkLimit - generatedWorkCount);
        }

        private PerkDefinition FindPerkDefinition(string perkName)
        {
            foreach (PerkDefinition definition in perkDefinitions)
                if (definition != null && definition.Name == perkName) return definition;
            return null;
        }

        private float PerkMultiplier(CrewMember member, PerkEffect effect)
        {
            float multiplier = 1f;
            if (member?.Perks == null) return multiplier;
            foreach (string perkName in member.Perks)
            {
                PerkDefinition definition = FindPerkDefinition(perkName);
                if (definition == null) continue;
                multiplier *= effect == PerkEffect.Fatigue
                    ? definition.FatigueCostMultiplier
                    : effect == PerkEffect.RestRecovery
                        ? definition.RestRecoveryMultiplier
                        : definition.WeekendRecoveryMultiplier;
            }
            return multiplier;
        }

        private static int ScalePerkValue(int value, float multiplier) =>
            Math.Max(0, (int)(value * multiplier + .5f));

        private void CreateRandomWork(DayReport report, string cause)
        {
            int id = ++nextRandomWorkId;
            int taskCount = random.Next(2, 5);
            int softDays = random.Next(balance.RandomWorkMinSoftDays,
                balance.RandomWorkMaxSoftDays + 1) + taskCount - 1;
            int reward = random.Next(balance.RandomWorkMinReward, balance.RandomWorkMaxReward + 1);
            RandomTaskTarget missionTarget =
                randomTaskWords.Targets[random.Next(randomTaskWords.Targets.Length)];
            RandomTaskAdjective missionAdjective =
                randomTaskWords.Adjectives[random.Next(randomTaskWords.Adjectives.Length)];
            var work = new WorkGroup
            {
                Id = $"random-work-{id}",
                Name = $"{missionAdjective.Text} {missionTarget.Text} 개척 임무",
                SoftDeadline = Day + softDays,
                HardDeadline = Day + softDays + balance.RandomWorkHardDeadlineDays,
                Required = false,
                PredecessorIds = Array.Empty<string>(),
                State = WorkState.Locked,
                AwaitingAcceptance = true,
                Priority = NextWorkPriority(),
                RewardCredits = reward,
                SoftPenaltyCredits = balance.RandomWorkSoftPenalty,
                HardPenaltyCredits = balance.RandomWorkHardPenalty
            };
            WorkTask predecessor = random.Next(100) < balance.RandomWorkDependencyChance
                ? Tasks.Where(candidate => candidate.State != TaskState.Failed)
                    .OrderBy(candidate => candidate.Id).FirstOrDefault()
                : null;
            string previousTaskId = predecessor?.Id;
            WorkTask firstTask = null;
            RiskLevel missionRisk = RiskLevel.Low;
            for (int taskIndex = 1; taskIndex <= taskCount; taskIndex++)
            {
                RandomTaskTarget target =
                    randomTaskWords.Targets[random.Next(randomTaskWords.Targets.Length)];
                RandomTaskAction action = SelectRandomAction(target.Role);
                RandomTaskAdjective adjective =
                    randomTaskWords.Adjectives[random.Next(randomTaskWords.Adjectives.Length)];
                var task = new WorkTask
                {
                    Id = $"random-task-{id}-{taskIndex}",
                    Name = $"{adjective.Text} {target.Text} {action.Text}",
                    Kind = TaskKind.SideMission,
                    RequiredRole = action.Role,
                    RequiredCompetencies = MergeCompetencies(
                        target.RequiredCompetencies, action.RequiredCompetencies),
                    RequiredWork = random.Next(
                        balance.RandomWorkMinRequiredDays,
                        balance.RandomWorkMaxRequiredDays + 1),
                    Required = true,
                    PrerequisiteId = previousTaskId,
                    Deadline = work.HardDeadline,
                    State = TaskState.Locked,
                    GroupId = work.Id,
                    Risk = adjective.Risk,
                    Importance = adjective.Risk == RiskLevel.High
                        ? ImportanceLevel.High
                        : ImportanceLevel.Medium,
                    Difficulty = Math.Max(1, Math.Min(5,
                        adjective.Difficulty + target.Difficulty + action.Difficulty)),
                    GeneratedAdjectiveId = adjective.Id,
                    GeneratedTargetId = target.Id,
                    GeneratedActionId = action.Id
                };
                if (firstTask == null) firstTask = task;
                if ((int)task.Risk > (int)missionRisk) missionRisk = task.Risk;
                Tasks.Add(task);
                previousTaskId = task.Id;
            }
            Groups.Add(work);
            Mail.Add(new MailEvent
            {
                Id = $"side-mission-offer-{id}",
                ArrivalDay = Day,
                From = "사장실",
                Subject = $"돌발임무 결정: {work.Name}",
                Body = $"사장실에서 {taskCount}개 실행 단계로 구성된 돌발임무의 즉시 결정을 요청했습니다. " +
                       $"성공 보상은 자원 {reward}입니다.\n\n발생 원인: {cause}",
                Instruction = "즉시 결정 팝업에서 승인 또는 거절을 선택하세요.",
                TargetTaskId = firstTask.Id,
                TargetWorkId = work.Id,
                Risk = missionRisk,
                ActivatesWork = true,
                IsProposal = false,
                IsBossRequest = true,
                ProposalStage = ProposalStage.None
            });
            RefreshStates();
            report.Lines.Add($"돌발임무 결정 요청: {work.Name} ({taskCount}개 실행 단계) · {cause}");
        }

        private RandomTaskAction SelectRandomAction(WorkRole role)
        {
            int compatibleCount = 0;
            foreach (RandomTaskAction candidate in randomTaskWords.Actions)
            {
                if (candidate.Role == role) compatibleCount++;
            }

            int selectedIndex = random.Next(compatibleCount);
            foreach (RandomTaskAction candidate in randomTaskWords.Actions)
            {
                if (candidate.Role != role) continue;
                if (selectedIndex-- == 0) return candidate;
            }

            throw new InvalidOperationException("Validated random task action was not found.");
        }

        private static int[] MergeCompetencies(int[] first, int[] second)
        {
            var merged = new int[3];
            int count = 0;
            AddCompetencies(first, merged, ref count);
            AddCompetencies(second, merged, ref count);
            var result = new int[count];
            for (int i = 0; i < count; i++) result[i] = merged[i];
            return result;
        }

        private static void AddCompetencies(int[] source, int[] destination, ref int count)
        {
            if (source == null) return;
            foreach (int competency in source)
            {
                bool exists = false;
                for (int i = 0; i < count; i++)
                    if (destination[i] == competency) exists = true;
                if (!exists && count < destination.Length) destination[count++] = competency;
            }
        }

        private void TryGrantWorkReward(WorkGroup group, DayReport report)
        {
            if (group.State != WorkState.Complete || group.RewardClaimed) return;
            group.RewardClaimed = true;
            if (IsCompany && group.CompanyKind == CompanyOpportunityKind.Research)
            {
                CompleteCompanyWork(group);
                return;
            }
            if (IsCompany && group.CompanyKind == CompanyOpportunityKind.Contract)
            {
                Company.PendingContracts += group.RewardCredits;
                CompleteCompanyWork(group);
                report.Lines.Add($"납품: {group.Name} · {Date(NextPayrollDay)} 입금 예정 {Woon(group.RewardCredits)}");
                return;
            }
            ChangeFunds(group.RewardCredits, "업무 완료 수입 · " + group.Name);
            CompleteCompanyWork(group);
            report.Lines.Add(IsCompany ? $"보상: {group.Name} +{Woon(group.RewardCredits)}" : $"보상: {group.Name} credit +{group.RewardCredits}");
        }

        private void ApplyScheduledAssignments(DayReport report)
        {
            foreach (WorkTask task in Tasks.Where(candidate =>
                         candidate.ScheduledDay > 0 && candidate.ScheduledDay <= Day).ToList())
            {
                int worker = task.ScheduledWorker;
                if (worker >= 0 && worker < Crew.Count) Crew[worker].RestScheduled = false;
                bool assigned = worker >= 0 && worker < Crew.Count && AssignPrimary(task, worker);
                report.Lines.Add(assigned
                    ? $"작업 시작: {Crew[worker].Name} → {task.Name}"
                    : $"시작 예약 불발: {task.Name}");
                task.ScheduledDay = 0;
                task.ScheduledWorker = -1;
            }
        }

        private void ApplyStaffingRecoveryPolicy(DayReport report, bool weekendRest)
        {
            if (weekendRest) return;
            for (int worker = 0; worker < Crew.Count; worker++)
            {
                CrewMember member = Crew[worker];
                if (member.Departed || member.PersonalLeaveDays > 0) continue;
                CrewOperatingPolicy policy = CrewPolicy(worker);
                bool recoveryMode = policy.Mode == CrewOperatingMode.Recovery;
                if (!recoveryMode && member.Fatigue < policy.FatigueLimit) continue;
                if (HasAllOutAssignment(worker) || member.InjuryDays > 0 || member.RestScheduled) continue;
                member.RestScheduled = true;
                member.History.Add($"{Date(Day)}: 운영 정책 자동 휴식");
                report.Lines.Add(recoveryMode
                    ? $"자동 로테이션: {member.Name} 회복조 휴식"
                    : $"자동 로테이션: {member.Name} 피로 한계 {policy.FatigueLimit} 도달 · 휴식");
            }
        }

        private void LearnAssignmentRule(WorkTask task, int crewIndex)
        {
            AssignmentRule rule = AssignmentRules.FirstOrDefault(candidate => candidate.Matches(task));
            if (rule == null)
            {
                AssignmentRules.Add(new AssignmentRule
                {
                    Kind = task.Kind,
                    RequiredRole = task.RequiredRole,
                    Difficulty = task.Difficulty,
                    Risk = task.Risk,
                    Importance = task.Importance,
                    CrewName = Crew[crewIndex].Name,
                    UpdateCount = 1
                });
                return;
            }

            rule.CrewName = Crew[crewIndex].Name;
            rule.UpdateCount++;
        }

        private void ApplyLearnedAssignments(DayReport report)
        {
            foreach (WorkTask task in Tasks.Where(candidate =>
                         candidate.AssignedCharacter < 0 &&
                         string.IsNullOrEmpty(candidate.StakeholderRequestId) &&
                         candidate.ScheduledDay <= 0 &&
                         candidate.State == TaskState.Available)
                         .OrderBy(candidate => ParentWork(candidate)?.Priority ?? int.MaxValue)
                         .ThenBy(candidate => candidate.Id).ToList())
            {
                AssignmentRule rule = AssignmentRules.FirstOrDefault(candidate => candidate.Matches(task));
                if (rule == null || !AutomaticDependenciesComplete(task)) continue;
                int worker = Crew.FindIndex(member => member.Name == rule.CrewName);
                if (!WorkerCanTakePrimary(worker) || !IsStaffingCandidate(task, worker)) continue;
                if (!AssignPrimary(task, worker)) continue;
                report.Lines.Add($"자동 배정: {Crew[worker].Name} → {task.Name}");
            }
        }

        private void ApplyCompetencyAssignments(DayReport report)
        {
            foreach (WorkTask task in Tasks.OrderBy(candidate =>
                         ParentWork(candidate)?.Priority ?? int.MaxValue).ThenBy(candidate => candidate.Id))
            {
                if (task.AssignedCharacter >= 0 || task.ScheduledDay > 0 ||
                    !string.IsNullOrEmpty(task.StakeholderRequestId) ||
                    task.State != TaskState.Available || !AutomaticDependenciesComplete(task)) continue;
                if (IsPlanningPipelineTask(task) && !automaticOperationsActive) continue;
                if (!CompetencyAutoAssignment && !Delegated(task.RequiredRole)) continue;
                int bestWorker = SelectStaffingWorker(task, false);
                if (bestWorker < 0 || !AssignPrimary(task, bestWorker)) continue;
                float bestMultiplier = CompetencyOutputMultiplier(Crew[bestWorker], task);
                report.Lines.Add(
                    $"조직 자동 배정: {Crew[bestWorker].Name} → {task.Name} " +
                    $"({StaffingPlan.Style} · {RoleDepthRank(task.RequiredRole, bestWorker) + 1}순위 · ×{bestMultiplier:0.##})");
            }
        }

        private void ApplyAutomaticParallelSupport(DayReport report)
        {
            if (!automaticOperationsActive) return;
            foreach (WorkTask task in Tasks)
            {
                if (task.AssignedCharacter >= 0 || task.State != TaskState.Available ||
                    IsPlanningPipelineTask(task) || !AutomaticDependenciesComplete(task) ||
                    task.RemainingWork > balance.ParallelMaximumRemainingDays) continue;
                WorkGroup group = ParentWork(task);
                if (group?.Id == null || !group.Id.StartsWith("proposal-work-")) continue;

                int bestWorker = -1;
                float bestScore = float.MinValue;
                for (int worker = 0; worker < Crew.Count; worker++)
                {
                    if (!Crew[worker].Available || !IsStaffingCandidate(task, worker)) continue;
                    bool hasPrimary = false;
                    bool hasParallel = false;
                    foreach (WorkTask assigned in Tasks)
                    {
                        if (assigned.AssignedCharacter != worker || !IsOngoingAssignment(assigned)) continue;
                        if (assigned.IsParallelAssignment) hasParallel = true;
                        else hasPrimary = true;
                    }
                    if (!hasPrimary || hasParallel) continue;
                    float score = CompetencyOutputMultiplier(Crew[worker], task) * 100f -
                                  Crew[worker].Fatigue;
                    if (score <= bestScore) continue;
                    bestScore = score;
                    bestWorker = worker;
                }
                if (bestWorker < 0 || !AssignParallel(task.Id, bestWorker)) continue;
                report.Lines.Add($"병렬 지원 배치: {Crew[bestWorker].Name} → {task.Name}");
            }
        }

        private int SelectStaffingWorker(WorkTask task, bool allowBusy)
        {
            int bestWorker = -1;
            float bestScore = float.MinValue;
            for (int worker = 0; worker < Crew.Count; worker++)
            {
                if (allowBusy)
                {
                    if (!Crew[worker].Available) continue;
                }
                else if (!WorkerCanTakePrimary(worker)) continue;
                if (!IsStaffingCandidate(task, worker)) continue;
                bool urgent = ParentWork(task)?.Urgent == true;
                float multiplier = CompetencyOutputMultiplier(Crew[worker], task);
                float score = StaffingScore(task, worker, multiplier, urgent);
                if (score < bestScore - .001f) continue;
                if (Math.Abs(score - bestScore) < .001f && bestWorker >= 0 &&
                    (Crew[worker].Fatigue > Crew[bestWorker].Fatigue ||
                     Crew[worker].Fatigue == Crew[bestWorker].Fatigue && worker > bestWorker)) continue;
                bestWorker = worker;
                bestScore = score;
            }
            return bestWorker;
        }

        private bool IsStaffingCandidate(WorkTask task, int worker)
        {
            if (worker < 0 || worker >= Crew.Count || !Crew[worker].Available) return false;
            if (Crew[worker].MedicalLeaveDay == Day && ParentWork(task)?.InBreach == true) return false;
            if (IsPlanningPipelineTask(task) && !IsPlanningCapable(worker)) return false;
            CrewOperatingPolicy policy = CrewPolicy(worker);
            bool urgent = ParentWork(task)?.Urgent == true;
            if (policy.Mode == CrewOperatingMode.Recovery) return false;
            if (policy.Mode == CrewOperatingMode.Emergency && !urgent) return false;
            if (Crew[worker].Fatigue >= policy.FatigueLimit && !urgent) return false;
            return StaffingPlan.Style != OperationsStyle.Growth ||
                   CompetencyOutputMultiplier(Crew[worker], task) >= .75f;
        }

        private float StaffingScore(WorkTask task, int worker, float multiplier, bool urgent)
        {
            int rank = RoleDepthRank(task.RequiredRole, worker);
            CrewOperatingPolicy policy = CrewPolicy(worker);
            float starter = policy.Mode == CrewOperatingMode.Starter ? 8f : 0f;
            float emergency = policy.Mode == CrewOperatingMode.Emergency && urgent ? 6f : 0f;
            float relationship = RelationshipStaffingPreference(task, worker);
            if (Crew[worker].Specialty == task.RequiredRole && Delegated(task.RequiredRole)) relationship += 60f;
            switch (StaffingPlan.Style)
            {
                case OperationsStyle.Continuity:
                    return 160f - rank * 36f + multiplier * 14f - Crew[worker].Fatigue * .2f + starter + relationship;
                case OperationsStyle.Deadline:
                    return 90f - rank * 12f + multiplier * 60f - Crew[worker].Fatigue * .2f + starter + emergency + relationship;
                case OperationsStyle.Growth:
                    return 120f - rank * 10f - Crew[worker].Fatigue * .5f +
                           (2f - multiplier) * 12f + starter + relationship;
                default:
                    return 120f - rank * 22f + multiplier * 32f - Crew[worker].Fatigue * .35f + starter + relationship;
            }
        }

        private int RoleDepthRank(WorkRole role, int worker)
        {
            int[] order = RoleDepthOrder(role);
            int rank = IndexOfWorker(order, worker);
            return rank >= 0 ? rank : Crew.Count;
        }

        private static int IndexOfWorker(int[] order, int worker)
        {
            if (order == null) return -1;
            for (int index = 0; index < order.Length; index++)
                if (order[index] == worker) return index;
            return -1;
        }

        private void ApplyPriorityPreemption(DayReport report)
        {
            foreach (WorkGroup work in Groups.Where(group => IsWorkVisible(group) &&
                         group.Urgent && !group.InBreach &&
                         group.State != WorkState.Complete && group.State != WorkState.Failed)
                         .OrderBy(group => group.Priority).ToList())
            {
                List<WorkTask> eligible = Tasks.Where(task => task.GroupId == work.Id &&
                    string.IsNullOrEmpty(task.StakeholderRequestId) &&
                    task.AssignedCharacter < 0 && task.State == TaskState.Available &&
                    AutomaticDependenciesComplete(task)).ToList();
                foreach (WorkTask target in eligible)
                {
                    int bestWorker = SelectStaffingWorker(target, true);
                    WorkTask selectedCurrent = bestWorker < 0 ? null : Tasks.FirstOrDefault(task =>
                        task.AssignedCharacter == bestWorker && !task.IsParallelAssignment &&
                        IsOngoingAssignment(task));
                    if (selectedCurrent != null &&
                        (ParentWork(selectedCurrent)?.Priority ?? int.MaxValue) <= work.Priority)
                        bestWorker = -1;
                    if (bestWorker < 0 || WorkerCanTakePrimary(bestWorker)) continue;
                    WorkTask interrupted = Tasks.FirstOrDefault(task => task.AssignedCharacter == bestWorker &&
                        !task.IsParallelAssignment && IsOngoingAssignment(task));
                    if (interrupted == null) break;
                    int interruptedWorker = interrupted.AssignedCharacter;
                    if (!AssignPrimary(interrupted, -1)) break;
                    report.Lines.Add($"우선순위 선점: {Crew[interruptedWorker].Name}의 {interrupted.Name} 중단 → {work.Name}");
                    if (AssignPrimary(target, interruptedWorker))
                        report.Lines.Add($"긴급 자동 배정: {Crew[interruptedWorker].Name} → {target.Name}");
                }
            }
        }

        private bool AutomaticDependenciesComplete(WorkTask task)
        {
            WorkGroup group = ParentWork(task);
            if (group == null || group.State == WorkState.Locked || group.State == WorkState.Failed)
                return false;
            if (group.PredecessorIds != null)
            {
                foreach (string predecessorId in group.PredecessorIds)
                {
                    WorkGroup predecessor = Groups.FirstOrDefault(candidate => candidate.Id == predecessorId);
                    if (predecessor == null || predecessor.State != WorkState.Complete) return false;
                }
            }
            if (task.IntegrationGate)
                foreach (WorkTask branch in Tasks)
                    if (branch != task && branch.GroupId == task.GroupId && branch.State != TaskState.Complete) return false;
            if (string.IsNullOrEmpty(task.PrerequisiteId)) return true;
            WorkTask prerequisite = Tasks.FirstOrDefault(candidate => candidate.Id == task.PrerequisiteId);
            return prerequisite != null && prerequisite.State == TaskState.Complete;
        }

        private bool WorkerCanTakePrimary(int worker)
        {
            if (worker < 0 || worker >= Crew.Count || !Crew[worker].Available) return false;
            return !Tasks.Any(candidate => candidate.AssignedCharacter == worker &&
                                           !candidate.IsParallelAssignment &&
                                           IsOngoingAssignment(candidate));
        }

        private bool HasAllOutAssignment(int worker)
        {
            return Tasks.Any(task => task.AssignedCharacter == worker && IsOngoingAssignment(task) &&
                ParentWork(task)?.AllOut == true);
        }

        private void ApplyMidpointReview(DayReport report)
        {
            if (MidpointReviewIssued || Day < MidpointReviewDay) return;
            MidpointReviewIssued = true;
            int completed = Groups.Count(group => group.State == WorkState.Complete);
            int overdue = Groups.Count(group => group.SoftDeadlineMissed &&
                                                group.State != WorkState.Complete);
            int failed = Groups.Count(group => group.State == WorkState.Failed);
            report.Lines.Add(
                $"중간평가 ({Date(MidpointReviewDay)}): 완료 {completed}/{Groups.Count}, 지연 {overdue}, 실패 {failed}");
        }

        private void NormalizeLoadedData()
        {
            if (Groups.All(group => group.Priority == 0))
                for (int i = 0; i < Groups.Count; i++) Groups[i].Priority = i;
            NormalizeWorkPriorities();
            foreach (WorkGroup group in Groups)
                if (group.PredecessorIds == null) group.PredecessorIds = Array.Empty<string>();
            foreach (WorkTask task in Tasks)
            {
                task.AssignedCharacter = task.AssignedCharacter < -1 ? -1 : task.AssignedCharacter;
                task.PlannedCharacter = task.PlannedCharacter < -1 ? -1 : task.PlannedCharacter;
                task.ScheduledWorker = task.ScheduledWorker < -1 ? -1 : task.ScheduledWorker;
                if (task.AssignedCharacter >= Crew.Count)
                {
                    task.AssignedCharacter = -1;
                    task.IsParallelAssignment = false;
                }
                if (task.PlannedCharacter >= Crew.Count) task.PlannedCharacter = -1;
                if (task.ScheduledWorker >= Crew.Count)
                {
                    task.ScheduledDay = 0;
                    task.ScheduledWorker = -1;
                }
                if (task.ScheduledDay <= 0 || task.ScheduledWorker < 0)
                {
                    task.ScheduledDay = 0;
                    task.ScheduledWorker = -1;
                }
                if (task.Progress > 0f && task.StartedDay <= 0)
                {
                    int referenceDay = task.State == TaskState.Complete
                        ? Math.Max(1, Day - 1)
                        : Day;
                    int elapsedDays = (int)task.Progress;
                    if (task.Progress - elapsedDays > .001f) elapsedDays++;
                    task.StartedDay = Math.Max(1,
                        referenceDay - elapsedDays + 1);
                }
                if (task.State == TaskState.Complete && task.CompletedDay <= 0)
                    task.CompletedDay = Math.Max(task.StartedDay, Day - 1);
                if (task.IncidentCheckpointMask == 0)
                {
                    if (task.StartedDay > 0 || task.Progress > 0f) task.IncidentCheckpointMask |= 1;
                    if (task.Completion + .001f >= .5f) task.IncidentCheckpointMask |= 2;
                    if (task.State == TaskState.Complete) task.IncidentCheckpointMask |= 4;
                }
                BackfillGeneratedWordIds(task);
                BackfillRequiredCompetencies(task);
                NormalizeStakeholderTaskBlock(task);
                task.Records = task.Records ?? new List<TaskRecord>();
                task.ForcedCompletionPenalty = Math.Max(0f,
                    Math.Min(1f, task.ForcedCompletionPenalty));
                if (task.DelayDays < 0) task.DelayDays = 0;
                WorkGroup group = ParentWork(task);
                if (group != null)
                {
                    if (group.PortfolioTarget) group.SoftDeadlineMissed = false;
                    task.Deadline = group.HardDeadline;
                }
            }
            for (int i = 0; i < Crew.Count; i++)
            {
                CrewMember member = Crew[i];
                if (member.PortraitVersion <= 0) member.PortraitVersion = CrewPortraitCatalog.CurrentVersion;
                if (member.PortraitSeed <= 0) member.PortraitSeed = CrewPortraitCatalog.StableSeedForRosterSlot(i);
                if (string.IsNullOrEmpty(member.PortraitAddress) ||
                    member.PortraitAddress.StartsWith("portraits/crew/crew-", StringComparison.Ordinal))
                    member.PortraitAddress = CrewPortraitCatalog.CompleteAddress(member.PortraitSeed);
                member.History = member.History ?? new List<string>();
                if (member.EmploymentStartDay <= 0) member.EmploymentStartDay = 1;
                if (member.Departed && member.EmploymentEndDay <= 0)
                    member.EmploymentEndDay = Math.Max(member.EmploymentStartDay,
                        member.LastPersonnelEventDay > 0 ? member.LastPersonnelEventDay : Day);
                if (i < crewPortraits.Length && string.IsNullOrEmpty(member.PortraitLabel))
                    member.PortraitLabel = crewPortraits[i];
                if (i < crewPortraitAddresses.Length && string.IsNullOrEmpty(member.PortraitAddress))
                    member.PortraitAddress = crewPortraitAddresses[i];
                if (i < crewPersonalities.Length && string.IsNullOrEmpty(member.Personality))
                    member.Personality = crewPersonalities[i];
                if (i < crewMemos.Length && string.IsNullOrEmpty(member.Memo))
                    member.Memo = crewMemos[i];
                if (member.Perks == null)
                    member.Perks = i < crewPerks.Length && crewPerks[i] != null
                        ? crewPerks[i]
                        : Array.Empty<string>();
                if (member.Competencies == null || member.Competencies.Length != CrewMember.CompetencyCount)
                    member.Competencies = i < crewCompetencies.Length && crewCompetencies[i] != null
                        ? (int[])crewCompetencies[i].Clone()
                        : new int[CrewMember.CompetencyCount];
                member.RestScheduled = false;
            }
            int highestRandomWorkId = Groups.Where(group => group.Id != null &&
                    (group.Id.StartsWith("random-work-") || group.Id.StartsWith("proposal-work-")))
                .Select(group => group.Id.StartsWith("random-work-")
                    ? int.TryParse(group.Id.Substring(12), out int randomValue) ? randomValue : 0
                    : int.TryParse(group.Id.Substring(14), out int proposalValue) ? proposalValue : 0)
                .DefaultIfEmpty(0).Max();
            nextRandomWorkId = highestRandomWorkId;
        }

        private void NormalizeStakeholderTaskBlock(WorkTask task)
        {
            if (task == null || string.IsNullOrEmpty(task.StakeholderRequestId)) return;
            StakeholderTaskDefinition target = StakeholderTargetTaskDefinition(task);
            if (target == null) return;
            if (UsesCatalogPlanning(task.StakeholderRequestId))
            {
                task.SelectedOptionIds = task.SelectedOptionIds ?? new string[0];
                task.Name = target.Name;
                task.Required = task.ScopeIncluded;
                task.RequiredRole = target.RequiredRole;
                task.RequiredCompetencies = Copy(target.RequiredCompetencies);
                task.MinimumCompetencies = Copy(target.MinimumCompetencies);
                task.RequiredWork = task.ScopeIncluded ? target.RequiredWork : 0f;
                if (target.Options != null)
                    foreach (StakeholderOptionDefinition option in target.Options)
                        if (task.SelectedOptionIds.Contains(option.Id))
                            task.RequiredWork += option.AdditionalWork;
                task.SelectedTaskBlockId = task.ScopeIncluded ? target.Id : string.Empty;
                task.SelectedInterpretationId = task.ScopeIncluded ? "base" : string.Empty;
                return;
            }
            if (string.IsNullOrEmpty(task.SelectedTaskBlockId) &&
                !string.IsNullOrEmpty(task.SelectedInterpretationId))
                task.SelectedTaskBlockId = target.Id;
            StakeholderTaskDefinition selected = StakeholderTaskDefinition(task);
            if (selected?.Interpretations != null)
                foreach (StakeholderInterpretationDefinition interpretation in selected.Interpretations)
                    if (interpretation.Id == task.SelectedInterpretationId)
                    {
                        ApplyStakeholderTaskBlock(task, selected, interpretation);
                        return;
                    }
            if (task.Progress <= 0f && task.State != TaskState.Complete)
            {
                task.Name = StakeholderSlotName(task);
                task.RequiredWork = 0f;
                task.RequiredCompetencies = new int[0];
                task.MinimumCompetencies = new int[0];
                task.SelectedTaskBlockId = string.Empty;
                task.SelectedInterpretationId = string.Empty;
                task.SelectedIntentTags = new string[0];
                if (task.AssignedCharacter >= 0) Detach(task, false);
            }
        }

        private void NormalizeWorkPriorities()
        {
            List<WorkGroup> ordered = Groups.OrderBy(group => group.Priority)
                .ThenBy(group => group.Id).ToList();
            for (int i = 0; i < ordered.Count; i++) ordered[i].Priority = i;
        }

        private int NextWorkPriority()
        {
            int highest = -1;
            foreach (WorkGroup group in Groups)
                if (group.Priority > highest) highest = group.Priority;
            return highest + 1;
        }

        private void MigrateLegacyGeneratedSideMissions()
        {
            foreach (WorkGroup group in Groups)
            {
                if (group.Id == null || !group.Id.StartsWith("random-work-") ||
                    group.State == WorkState.Complete || group.State == WorkState.Failed) continue;
                MailEvent offer = Mail.FirstOrDefault(mail => mail.TargetWorkId == group.Id);
                if (offer != null && (offer.IsProposal || offer.IsBossRequest)) continue;
                if (offer != null)
                {
                    bool hasStarted = Tasks.Any(task => task.GroupId == group.Id &&
                        (task.StartedDay > 0 || task.Progress > 0f));
                    if (!offer.Resolved && !hasStarted) group.AwaitingAcceptance = true;
                    offer.ActivatesWork = true;
                    offer.IsBossRequest = true;
                    offer.Instruction =
                        $"맡으려면 수락하세요. 실패 시 자원 {group.HardPenaltyCredits}가 차감됩니다.";
                }
                List<WorkTask> children = Tasks.Where(task => task.GroupId == group.Id).ToList();
                if (children.Count != 1 || children[0].Kind != TaskKind.SideMission) continue;

                WorkTask previous = children[0];
                group.SoftDeadline += 2;
                group.HardDeadline += 2;
                previous.Deadline = group.HardDeadline;
                RiskLevel missionRisk = previous.Risk;
                string idSuffix = group.Id.Substring(12);
                for (int taskIndex = 2; taskIndex <= 3; taskIndex++)
                {
                    RandomTaskTarget target =
                        randomTaskWords.Targets[random.Next(randomTaskWords.Targets.Length)];
                    RandomTaskAction action = SelectRandomAction(target.Role);
                    RandomTaskAdjective adjective =
                        randomTaskWords.Adjectives[random.Next(randomTaskWords.Adjectives.Length)];
                    var task = new WorkTask
                    {
                        Id = $"random-task-{idSuffix}-{taskIndex}",
                        Name = $"{adjective.Text} {target.Text} {action.Text}",
                        Kind = TaskKind.SideMission,
                        RequiredRole = action.Role,
                        RequiredCompetencies = MergeCompetencies(
                            target.RequiredCompetencies, action.RequiredCompetencies),
                        RequiredWork = random.Next(balance.RandomWorkMinRequiredDays,
                            balance.RandomWorkMaxRequiredDays + 1),
                        Required = true,
                        PrerequisiteId = previous.Id,
                        Deadline = group.HardDeadline,
                        State = TaskState.Locked,
                        GroupId = group.Id,
                        Risk = adjective.Risk,
                        Importance = adjective.Risk == RiskLevel.High
                            ? ImportanceLevel.High
                            : ImportanceLevel.Medium,
                        Difficulty = Math.Max(1, Math.Min(5,
                            adjective.Difficulty + target.Difficulty + action.Difficulty)),
                        GeneratedAdjectiveId = adjective.Id,
                        GeneratedTargetId = target.Id,
                        GeneratedActionId = action.Id
                    };
                    if ((int)task.Risk > (int)missionRisk) missionRisk = task.Risk;
                    Tasks.Add(task);
                    previous = task;
                }

                if (offer == null) continue;
                offer.Subject = $"사이드 미션 제안: {group.Name}";
                offer.Body = $"3개 하위 일감으로 재구성된 개척 임무입니다. 성공 보상은 자원 {group.RewardCredits}입니다.";
                offer.TargetTaskId = children[0].Id;
                offer.Risk = missionRisk;
            }
        }

        private void BackfillGeneratedWordIds(WorkTask task)
        {
            if (task == null || task.Kind != TaskKind.SideMission ||
                !string.IsNullOrEmpty(task.GeneratedAdjectiveId) ||
                string.IsNullOrEmpty(task.Name)) return;

            foreach (RandomTaskAdjective adjective in randomTaskWords.Adjectives)
            {
                foreach (RandomTaskTarget target in randomTaskWords.Targets)
                {
                    foreach (RandomTaskAction action in randomTaskWords.Actions)
                    {
                        if (target.Role != action.Role ||
                            task.Name != $"{adjective.Text} {target.Text} {action.Text}") continue;
                        task.GeneratedAdjectiveId = adjective.Id;
                        task.GeneratedTargetId = target.Id;
                        task.GeneratedActionId = action.Id;
                        return;
                    }
                }
            }
        }

        private void BackfillRequiredCompetencies(WorkTask task)
        {
            if (task.RequiredCompetencies != null && task.RequiredCompetencies.Length > 0) return;
            foreach (WorkTask definition in baseTasks)
            {
                if (definition.Id != task.Id || definition.RequiredCompetencies == null) continue;
                task.RequiredCompetencies = (int[])definition.RequiredCompetencies.Clone();
                return;
            }
            RandomTaskTarget target = null;
            RandomTaskAction action = null;
            foreach (RandomTaskTarget candidate in randomTaskWords.Targets)
                if (candidate.Id == task.GeneratedTargetId) target = candidate;
            foreach (RandomTaskAction candidate in randomTaskWords.Actions)
                if (candidate.Id == task.GeneratedActionId) action = candidate;
            task.RequiredCompetencies = target != null && action != null
                ? MergeCompetencies(target.RequiredCompetencies, action.RequiredCompetencies)
                : new[] { (int)task.RequiredRole };
        }

        private WorkGroup ParentWork(WorkTask task) =>
            Groups.FirstOrDefault(group => group.Id == task.GroupId);

        private static bool IsOngoingAssignment(WorkTask task) => task != null &&
            task.State != TaskState.Complete && task.State != TaskState.Failed;

        private void AddAssignmentRecord(WorkTask task, int crewIndex, string text)
        {
            CrewMember member = Crew[crewIndex];
            AddRecord(task, member.Name, RecordKind.Note, text, crewIndex,
                0f, TaskOutcome.None, task.IsParallelAssignment);
            member.History.Add($"{Date(Day)}: {task.Name} 배정");
            Log($"{member.Name} → {task.Name}");
        }

        private void AddRecord(WorkTask task, string actor, RecordKind kind, string text,
            int crewIndex = -1, float output = 0f, TaskOutcome outcome = TaskOutcome.None,
            bool parallel = false)
        {
            task.Records = task.Records ?? new List<TaskRecord>();
            task.Records.Add(new TaskRecord
            {
                Day = Day,
                Actor = actor,
                Kind = kind,
                Text = text,
                CrewIndex = crewIndex,
                Output = output,
                Outcome = outcome,
                Parallel = parallel
            });
        }

        private void Log(string text)
        {
            SystemLog.Add($"{Date(Day)}  {text}");
            if (SystemLog.Count > 100) SystemLog.RemoveAt(0);
        }
    }
}
