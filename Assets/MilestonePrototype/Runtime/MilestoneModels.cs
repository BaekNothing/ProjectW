using System;
using System.Collections.Generic;

namespace ProjectW.MilestonePrototype
{
    public enum WorkRole { Tech, Analysis, Management, Adaptation }
    public enum TaskKind { Milestone, SideMission, Recovery, Regeneration }
    public enum TaskState { Locked, Available, Active, Complete, Failed }
    public enum WorkState { Locked, Available, InProgress, Complete, Failed }
    public enum RiskLevel { Low, Medium, High }
    public enum ImportanceLevel { Low, Medium, High }
    public enum RecordKind { Output, Note, Issue, Absence }
    public enum TaskOutcome { None, Failure, Success, GreatSuccess }
    public enum Weekday { Monday, Tuesday, Wednesday, Thursday, Friday, Saturday, Sunday }
    public enum ProposalStage { None, Draft, Question, Accepted, Declined }
    public enum ProposalPitch { Stability, Growth, Efficiency, Decline }
    public enum BossPreference { Stability, Growth, Efficiency }
    public enum CrewOperatingMode { Starter, Support, Recovery, Emergency }
    public enum OperationsStyle { Continuity, Balanced, Deadline, Growth }
    public enum PersonnelRequestKind { None, JobChange, Illness, Vacation, SalaryIncrease, FamilyEvent }
    public enum RecruitmentQuality { None, Developing, Standard, Exceptional }

    [Serializable]
    public sealed class CrewRelationship
    {
        public string CrewAId;
        public string CrewBId;
        public int AffinityAToB = 50;
        public int AffinityBToA = 50;
        public int Teamwork = 20;
        public int LastChangedDay;
        public string LastReason;
        public List<string> History = new List<string>();
    }

    [Serializable]
    public sealed class PersonalitySocialDefinition
    {
        public string Name;
        public int Pace;
        public int Risk;
        public int Flexibility;
        public int Sociability;
        public int Empathy;
    }

    [Serializable]
    public sealed class WorkTask
    {
        public string Id;
        public string Name;
        public TaskKind Kind;
        public WorkRole RequiredRole;
        public int[] RequiredCompetencies;
        public float RequiredWork;
        public float Progress;
        public int Deadline;
        public bool Required;
        public string PrerequisiteId;
        public bool IntegrationGate;
        // Zero retains the full-completion rule for ordinary dependencies.
        public int PrerequisitePercent;

        public bool CanFollow(WorkTask predecessor) =>
            predecessor.State == TaskState.Complete || PrerequisitePercent > 0 &&
            (StartedDay > 0 || AssignedCharacter >= 0 ||
             predecessor.Progress >= predecessor.EffectiveRequiredWork * PrerequisitePercent / 100f);

        public float WorkUntilHandoff(WorkTask predecessor) => PrerequisitePercent > 0
            ? Math.Max(0f, predecessor.EffectiveRequiredWork * PrerequisitePercent / 100f - predecessor.Progress)
            : predecessor.RemainingWork;
        public int SupportDay;
        public int AssignedCharacter = -1;
        public string AssignedEmployeeId;
        public bool IsParallelAssignment;
        public TaskState State;
        public int DelayDays;
        public float ForcedCompletionPenalty;
        public string GroupId;
        public RiskLevel Risk;
        public ImportanceLevel Importance;
        public float ContextCostDays;
        public int SplitCount;
        public int LastWorker = -1;
        public int Difficulty;
        public float LastOutput;
        public TaskOutcome LastOutcome;
        public int StageOpenDay;
        public string ForecastEmployeeId;
        public float ForecastOutput;
        public int ReservedThrough;
        public int ForecastStart;
        public int ForecastEnd;
        public int StageTargetDay;
        public int ScheduledDay;
        public int ScheduledWorker = -1;
        public string ScheduledEmployeeId;
        public int StartedDay;
        public int CompletedDay;
        public int IncidentCheckpointMask;
        public string GeneratedAdjectiveId;
        public string GeneratedTargetId;
        public string GeneratedActionId;
        public string StakeholderRequestId;
        public int ContributionWeight;
        public int[] MinimumCompetencies;
        public int PlannedCharacter = -1;
        public string PlannedEmployeeId;
        public string SelectedTaskBlockId;
        public string SelectedInterpretationId;
        public string[] SelectedIntentTags;
        public bool ScopeIncluded;
        public string[] SelectedOptionIds;
        public List<TaskRecord> Records = new List<TaskRecord>();

