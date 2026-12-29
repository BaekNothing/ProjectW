using NUnit.Framework;
using UnityEngine;

namespace ProjectW.MilestonePrototype.Tests
{
    public sealed class CompanyManagementTests
    {
        [Test]
        public void CompanyStartsWithFourEmployeesAndNoLegacyObjectives()
        {
            var game = new MilestoneSimulation();
            Assert.That(game.IsCompany, Is.True);
            Assert.That(game.ActiveEmployees, Is.EqualTo(4));
            Assert.That(game.Groups.Count, Is.Zero);
            Assert.That(game.StartRecruitment(), Is.False);
            Assert.That(game.IsLost, Is.False);
            Assert.That(MilestoneSimulation.Woon(35), Is.EqualTo("3,500,000 WN"));
        }

        [Test]
        public void ProductionEconomyUses2026NominalScaleAndShowsMeaningfulRunway()
        {
            TaskSystemData data = TaskSystemDataLoader.LoadProduction();
            Assert.That(data.StartingResources, Is.EqualTo(1500));
            Assert.That(data.Balance.BaseSalary, Is.EqualTo(50));
            Assert.That(data.Company.Offices[1].Rent, Is.EqualTo(50));
            Assert.That(data.Company.Offices[2].Rent, Is.EqualTo(160));
            Assert.That(data.Company.LoanAmount, Is.EqualTo(500));
            Assert.That(data.Company.TrainingCost, Is.EqualTo(20));
            Assert.That(data.Company.MarketingCost, Is.EqualTo(50));
            Assert.That(data.Company.MaintenanceCost, Is.EqualTo(30));
            Assert.That(data.Company.Industries, Has.All.Matches<CompanyIndustry>(industry =>
                industry.ContractReward >= 160 && industry.DevelopmentCost >= 90));

            data.Balance.PersonnelFirstDay = 1000;
            data.Balance.FirstRegularCheckupDay = 1000;
            var game = new MilestoneSimulation(data);
            game.Company.NextOpportunityDay = 1000;
            game.SetAutomaticOperations(true);
            for (int elapsed = 0; elapsed < 30; elapsed++)
            {
                game.ResolveAutomaticDecisions();
                if (game.Company.Pending != null) game.DecideCompanyOpportunity(false);
                Assert.That(game.CanAdvanceDay, Is.True, $"D{game.Day} should advance during the runway check.");
                game.AdvanceDay();
            }
            Assert.That(game.Resources, Is.EqualTo(1295));
        }

        [Test]
        public void CompanyDataContainsNoLegacyRequestOrProposalPipeline()
        {
            TaskSystemData data = TaskSystemDataLoader.Load();
            Assert.That(data.StakeholderRequests, Is.Null.Or.Empty);
            Assert.That(data.Mail, Has.None.Matches<MailEvent>(mail =>
                mail.IsProposal || !string.IsNullOrEmpty(mail.StakeholderRequestId)));
            var game = new MilestoneSimulation(data);
            Assert.That(game.Mail, Has.None.Matches<MailEvent>(mail =>
                mail.IsProposal || !string.IsNullOrEmpty(mail.StakeholderRequestId)));
            Assert.That(game.PlanningTask, Is.Null);
            Assert.That(game.ReadyMadeProposals, Is.Empty);
        }

        [Test]
        public void OpportunityIsBlockingAndCreatesWorkOnAcceptance()
        {
            var game = new MilestoneSimulation();
            game.AdvanceDay();
            Assert.That(game.Company.Pending, Is.Not.Null);
            Assert.That(game.CanAdvanceDay, Is.False);
            int industry = game.Company.Pending.Industry;
            int day = game.Day;
            game.AdvanceDay();
            Assert.That(game.Day, Is.EqualTo(day));
            Assert.That(game.DecideCompanyOpportunity(true), Is.True);
            Assert.That(game.Groups.Count, Is.EqualTo(1));
            Assert.That(game.Tasks.Count, Is.EqualTo(4));
            Assert.That(game.Tasks[0].Name, Is.EqualTo(game.CompanyRules.Industries[industry].ContractStages[0]));
            Assert.That(game.Tasks[3].Name, Is.EqualTo(game.CompanyRules.Industries[industry].ContractStages[3]));
        }

