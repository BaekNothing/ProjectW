using System;
using System.IO;
using UnityEngine;

namespace ProjectW.MilestonePrototype
{
    public static class TaskSystemDataLoader
    {
        public const int SupportedSchema = 1;
        public const string FileName = "task-system.json";
        public const string OverrideStorageKey = "projectw.game-data.override.v1";
        private const string ResourceName = "task-system";
        private static string patchDataPath;
        private static ProjectW.Contracts.IStringStorage storage;

        public static void Configure(string dataPath, ProjectW.Contracts.IStringStorage value = null)
        {
            patchDataPath = string.IsNullOrWhiteSpace(dataPath) ? null : dataPath;
            storage = value;
        }

        public static TaskSystemData Load()
        {
            string json = null;
            if (storage != null && storage.TryGetString(OverrideStorageKey, out string overridden) &&
                !string.IsNullOrWhiteSpace(overridden))
                json = overridden;
            if (string.IsNullOrWhiteSpace(json) && !string.IsNullOrWhiteSpace(patchDataPath))
            {
                string path = Path.Combine(patchDataPath, FileName);
                if (File.Exists(path)) json = File.ReadAllText(path);
            }

            if (string.IsNullOrWhiteSpace(json))
            {
                TextAsset asset = Resources.Load<TextAsset>(ResourceName);
                if (asset != null) json = asset.text;
            }

            if (string.IsNullOrWhiteSpace(json))
                throw new InvalidOperationException($"Required gameplay data '{FileName}' was not found.");

            return Parse(json);
        }

        public static TaskSystemData LoadProduction()
        {
            string json = null;
            if (!string.IsNullOrWhiteSpace(patchDataPath))
            {
                string path = Path.Combine(patchDataPath, FileName);
                if (File.Exists(path)) json = File.ReadAllText(path);
            }

            if (string.IsNullOrWhiteSpace(json))
            {
                TextAsset asset = Resources.Load<TextAsset>(ResourceName);
                if (asset != null) json = asset.text;
            }

            if (string.IsNullOrWhiteSpace(json))
                throw new InvalidOperationException($"Required gameplay data '{FileName}' was not found.");

            return Parse(json);
        }

        public static string Serialize(TaskSystemData data)
        {
            Validate(data);
            return JsonUtility.ToJson(data, true);
        }

        public static TaskSystemData Parse(string json)
        {
            TaskSystemData data = ParseUnchecked(json);
            Validate(data);
            return data;
        }

        public static TaskSystemData ParseUnchecked(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
                throw new InvalidOperationException("Gameplay data JSON is empty.");
            TaskSystemData data;
            try
            {
                data = JsonUtility.FromJson<TaskSystemData>(json);
            }
            catch (Exception exception)
            {
                throw new InvalidOperationException($"Gameplay data '{FileName}' is invalid JSON.", exception);
            }

            return data;
        }

        public static void SaveOverride(TaskSystemData data)
        {
            if (storage == null) throw new InvalidOperationException("Gameplay data storage is unavailable.");
            storage.SetString(OverrideStorageKey, Serialize(data));
        }

        public static void DeleteOverride()
        {
            if (storage != null) storage.DeleteKey(OverrideStorageKey);
        }