        public int TargetEffort;
        public int OutputQuality;
        public int EffortPercent => TargetEffort >= 100 && TargetEffort <= 260 ? TargetEffort : 100;
        public float EffectiveRequiredWork => RequiredWork * (EffortPercent / 100f) + ContextCostDays;
        public float RemainingWork => Math.Max(0f, EffectiveRequiredWork - Progress);
        public float Completion => EffectiveRequiredWork <= 0 ? 1f : Math.Min(1f, Progress / EffectiveRequiredWork);
    }

    [Serializable]
    public sealed class CrewMember
    {
        public const int CompetencyCount = 6;
        public const int MinimumCompetency = 2;
        public const int MaximumCompetency = 7;

        public string Id;
        public string Name;
        public string PortraitLabel;
        public string PortraitAddress;
        public int PortraitVersion;
        public int PortraitSeed;
        public string Personality;
        public string Memo;
        public string[] Perks;
        public WorkRole Specialty;
        public int Skill;
        public int[] Competencies;
        public int Fatigue;
        // Missing fields in pre-health saves deserialize as zero, meaning fully healthy.
        public int HealthLoss;
        public int Health => 100 - HealthLoss;
        public int Dissatisfaction;
        public int Experience;
        public int InjuryDays;
        public int RegenerationCount;
        public int Trust;
        public int Pride;
        public int Authority;
        public int Mental = 70;
        public float DailyOutput = 1f;
        public bool RestScheduled;
        public int MedicalLeaveDay;
        public int MedicalHalfDay;
        public int MedicalFileUpdatedDay;
        public int MedicalFileHealth;
        public int MedicalFileFatigue;
        public int MedicalFileMental;
        public int MedicalFileTrust;
        public bool Departed;
        public int PersonalLeaveDays;
        public PersonnelRequestKind ActiveAbsenceKind;
        public int PlannedLeaveStartDay;
        public int PlannedLeaveDays;
        public int AnnualLeaveYear;
        public int AnnualLeaveUsed;
        public int SalaryAdjustment;
        public bool FoundingMember;
        public bool Representative;
        public int EntryAge;
        public bool Accountant;
        public bool TeamLead;
        public int ExecutiveMode; // 0 normal, 1 weekends, 2 management only
        public bool ManagementOnly => Representative && ExecutiveMode == 2;
        public string PersonnelName => Name + (Representative ? " (대표)" : Accountant ? " (전문 회계인)" : "");
        public int LastPersonnelEventDay;
        public int RecruitmentCompletionDay;
        public RecruitmentQuality RecruitmentQuality;
        public int RecruitmentCount;
        public int EmploymentStartDay = 1;
        public int EmploymentEndDay;
        public List<string> History = new List<string>();

        public bool Available => !Departed && !ManagementOnly && InjuryDays <= 0 && PersonalLeaveDays <= 0 && !RestScheduled;
        public string Condition => Departed ? "퇴사" : PersonalLeaveDays > 0 ? $"{MilestoneSimulation.AbsenceLabel(ActiveAbsenceKind)} {PersonalLeaveDays}일" :
            InjuryDays > 0 ? $"건강 회복 {InjuryDays}일" : Fatigue >= 80 ? "소진" :
            Fatigue >= 55 ? "과로" : Fatigue >= 30 ? "피로" : "정상";

        public static string CompetencyGrade(int value)
        {
            if (value >= 7) return "S";
            if (value == 6) return "A";
            if (value == 5) return "B";
            if (value == 4) return "C";
            if (value == 3) return "D";
            return "F";
        }
    }

    public sealed class DayReport
    {
        public readonly List<string> Lines = new List<string>();
    }

    [Serializable]
    public sealed class TaskRecord
    {
        public int Day;
        public string Actor;
        public RecordKind Kind;
        public string Text;
        public int CrewIndex = -1;
        public float Output;
        public TaskOutcome Outcome;
        public bool Parallel;
    }