        [Test]
        public void ZeroCashAllowsFinancingAndRoundTripPreservesCompany()
        {
            TaskSystemData data = TaskSystemDataLoader.Load();
            data.StartingResources = 0;
            var game = new MilestoneSimulation(data);
            Assert.That(game.IsLost, Is.False);
            Assert.That(game.CompanyLoan(), Is.True);
            int debt = game.Company.Debt;
            int cash = game.Resources;
            string json = JsonUtility.ToJson(game.CreateSnapshot());
            var restored = new MilestoneSimulation(data);
            Assert.That(restored.Restore(JsonUtility.FromJson<CampaignSnapshot>(json)), Is.True);
            Assert.That(restored.Company.Debt, Is.EqualTo(debt));
            Assert.That(restored.Resources, Is.EqualTo(cash));
            Assert.That(restored.ActiveEmployees, Is.EqualTo(4));
            Assert.That(restored.EndCompany("청산"), Is.True);
            Assert.That(restored.IsLost, Is.True);
        }

        [Test]
        public void OfficeMoveAndTrainingUseTheCompanyWorkforce()
        {
            var game = new MilestoneSimulation();
            Assert.That(game.MoveCompanyOffice(1), Is.True);
            Assert.That(game.Company.MovingTo, Is.EqualTo(1));
            Assert.That(game.TrainEmployee(game.Crew[0].Id), Is.True);
            Assert.That(game.TrainEmployee(game.Crew[0].Id), Is.False);
            Assert.That(game.Groups[0].CompanyKind, Is.EqualTo(CompanyOpportunityKind.Training));
        }

        [Test]
        public void GanttKeepsActualLeaveAfterWorkerReturns()
        {
            var game = new MilestoneSimulation(513);
            game.GrantFirstClientOpportunity();
            Assert.That(game.DecideCompanyOpportunity(true), Is.True);
            Assert.That(game.Assign(game.Tasks[0].Id, 0), Is.True);
            var task = game.Tasks[0];
            task.StartedDay = game.Day;
            game.Crew[0].PersonalLeaveDays = 1;
            game.Crew[0].ActiveAbsenceKind = PersonnelRequestKind.Vacation;
            int today = game.Day;
            game.AdvanceDay();
            Assert.That(game.Crew[0].PersonalLeaveDays, Is.Zero);
            Assert.That(task.Records.Exists(record => record.Kind == RecordKind.Absence &&
                record.Day == today && record.Text == "연차" && record.CrewIndex == 0), Is.True);
        }

        [TestCase(1, 0)]
        [TestCase(31, 1)]
        [TestCase(361, 11)]
        [TestCase(366, 15)]
        [TestCase(1096, 16)]
        [TestCase(7666, 25)]
        public void AnnualLeaveEntitlementGrowsWithEmploymentTenure(int day, int entitlement)
        {
            var game = new MilestoneSimulation(513);
            CampaignSnapshot snapshot = game.CreateSnapshot();
            snapshot.Day = day;
            Assert.That(game.Restore(snapshot), Is.True);
            Assert.That(game.AnnualLeaveEntitlement(game.Crew[0]), Is.EqualTo(entitlement));
        }