        public static void Validate(TaskSystemData data)
        {
            if (data == null || data.SchemaVersion != SupportedSchema)
                throw new InvalidOperationException($"Unsupported task-system schema {data?.SchemaVersion ?? 0}.");
            if (data.Balance == null || data.Works == null || data.Tasks == null || data.Crew == null ||
                data.PersonalityDefinitions == null || data.PersonalityDefinitions.Length == 0 ||
                data.PerkDefinitions == null || data.PerkDefinitions.Length == 0 ||
                data.Codex == null || data.Codex.Length == 0 ||
                data.RandomTaskWords == null ||
                data.RandomTaskWords.Adjectives == null || data.RandomTaskWords.Adjectives.Length == 0 ||
                data.RandomTaskWords.Targets == null || data.RandomTaskWords.Targets.Length == 0 ||
                data.RandomTaskWords.Actions == null || data.RandomTaskWords.Actions.Length == 0 ||
                data.RecruitmentFamilyNames == null || data.RecruitmentFamilyNames.Length == 0 ||
                data.RecruitmentGivenNames == null || data.RecruitmentGivenNames.Length == 0)
                throw new InvalidOperationException("Task-system data is missing a required section.");
            foreach (string familyName in data.RecruitmentFamilyNames)
                if (string.IsNullOrWhiteSpace(familyName))
                    throw new InvalidOperationException("Recruitment family names cannot be blank.");
            foreach (string givenName in data.RecruitmentGivenNames)
                if (string.IsNullOrWhiteSpace(givenName))
                    throw new InvalidOperationException("Recruitment given names cannot be blank.");
            if (data.Crew.Length != MilestoneSimulation.TeamSize)
                throw new InvalidOperationException(
                    $"A field team must contain exactly {MilestoneSimulation.TeamSize} crew members.");
            if (data.Company != null)
            {
                CompanySettings company = data.Company;
                if (data.StakeholderRequests != null && data.StakeholderRequests.Length > 0)
                    throw new InvalidOperationException("Company mode cannot contain legacy stakeholder requests.");
                if (data.Mail != null)
                    foreach (MailEvent mail in data.Mail)
                        if (mail != null && (mail.IsProposal || !string.IsNullOrEmpty(mail.StakeholderRequestId)))
                            throw new InvalidOperationException("Company mode cannot contain legacy request or proposal mail.");
                if (company.InitialEmployees < 1 || company.InitialEmployees > data.Crew.Length ||
                    company.OpportunityInterval < 1 || company.OpportunityChancePercent < 1 || company.OpportunityChancePercent > 100 || company.InsolvencyGraceDays < 1 || company.LoanAmount < 1 ||
                    company.Offices == null || company.Offices.Length == 0 || company.Industries == null || company.Industries.Length == 0)
                    throw new InvalidOperationException("Company settings are invalid.");
                foreach (CompanyOffice office in company.Offices)
                    if (office == null || string.IsNullOrEmpty(office.Name) || office.Capacity < 1 || office.MoveCost < 0 || office.Rent < 0 || office.MoveDays < 1)
                        throw new InvalidOperationException("Company office settings are invalid.");
                if (company.Offices[0].Capacity < company.InitialEmployees)
                    throw new InvalidOperationException("Initial office cannot house the initial workforce.");
                foreach (CompanyIndustry industry in company.Industries)
                    if (industry == null || string.IsNullOrEmpty(industry.Name) || string.IsNullOrEmpty(industry.Contract) ||
                        string.IsNullOrEmpty(industry.Service) || string.IsNullOrEmpty(industry.Technology) || industry.WorkDays < 3 ||
                        industry.ContractReward < 1 || industry.DevelopmentCost < 1 || industry.ServicePrice < 1 || industry.ServiceCost < 1 ||
                        industry.WeeklyGrowthPermille < 0 || industry.CycleAmplitude < 1 || industry.CycleAmplitude >= 100 ||
                        industry.CompetitionSupply < 1 || industry.ContractCapacity < 1 ||
                        industry.ServiceExperienceRequired < 0 || industry.ServiceTechnologyRequired < 0)
                        throw new InvalidOperationException("Company industry settings are invalid.");
                foreach (CompanyIndustry industry in company.Industries)
                {
                    ValidateCompanyTemplate(industry.ContractStages, industry.ContractRoles, industry.ContractCompetencies, industry.Name + " contract");
                    ValidateCompanyTemplate(industry.ServiceStages, industry.ServiceRoles, industry.ServiceCompetencies, industry.Name + " service");
                    ValidateCompanyTemplate(industry.ResearchStages, industry.ResearchRoles, industry.ResearchCompetencies, industry.Name + " research");
                }
            }
            if (data.Balance.PersonnelFirstDay < 2 ||
                data.Balance.PersonnelGlobalCooldownDays < 1 ||
                data.Balance.PersonnelWorkerCooldownDays < data.Balance.PersonnelGlobalCooldownDays ||
                data.Balance.PersonnelDailyTriggerChancePercent < 0 ||
                data.Balance.PersonnelDailyTriggerChancePercent > 100 ||
                data.Balance.PersonnelJobChangeDissatisfaction < 0 ||
                data.Balance.PersonnelJobChangeDissatisfaction > 100 ||
                data.Balance.PersonnelJobChangeTrust < 0 ||
                data.Balance.PersonnelJobChangeTrust > 100 ||
                data.Balance.PersonnelIllnessFatigue < 0 ||
                data.Balance.PersonnelIllnessFatigue > 100 ||
                data.Balance.PersonnelIllnessMental < 0 ||
                data.Balance.PersonnelIllnessMental > 100 ||
                data.Balance.PersonnelVacationFatigue < 0 ||
                data.Balance.PersonnelVacationFatigue > 100 ||
                data.Balance.PersonnelVacationMental < 0 ||
                data.Balance.PersonnelVacationMental > 100 ||
                data.Balance.PersonnelSalaryExperienceStep < 1 ||
                data.Balance.PersonnelVacationLeadDays < 0 ||
                data.Balance.PersonnelVacationDays < 1 ||
                data.Balance.PersonnelSickLeaveDays < 1 ||
                data.Balance.PersonnelRetentionCost < 0 ||
                data.Balance.PersonnelSalaryIncrease < 0 ||
                data.Balance.RecruitmentMinimumDays < 1 ||
                data.Balance.RecruitmentMaximumDays < data.Balance.RecruitmentMinimumDays ||
                data.Balance.HandoverMinimumRetentionPercent < 1 ||
                data.Balance.HandoverMaximumRetentionPercent <
                    data.Balance.HandoverMinimumRetentionPercent ||
                data.Balance.HandoverMaximumRetentionPercent >= 100 ||
                data.Balance.HandoverMinimumDelayDays < 0 ||
                data.Balance.HandoverMaximumDelayDays < data.Balance.HandoverMinimumDelayDays ||
                data.Balance.HandoverFatigue < 0 ||
                data.Balance.HandoverDissatisfaction < 0 ||
                data.Balance.RelationshipInitialAffinity < 0 ||
                data.Balance.RelationshipInitialAffinity > 100 ||
                data.Balance.RelationshipInitialTeamwork < 0 ||
                data.Balance.RelationshipInitialTeamwork > 100 ||
                data.Balance.RelationshipDailyAffinityLimit < 1 ||
                data.Balance.RelationshipDailyTeamworkLimit < 1 ||
                data.Balance.RelationshipMinimumEfficiency <= 0f ||
                data.Balance.RelationshipMinimumEfficiency > 1f ||
                data.Balance.RelationshipMaximumEfficiency < 1f ||
                data.Balance.RelationshipStaffingScoreWeight < 0f)
                throw new InvalidOperationException("Personnel challenge balance values are invalid.");
            foreach (CrewMember member in data.Crew)
            {
                if (member == null || string.IsNullOrWhiteSpace(member.Id) ||
                    string.IsNullOrWhiteSpace(member.Personality))
                    throw new InvalidOperationException("Every crew member requires a personality.");
                if (string.IsNullOrWhiteSpace(member.PortraitAddress))
                    throw new InvalidOperationException("Every crew member requires a portrait address.");
                if (member == null || member.Competencies == null ||
                    member.Competencies.Length != CrewMember.CompetencyCount)
                    throw new InvalidOperationException(
                        $"Every crew member requires exactly {CrewMember.CompetencyCount} competencies.");
                foreach (int competency in member.Competencies)
                    if (competency < CrewMember.MinimumCompetency ||
                        competency > CrewMember.MaximumCompetency)
                        throw new InvalidOperationException(
                            $"Crew competencies must be between {CrewMember.MinimumCompetency} and {CrewMember.MaximumCompetency}.");
                if (member.Perks != null)
                    foreach (string perkName in member.Perks)
                    {
                        bool found = false;
                        foreach (PerkDefinition definition in data.PerkDefinitions)
                            if (definition != null && definition.Name == perkName) found = true;
                        if (!found)
                            throw new InvalidOperationException($"Crew perk '{perkName}' has no definition.");
                    }
            }
            for (int index = 0; index < data.Crew.Length; index++)
            {
                for (int previous = 0; previous < index; previous++)
                    if (data.Crew[previous].Id == data.Crew[index].Id)
                        throw new InvalidOperationException($"Crew id '{data.Crew[index].Id}' is duplicated.");
                bool hasPersonality = false;
                foreach (PersonalitySocialDefinition definition in data.PersonalityDefinitions)
                    if (definition != null && definition.Name == data.Crew[index].Personality)
                        hasPersonality = true;
                if (!hasPersonality)
                    throw new InvalidOperationException(
                        $"Crew personality '{data.Crew[index].Personality}' has no social definition.");
            }
            for (int index = 0; index < data.PersonalityDefinitions.Length; index++)
            {
                PersonalitySocialDefinition definition = data.PersonalityDefinitions[index];
                if (definition == null || string.IsNullOrWhiteSpace(definition.Name) ||
                    definition.Pace < -2 || definition.Pace > 2 ||
                    definition.Risk < -2 || definition.Risk > 2 ||
                    definition.Flexibility < -2 || definition.Flexibility > 2 ||
                    definition.Sociability < -2 || definition.Sociability > 2 ||
                    definition.Empathy < -2 || definition.Empathy > 2)
                    throw new InvalidOperationException("Personality social definitions require a name and -2..2 axes.");
                for (int previous = 0; previous < index; previous++)
                    if (data.PersonalityDefinitions[previous].Name == definition.Name)
                        throw new InvalidOperationException(
                            $"Personality definition '{definition.Name}' is duplicated.");
            }
            for (int index = 0; index < data.PerkDefinitions.Length; index++)
            {
                PerkDefinition definition = data.PerkDefinitions[index];
                if (definition == null || string.IsNullOrWhiteSpace(definition.Name) ||
                    definition.IncidentStartMultiplier < 0f ||
                    definition.IncidentHalfMultiplier < 0f ||
                    definition.IncidentCompleteMultiplier < 0f ||
                    definition.FatigueCostMultiplier < 0f ||
                    definition.RestRecoveryMultiplier < 0f ||
                    definition.WeekendRecoveryMultiplier < 0f)
                    throw new InvalidOperationException("Every perk requires a name and non-negative multipliers.");
                for (int previous = 0; previous < index; previous++)
                    if (data.PerkDefinitions[previous].Name == definition.Name)
                        throw new InvalidOperationException($"Perk definition '{definition.Name}' is duplicated.");
            }
            foreach (WorkTask task in data.Tasks)
                ValidateRequiredCompetencies(task?.RequiredCompetencies, "Every Task");
            if (data.StakeholderRequests != null)
            {
                foreach (StakeholderRequestDefinition request in data.StakeholderRequests)
                {
                    if (request == null || string.IsNullOrWhiteSpace(request.Id) ||
                        string.IsNullOrWhiteSpace(request.MailId) ||
                        string.IsNullOrWhiteSpace(request.Stakeholder) ||
                        string.IsNullOrWhiteSpace(request.Brief) || request.PlannedWeeks <= 0 ||
                        request.SoftDeadlineDays <= 0 ||
                        request.HardDeadlineDays < request.SoftDeadlineDays ||
                        request.InitialClarity < 0 || request.InitialClarity > 100 ||
                        request.PlanAcceptanceScore < 1 || request.PlanAcceptanceScore > 100 ||
                        request.MaxPlanRejections < 1 || request.MaxPlanRejections > 10 ||
                        request.PlanReviewMinDays < 1 ||
                        request.PlanReviewMaxDays < request.PlanReviewMinDays ||
                        request.LateScoreMultiplier < 0f || request.LateScoreMultiplier > 1f ||
                        request.Clarifications == null || request.Clarifications.Length == 0 ||
                        request.Guidance == null || request.Guidance.Length == 0 ||
                        request.Tasks == null || request.Tasks.Length == 0 ||
                        request.MinimumSelectedTasks < 1 ||
                        request.MinimumSelectedTasks > request.Tasks.Length)
                        throw new InvalidOperationException(
                            "Every stakeholder request requires valid timing, clarity, guidance, and Tasks.");
                    bool catalogPlanning = false;
                    foreach (StakeholderTaskDefinition task in request.Tasks)
                        if (task != null && task.Options != null) catalogPlanning = true;
                    int totalWeight = 0;
                    foreach (StakeholderClarificationDefinition clarification in request.Clarifications)
                        if (clarification == null || string.IsNullOrWhiteSpace(clarification.Id) ||
                            string.IsNullOrWhiteSpace(clarification.Name) || clarification.LeadDays <= 0 ||
                            clarification.ClarityGain <= 0)
                            throw new InvalidOperationException(
                                "Every stakeholder clarification requires a name, lead time, and clarity gain.");
                    foreach (StakeholderGuidanceDefinition guidance in request.Guidance)
                        if (guidance == null || guidance.MinimumClarity < 0 ||
                            guidance.MinimumClarity > 100 || string.IsNullOrWhiteSpace(guidance.Text))
                            throw new InvalidOperationException(
                                "Every stakeholder guidance item requires a clarity threshold and text.");
                    foreach (StakeholderTaskDefinition task in request.Tasks)
                    {
                        if (task == null || string.IsNullOrWhiteSpace(task.Id) ||
                            string.IsNullOrWhiteSpace(task.Name) || task.ContributionWeight <= 0 ||
                            task.RequiredWork <= 0f || task.MinimumCompetencies == null ||
                            task.RequiredCompetencies == null ||
                            task.MinimumCompetencies.Length != task.RequiredCompetencies.Length ||
                            task.TargetIntentTags == null || task.TargetIntentTags.Length == 0 ||
                            (!catalogPlanning &&
                             (task.Interpretations == null || task.Interpretations.Length < 2)))
                            throw new InvalidOperationException(
                                "Every stakeholder Task requires weight, workload, competency minimums, intent, and interpretations.");
                        ValidateRequiredCompetencies(task.RequiredCompetencies, "Every stakeholder Task");
                        foreach (int minimum in task.MinimumCompetencies)
                            if (minimum < CrewMember.MinimumCompetency ||
                                minimum > CrewMember.MaximumCompetency)
                                throw new InvalidOperationException(
                                    "Stakeholder Task competency minimums are out of range.");
                        if (catalogPlanning)
                        {
                            if (string.IsNullOrWhiteSpace(task.Description) || task.Options == null ||
                                task.Options.Length == 0)
                                throw new InvalidOperationException(
                                    "Every catalog Task requires a description and options.");
                            foreach (StakeholderOptionDefinition option in task.Options)
                                if (option == null || string.IsNullOrWhiteSpace(option.Id) ||
                                    string.IsNullOrWhiteSpace(option.Name) ||
                                    string.IsNullOrWhiteSpace(option.Description) ||
                                    option.AdditionalWork <= 0f)
                                    throw new InvalidOperationException(
                                        "Every catalog option requires content and positive work.");
                        }
                        else
                        {
                            foreach (StakeholderInterpretationDefinition interpretation in task.Interpretations)
                                if (interpretation == null || string.IsNullOrWhiteSpace(interpretation.Id) ||
                                    string.IsNullOrWhiteSpace(interpretation.Name) ||
                                    interpretation.IntentTags == null || interpretation.IntentTags.Length == 0)
                                    throw new InvalidOperationException(
                                        "Every stakeholder Task interpretation requires intent tags.");
                        }
                        totalWeight += task.ContributionWeight;
                    }
                    if (!catalogPlanning && totalWeight != 100)
                        throw new InvalidOperationException(
                            "Stakeholder Task contribution weights must total 100.");
                    bool mailExists = false;
                    if (data.Mail != null)
                        foreach (MailEvent mail in data.Mail)
                            if (mail != null && mail.Id == request.MailId &&
                                mail.StakeholderRequestId == request.Id)
                                mailExists = true;
                    if (!mailExists)
                        throw new InvalidOperationException(
                            "Every stakeholder request requires a matching request mail.");
                }
            }
            if (data.CriticalEvents != null)
            {
                for (int index = 0; index < data.CriticalEvents.Length; index++)
                {
                    CriticalEventDefinition definition = data.CriticalEvents[index];
                    if (definition == null || string.IsNullOrWhiteSpace(definition.Id) ||
                        definition.StartDay <= 0 || string.IsNullOrWhiteSpace(definition.FirstNodeId) ||
                        definition.Nodes == null || definition.Nodes.Length == 0)
                        throw new InvalidOperationException("Every critical event requires an id, start day, first node, and nodes.");
                    if (data.Company != null)
                    {
                        if (definition.MinPhase < 0 || definition.MinPhase > 4 ||
                            MilestoneSimulation.StoryConditionLabel(definition.Condition) == null ||
                            definition.FateName == "첫 거래처" || definition.FateName == "연구실의 인연")
                            throw new InvalidOperationException("Invalid company event condition or reserved fate name.");
                        for (int prior = 0; prior < index; prior++)
                        {
                            CriticalEventDefinition previous = data.CriticalEvents[prior];
                            if (previous.Id == definition.Id || !string.IsNullOrEmpty(definition.FateName) &&
                                previous.FateName == definition.FateName)
                                throw new InvalidOperationException("Duplicate company event ID or fate name.");
                        }
                    }
                    bool hasFirstNode = false;
                    foreach (CriticalEventNode node in definition.Nodes)
                    {
                        if (node == null || string.IsNullOrWhiteSpace(node.Id) ||
                            string.IsNullOrWhiteSpace(node.Subject) || node.Choices == null ||
                            node.Choices.Length == 0)
                            throw new InvalidOperationException("Every critical event node requires content and choices.");
                        if (node.Id == definition.FirstNodeId) hasFirstNode = true;
                        foreach (CriticalEventChoice choice in node.Choices)
                        {
                            if (choice == null || string.IsNullOrWhiteSpace(choice.Id) ||
                                string.IsNullOrWhiteSpace(choice.Text) || choice.Outcomes == null ||
                                choice.Outcomes.Length == 0)
                                throw new InvalidOperationException("Every critical event choice requires weighted outcomes.");
                            int totalWeight = 0;
                            foreach (CriticalEventOutcome outcome in choice.Outcomes)
                            {
                                if (outcome == null)
                                    throw new InvalidOperationException("Critical event outcomes cannot be null.");
                                if (outcome.Weight > 0) totalWeight += outcome.Weight;
                                if (!string.IsNullOrWhiteSpace(outcome.NextNodeId))
                                {
                                    bool hasNextNode = false;
                                    foreach (CriticalEventNode candidate in definition.Nodes)
                                        if (candidate != null && candidate.Id == outcome.NextNodeId)
                                            hasNextNode = true;
                                    if (!hasNextNode)
                                        throw new InvalidOperationException("A critical event next node was not found.");
                                }
                            }
                            if (totalWeight <= 0)
                                throw new InvalidOperationException("Critical event outcome weights must total above zero.");
                        }
                    }
                    if (!hasFirstNode)
                        throw new InvalidOperationException("A critical event first node was not found.");
                }
            }
            for (int i = 0; i < data.Codex.Length; i++)
            {
                CodexEntry entry = data.Codex[i];
                if (entry == null || string.IsNullOrWhiteSpace(entry.Id) ||
                    string.IsNullOrWhiteSpace(entry.Category) ||
                    string.IsNullOrWhiteSpace(entry.Name) ||
                    string.IsNullOrWhiteSpace(entry.Description))
                    throw new InvalidOperationException("Every Codex entry requires an id, category, name, and description.");
                for (int previous = 0; previous < i; previous++)
                    if (data.Codex[previous].Id == entry.Id)
                        throw new InvalidOperationException($"Codex entry id '{entry.Id}' is duplicated.");
            }
            if (data.CampaignEndDay <= 0 || data.MidpointReviewDay <= 0 ||
                data.MidpointReviewDay >= data.CampaignEndDay || data.StartingResources < 0)
                throw new InvalidOperationException("Task-system campaign values are invalid.");
            if (data.Balance.PrimaryProgressDays <= 0f ||
                data.Balance.InterruptionCostDays < 0f ||
                data.Balance.ResumptionCostDays < 0f ||
                data.Balance.WeekendFatigueRecovery < 0 ||
                data.Balance.WeekendMentalRecovery < 0 ||
                data.Balance.WeekendInjuryRecoveryChance < 0 ||
                data.Balance.WeekendInjuryRecoveryChance > 100 ||
                data.Balance.FirstRegularCheckupDay <= 0 ||
                data.Balance.RegularCheckupIntervalDays <= 0 ||
                data.Balance.UnscheduledCheckupResourceCost < 0 ||
                data.Balance.RegenerationResourceCost < 0 ||
                data.Balance.RegenerationAbilityInheritanceCost < 0 ||
                data.Balance.RegenerationPerkInheritanceCost < 0 ||
                data.Balance.RegenerationPersonalityRetentionWeight < 0 ||
                data.Balance.RegenerationPersonalityRetentionWeight > 100 ||
                data.Balance.PayrollIntervalDays <= 0 ||
                data.Balance.BaseSalary < 0 ||
                data.Balance.ExperiencePerSalaryIncrease <= 0 ||
                data.Balance.SalaryIncrease < 0 ||
                data.Balance.PrerequisiteProgressLimit < 0f ||
                data.Balance.PrerequisiteProgressLimit > 1f ||
                data.Balance.GreatSuccessSpilloverChance < 0 ||
                data.Balance.GreatSuccessSpilloverChance > 100 ||
                data.Balance.GreatSuccessSpilloverProgress <= 0f ||
                data.Balance.StalledParallelCompletionThreshold <= 0f ||
                data.Balance.StalledParallelCompletionThreshold >= 1f ||
                data.Balance.StalledParallelForceDays < 1 ||
                data.Balance.ForcedCompletionOutcomePenaltyScale < 0f ||
                data.Balance.ForcedCompletionOutcomePenaltyScale > 1f ||
                data.Balance.LowOutputChance < 0 ||
                data.Balance.HighOutputChance < 0 ||
                data.Balance.LowOutputChance + data.Balance.HighOutputChance > 100 ||
                data.Balance.FreshLowOutputChance < 0 ||
                data.Balance.FreshHighOutputChance < 0 ||
                data.Balance.FreshLowOutputChance + data.Balance.FreshHighOutputChance > 100 ||
                data.Balance.ExhaustedLowOutputChance < 0 ||
                data.Balance.ExhaustedHighOutputChance < 0 ||
                data.Balance.ExhaustedLowOutputChance + data.Balance.ExhaustedHighOutputChance > 100 ||
                data.Balance.LowOutputMultiplier <= 0f ||
                data.Balance.HighOutputMultiplier <= 0f)
                throw new InvalidOperationException("Task-system balance values are invalid.");
            if (data.Balance.RandomWorkChanceScalePercent < 0 ||
                data.Balance.RandomWorkChanceScalePercent > 100 ||
                data.Balance.RandomWorkMinRequiredDays <= 0 ||
                data.Balance.RandomWorkMaxRequiredDays <
                data.Balance.RandomWorkMinRequiredDays)
                throw new InvalidOperationException("Random work balance values are invalid.");
            foreach (RandomTaskTarget target in data.RandomTaskWords.Targets)
            {
                bool hasCompatibleAction = false;
                foreach (RandomTaskAction action in data.RandomTaskWords.Actions)
                {
                    if (action != null && target != null && action.Role == target.Role)
                        hasCompatibleAction = true;
                }
                if (target == null || string.IsNullOrWhiteSpace(target.Id) ||
                    string.IsNullOrWhiteSpace(target.Text) || !hasCompatibleAction)
                    throw new InvalidOperationException(
                        "Every random task target requires at least one compatible action.");
                ValidateRequiredCompetencies(target.RequiredCompetencies, "Every random task target");
            }
            foreach (RandomTaskAdjective adjective in data.RandomTaskWords.Adjectives)
            {
                if (adjective == null || string.IsNullOrWhiteSpace(adjective.Id) ||
                    string.IsNullOrWhiteSpace(adjective.Text))
                    throw new InvalidOperationException("Random task words cannot be empty.");
            }
            foreach (RandomTaskAction action in data.RandomTaskWords.Actions)
            {
                if (action == null || string.IsNullOrWhiteSpace(action.Id) ||
                    string.IsNullOrWhiteSpace(action.Text))
                    throw new InvalidOperationException("Random task words cannot be empty.");
                ValidateRequiredCompetencies(action.RequiredCompetencies, "Every random task action");
            }
        }