    [Serializable]
    public sealed class WorkGroup
    {
        public string CompanyOpportunityId;
        public CompanyOpportunityKind CompanyKind;
        public int SalesChannel;
        public string DefenseServiceId;
        public int ClientsAtRisk;
        public int ClientId;
        public int[] RiskClientIds;
        public int CompanyIndustry = -1;
        public int CompanyScale = 1;
        public ResearchPath Research;
        public int ResearchChance;
        public int CompanyPlannedDurationDays;
        public bool PortfolioTarget => CompanyKind == CompanyOpportunityKind.Research && Research == ResearchPath.Foundation;
        public string ReviewTaskId;
        public int DueQuality, ExtensionDay;
        public int LateDays, Damages, NightPay;
        public bool InBreach => LateDays > 0 && State != WorkState.Complete && State != WorkState.Failed;
        public int WarrantyDay, ReferralDay, ReferralExpiry;
        public bool OffersSupport, Warranty, RiskReported;
        public int SupportCycle, NextSupportDay, SupportStartDay;
        public bool DeliveryExtended, AcceptedPartial;
        public int ExpectedQuality => CompanyScale >= 3 ? 85 : CompanyScale == 2 ? 70 : 55;
        public int FinalQuality;
        public int QualityAdjustment;
        public int BaseQuality;
        public bool HasDeliverable => CompanyPlannedDurationDays > 0 &&
            (CompanyKind == CompanyOpportunityKind.Research || CompanyKind == CompanyOpportunityKind.Service ||
             CompanyKind == CompanyOpportunityKind.Maintenance || CompanyKind == CompanyOpportunityKind.Contract ||
             CompanyKind == CompanyOpportunityKind.Grant);
        public string TrainingEmployeeId;
        public string MaintenanceServiceId;
        public string Id;
        public string Name;
        public int SoftDeadline;
        public int HardDeadline;
        public bool Required = true;
        public string[] PredecessorIds;
        public WorkState State;
        public bool SoftDeadlineMissed;
        public int RewardCredits;
        public int SoftPenaltyCredits;
        public int HardPenaltyCredits;
        public bool RewardClaimed;
        public bool SoftPenaltyApplied;
        public bool HardPenaltyApplied;
        public int RevealDay;
        public bool AwaitingAcceptance;
        public int ProposalCostCredits;
        public int ProposalSoftDurationDays;
        public int ProposalHardDurationDays;
        public int Priority;
        public bool Urgent;
        public bool AllOut;
        public string StakeholderRequestId;
    }