        [Test]
        public void AnnualLeaveSchedulesWithoutApprovalAndSurvivesSaveAcrossWeekend()
        {
            TaskSystemData data = TaskSystemDataLoader.LoadProduction();
            data.Balance.PersonnelDailyTriggerChancePercent = 0;
            data.Balance.PersonnelFirstDay = 1000;
            data.Balance.FirstRegularCheckupDay = 1000;
            var game = new MilestoneSimulation(data, 513);
            CampaignSnapshot snapshot = game.CreateSnapshot();
            snapshot.Day = 94;
            snapshot.Company.NextOpportunityDay = 1000;
            Assert.That(game.Restore(snapshot), Is.True);
            Assert.That(game.AnnualLeaveRemaining(game.Crew[0]), Is.EqualTo(3));
            Assert.That(game.TryScheduleAnnualLeave(0), Is.True);
            Assert.That(game.TryScheduleAnnualLeave(0), Is.False);
            Assert.That(game.HasPendingPersonnelDecision, Is.False);
            Assert.That(game.AnnualLeaveRemaining(game.Crew[0]), Is.Zero);
            Assert.That(game.SystemLog.Exists(log => NotificationCenter.IsAnnualLeaveNotice(log)), Is.True);

            string json = JsonUtility.ToJson(game.CreateSnapshot());
            var restored = new MilestoneSimulation(data, 513);
            Assert.That(restored.Restore(JsonUtility.FromJson<CampaignSnapshot>(json)), Is.True);
            Assert.That(restored.AnnualLeaveRemaining(restored.Crew[0]), Is.Zero);
            Assert.That(restored.Crew[0].PlannedLeaveDays, Is.EqualTo(3));
            Assert.That(restored.Crew[0].PlannedLeaveStartDay, Is.EqualTo(96));
            for (int day = 94; day <= 98; day++)
            {
                Assert.That(restored.CanAdvanceDay, Is.True);
                restored.AdvanceDay();
            }
            Assert.That(restored.Crew[0].PersonalLeaveDays, Is.EqualTo(2));
            restored.AdvanceDay();
            restored.AdvanceDay();
            Assert.That(restored.Crew[0].PersonalLeaveDays, Is.Zero);
            Assert.That(restored.AnnualLeaveRemaining(restored.Crew[0]), Is.Zero);
            CampaignSnapshot anniversary = restored.CreateSnapshot();
            anniversary.Day = 366;
            Assert.That(restored.Restore(anniversary), Is.True);
            Assert.That(restored.AnnualLeaveRemaining(restored.Crew[0]), Is.EqualTo(15));
        }

        [TestCase(PersonnelRequestKind.Illness)]
        [TestCase(PersonnelRequestKind.FamilyEvent)]
        public void SpecialLeaveRequiresApprovalAndDoesNotConsumeAnnualLeave(PersonnelRequestKind kind)
        {
            var game = new MilestoneSimulation(513);
            game.Mail.Add(new MailEvent { Id = "special-leave", ArrivalDay = game.Day,
                IsPersonnelRequest = true, PersonnelKind = kind, PersonnelCrewIndex = 0 });
            Assert.That(game.CanAdvanceDay, Is.False);
            Assert.That(game.OpenPersonnelInterview("special-leave"), Is.True);
            Assert.That(game.ResolvePersonnelRequest("special-leave", true), Is.True);
            Assert.That(game.Crew[0].PersonalLeaveDays, Is.GreaterThan(0));
            Assert.That(game.Crew[0].ActiveAbsenceKind, Is.EqualTo(kind));
            Assert.That(game.Crew[0].AnnualLeaveUsed, Is.Zero);
            Assert.That(game.CanAdvanceDay, Is.True);
        }

        [Test]
        public void CompanyWorkHealthEventRequestsSickLeaveInsteadOfInjury()
        {
            TaskSystemData data = TaskSystemDataLoader.LoadProduction();
            data.Balance.PersonnelFirstDay = 2;
            data.Balance.HighFatigueAccidentChance = 100;
            data.Balance.MediumFatigueAccidentChance = 100;
            var game = new MilestoneSimulation(data, 513);
            game.GrantFirstClientOpportunity();
            Assert.That(game.DecideCompanyOpportunity(true), Is.True);
            game.Company.NextOpportunityDay = 1000;
            game.Crew[0].Fatigue = 80;
            game.AdjustCrewFatigueLimit(0, 100);
            Assert.That(game.Assign(game.Tasks[0].Id, 0), Is.True);
            game.AdvanceDay();
            Assert.That(game.Crew[0].InjuryDays, Is.Zero);
            Assert.That(game.PendingPersonnelRequest, Is.Not.Null);
            Assert.That(game.PendingPersonnelRequest.PersonnelKind, Is.EqualTo(PersonnelRequestKind.Illness));
            Assert.That(game.PendingPersonnelRequest.PersonnelInterviewOpened, Is.True);
            Assert.That(game.CanAdvanceDay, Is.False);
        }