        private static void ValidateRequiredCompetencies(int[] competencies, string owner)
        {
            if (competencies == null || competencies.Length < 1 || competencies.Length > 3)
                throw new InvalidOperationException($"{owner} requires one to three competencies.");
            for (int i = 0; i < competencies.Length; i++)
            {
                if (competencies[i] < 0 || competencies[i] >= CrewMember.CompetencyCount)
                    throw new InvalidOperationException($"{owner} contains an invalid competency index.");
                for (int previous = 0; previous < i; previous++)
                    if (competencies[previous] == competencies[i])
                        throw new InvalidOperationException($"{owner} cannot repeat a competency.");
            }
        }

        private static void ValidateCompanyTemplate(string[] stages, int[] roles, int[] competencies, string owner)
        {
            if (stages == null && roles == null && competencies == null) return;
            if (stages == null || roles == null || competencies == null || stages.Length < 1 ||
                roles.Length != stages.Length || competencies.Length != stages.Length)
                throw new InvalidOperationException($"{owner} template arrays must have matching lengths.");
            for (int i = 0; i < stages.Length; i++)
                if (string.IsNullOrWhiteSpace(stages[i]) || roles[i] < 0 || roles[i] > (int)WorkRole.Adaptation ||
                    competencies[i] < 0 || competencies[i] >= CrewMember.CompetencyCount)
                    throw new InvalidOperationException($"{owner} template contains an invalid stage.");
        }
    }
}