    [Serializable]
    public sealed class TaskSystemBalance
    {
        public float PrimaryProgressDays = 1f;
        public float ParallelProgressDays = 1f;
        public float ParallelMaximumRemainingDays = 1f;
        public float InterruptionCostDays = .5f;
        public float ResumptionCostDays = .5f;
        public int MatchingFatigue = 4;
        public int MismatchedFatigue = 7;
        public int ParallelFatigue = 5;
        public int SpecialtyMismatchDissatisfaction = 3;
        public int CompetencyGapDissatisfaction = 2;
        public int ParallelDissatisfaction = 5;
        public int RestDissatisfactionRecovery = 4;
        public int WeekendDissatisfactionRecovery = 6;
        public float MaximumDissatisfactionEfficiencyPenalty = .4f;
        public int SoftDeadlineFatigue = 4;
        public int RestRecovery = 9;
        public int WeekendFatigueRecovery = 9;
        public int WeekendMentalRecovery = 8;
        public int WeekendInjuryRecoveryChance = 35;
        public int FirstRegularCheckupDay = 61;
        public int RegularCheckupIntervalDays = 56;
        public int UnscheduledCheckupResourceCost = 1;
        public int RegenerationResourceCost = 3;
        public int RegenerationAbilityInheritanceCost = 5;
        public int RegenerationPerkInheritanceCost = 4;
        public int PersonnelFirstDay = 15;
        public int PersonnelGlobalCooldownDays = 21;
        public int PersonnelWorkerCooldownDays = 45;
        public int PersonnelDailyTriggerChancePercent = 5;
        public int PersonnelJobChangeDissatisfaction = 60;
        public int PersonnelJobChangeTrust = 35;
        public int PersonnelIllnessFatigue = 75;
        public int PersonnelIllnessMental = 35;
        public int PersonnelVacationFatigue = 55;
        public int PersonnelVacationMental = 55;
        public int PersonnelSalaryExperienceStep = 30;
        public int PersonnelVacationLeadDays = 2;
        public int PersonnelVacationDays = 3;
        public int PersonnelSickLeaveDays = 3;
        public int PersonnelRetentionCost = 2;
        public int PersonnelSalaryIncrease = 1;
        public int RecruitmentMinimumDays = 5;
        public int RecruitmentMaximumDays = 10;
        public int HandoverMinimumRetentionPercent = 45;
        public int HandoverMaximumRetentionPercent = 85;
        public int HandoverMinimumDelayDays = 1;
        public int HandoverMaximumDelayDays = 3;
        public int HandoverFatigue = 8;
        public int HandoverDissatisfaction = 5;
        public int RelationshipInitialAffinity = 50;
        public int RelationshipInitialTeamwork = 20;
        public int RelationshipDailyAffinityLimit = 3;
        public int RelationshipDailyTeamworkLimit = 4;
        public int RelationshipHealthyFailureAffinityLoss = 1;
        public int RelationshipAbsenceAffinityLoss = 1;
        public int RelationshipAbsenceTeamworkLoss = 1;
        public int RelationshipSuccessTeamworkGain = 1;
        public int RelationshipGreatSuccessAffinityGain = 1;
        public int RelationshipGreatSuccessTeamworkGain = 2;
        public float RelationshipMinimumEfficiency = .9f;
        public float RelationshipMaximumEfficiency = 1.1f;
        public float RelationshipStaffingScoreWeight = 12f;
        public int RegenerationPersonalityRetentionWeight = 60;
        public int PayrollIntervalDays = 30;
        public int BaseSalary = 1;
        public int ExperiencePerSalaryIncrease = 20;
        public int SalaryIncrease = 1;
        public int HighFatigueAccidentChance = 28;
        public int MediumFatigueAccidentChance = 10;
        public int MismatchAccidentChance = 6;
        public int SideMissionLimit = 3;
        public int BaseSideMissionChance = 8;
        public int RandomWorkLimit = 3;
        public int RandomWorkMinSoftDays = 3;
        public int RandomWorkMaxSoftDays = 6;
        public int RandomWorkHardDeadlineDays = 3;
        public int RandomWorkMinReward = 2;
        public int RandomWorkMaxReward = 5;
        public int RandomWorkSoftPenalty = 1;
        public int RandomWorkHardPenalty = 4;
        public int RandomWorkDependencyChance = 15;
        public int RandomWorkChanceScalePercent = 80;
        public int RandomWorkMinRequiredDays = 1;
        public int RandomWorkMaxRequiredDays = 2;
        public float PlanningCycleWork = 3f;
        public int PlanningProposalMin = 3;
        public int PlanningProposalMax = 4;
        public float PlanningPerkOutputMultiplier = 1.25f;
        public float PrerequisiteProgressLimit = .3f;
        public int GreatSuccessSpilloverChance = 80;
        public float GreatSuccessSpilloverProgress = .3f;
        public float StalledParallelCompletionThreshold = .8f;
        public int StalledParallelForceDays = 14;
        public float ForcedCompletionOutcomePenaltyScale = .5f;
        public int LowOutputChance = 20;
        public int HighOutputChance = 20;
        public int FreshLowOutputChance = 5;
        public int FreshHighOutputChance = 35;
        public int ExhaustedLowOutputChance = 100;
        public int ExhaustedHighOutputChance = 0;
        public float LowOutputMultiplier = .7f;
        public float HighOutputMultiplier = 1.3f;
    }

    [Serializable]
    public sealed class RandomTaskAdjective
    {
        public string Id;
        public string Text;
        public RiskLevel Risk;
        public int Difficulty;
    }