        [Test]
        public void EmployeeReferencesAndRandomStreamsSurviveSaveRestore()
        {
            var game = new MilestoneSimulation(513);
            game.GrantFirstClientOpportunity();
            Assert.That(game.DecideCompanyOpportunity(true), Is.True);
            Assert.That(game.Assign(game.Tasks[0].Id, 0), Is.True);
            string employeeId = game.Crew[0].Id;
            string json = JsonUtility.ToJson(game.CreateSnapshot());
            var other = new MilestoneSimulation(1);
            Assert.That(other.Restore(JsonUtility.FromJson<CampaignSnapshot>(json)), Is.True);
            Assert.That(other.Crew[other.Tasks[0].AssignedCharacter].Id, Is.EqualTo(employeeId));
            Assert.That(other.Company.Pending, Is.Null);
            Assert.That(other.CanAdvanceDay, Is.True);
            game.AdvanceDay();
            other.AdvanceDay();
            Assert.That(other.Day, Is.EqualTo(game.Day));
            Assert.That(other.Tasks[0].Progress, Is.EqualTo(game.Tasks[0].Progress));
            Assert.That(other.Company.RandomState, Is.EqualTo(game.Company.RandomState));
        }

        [Test]
        public void RealPendingOpportunityRemainsBlockingAfterSaveRestore()
        {
            var game = new MilestoneSimulation(513);
            game.GrantFirstClientOpportunity();
            string opportunityId = game.Company.Pending.Id;
            var restored = new MilestoneSimulation(1);
            string json = JsonUtility.ToJson(game.CreateSnapshot());
            Assert.That(restored.Restore(JsonUtility.FromJson<CampaignSnapshot>(json)), Is.True);
            Assert.That(restored.Company.Pending.Id, Is.EqualTo(opportunityId));
            Assert.That(restored.CanAdvanceDay, Is.False);
            Assert.That(restored.DecideCompanyOpportunity(true), Is.True);
            Assert.That(restored.CanAdvanceDay, Is.True);
        }

        [Test]
        public void MarketGrowthCycleAndCompetitionAreSeededAndPersistedSeparately()
        {
            var first = new MilestoneSimulation(913);
            var second = new MilestoneSimulation(913);
            for (int elapsed = 0; elapsed < 70; elapsed++)
            {
                if (first.Company.Pending != null) first.DecideCompanyOpportunity(false);
                if (second.Company.Pending != null) second.DecideCompanyOpportunity(false);
                first.AdvanceDay();
                second.AdvanceDay();
            }
            Assert.That(first.Company.MarketSize, Is.EqualTo(second.Company.MarketSize));
            Assert.That(first.Company.Economy, Is.EqualTo(second.Company.Economy));
            Assert.That(first.Company.Competition, Is.EqualTo(second.Company.Competition));
            Assert.That(first.Company.MarketSize[0], Is.GreaterThan(100));
            Assert.That(first.Company.Market[0], Is.Not.EqualTo(first.Company.MarketSize[0]));

            string json = JsonUtility.ToJson(first.CreateSnapshot());
            var restored = new MilestoneSimulation(1);
            Assert.That(restored.Restore(JsonUtility.FromJson<CampaignSnapshot>(json)), Is.True);
            Assert.That(restored.Company.MarketSize, Is.EqualTo(first.Company.MarketSize));
            Assert.That(restored.Company.EconomyPhaseUntil, Is.EqualTo(first.Company.EconomyPhaseUntil));
        }