    [Serializable]
    public sealed class RandomTaskTarget
    {
        public string Id;
        public string Text;
        public WorkRole Role;
        public int[] RequiredCompetencies;
        public int Difficulty;
    }

    [Serializable]
    public sealed class RandomTaskAction
    {
        public string Id;
        public string Text;
        public WorkRole Role;
        public int[] RequiredCompetencies;
        public int Difficulty;
    }

    [Serializable]
    public sealed class RandomTaskWordPool
    {
        public RandomTaskAdjective[] Adjectives;
        public RandomTaskTarget[] Targets;
        public RandomTaskAction[] Actions;
    }

    [Serializable]
    public sealed class PerkDefinition
    {
        public string Name;
        public string Description;
        public float IncidentStartMultiplier = 1f;
        public float IncidentHalfMultiplier = 1f;
        public float IncidentCompleteMultiplier = 1f;
        public float FatigueCostMultiplier = 1f;
        public float RestRecoveryMultiplier = 1f;
        public float WeekendRecoveryMultiplier = 1f;
    }

    public sealed class IncidentChancePreview
    {
        public int CheckpointPercent;
        public int ChanceBasisPoints;
        public float TotalMultiplier;
        public string Formula;
    }

    public sealed class TaskCostPreview
    {
        public float RemainingDays;
        public float AdditionalContextDays;
        public int PrimaryFatigue;
        public int ParallelFatigue;
        public bool CanRunInParallel;
        public float CompetencyMultiplier;
    }

    public sealed class ProposalEstimate
    {
        public int TaskCount;
        public float TotalWork;
        public int CostCredits;
        public int RewardCredits;
        public int SoftDeadlineDay;
        public int HardDeadlineDay;
        public int SoftDurationDays;
        public int HardDurationDays;
        public RiskLevel Risk;
    }

    [Serializable]
    public sealed class ReadyMadeProposal
    {
        public string Id;
        public int BatchId;
        public int CreatedDay;
        public int ExpiresDay;
        public string TargetId;
        public string[] ActionIds;
        public ProposalPitch Pitch;
        public int CostCredits;
        public int RewardCredits;
        public float TotalWork;
        public RiskLevel Risk;
        public int SoftDurationDays;
        public int HardDurationDays;
        public string PlannerName;
    }

    public sealed class TaskScheduleEstimate
    {
        public string TaskId;
        public int WorkerIndex;
        public float ExpectedDailyOutput;
        public float EstimatedWork;
        public int DurationDays;
        public int StartDay;
        public int CompletionDay;
        public int SuccessorStart => Math.Max(CompletionDay, ReservedThrough) + 1;
        public int ReservedThrough;
        public bool RollingStart;
        public string StartReason;
    }

    [Serializable]
    public sealed class AssignmentRule
    {
        public TaskKind Kind;
        public WorkRole RequiredRole;
        public int Difficulty;
        public RiskLevel Risk;
        public ImportanceLevel Importance;
        public string CrewName;
        public int UpdateCount;

        public bool Matches(WorkTask task) =>
            task != null &&
            Kind == task.Kind &&
            RequiredRole == task.RequiredRole &&
            Difficulty == task.Difficulty &&
            Risk == task.Risk &&
            Importance == task.Importance;
    }

    [Serializable]
    public sealed class RoleDepthChart
    {
        public WorkRole Role;
        public int[] CrewOrder;
    }

    [Serializable]
    public sealed class CrewOperatingPolicy
    {
        public int CrewIndex;
        public CrewOperatingMode Mode;
        public int FatigueLimit = 70;
    }

    [Serializable]
    public sealed class StaffingPlan
    {
        public OperationsStyle Style = OperationsStyle.Balanced;
        public RoleDepthChart[] RoleDepthCharts;
        public CrewOperatingPolicy[] CrewPolicies;
    }

    [Serializable]
    public sealed class RecruitmentRequest
    {
        public string Id;
        public int RequestedDay;
        public int CompletionDay;
        public string CandidateName;
        public int PortraitVersion;
        public int PortraitSeed;
        public string ReplacementCrewName;
        public WorkRole TargetSpecialty;
        public int BaselineCrewIndex;
        public RecruitmentQuality Quality;
        public bool Completed;
        public bool Accountant;
        public int HiredCrewIndex = -1;
    }

    [Serializable]
    public sealed class TaskSystemData
    {
        public CompanySettings Company;
        public int SchemaVersion;
        public string TransferCategory;
        public int CampaignEndDay;
        public int MidpointReviewDay;
        public int StartingResources;
        public TaskSystemBalance Balance;
        public WorkGroup[] Works;
        public WorkTask[] Tasks;
        public CrewMember[] Crew;
        public PersonalitySocialDefinition[] PersonalityDefinitions;
        public string[] RecruitmentFamilyNames;
        public string[] RecruitmentGivenNames;
        public PerkDefinition[] PerkDefinitions;
        public RandomTaskWordPool RandomTaskWords;
        public MailEvent[] Mail;
        public CriticalEventDefinition[] CriticalEvents;
        public CodexEntry[] Codex;
        public StakeholderRequestDefinition[] StakeholderRequests;
    }

    [Serializable]
    public sealed class StakeholderRequestDefinition
    {
        public string Id;
        public string MailId;
        public string Stakeholder;
        public string ProjectName;
        public string Brief;
        public int PlannedWeeks;
        public int SoftDeadlineDays;
        public int HardDeadlineDays;
        public int InitialClarity;
        public int PlanAcceptanceScore = 70;
        public int MaxPlanRejections = 3;
        public int PlanReviewMinDays = 1;
        public int PlanReviewMaxDays = 3;
        public float LateScoreMultiplier = .8f;
        public StakeholderClarificationDefinition[] Clarifications;
        public StakeholderGuidanceDefinition[] Guidance;
        public StakeholderTaskDefinition[] Tasks;
        public int MinimumSelectedTasks = 1;
    }

    [Serializable]
    public sealed class StakeholderClarificationDefinition
    {
        public string Id;
        public string Name;
        public int LeadDays;
        public int ClarityGain;
    }

    [Serializable]
    public sealed class StakeholderGuidanceDefinition
    {
        public int MinimumClarity;
        public string Text;
    }

    [Serializable]
    public sealed class StakeholderTaskDefinition
    {
        public string Id;
        public string Name;
        public int ContributionWeight;
        public WorkRole RequiredRole;
        public int[] RequiredCompetencies;
        public int[] MinimumCompetencies;
        public float RequiredWork;
        public string[] TargetIntentTags;
        public StakeholderInterpretationDefinition[] Interpretations;
        public string Description;
        public bool DefaultIncluded;
        public bool TargetIncluded;
        public string[] RequiredInformation;
        public StakeholderOptionDefinition[] Options;
    }

    [Serializable]
    public sealed class StakeholderOptionDefinition
    {
        public string Id;
        public string Name;
        public string Description;
        public float AdditionalWork;
        public bool TargetIncluded;
        public string[] RequiredInformation;
        public string[] RiskNotes;
        public string[] ConflictingOptionIds;
    }

    [Serializable]
    public sealed class StakeholderInterpretationDefinition
    {
        public string Id;
        public string Name;
        public string Description;
        public string[] IntentTags;
    }

    [Serializable]
    public sealed class StakeholderRequestState
    {
        public string Id;
        public string MailId;
        public string WorkId;
        public int Clarity;
        public bool PlanningStarted;
        public bool PlanConfirmed;
        public bool PlanFailed;
        public int PlanSubmissionCount;
        public int PlanRejectionCount;
        public int PendingPlanReviewDay;
        public int LastPlanProjectedCompletionDay;
        public int LastPlanProjectedFit = -1;
        public string LastPlanReviewMessage;
        public string PendingClarificationId;
        public int PendingClarificationDay;
        public int FitScore = -1;
        public int ScoredDay;
    }

    [Serializable]
    public sealed class CriticalEventDefinition
    {
        public string Id;
        public int StartDay;
        public string FirstNodeId;
        public string Condition;
        public string FateName;
        public int MinPhase;
        public CriticalEventNode[] Nodes;
    }

    [Serializable]
    public sealed class CriticalEventNode
    {
        public string Id;
        public string From;
        public string Subject;
        public string Body;
        public RiskLevel Risk;
        public CriticalEventChoice[] Choices;
    }