        [Test]
        public void BusinessModelsCreateDifferentDataAuthoredWorkflows()
        {
            var game = new MilestoneSimulation(44);
            game.Company.Pending = new CompanyOpportunity
            {
                Id = "service-test", Kind = CompanyOpportunityKind.Service, Industry = 2,
                Expires = game.Day + 5, Cost = 1, Scale = 1, MarketDemand = 100
            };
            Assert.That(game.DecideCompanyOpportunity(true), Is.True);
            Assert.That(game.Tasks.Count, Is.EqualTo(4));
            Assert.That(game.Tasks[0].Name, Is.EqualTo("시장 조사"));
            Assert.That(game.Tasks[1].Name, Is.EqualTo("게임 프로토타입"));
            Assert.That(game.Tasks[0].RequiredRole, Is.EqualTo(WorkRole.Analysis));

            var research = new MilestoneSimulation(44);
            research.Company.Pending = new CompanyOpportunity
            {
                Id = "research-test", Kind = CompanyOpportunityKind.Research, Industry = 2,
                Expires = research.Day + 5, Cost = 1, Scale = 1, MarketDemand = 100
            };
            Assert.That(research.DecideCompanyOpportunity(true), Is.True);
            Assert.That(research.Tasks[0].Name, Is.EqualTo("기술 가설"));
            Assert.That(research.Tasks[3].Name, Is.EqualTo("기술 자산 등록"));
        }

        [Test]
        public void ProjectScaleAndDurationFavorSmallShortWork()
        {
            int small = 0, medium = 0, large = 0;
            for (int roll = 0; roll < 100; roll++)
            {
                int scale = MilestoneSimulation.ProjectScaleFromRoll(roll, 3);
                if (scale == 1) small++;
                else if (scale == 2) medium++;
                else large++;
            }
            Assert.That(small, Is.EqualTo(74));
            Assert.That(medium, Is.EqualTo(21));
            Assert.That(large, Is.EqualTo(5));
            Assert.That(MilestoneSimulation.ProjectDurationDays(1, 6, 0), Is.InRange(14, 28));
            Assert.That(MilestoneSimulation.ProjectDurationDays(2, 6, 0), Is.InRange(42, 90));
            Assert.That(MilestoneSimulation.ProjectDurationDays(3, 6, 0), Is.GreaterThanOrEqualTo(91));
            Assert.That(MilestoneSimulation.ProjectScaleFromRoll(99, 1), Is.EqualTo(1));
        }

        [Test]
        public void PortfolioConvergesFutureOpportunityWeightOnCompletedField()
        {
            var game = new MilestoneSimulation(73);
            int originalExternal = game.CompanyOpportunityFieldWeight(0, CompanyOpportunitySource.ExternalOffer);
            int originalInternal = game.CompanyOpportunityFieldWeight(0, CompanyOpportunitySource.InternalPlan);
            int otherExternal = game.CompanyOpportunityFieldWeight(1, CompanyOpportunitySource.ExternalOffer);
            game.Company.Portfolio[0] = 5;
            int focusedExternal = game.CompanyOpportunityFieldWeight(0, CompanyOpportunitySource.ExternalOffer);
            int focusedInternal = game.CompanyOpportunityFieldWeight(0, CompanyOpportunitySource.InternalPlan);
            Assert.That(focusedExternal, Is.GreaterThan(originalExternal * 2));
            Assert.That(focusedInternal, Is.GreaterThan(originalInternal));
            Assert.That(game.CompanyOpportunityFieldWeight(1, CompanyOpportunitySource.ExternalOffer),
                Is.EqualTo(otherExternal));
            string json = JsonUtility.ToJson(game.CreateSnapshot());
            var restored = new MilestoneSimulation(1);
            Assert.That(restored.Restore(JsonUtility.FromJson<CampaignSnapshot>(json)), Is.True);
            Assert.That(restored.Company.Portfolio[0], Is.EqualTo(5));
            Assert.That(restored.CompanyOpportunityFieldWeight(0, CompanyOpportunitySource.ExternalOffer),
                Is.EqualTo(focusedExternal));
        }

        [Test]
        public void PrimaryIndustryCanBeChangedAnyTimeAndPersists()
        {
            var game = new MilestoneSimulation(73);
            int firstBase = game.CompanyOpportunityFieldWeight(0, CompanyOpportunitySource.ExternalOffer);
            int secondBase = game.CompanyOpportunityFieldWeight(1, CompanyOpportunitySource.ExternalOffer);

            Assert.That(game.SetCompanyPrimaryIndustry(0), Is.True);
            Assert.That(game.CompanyOpportunityFieldWeight(0, CompanyOpportunitySource.ExternalOffer),
                Is.EqualTo(firstBase * 150 / 100));
            Assert.That(game.CompanyOpportunityFieldWeight(1, CompanyOpportunitySource.ExternalOffer),
                Is.EqualTo(secondBase));
            Assert.That(game.SetCompanyPrimaryIndustry(1), Is.True);
            Assert.That(game.CompanyOpportunityFieldWeight(0, CompanyOpportunitySource.ExternalOffer),
                Is.EqualTo(firstBase));

            string json = JsonUtility.ToJson(game.CreateSnapshot());
            var restored = new MilestoneSimulation(1);
            Assert.That(restored.Restore(JsonUtility.FromJson<CampaignSnapshot>(json)), Is.True);
            Assert.That(restored.Company.PrimaryIndustry, Is.EqualTo(2));
            Assert.That(restored.CompanyOpportunityFieldWeight(1, CompanyOpportunitySource.ExternalOffer),
                Is.EqualTo(secondBase * 150 / 100));
            Assert.That(restored.SetCompanyPrimaryIndustry(-1), Is.True);
            Assert.That(restored.CompanyOpportunityFieldWeight(1, CompanyOpportunitySource.ExternalOffer),
                Is.EqualTo(secondBase));
        }

        [Test]
        public void FatesAreRuntimeTriggersWithPerRunLimitsAndSavedUsage()
        {
            var game = new MilestoneSimulation(314);
            Assert.That(game.CanTriggerFate("연구실의 인연"), Is.True);
            Assert.That(game.TriggerFate("연구실의 인연"), Is.True);
            Assert.That(game.Company.Technology[0], Is.EqualTo(1));
            Assert.That(game.Company.ResearchFateUses, Is.EqualTo(1));
            Assert.That(game.TriggerFate("연구실의 인연"), Is.False);

            game.Company.Pending = null;
            Assert.That(game.TriggerFate("첫 거래처"), Is.True);
            Assert.That(game.Company.Pending, Is.Not.Null);
            Assert.That(game.Company.FirstClientFateUses, Is.EqualTo(1));
            Assert.That(game.TriggerFate("첫 거래처"), Is.False);

            string json = JsonUtility.ToJson(game.CreateSnapshot());
            var restored = new MilestoneSimulation(1);
            Assert.That(restored.Restore(JsonUtility.FromJson<CampaignSnapshot>(json)), Is.True);
            Assert.That(restored.Company.ResearchFateUses, Is.EqualTo(1));
            Assert.That(restored.Company.FirstClientFateUses, Is.EqualTo(1));
            Assert.That(restored.CanTriggerFate("연구실의 인연"), Is.False);
            Assert.That(restored.CanTriggerFate("첫 거래처"), Is.False);
        }

        [Test]
        public void FailedFateTriggerDoesNotConsumeItsRunLimit()
        {
            var game = new MilestoneSimulation(271);
            game.GrantFirstClientOpportunity();
            Assert.That(game.CanTriggerFate("첫 거래처"), Is.False);
            Assert.That(game.TriggerFate("첫 거래처"), Is.False);
            Assert.That(game.Company.FirstClientFateUses, Is.Zero);
        }
    }
}