    [Serializable]
    public sealed class CriticalEventChoice
    {
        public string Id;
        public string Text;
        public string Forecast;
        public CriticalEventOutcome[] Outcomes;
    }

    [Serializable]
    public sealed class CriticalEventOutcome
    {
        public int Weight;
        public string Text;
        public int ResourceDelta;
        public int CrewIndex = -1;
        public int FatigueDelta;
        public int SuccessChanceDelta;
        public string NextNodeId;
    }

    [Serializable]
    public sealed class MailEvent
    {
        public int ClientId;
        public string Id;
        public int ArrivalDay;
        public string From;
        public string Subject;
        public string Body;
        public string Instruction;
        public string TargetTaskId;
        public string TargetWorkId;
        public int DeadlineDelta;
        public int ResourceDelta;
        public RiskLevel Risk;
          public bool Read;
          public bool Resolved;
          public bool ActivatesWork;
          public bool IsCritical;
          public string CriticalEventId;
          public string CriticalNodeId;
          public bool IsMedicalReport;
          public MedicalResult[] MedicalResults;
          public bool IsProposal;
          public bool IsBossRequest;
          public ProposalStage ProposalStage;
          public BossPreference BossPreference;
          public bool IncludedInWeeklyFieldReport;
          public bool IsWeeklyFieldReport;
          public WeeklyFieldDecisionItem[] WeeklyFieldItems;
          public string StakeholderRequestId;
          public bool IsPersonnelRequest;
          public PersonnelRequestKind PersonnelKind;
          public int PersonnelCrewIndex = -1;
          public bool PersonnelInterviewOpened;
          public bool PersonnelDecisionApproved;
    }

    [Serializable]
    public sealed class WeeklyFieldDecisionItem
    {
        public string SourceMailId;
        public int ArrivalDay;
        public string From;
        public string Subject;
        public string Body;
        public string Instruction;
        public string TargetTaskId;
        public string TargetWorkId;
        public int DeadlineDelta;
        public int ResourceDelta;
        public RiskLevel Risk;
        public bool Decided;
        public bool Approved;
    }

    [Serializable]
    public sealed class MedicalResult
    {
        public int CrewIndex;
        public int ExamDay;
        public int DeliveryDay;
        public int Health;
        public int Fatigue;
        public int Mental;
        public int Trust;
    }

    [Serializable]
    public sealed class CodexEntry
    {
        public string Id;
        public string Category;
        public string Name;
        public string Description;
    }

    public sealed class OperationsReport
    {
        public int Complete;
        public int Active;
        public int Available;
        public int Locked;
        public int Delayed;
        public int HighRisk;
        public int OverloadedCrew;
    }

    [Serializable]
    public sealed class CampaignSnapshot
    {
        public CompanyState Company;
        public int SchemaVersion = 1;
        public int Day;
        public int Resources;
        public WorkTask[] Tasks;
        public WorkGroup[] Groups;
        public CrewMember[] Crew;
        public MailEvent[] Mail;
        public MailEvent[] PendingWeeklyFieldItems;
        public string[] Log;
        public AssignmentRule[] AssignmentRules;
        public string[] DiscoveredTaskWordIds;
        public string[] DiscoveredCrewTraitIds;
        public string[] DiscoveredCrewTraitSources;
        public bool MidpointReviewIssued;
        public bool CompetencyAutoAssignment;
        public bool HasAutoAssignmentPreference;
        public bool Crunch;
        public ReadyMadeProposal[] ReadyMadeProposals;
        public int NextProposalBatchDay;
        public int NextReadyProposalId;
        public MedicalResult[] PendingMedicalResults;
        public string ActiveCriticalEventId;
        public string ActiveCriticalNodeId;
        public int ActiveCriticalNodeArrivalDay;
        public int TaskSuccessChanceModifier;
        public StaffingPlan StaffingPlan;
        public StakeholderRequestState[] StakeholderRequests;
        public int NextPersonnelChallengeDay;
        public RecruitmentRequest[] Recruitments;
        public CrewRelationship[] CrewRelationships;
    }

}
