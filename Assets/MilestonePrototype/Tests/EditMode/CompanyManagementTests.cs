using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using UnityEditor;

namespace ProjectW.MilestonePrototype.Tests
{
    public sealed class CompanyManagementTests
    {
        private static MilestoneSimulation Reload(MilestoneSimulation game)
        {
            var restored = new MilestoneSimulation(12);
            Assert.That(restored.Restore(JsonUtility.FromJson<CampaignSnapshot>(
                JsonUtility.ToJson(game.CreateSnapshot()))), Is.True);
            return restored;
        }

        private static string Headlines(MilestoneSimulation game)
        {
            Assert.That(game.Company.FirstUnreadNews, Is.Positive);
            string text = "";
            for (int i = game.Company.FirstUnreadNews - 1; i < game.Company.History.Count; i++)
                text += game.Company.History[i].Headline;
            return text;
        }

        [Test]
        public void CalendarSurvivesReloadAndSkipsHolidaysInForecastAndExecution()
        {
            var game = Venture();
            Assert.That(game.Date(1), Is.Not.EqualTo(Startup(3, 1462).Date(1)));
            Assert.That(Reload(game).Date(1), Is.EqualTo(game.Date(1)));
            game.Company.CalendarOffset = -4;
            Assert.That(game.CurrentWeekday, Is.EqualTo(Weekday.Thursday));
            Assert.That(game.Date(1), Is.EqualTo("01/01"));
            Assert.That(game.Date(366), Is.EqualTo("01/01"));
            Assert.That(game.Date(790), Is.EqualTo("02/29"));
            Assert.That(game.IsDayOff(48), Is.True); // Lunar New Year
            Assert.That(game.IsDayOff(61), Is.True); // substitute Monday
            Assert.That(game.StartResearch(0, ResearchPath.Foundation), Is.True);
            Assert.That(game.BuildPrioritySchedule()[0].StartDay, Is.EqualTo(2));
            game.AdvanceDay();
            Assert.That(game.Tasks[0].Progress, Is.Zero);
        }

        [Test]
        public void TwoPersonResearchReleasesRealStagesAndRestoresAnOlderPlan()
        {
            var game = Startup(2);
            game.Company.CalendarOffset = 0;
            Assert.That(game.StartResearch(0, ResearchPath.Foundation), Is.True);
            Assert.That(game.Tasks[1].StageOpenDay, Is.EqualTo(2));
            int deadline = game.Groups[0].HardDeadline;
            game.Crew[0].DailyOutput = 20;
            Assert.That(game.Assign(game.Tasks[0].Id, 0), Is.True);
            game.AdvanceDay();
            Assert.That(game.Tasks[0].CompletedDay, Is.EqualTo(1));
            Assert.That(game.Tasks[1].StageOpenDay, Is.EqualTo(2));
            Assert.That(game.Tasks[2].StageOpenDay, Is.EqualTo(3));
            Assert.That(game.Tasks[3].StageOpenDay, Is.EqualTo(4));
            Assert.That(game.Groups[0].HardDeadline, Is.EqualTo(deadline));
            // Old saves kept the original stage windows after the predecessor finished.
            game.Tasks[1].StageOpenDay = 10;
            game.Tasks[1].StageTargetDay = 19;
            game.Tasks[2].StageOpenDay = 20;
            game.Tasks[2].StageTargetDay = 29;
            game = Reload(Reload(game));
            Assert.That(game.Tasks[2].StageOpenDay, Is.EqualTo(3));
            Assert.That(game.BuildPrioritySchedule()[1].StartDay, Is.EqualTo(2));
            game.AdvanceDay();
            Assert.That(game.Tasks[1].StartedDay, Is.EqualTo(2));
        }

        [TestCase(true, false)]
        [TestCase(false, false)]
        [TestCase(false, true)]
        public void TwoPersonHandoffUsesFreeColleagueUnlessManuallyScheduled(bool reserved, bool lowerPriority)
        {
            var game = Startup(2);
            game.Company.CalendarOffset = 0;
            game.StartResearch(0, ResearchPath.Foundation);
            Assert.That(game.StartResearch(1, ResearchPath.Foundation), Is.True);
            if (lowerPriority)
            {
                Assert.That(game.MoveWorkPriority(game.Groups[1].Id, -1), Is.True);
                // The higher-priority project's locked future stages cannot occupy today.
                game.Tasks[5].ForecastEmployeeId = game.Crew[0].Id;
            }
            var next = game.Tasks[1];
            game.Crew[0].DailyOutput = 20;
            game.Crew[1].DailyOutput = .25f;
            Assert.That(game.Assign(game.Tasks[0].Id, 0), Is.True);
            Assert.That(game.Assign(game.Tasks[4].Id, 1), Is.True);
            next.ForecastEmployeeId = game.Crew[1].Id;
            if (reserved) Assert.That(game.Schedule(next.Id, 1, 15), Is.True);
            game.AdvanceDay();
            var estimate = System.Array.Find(game.BuildPrioritySchedule(), item => item.TaskId == next.Id);
            Assert.That(estimate.WorkerIndex, Is.EqualTo(reserved ? 1 : 0));
            if (reserved)
            {
                Assert.That(estimate.StartDay, Is.GreaterThanOrEqualTo(15));
                Assert.That(next.ScheduledDay, Is.EqualTo(15));
            }
            else Assert.That(estimate.StartDay, Is.EqualTo(2));
            game.AdvanceDay();
            Assert.That(next.StartedDay, Is.EqualTo(reserved ? 0 : 2));
        }

        [Test]
        public void ForecastPropagatesDelayButWaitsForCompletionToPullSuccessorsForward()
        {
            var game = Venture();
            game.Company.CalendarOffset = 0;
            Assert.That(game.StartResearch(0, ResearchPath.Foundation), Is.True);
            foreach (var task in game.Tasks) task.StageOpenDay = 0;
            Assert.That(game.Assign(game.Tasks[0].Id, 0), Is.True);
            var first = game.BuildPrioritySchedule();
            game.Crew[0].DailyOutput = .25f;
            var delayed = game.BuildPrioritySchedule();
            Assert.That(delayed[1].StartDay, Is.GreaterThan(first[1].StartDay));
            Assert.That(delayed[2].StartDay, Is.GreaterThan(first[2].StartDay));
            game = Reload(game);
            foreach (var member in game.Crew) member.DailyOutput = 10f;
            var faster = game.BuildPrioritySchedule();
            Assert.That(faster[0].CompletionDay, Is.LessThan(delayed[0].CompletionDay));
            Assert.That(faster[1].StartDay, Is.EqualTo(delayed[1].StartDay));
            Assert.That(faster[2].CompletionDay, Is.EqualTo(delayed[2].CompletionDay));
            game.AdvanceDay();
            Assert.That(game.Tasks[0].State, Is.EqualTo(TaskState.Complete));
            Assert.That(game.BuildPrioritySchedule()[1].StartDay, Is.LessThan(delayed[1].StartDay));
        }

        [Test]
        public void StoryPoolsAreUniqueStableAndRenewAfterFourCalendarMonths()
        {
            var game = Startup(1, 322);
            game.Company.CalendarOffset = -4;
            int total = game.CompanyStories.Length + 2;
            var run = game.Company.RunStories;
            var period = game.Company.PeriodStories;
            Assert.That(run.Length, Is.InRange((total * 3 + 9) / 10, total / 2));
            Assert.That(run, Is.Unique);
            Assert.That(period, Is.Unique.And.SubsetOf(run));
            Assert.That(period.Length, Is.EqualTo((run.Length + 1) / 2));
            Assert.That(Startup(2, 322).Company.RunStories, Is.EqualTo(run));
            Assert.That(Startup(1, 731).Company.RunStories, Is.Not.EqualTo(run));
            var save = game.CreateSnapshot();
            save.Day = 120; // April 30
            Assert.That(game.Restore(save), Is.True);
            Assert.That(game.Company.PeriodStories, Is.EqualTo(period));
            save.Day++;
            Assert.That(game.Restore(save), Is.True);
            Assert.That(game.Company.StoryPeriod, Is.EqualTo(1));
            Assert.That(game.Company.PeriodStories, Is.Not.EqualTo(period).And.SubsetOf(run));
            Assert.That(Reload(game).Company.PeriodStories, Is.EqualTo(game.Company.PeriodStories));
            save.Company.RunStories = null;
            Assert.That(game.Restore(save), Is.True);
            Assert.That(game.Company.RunStories, Is.EqualTo(run));
            // October 31 to February 28
            Assert.That(GameCalendar.FoundingPeriod(120, 299), Is.Zero);
            Assert.That(GameCalendar.FoundingPeriod(121, 299), Is.EqualTo(1));
        }

        [Test]
        public void FailedRollStaysSpentWhileIneligibleStoriesWaitAcrossReload()
        {
            var game = Startup(1, 322);
            game.Company.CalendarOffset = -4;
            int repair = System.Array.IndexOf(game.Company.PeriodStories, "repair");
            int network = System.Array.IndexOf(game.Company.PeriodStories, "network");
            for (int day = 1; day < 10; day++) game.AdvanceDay();
            Assert.That(game.Company.StoryRollDays[repair], Is.EqualTo(10));
            Assert.That(game.StorySeen("repair", false), Is.False);
            Assert.That(game.Company.StoryRollDays[network], Is.Zero);
            game.ChooseCriticalEvent(game.ActiveCriticalNode().Choices[0].Id);
            game = Reload(game);
            while (game.Day < 17 && game.CanAdvanceDay) game.AdvanceDay();
            Assert.That(game.Company.StoryRollDays[repair], Is.EqualTo(10));
            Assert.That(game.Company.StoryRollDays[network], Is.EqualTo(17));
        }

        [Test]
        public void NaturalStoriesShareWeeklySpacingAndMajorCooldownAcrossReload()
        {
            var game = Startup(1, 322); // clinic and network pass their first-period rolls
            game.Company.CalendarOffset = -4;
            game.Company.NextOpportunityDay = 1000;
            game.Company.LastMajorDay = 1;
            for (int i = 1; i < 17; i++)
            {
                game.AdvanceDay();
                if (game.Day == 10)
                {
                    Assert.That(game.HasPendingCriticalChoice, Is.True);
                    game.ChooseCriticalEvent(game.ActiveCriticalNode().Choices[0].Id);
                    game = Reload(game);
                    Assert.That(game.Company.LastMajorDay, Is.EqualTo(1));
                    game.Company.Clients[0] = 4;
                    game.Company.NextRivalDay = 11;
                }
                if (game.Day < 17) Assert.That(game.HasPendingCriticalChoice, Is.False);
                Assert.That(game.Company.Pending, Is.Null);
                game.AcknowledgeNews();
            }
            Assert.That(game.Company.LastStoryDay, Is.EqualTo(17));
            Assert.That(game.HasPendingCriticalChoice, Is.True);
        }

        [Test]
        public void PulledForwardTaskUsesActualStartInsteadOfItsOldReservation()
        {
            var game = Venture();
            game.Company.CalendarOffset = 0;
            game.StartResearch(0, ResearchPath.Foundation);
            var task = game.Tasks[0];
            task.ScheduledDay = 22;
            var scheduled = game.BuildPrioritySchedule()[0];
            Assert.That(scheduled.StartDay, Is.EqualTo(22));
            task.ScheduledDay = 0;
            Assert.That(game.Assign(task.Id, 0), Is.True);
            var actual = game.BuildPrioritySchedule()[0];
            Assert.That(actual.StartDay, Is.EqualTo(1));
            Assert.That(actual.SuccessorStart, Is.LessThan(scheduled.StartDay));
        }

        private static MilestoneSimulation Venture()
        {
            var data = TaskSystemDataLoader.LoadProduction();
            data.Balance.PersonnelFirstDay = 1000;
            data.Balance.PersonnelDailyTriggerChancePercent = 0;
            data.CriticalEvents = new CriticalEventDefinition[0];
            var game = new MilestoneSimulation(data, 731, 3);
            game.Company.NextOpportunityDay = 1000;
            return game;
        }

        private static void FinishLab(MilestoneSimulation game, int chance)
        {
            var project = game.Groups[game.Groups.Count - 1];
            project.ResearchChance = chance;
            foreach (var task in game.Tasks)
                if (task.GroupId == project.Id) { task.RequiredWork = 1; task.StageOpenDay = 0; }
            for (int i = 0; i < 18 && !project.RewardClaimed; i++)
            {
                if (game.Company.FirstUnreadNews > 0) game.AcknowledgeNews();
                game.AdvanceDay();
            }
            Assert.That(project.RewardClaimed, Is.True, $"D{game.Day} {project.State} pending={game.Company.Pending?.Id} event={game.HasPendingCriticalChoice}");
        }

        [Test]
        public void FirstResearchUnlocksSalesAndInvestmentWithoutRevenue()
        {
            var game = Venture();
            game.Company.CalendarOffset = -4; // Start January 1, before the first settlement window.
            game.Company.ChoosingResearch = true;
            Assert.That(Reload(game).CanAdvanceDay, Is.False);
            Assert.That(game.StartProspecting(0, 0), Is.False);
            Assert.That(game.Pitch(0), Is.False);
            Assert.That(game.TriggerFate("첫 거래처"), Is.False);
            int money = game.Resources;
            Assert.That(game.StartResearch(0, ResearchPath.Foundation), Is.True);
            Assert.That(game.StartResearch(0, ResearchPath.Foundation), Is.False);
            Assert.That(game.CanSell(0), Is.False);
            var restored = Venture();
            Assert.That(restored.Restore(JsonUtility.FromJson<CampaignSnapshot>(
                JsonUtility.ToJson(game.CreateSnapshot()))), Is.True);
            game = restored;
            FinishLab(game, 100);
            Assert.That(game.Resources, Is.EqualTo(money - 5));
            Assert.That(Headlines(game), Does.Contain("시제품"));
            Assert.That(game.CanSell(0), Is.True);
            Assert.That(game.CanSell(1), Is.False);
            game.AcknowledgeNews();
            Assert.That(game.Pitch(0), Is.True);
            int share = game.Company.FounderShare;
            int funding = game.Company.Pending.Reward;
            Assert.That(funding, Is.Positive);
            Assert.That(game.DecideCompanyOpportunity(true), Is.True);
            Assert.That(game.Company.FounderShare, Is.LessThan(share));
            Assert.That(game.Company.Raised, Is.EqualTo(funding));
            Assert.That(game.Resources, Is.EqualTo(money - 5 + funding));
            game.PeriodResults(1, game.Day, out int revenue, out int costs);
            Assert.That(revenue, Is.Zero);
            Assert.That(costs, Is.EqualTo(5));
            game.AcknowledgeNews();
            game.Company.FundingDay = 0;
            Assert.That(game.Pitch(0), Is.False);
            Assert.That(game.StartResearch(0, ResearchPath.Innovation), Is.True);
            FinishLab(game, 100);
            game.AcknowledgeNews();
            Assert.That(game.CanResearch(0, ResearchPath.Generation), Is.True);
            Assert.That(game.Pitch(0), Is.True);
        }

        [TestCase(1, 0)]
        [TestCase(1, 1)]
        [TestCase(2, 2)]
        [TestCase(3, 3)]
        public void RealStartupResearchRespectsDependenciesWithoutCalendarGates(int size, int field)
        {
            var data = TaskSystemDataLoader.LoadProduction();
            data.CriticalEvents = new CriticalEventDefinition[0];
            var game = new MilestoneSimulation(data, 731, size);
            game.Company.ChoosingResearch = true;
            Assert.That(game.StartResearch(field, ResearchPath.Foundation), Is.True);
            int initial = game.Resources;
            Assert.That(game.Groups[0].CompanyPlannedDurationDays, Is.EqualTo(36));
            Assert.That(game.Tasks[3].StageOpenDay, Is.EqualTo(4));
            Assert.That(game.Schedule(game.Tasks[3].Id, 0, 1), Is.False);
            Assert.That(game.Assign(game.Tasks[3].Id, 0), Is.False);
            var plan = game.BuildPrioritySchedule();
            Assert.That(plan[3].StartDay, Is.GreaterThan(plan[2].CompletionDay));
            var restored = Reload(game);
            Assert.That(restored.Tasks[3].StageOpenDay, Is.EqualTo(4));
            Assert.That(restored.Tasks[3].StageTargetDay, Is.EqualTo(36));
            game.Groups[0].ResearchChance = 100;
            data.Balance.PersonnelDailyTriggerChancePercent = 0;
            for (int i = 0; i < 54 && !game.HasPortfolio; i++)
            {
                game.AcknowledgeNews();
                if (game.Company.Pending != null) game.DecideCompanyOpportunity(false);
                Assert.That(game.Tasks[3].State, Is.Not.EqualTo(TaskState.Complete));
                game.AdvanceDay();
            }
            Assert.That(game.HasPortfolio, Is.True, $"D{game.Day} {game.Groups[0].State}");
            Assert.That(game.Resources, Is.LessThan(initial));
            Assert.That(game.Day, Is.InRange(5, 55));
            foreach (var task in game.Tasks)
            {
                Assert.That(task.RequiredWork, Is.GreaterThanOrEqualTo(3));
                Assert.That(task.StartedDay, Is.GreaterThanOrEqualTo(task.StageOpenDay));
            }
        }

        [Test]
        public void SoloResearchCanFinishBeforeDayThirtyWithNoWaitForRegistration()
        {
            var game = Startup(1);
            game.Company.CalendarOffset = 0;
            game.Crew[0].DailyOutput = 100;
            Assert.That(game.StartResearch(0, ResearchPath.Foundation), Is.True);
            game.Groups[0].ResearchChance = 100;
            game.Tasks[3].StageOpenDay = 30;
            game = Reload(game);
            Assert.That(game.BuildPrioritySchedule()[3].StartDay, Is.EqualTo(4));
            for (int i = 0; i < 4; i++)
            {
                game.AcknowledgeNews();
                game.AdvanceDay();
                Assert.That(game.Tasks[i].CompletedDay, Is.EqualTo(i + 1));
            }
            Assert.That(game.HasPortfolio, Is.True);
        }

        [Test]
        public void EffortPolicyAndStageOverridesChangeForecastAndSurviveReload()
        {
            var game = Venture();
            game.PrepareFoundingPolicy();
            int selected = game.Company.ProjectEffort;
            Assert.That(selected, Is.InRange(100, 260));
            Assert.That(Reload(game).Company.ProjectEffort, Is.EqualTo(selected));
            game.Company.ChoosingPolicy = false;
            game.Company.DefaultEffort = 150;
            game.SetCompanyPrimaryIndustry(2);
            Assert.That(game.FirstResearchField, Is.EqualTo(2));
            Assert.That(game.StartResearch(game.FirstResearchField, ResearchPath.Foundation, 270), Is.False);
            Assert.That(game.StartResearch(game.FirstResearchField, ResearchPath.Foundation), Is.True);
            var task = game.Tasks[0];
            Assert.That(task.EffectiveRequiredWork, Is.EqualTo(task.RequiredWork * 1.5f));
            int deadline = game.Groups[0].HardDeadline;
            int original = game.BuildPrioritySchedule()[0].CompletionDay;
            Assert.That(game.SetTaskEffort(task, 260), Is.True);
            Assert.That(game.BuildPrioritySchedule()[0].CompletionDay, Is.GreaterThan(original));
            Assert.That(game.Groups[0].HardDeadline, Is.GreaterThan(deadline));
            Assert.That(game.SetTaskEffort(task, 90), Is.False);
            task.Progress = task.RequiredWork + .1f;
            Assert.That(game.SetTaskEffort(task, 100), Is.False);
            game = Reload(game);
            Assert.That(game.Tasks[0].EffortPercent, Is.EqualTo(260));
            Assert.That(game.Tasks[1].EffortPercent, Is.EqualTo(150));
            Assert.That(game.Company.ProjectEffort, Is.EqualTo(150));
        }

        [Test]
        public void ContractEffortChangesQualityWithoutMovingItsDeadline()
        {
            var game = Venture();
            SeedProduct(game);
            game.GrantFirstClientOpportunity();
            Assert.That(game.DecideCompanyOpportunity(true), Is.True);
            var work = game.Groups[0];
            int deadline = work.HardDeadline;
            Assert.That(game.SetTaskEffort(game.Tasks[0], 260), Is.True);
            Assert.That(work.HardDeadline, Is.EqualTo(deadline));
            foreach (var worker in game.Crew) worker.DailyOutput = 100;
            for (int i = 0; i < 16 && !work.RewardClaimed; i++)
            {
                game.AcknowledgeNews();
                game.AdvanceDay();
            }
            Assert.That(work.RewardClaimed, Is.True);
            float sum = 0, weight = 0;
            foreach (var task in game.Tasks)
            {
                Assert.That(task.OutputQuality, Is.GreaterThanOrEqualTo(MilestoneSimulation.QualityFloor(task.EffortPercent)));
                sum += task.RequiredWork * task.OutputQuality;
                weight += task.RequiredWork;
            }
            Assert.That(work.BaseQuality, Is.EqualTo((int)(sum / weight + .5f)));
            Assert.That(work.FinalQuality, Is.InRange(25, 100));
            Assert.That(work.QualityAdjustment, Is.InRange(-20, 20));
        }

        [Test]
        public void HighEffortHasQualityFloorAndOnePersistentReview()
        {
            var game = Venture();
            Assert.That(game.StartResearch(0, ResearchPath.Foundation, 260), Is.True);
            Assert.That(game.Company.ProjectEffort, Is.EqualTo(100));
            foreach (var worker in game.Crew) worker.DailyOutput = 100;
            FinishLab(game, 100);
            WorkGroup work = game.Groups[0];
            Assert.That(work.FinalQuality, Is.InRange(85, 100));
            Assert.That(work.QualityAdjustment, Is.InRange(-20, 20));
            Assert.That(game.Company.Research[0].CraftBonus, Is.Positive);
            Assert.That(Headlines(game), Does.Contain("산출물 S등급"));
            Assert.That(game.SetTaskEffort(game.Tasks[0], 100), Is.False);
            Assert.That(Reload(game).Groups[0].FinalQuality, Is.EqualTo(work.FinalQuality));
            Assert.That(MilestoneSimulation.QualityGrade(62), Is.EqualTo("B"));
            Assert.That(MilestoneSimulation.QualityGrade(25), Is.EqualTo("F"));
        }

        [Test]
        public void PortfolioContinuesAfterBothTargetsWithoutPenalty()
        {
            var game = Venture();
            Assert.That(game.StartResearch(1, ResearchPath.Foundation), Is.True);
            var work = game.Groups[0];
            work.SoftDeadline = work.HardDeadline = game.Day;
            work.SoftPenaltyCredits = work.HardPenaltyCredits = 100;
            int cash = game.Resources;
            game.AdvanceDay();
            Assert.That(work.State, Is.Not.EqualTo(WorkState.Failed));
            Assert.That(work.SoftDeadlineMissed, Is.False);
            Assert.That(game.Resources, Is.EqualTo(cash));
            Assert.That(game.Company.Research[1].Retry, Is.False);
            Assert.That(game.PendingDelivery, Is.Null);
            foreach (var worker in game.Crew) worker.DailyOutput = 100;
            FinishLab(game, 100);
            Assert.That(game.CanSell(1), Is.True);
        }

        private static MilestoneSimulation DueContract(int remaining = 1)
        {
            var game = Venture();
            game.Company.CalendarOffset = 19;
            SeedProduct(game);
            game.GrantFirstClientOpportunity();
            Assert.That(game.DecideCompanyOpportunity(true), Is.True);
            var work = game.Groups[0];
            work.SoftDeadline = work.HardDeadline = game.Day;
            for (int i = 0; i < game.Tasks.Count; i++)
            {
                var task = game.Tasks[i];
                task.Deadline = game.Day;
                task.StageOpenDay = game.Day;
                task.TargetEffort = 260;
                task.RequiredWork = 10;
                if (i >= game.Tasks.Count - remaining) { task.Progress = 1; continue; }
                task.State = TaskState.Complete;
                task.Progress = task.EffectiveRequiredWork;
                task.CompletedDay = game.Day;
                task.OutputQuality = 85;
            }
            game.AdvanceDay();
            return game;
        }

        [Test]
        public void DeliveryReviewRestoresAndBooksOnceBeforeSettlement()
        {
            var game = DueContract();
            Assert.That(game.PendingDelivery, Is.Not.Null);
            int score = game.PendingDelivery.DueQuality;
            Assert.That(score, Is.Positive);
            Assert.That(game.CanAdvanceDay, Is.False);
            game.AdvanceDay();
            game = Reload(game);
            Assert.That(game.Day, Is.EqualTo(1));
            var work = game.PendingDelivery;
            Assert.That(work.DueQuality, Is.EqualTo(score));
            int cash = game.Resources + game.NextSettlement().SettlementDelta + work.RewardCredits;
            Assert.That(game.ResolveDelivery(work, false), Is.True);
            Assert.That(game.ResolveDelivery(work, false), Is.False);
            Assert.That(work.FinalQuality, Is.EqualTo(score));
            Assert.That(work.RewardClaimed, Is.True);
            Assert.That(game.Day, Is.EqualTo(2));
            Assert.That(game.Resources, Is.EqualTo(cash));
            Assert.That(game.Company.PendingContracts, Is.Zero);
            Assert.That(game.Client(work.ClientId).Deliveries, Is.EqualTo(1));
        }

        [Test]
        public void NegotiationKeepsProgressAndRollAndCostsTrust()
        {
            var game = DueContract();
            var work = game.PendingDelivery;
            int roll = work.QualityAdjustment;
            var last = game.Tasks[game.Tasks.Count - 1];
            float progress = last.Progress;
            Assert.That(game.ResolveDelivery(work, true), Is.True);
            Assert.That(last.Progress, Is.EqualTo(progress));
            Assert.That(last.Deadline, Is.GreaterThan(game.Day));
            Assert.That(work.RewardClaimed, Is.False);
            Assert.That(game.Company.Research[0].TrustPenalty, Is.EqualTo(10));
            game = Reload(game);
            foreach (var worker in game.Crew) worker.DailyOutput = 100;
            for (int i = 0; i < 8 && !game.Groups[0].RewardClaimed; i++)
            {
                game.AcknowledgeNews();
                game.AdvanceDay();
            }
            Assert.That(game.Groups[0].RewardClaimed, Is.True);
            Assert.That(game.Groups[0].QualityAdjustment, Is.EqualTo(roll));
            Assert.That(game.Groups[0].FinalQuality, Is.AtLeast(85));
            Assert.That(game.Company.Research[0].TrustPenalty, Is.EqualTo(5));
        }

        [Test]
        public void TwoUnfinishedStagesForceDelivery()
        {
            var game = DueContract(2);
            Assert.That(game.PendingDelivery, Is.Null);
            var work = game.Groups[0];
            Assert.That(work.InBreach && work.AllOut && work.Urgent, Is.True);
            Assert.That(work.Damages, Is.EqualTo(MilestoneSimulation.DailyDamages(work.RewardCredits, 1)));
            Assert.That(game.ConfigureWorkFocus(work.Id, false, false), Is.False);
            game = Reload(game);
            work = game.Groups[0];
            Assert.That(work.LateDays, Is.EqualTo(1));
            game.AcknowledgeNews();
            game.SetCompetencyAutoAssignment(false);
            Assert.That(game.CanAdvanceDay, Is.True);
            var report = game.AdvanceDay();
            Assert.That(work.NightPay, Is.Positive, string.Join(" / ", report.Lines));
            Assert.That(work.LateDays, Is.EqualTo(2));
            Assert.That(game.TerminateContract(work), Is.True);
            Assert.That(game.TerminateContract(work), Is.False);
            Assert.That(work.State, Is.EqualTo(WorkState.Failed));
            Assert.That(game.Company.PendingContracts, Is.Zero);
        }

        [Test]
        public void EmergencySupportAndHireSurviveReloadAndDeliverOnce()
        {
            var game = DueContract(2);
            game.AcknowledgeNews();
            var task = game.Tasks[game.Tasks.Count - 2];
            Assert.That(game.OrderSupport(task), Is.True);
            Assert.That(game.OrderSupport(task), Is.False);
            int employees = game.ActiveEmployees;
            Assert.That(game.HireImmediately(task), Is.True);
            Assert.That(game.ActiveEmployees, Is.EqualTo(employees + 1));
            game = Reload(game);
            Assert.That(game.OrderSupport(game.Tasks[game.Tasks.Count - 2]), Is.False);
            foreach (var member in game.Crew) member.DailyOutput = 1000;
            for (int i = 0; i < 5 && game.Groups[0].InBreach; i++)
            {
                game.AcknowledgeNews();
                game.AdvanceDay();
            }
            var work = game.Groups[0];
            Assert.That(work.State, Is.EqualTo(WorkState.Complete));
            Assert.That(work.AllOut || work.Urgent || work.InBreach, Is.False);
            Assert.That(game.Company.PendingContracts, Is.EqualTo(work.RewardCredits));
            Assert.That(game.TerminateContract(work), Is.False);
        }

        [Test]
        public void SavedAftercareAndDelegationDoNotReplaceMarketOffers()
        {
            var game = DueContract();
            Assert.That(game.ResolveDelivery(game.PendingDelivery, false), Is.True);
            var source = game.Groups[0];
            source.WarrantyDay = source.ReferralDay = game.Day + 1;
            source.ReferralExpiry = game.Day + 3;
            source.OffersSupport = true;
            Assert.That(game.ToggleLead(game.Crew[1]), Is.True);
            game = Reload(game);
            Assert.That(game.Delegated(game.Crew[1].Specialty), Is.True);
            game.AcknowledgeNews();
            game.AdvanceDay();
            Assert.That(game.Groups[1].Warranty, Is.True);
            game.GrantFirstClientOpportunity();
            var pending = game.Company.Pending;
            Assert.That(game.DecideReferral(game.Groups[0], true), Is.True);
            Assert.That(game.DecideReferral(game.Groups[0], true), Is.False);
            Assert.That(game.Company.Pending, Is.SameAs(pending));
            Assert.That(game.Groups[2].ClientId, Is.EqualTo(game.Groups[0].ClientId));
        }

        [Test]
        public void ExtendedOverrunCostsCashOnHolidaysAndLongDelayDoesNotRestoreClient()
        {
            var game = DueContract();
            var work = game.PendingDelivery;
            Assert.That(game.ResolveDelivery(work, true), Is.True);
            work.HardDeadline = game.Day;
            game.Company.RetreatDay = game.Day + 1;
            game.Company.NextRivalDay = 1000;
            var last = game.Tasks[game.Tasks.Count - 1];
            last.RequiredWork = 500;
            last.Deadline = game.Day;
            game.Client(work.ClientId).Active = true;
            game.Company.Clients[work.CompanyIndustry] = 1;
            game.AcknowledgeNews();
            game.AdvanceDay();
            Assert.That(work.LateDays, Is.EqualTo(1));
            int cash = game.Resources;
            game.AcknowledgeNews();
            game.AdvanceDay();
            Assert.That(work.NightPay, Is.Zero);
            Assert.That(game.Resources, Is.EqualTo(cash - MilestoneSimulation.DailyDamages(work.RewardCredits, 2)));
            for (int i = 0; i < 13; i++)
            {
                game.AcknowledgeNews();
                game.AdvanceDay();
            }
            Assert.That(work.LateDays, Is.EqualTo(15));
            Assert.That(game.Client(work.ClientId).Active, Is.False);
            Assert.That(work.Damages, Is.EqualTo(MilestoneSimulation.TotalDamages(work.RewardCredits, 15)));
            foreach (var worker in game.Crew) worker.DailyOutput = 10000;
            game.AcknowledgeNews();
            game.AdvanceDay();
            Assert.That(work.RewardClaimed, Is.True);
            Assert.That(game.Client(work.ClientId).Active, Is.False);
        }

        [Test]
        public void ReferralExpiresWithoutBlockingTimeAndCountsOnce()
        {
            var game = DueContract();
            game.ResolveDelivery(game.PendingDelivery, false);
            var work = game.Groups[0];
            work.ReferralDay = work.ReferralExpiry = game.Day;
            work.WarrantyDay = 0;
            var offer = game.Referral(work);
            game.AcknowledgeNews();
            game.AdvanceDay();
            Assert.That(game.Referral(work), Is.Null);
            Assert.That(game.Company.MissedValue, Is.EqualTo(offer.Reward));
            Assert.That(game.DecideReferral(work, true), Is.False);
            game.AdvanceDay();
            Assert.That(game.Company.MissedCount, Is.EqualTo(1));
        }

        [TestCase(CompanyOpportunityKind.Contract)]
        [TestCase(CompanyOpportunityKind.Grant)]
        [TestCase(CompanyOpportunityKind.Maintenance)]
        public void IndependentMiddleStagesRunTogetherAndJoinAtReview(CompanyOpportunityKind kind)
        {
            var game = Venture();
            game.Company.CalendarOffset = 0;
            SeedProduct(game);
            game.GrantFirstClientOpportunity();
            game.Company.Pending.Kind = kind;
            game.Company.Pending.Scale = 1;
            Assert.That(game.DecideCompanyOpportunity(true), Is.True);
            var plan = game.BuildPrioritySchedule();
            Assert.That(plan[1].StartDay, Is.EqualTo(plan[2].StartDay));
            Assert.That(plan[1].WorkerIndex, Is.Not.EqualTo(plan[2].WorkerIndex));
            Assert.That(plan[3].StartDay, Is.GreaterThan(Mathf.Max(plan[1].CompletionDay, plan[2].CompletionDay)));
            // Restore a linear plan from an earlier campaign without losing its reservation.
            game.Tasks[2].PrerequisiteId = game.Tasks[1].Id;
            game.Tasks[3].IntegrationGate = false;
            Assert.That(game.Schedule(game.Tasks[2].Id, 1, 2), Is.True);
            game = Reload(game);
            Assert.That(game.Tasks[2].ScheduledDay, Is.EqualTo(2));
            Assert.That(game.Tasks[2].PrerequisiteId, Is.EqualTo(game.Tasks[0].Id));
            Assert.That(game.Tasks[3].IntegrationGate, Is.True);
            game.Crew[0].DailyOutput = 100;
            Assert.That(game.Assign(game.Tasks[0].Id, 0), Is.True);
            game.AdvanceDay();
            Assert.That(game.Tasks[1].State, Is.EqualTo(TaskState.Available));
            Assert.That(game.Tasks[2].State, Is.EqualTo(TaskState.Available));
            game.Tasks[1].RequiredWork = 1000;
            game.Crew[1].DailyOutput = 100;
            game.AdvanceDay();
            Assert.That(game.Tasks[1].StartedDay, Is.EqualTo(2));
            Assert.That(game.Tasks[2].CompletedDay, Is.EqualTo(2));
            Assert.That(game.Tasks[3].State, Is.EqualTo(TaskState.Locked));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void HalfProgressOpensSuccessorAndReviewStillWaitsForSlowerStage(bool service)
        {
            var game = Venture();
            game.Company.CalendarOffset = 0;
            if (service)
            {
                SeedProduct(game);
                game.Company.Research[0].Commercial = 1;
                Assert.That(game.PlanService(0), Is.True);
                Assert.That(game.DecideCompanyOpportunity(true), Is.True);
            }
            else Assert.That(game.StartResearch(0, ResearchPath.Foundation), Is.True);
            game.Crew[0].DailyOutput = 100;
            Assert.That(game.Assign(game.Tasks[0].Id, 0), Is.True);
            game.AdvanceDay();
            game.Tasks[1].RequiredWork = 10;
            game.Tasks[1].ContextCostDays = 2;
            game.Tasks[1].TargetEffort = 180;
            game.Tasks[1].StartedDay = 2;
            game.Tasks[1].Progress = 9.99f;
            var snapshot = game.CreateSnapshot();
            snapshot.Day = 3;
            Assert.That(game.Restore(snapshot), Is.True);
            Assert.That(game.Tasks[2].State, Is.EqualTo(TaskState.Locked));
            game.Tasks[1].Progress = 10;
            game = Reload(game);
            Assert.That(game.Tasks[2].State, Is.EqualTo(TaskState.Available));
            game.Crew[1].DailyOutput = .1f;
            game.Crew[0].DailyOutput = 100;
            Assert.That(game.Assign(game.Tasks[1].Id, 1), Is.True);
            Assert.That(game.Assign(game.Tasks[2].Id, 0), Is.True);
            game.AdvanceDay();
            Assert.That(game.Tasks[2].State, Is.EqualTo(TaskState.Complete));
            Assert.That(game.Tasks[1].State, Is.Not.EqualTo(TaskState.Complete));
            Assert.That(Reload(game).Tasks[3].State, Is.EqualTo(TaskState.Locked));
        }

        [Test]
        public void DelayedHandoffKeepsReservationUntilActualHalfProgress()
        {
            var game = Venture();
            game.Company.CalendarOffset = 0;
            game.StartResearch(0, ResearchPath.Foundation);
            game.Crew[0].DailyOutput = 100;
            game.Assign(game.Tasks[0].Id, 0);
            game.AdvanceDay();
            game.Tasks[1].RequiredWork = 20;
            game.Crew[1].DailyOutput = 1;
            Assert.That(game.Assign(game.Tasks[1].Id, 1), Is.True);
            Assert.That(game.Schedule(game.Tasks[2].Id, 2, 3), Is.True);
            game.AdvanceDay();
            game.AdvanceDay();
            Assert.That(game.Tasks[2].ScheduledWorker, Is.EqualTo(2));
            Assert.That(game.Tasks[2].StartedDay, Is.Zero);
            game.Tasks[1].Progress = 9.99f;
            game.AdvanceDay();
            Assert.That(game.Tasks[1].Completion, Is.InRange(.5f, .99f));
            Assert.That(game.Tasks[2].State, Is.EqualTo(TaskState.Available));
            game = Reload(game);
            game.AdvanceDay();
            Assert.That(game.Tasks[2].StartedDay, Is.EqualTo(5));
            Assert.That(game.Tasks[2].LastWorker, Is.EqualTo(2));
        }

        [Test]
        public void HandoffForecastUsesWorkingDaysAndPreservesSingleWorkerCapacity()
        {
            var game = Venture();
            game.Company.CalendarOffset = 0;
            game.StartResearch(0, ResearchPath.Foundation);
            game.Tasks[1].RequiredWork = 20;
            Assert.That(game.Schedule(game.Tasks[1].Id, 1, 12), Is.True);
            Assert.That(game.Schedule(game.Tasks[2].Id, 2, 13), Is.True);
            var before = game.BuildPrioritySchedule();
            Assert.That(before[2].StartDay, Is.LessThan(before[1].CompletionDay));
            game.Crew[1].PlannedLeaveStartDay = 15;
            game.Crew[1].PlannedLeaveDays = 3;
            var after = game.BuildPrioritySchedule();
            Assert.That(after[2].StartDay, Is.GreaterThan(before[2].StartDay));
            Assert.That(game.IsDayOff(after[2].StartDay), Is.False);
            var solo = Startup(1);
            solo.StartResearch(0, ResearchPath.Foundation);
            var plan = solo.BuildPrioritySchedule();
            Assert.That(plan[2].StartDay, Is.GreaterThan(plan[1].CompletionDay));
        }

        [Test]
        public void ContractPreviewLeavesNoTasksAndIntegrationWaitsForEveryBranch()
        {
            var game = Venture();
            SeedProduct(game);
            game.GrantFirstClientOpportunity();
            game.Company.Pending.Scale = 3;
            game.Company.Pending.PlannedDurationDays = 120;
            Assert.That(game.OfferForecast(game.Company.Pending), Does.Contain("구현"));
            Assert.That(game.Groups, Is.Empty);
            Assert.That(game.Tasks, Is.Empty);
            game.DecideCompanyOpportunity(true);
            var gate = game.Tasks[game.Tasks.Count - 1];
            Assert.That(gate.IntegrationGate, Is.True);
            var plan = game.BuildPrioritySchedule();
            int latest = 0, start = 0;
            foreach (var item in plan)
                if (item.TaskId == gate.Id) start = item.StartDay;
                else latest = Mathf.Max(latest, item.CompletionDay);
            Assert.That(start, Is.GreaterThan(latest));
            foreach (var worker in game.Crew) worker.DailyOutput = 1000;
            for (int i = 0; i < 6 && game.Tasks[0].State != TaskState.Complete; i++) game.AdvanceDay();
            Assert.That(game.Tasks[1].State, Is.EqualTo(TaskState.Available));
            Assert.That(game.Tasks[2].State, Is.EqualTo(TaskState.Available));
            Assert.That(gate.State, Is.EqualTo(TaskState.Locked));
        }

        [Test]
        public void OnlyAnniversariesCloseTheOfficeAndBurnoutNeedsAnEmployedColleague()
        {
            var solo = Startup(1);
            solo.Crew[0].Fatigue = 80;
            Assert.That(solo.TriggerFate("멈출 용기"), Is.False);
            var game = Startup(2);
            game.Company.CalendarOffset = 0;
            Assert.That(game.StartResearch(0, ResearchPath.Foundation), Is.True);
            game.Crew[0].Fatigue = 60;
            Assert.That(game.TriggerFate("같이 걷는 길"), Is.False);
            Assert.That(game.TriggerFate("멈출 용기"), Is.False);
            game.Crew[1].Fatigue = 55;
            game.Crew[1].Departed = true;
            Assert.That(game.TriggerFate("멈출 용기"), Is.False);
            game.Crew[1].Departed = false;
            game.Groups[0].AllOut = true;
            game.SetExecutiveMode(1);
            Assert.That(game.Assign(game.Tasks[0].Id, 0), Is.True);
            Assert.That(game.TriggerFate("멈출 용기"), Is.True);
            Assert.That(game.ChooseCriticalEvent("burnout-b"), Is.True);
            game = Reload(game);
            Assert.That(game.IsDayOff(1), Is.False);
            game.AdvanceDay();
            Assert.That(game.Tasks[0].Progress, Is.Positive);
            Assert.That(game.IsCompanyHoliday(365), Is.False);
            Assert.That(game.IsCompanyHoliday(366), Is.True);
            Assert.That(game.IsCompanyHoliday(367), Is.False);
            Assert.That(game.IsCompanyHoliday(1097), Is.True);
            var save = game.CreateSnapshot();
            save.Day = 366;
            Assert.That(game.Restore(save), Is.True);
            Assert.That(game.TriggerFate("같이 걷는 길"), Is.True);
            Assert.That(game.ChooseCriticalEvent("weekend-b"), Is.True);
            Assert.That(Reload(game).IsCompanyHoliday(366), Is.True);
        }

        [Test]
        public void ProjectStatusCountsEachActiveProjectOnlyOnce()
        {
            var game = Venture();
            SeedProduct(game);
            game.GrantFirstClientOpportunity();
            game.DecideCompanyOpportunity(true);
            var work = game.Groups[0];
            game.BuildPrioritySchedule();
            int end = game.Tasks[game.Tasks.Count - 1].ForecastEnd;
            work.SoftDeadline = end + 3;
            work.HardDeadline = end + 7;
            ProjectWUiProjection.ProjectCounts(game, game.BuildPrioritySchedule(), out int green, out int yellow, out int red);
            Assert.That(green, Is.EqualTo(1));
            work.SoftDeadline = end;
            ProjectWUiProjection.ProjectCounts(game, game.BuildPrioritySchedule(), out green, out yellow, out red);
            Assert.That(yellow, Is.EqualTo(1));
            work.HardDeadline = end - 1;
            ProjectWUiProjection.ProjectCounts(game, game.BuildPrioritySchedule(), out green, out yellow, out red);
            Assert.That(red, Is.EqualTo(1));
            work.State = WorkState.Complete;
            ProjectWUiProjection.ProjectCounts(game, game.BuildPrioritySchedule(), out green, out yellow, out red);
            Assert.That(green + yellow + red, Is.Zero);
        }

        [Test]
        public void CommercialResearchUnlocksServiceWithoutContractExperience()
        {
            var game = Venture();
            SeedProduct(game, 2);
            game.Company.Experience[2] = 0;
            Assert.That(game.ServiceReady(2), Is.False);
            Assert.That(game.StartResearch(2, ResearchPath.Commercial), Is.True);
            FinishLab(game, 100);
            game.AcknowledgeNews();
            Assert.That(game.PlanService(2), Is.True);
            Assert.That(game.Company.Pending.Kind, Is.EqualTo(CompanyOpportunityKind.Service));
            Assert.That(game.DecideCompanyOpportunity(true), Is.True);
            Assert.That(game.ServiceReady(2), Is.False);
        }

        [Test]
        public void LegacyPortfolioAndDebtMigrateOnlyOnce()
        {
            var game = Venture();
            game.Company.Research = null;
            game.Company.Portfolio[1] = 4;
            game.Company.Technology[1] = 3;
            game.Company.Debt = 500;
            game.Company.LoanDates = game.Company.LoanBalances = null;
            game = Reload(game);
            Assert.That(game.CanSell(1), Is.True);
            Assert.That(game.Company.Research[1].Revision, Is.EqualTo(3));
            Assert.That(game.Company.LoanDates[0], Is.EqualTo(91));
            game.AdvanceDay();
            Assert.That(Reload(game).Company.LoanDates[0], Is.EqualTo(91));
        }

        [Test]
        public void LoanMaturityBecomesPayableWithoutCountingPrincipalAsLoss()
        {
            var game = Venture();
            Assert.That(game.CompanyLoan(), Is.True);
            Assert.That(game.Company.LoanDates[0], Is.EqualTo(91));
            var snapshot = game.CreateSnapshot();
            snapshot.Resources = 100;
            snapshot.Company.LoanDates[0] = 3;
            Assert.That(game.Restore(snapshot), Is.True);
            game.AdvanceDay();
            Assert.That(Headlines(game), Does.Contain("상환 위기"));
            game = Reload(game);
            Assert.That(game.CanAdvanceDay, Is.False);
            Assert.That(Headlines(game), Does.Contain("상환 위기"));
            game.AcknowledgeNews();
            game.AdvanceDay();
            Assert.That(game.Company.Debt, Is.Zero);
            Assert.That(game.Company.Payable, Is.EqualTo(400));
            Assert.That(Headlines(game), Does.Contain("부도 유예"));
            game.PeriodResults(1, 3, out int revenue, out int costs);
            Assert.That(revenue + costs, Is.Zero);
        }

        [Test]
        public void SeparateMaturitiesAndEarlyRepaymentDoNotChargeTwice()
        {
            var game = Venture();
            int initial = game.Resources;
            Assert.That(game.CompanyLoan(), Is.True);
            game.AdvanceDay();
            Assert.That(game.CompanyLoan(), Is.True);
            Assert.That(game.Company.LoanDates, Is.EqualTo(new[] { 91, 92, 0 }));
            Assert.That(game.RepayCompanyLoan(), Is.True);
            Assert.That(game.Resources, Is.EqualTo(initial));
            Assert.That(game.Company.LoanDates, Is.EqualTo(new[] { 0, 0, 0 }));
            Assert.That(Headlines(game), Does.Contain("빚 없는 회사"));
        }

        [Test]
        public void InvestorInterestDecaysAndResearchFailureReducesValuation()
        {
            var game = Venture();
            SeedProduct(game);
            game.Company.Research[0].Hype = 30;
            game.Company.Research[0].LastSuccess = 7;
            var snapshot = game.CreateSnapshot();
            snapshot.Day = 48;
            Assert.That(game.Restore(snapshot), Is.True);
            game.AdvanceDay();
            Assert.That(game.Company.Research[0].Hype, Is.EqualTo(25));
            Assert.That(Headlines(game), Does.Contain("냉각"));
            game.AcknowledgeNews();
            Assert.That(game.StartResearch(0, ResearchPath.Innovation), Is.True);
            int before = game.ExpectationValue;
            game.Groups[0].HardDeadline = game.Day;
            game.AdvanceDay();
            Assert.That(game.ExpectationValue, Is.LessThan(before));
            Assert.That(game.Company.Research[0].Revision, Is.EqualTo(1));
        }

        [Test]
        public void CashTrendSeparatesCurrentCashFromSettlementAndPrincipal()
        {
            var game = Venture();
            game.Company.CalendarOffset = 19;
            Assert.That(game.NextPayrollDay, Is.EqualTo(game.Day));
            game.Company.Debt = game.Company.LoanBalances[0] = game.Resources + 100;
            game.Company.LoanDates[0] = game.Day + 1;
            int[] balances = game.CashTrend();
            Assert.That(balances.Length, Is.EqualTo(31));
            Assert.That(balances[0], Is.EqualTo(game.Resources));
            Assert.That(balances[1], Is.EqualTo(game.NextSettlement().Balance));
            Assert.That(balances[2], Is.EqualTo(balances[1] - game.Company.Debt));
            Assert.That(balances[2], Is.Negative);
            Assert.That(balances[30], Is.EqualTo(game.ForecastCash().Balance));
        }

        [Test]
        public void RunwayUsesConfirmedReceiptsOnceAndIncludesPrincipal()
        {
            var game = Venture();
            game.Company.CalendarOffset = 18;
            var save = game.CreateSnapshot();
            int cost = -game.NextSettlement().SettlementDelta;
            save.Resources = cost;
            Assert.That(game.Restore(save), Is.True);
            Assert.That(game.CashRunway(), Is.EqualTo("1개월 미만"));
            game.Company.PendingContracts = 2 * cost;
            Assert.That(game.CashRunway(), Is.EqualTo("약 2개월"));
            game.Company.PendingContracts = 20 * cost;
            Assert.That(game.CashRunway(), Is.EqualTo("12개월 이상"));
            game.Company.Debt = game.Company.LoanBalances[0] = 20 * cost;
            game.Company.LoanDates[0] = game.Day + 40;
            Assert.That(game.CashRunway(), Is.EqualTo("약 1개월"));
        }

        [Test]
        public void RepresentativeSetsFixedPayIncludingZeroAtSettlement()
        {
            var game = Venture();
            game.Company.CalendarOffset = 19;
            int cash = game.Resources;
            int original = game.NextSettlement().SettlementDelta;
            Assert.That(game.SetRepresentativeAllowance(-1), Is.False);
            Assert.That(game.SetRepresentativeAllowance(0), Is.True);
            game = Reload(game);
            game.Crew[0].Experience = 999;
            Assert.That(game.CurrentBaseSalary(game.Crew[0]), Is.Zero);
            Assert.That(game.NextSettlement().SettlementDelta, Is.EqualTo(original + 25));
            Assert.That(game.SetRepresentativeAllowance(37), Is.True);
            Assert.That(game.Resources, Is.EqualTo(cash));
            Assert.That(game.NextSettlement().SettlementDelta, Is.EqualTo(original - 12));
            game.AdvanceDay();
            Assert.That(game.Resources, Is.EqualTo(cash + original - 12));
        }

        [Test]
        public void LegacyRepresentativeKeepsPayAndStopsEmployeeRequests()
        {
            var game = Venture();
            var save = game.CreateSnapshot();
            save.Day = 370;
            save.Company.AllowanceSet = false;
            var leader = save.Crew[0];
            leader.SalaryAdjustment = 7;
            leader.PlannedLeaveStartDay = 371;
            leader.PersonalLeaveDays = leader.PlannedLeaveDays = 2;
            leader.ActiveAbsenceKind = PersonnelRequestKind.Illness;
            save.Mail = new[] { new MailEvent { Id = "raise", IsPersonnelRequest = true,
                PersonnelCrewIndex = 0, PersonnelKind = PersonnelRequestKind.SalaryIncrease, ArrivalDay = 369 } };
            Assert.That(game.Restore(save), Is.True);
            Assert.That(game.HasPendingPersonnelDecision, Is.False);
            Assert.That(game.CurrentBaseSalary(leader), Is.EqualTo(32));
            Assert.That(leader.PersonalLeaveDays + leader.PlannedLeaveDays + leader.PlannedLeaveStartDay, Is.Zero);
            Assert.That(game.AnnualLeaveEntitlement(leader), Is.Zero);
            Assert.That(game.TryScheduleAnnualLeave(0), Is.False);
            leader.Experience = 999;
            Assert.That(game.PersonnelTriggerFor(leader, out _), Is.EqualTo(PersonnelRequestKind.None));
            leader.HealthLoss = 95;
            Assert.That(game.PersonnelTriggerFor(leader, out _), Is.EqualTo(PersonnelRequestKind.None));
        }

        [Test]
        public void SettlementPaysOnceAtCloseIncludingServiceAndDebtInterest()
        {
            var game = Venture();
            game.Company.CalendarOffset = 18; // January 23
            int initial = game.Resources;
            Assert.That(game.CompanyLoan(), Is.True);
            Assert.That(game.Resources, Is.EqualTo(initial + 500));
            game.Company.PendingContracts = 300;
            game.Company.PendingServiceRevenue = 80;
            game.Company.PendingServiceCosts = 20;
            int net = 360 - game.TotalPayroll() - game.CompanyRules.Offices[0].Rent - 25;
            Assert.That(game.NextSettlement().SettlementDelta, Is.EqualTo(net));
            Assert.That(game.SettlementAmount(2), Is.EqualTo(net));
            Assert.That(game.SettlementAmount(33), Is.EqualTo(net - 360));
            game.AdvanceDay();
            Assert.That(game.Date(game.Day), Is.EqualTo("01/24"));
            Assert.That(game.Resources, Is.EqualTo(initial + 500));
            game = Reload(game);
            game.AcknowledgeNews();
            game.AdvanceDay();
            Assert.That(game.Resources, Is.EqualTo(initial + 500 + net));
            Assert.That(game.Date(game.NextPayrollDay), Is.EqualTo("02/24"));
            Assert.That(game.SettlementAmount(2), Is.EqualTo(net));
            Assert.That(game.NextSettlement().Receivables, Is.Zero);
            Assert.That(game.NextSettlement().ServiceNet, Is.Zero);
            Assert.That(game.Company.Payable, Is.Zero);
        }

        [TestCase(24, 24)]
        [TestCase(25, 55)]
        [TestCase(56, 83)]
        [TestCase(359, 389)]
        [TestCase(790, 814)]
        public void SettlementUsesCampaignCalendar(int date, int expected)
        {
            Assert.That(GameCalendar.SettlementDay(date, -4), Is.EqualTo(expected));
        }

        [TestCase(74, "eff-low")]
        [TestCase(75, "eff-mid")]
        [TestCase(99, "eff-mid")]
        [TestCase(100, "eff-high")]
        public void EfficiencyColorUsesDisplayedOutput(int percent, string style)
        {
            Assert.That(ProjectWUiProjection.EfficiencyClass(percent), Is.EqualTo(style));
        }

        [Test]
        public void FiscalRiskDeduplicatesAndReappearsAfterRecovery()
        {
            var game = Venture();
            var save = game.CreateSnapshot();
            save.Resources = 5;
            Assert.That(game.Restore(save), Is.True);
            game.AdvanceDay();
            Assert.That(Headlines(game), Does.Contain("급여 지급"));
            game.AcknowledgeNews();
            game.AdvanceDay();
            Assert.That(game.Company.FirstUnreadNews, Is.Zero);
            Assert.That(game.CompanyLoan(), Is.True);
            game.AdvanceDay();
            Assert.That(game.Company.FinancialRisks, Is.Zero);
            Assert.That(game.RepayCompanyLoan(), Is.True);
            game.AcknowledgeNews();
            game.AdvanceDay();
            Assert.That(Headlines(game), Does.Contain("급여 지급"));
        }

        [Test]
        public void ProfitableMonthAfterLossMakesHeadlineAndIgnoresFinancing()
        {
            var game = Venture();
            var save = game.CreateSnapshot();
            save.Day = 59;
            save.Company.CalendarOffset = -4; // February 28
            save.Company.LastProfit = -10;
            save.Company.LastClose = 31;
            save.Company.Ledger.Add(new CompanyLedgerEntry { Day = 51, Category = "투자금", Amount = 1000 });
            save.Company.Ledger.Add(new CompanyLedgerEntry { Day = 55, Category = "업무 완료 수입", Amount = 400 });
            save.Company.Ledger.Add(new CompanyLedgerEntry { Day = 55, Category = "급여", Amount = -game.TotalPayroll() });
            Assert.That(game.Restore(save), Is.True);
            game.AdvanceDay();
            Assert.That(game.Company.LastProfit, Is.EqualTo(400 - game.TotalPayroll()));
            Assert.That(Headlines(game), Does.Contain("흑자 전환"));
            Assert.That(game.Company.History.Exists(entry => entry.Description.Contains("최대 영업이익")), Is.True);
        }

        private static void SeedProduct(MilestoneSimulation game, int field = 0)
        {
            game.Company.Research[field] = new ResearchAsset { Revision = 1, Generation = 1, Innovation = 20, Hype = 20 };
        }

        private static MilestoneSimulation Startup(int size, int seed = 731)
        {
            var data = TaskSystemDataLoader.LoadProduction();
            data.Balance.PersonnelFirstDay = 1000;
            return new MilestoneSimulation(data, seed, size);
        }

        [Test]
        public void SalesPolicyWaitsForConfirmationAndRespectsDecisionsAndCosts()
        {
            var game = Startup(3);
            var state = game.Company;
            state.ChoosingPolicy = true;
            state.SalesMode = 1;
            state.SalesChannel = 2;
            state.PrimaryIndustry = 1;
            state.Clients[0] = 0;
            Assert.That(game.CanAdvanceDay, Is.False);
            game.RunSalesPolicy();
            Assert.That(game.Groups, Is.Empty);
            state.ChoosingPolicy = false;
            SeedProduct(game);
            game.GrantFirstClientOpportunity();
            game.RunSalesPolicy();
            Assert.That(game.Groups, Is.Empty);
            game.DecideCompanyOpportunity(false);
            game.RunSalesPolicy();
            Assert.That(game.Groups[0].SalesChannel, Is.Zero);
            var restored = Reload(game);
            Assert.That(restored.Company.SalesMode, Is.EqualTo(1));
            Assert.That(restored.Company.SalesChannel, Is.EqualTo(2));
            restored.Company.NextSalesDay = 1;
            restored.RunSalesPolicy();
            Assert.That(restored.Groups.Count, Is.EqualTo(1));
        }

        [TestCase(7)]
        [TestCase(14)]
        [TestCase(30)]
        public void PeriodicVisitsStartOnlyWhenDueAndChargeOnce(int interval)
        {
            var game = Startup(3);
            game.Company.SalesMode = interval;
            game.Company.SalesChannel = 1;
            game.Company.SalesTarget = 2;
            game.Company.NextSalesDay = game.Day + 1;
            SeedProduct(game);
            int cash = game.Resources;
            game.RunSalesPolicy();
            Assert.That(game.Groups, Is.Empty);
            game.Company.NextSalesDay = game.Day;
            game.RunSalesPolicy();
            game.RunSalesPolicy();
            Assert.That(game.Resources, Is.EqualTo(cash - 2));
            Assert.That(game.Company.SalesCursor, Is.EqualTo(1));
            Assert.That(Reload(game).Company.NextSalesDay, Is.EqualTo(game.Day + interval));
        }

        [Test]
        public void RenewalKeepsIdentityAndAccumulatesDeliveryHistory()
        {
            var game = Startup(3);
            game.Company.Clients[0] = 1;
            game.Company.OpportunitySequence = 2;
            SeedProduct(game);
            game.GrantFirstClientOpportunity();
            int id = game.Company.Pending.ClientId;
            string name = game.Client(id).Name;
            Assert.That(game.Client(id).Active, Is.True);
            int price = game.Company.Pending.Reward;
            game = Reload(game);
            Assert.That(game.Client(id).Name, Is.EqualTo(name));
            game.DecideCompanyOpportunity(true);
            game.Company.NextOpportunityDay = 100;
            foreach (var task in game.Tasks) { task.RequiredWork = 1; task.StageOpenDay = 0; }
            for (int i = 0; i < 16 && !game.Groups[0].RewardClaimed; i++) game.AdvanceDay();
            Assert.That(game.Client(id).Deliveries, Is.EqualTo(1));
            Assert.That(game.Client(id).Revenue, Is.EqualTo(price));
            Assert.That(game.Company.Clients[0], Is.EqualTo(1));
            Assert.That(game.Mail.Exists(letter => letter.From == name), Is.True);
        }

        [Test]
        public void LeaveForecastPropagatesAcrossStagesAndSkipsWeekends()
        {
            var game = Startup(3);
            SeedProduct(game);
            game.GrantFirstClientOpportunity();
            game.DecideCompanyOpportunity(true);
            foreach (var task in game.Tasks)
            {
                task.RequiredWork = 1;
                task.StageOpenDay = 0;
                task.ScheduledWorker = 0;
            }
            var work = game.Groups[0];
            work.SoftDeadline = 5;
            work.HardDeadline = 7;
            string impact = game.LeaveImpact(0, 1, 5, true, out string focus, out bool hard);
            Assert.That(impact, Does.Contain(work.Name));
            Assert.That(focus, Is.EqualTo(game.Tasks[game.Tasks.Count - 1].Id));
            Assert.That(hard, Is.True);
            Assert.That(game.Crew[0].PlannedLeaveStartDay, Is.Zero);
            work.SoftDeadline = 100;
            Assert.That(game.LeaveImpact(0, 1, 5, true, out _, out _), Is.Empty);
        }

        [TestCase("원칙적", "체력 관리", false)]
        [TestCase("대담함", "체력 관리", true)]
        [TestCase("신중함", "칼퇴주의", true)]
        public void RiskyAnnualLeaveRequiresTraitAndPreservesWarning(string personality, string perk, bool allowed)
        {
            var game = Startup(3);
            var snapshot = game.CreateSnapshot();
            snapshot.Day = 94;
            Assert.That(game.Restore(snapshot), Is.True);
            SeedProduct(game);
            game.GrantFirstClientOpportunity();
            game.DecideCompanyOpportunity(true);
            foreach (var task in game.Tasks) { task.ScheduledWorker = 1; task.StageOpenDay = 0; }
            game.Groups[0].SoftDeadline = 95;
            game.Groups[0].HardDeadline = 96;
            var employee = game.Crew[1];
            employee.Personality = personality;
            employee.Perks = new[] { perk };
            int remaining = game.AnnualLeaveRemaining(employee);
            Assert.That(game.TryScheduleAnnualLeave(1), Is.EqualTo(allowed));
            if (!allowed)
            {
                Assert.That(game.AnnualLeaveRemaining(employee), Is.EqualTo(remaining));
                Assert.That(employee.PlannedLeaveStartDay, Is.Zero);
                Assert.That(game.Company.LeaveWarning, Is.Null.Or.Empty);
                Assert.That(game.CanAdvanceDay, Is.True);
                game.Groups[0].SoftDeadline = 200;
                game.Groups[0].HardDeadline = 220;
                Assert.That(game.TryScheduleAnnualLeave(1), Is.True);
                return;
            }
            Assert.That(game.AnnualLeaveRemaining(employee), Is.LessThan(remaining));
            var restored = Reload(game);
            Assert.That(restored.Company.LeaveWarning, Does.Contain(game.Groups[0].Name));
            Assert.That(restored.Company.LeaveHardRisk, Is.True);
            Assert.That(restored.CanAdvanceDay, Is.False);
            restored.Company.LeaveWarning = null;
            Assert.That(restored.CanAdvanceDay, Is.True);
        }

        [Test]
        public void VisitWithoutFundsNotifiesOnceAndPreservesTheSchedule()
        {
            var game = Startup(3);
            SeedProduct(game);
            var snapshot = game.CreateSnapshot();
            snapshot.Resources = 1;
            Assert.That(game.Restore(snapshot), Is.True);
            game.Company.SalesMode = 1;
            game.Company.SalesChannel = 1;
            game.RunSalesPolicy();
            game.RunSalesPolicy();
            Assert.That(game.SystemLog.FindAll(log => log.Contains("기업 방문 보류")).Count, Is.EqualTo(1));
            Assert.That(game.SystemLog.Exists(log => log.Contains("기업 방문 보류") &&
                NotificationCenter.ShowActivityCard(log)), Is.True);
            Assert.That(game.Groups, Is.Empty);
            Assert.That(game.Resources, Is.EqualTo(1));
        }

        [Test]
        public void DatesOnlyProgressOnScheduleAndResumeAtTheSameSpeed()
        {
            var host = new GameObject("Schedule clock test");
            try
            {
                var ui = host.AddComponent<ProjectWUiController>();
                var tree = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(
                    "Assets/MilestonePrototype/RemoteAssets/UI/StudioUI/ProjectWRoot.uxml").CloneTree();
                var game = Startup(2);
                var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
                var type = typeof(ProjectWUiController);
                void Set(string key, object value) => type.GetField(key, flags).SetValue(ui, value);
                object Get(string key) => type.GetField(key, flags).GetValue(ui);
                void Call(string key, params object[] args) => type.GetMethod(key, flags).Invoke(ui, args);
                Set("game", game);
                Set("root", tree);
                Set("appRoot", tree.Q<VisualElement>("app-root"));
                Call("BindShell");
                tree.Q<VisualElement>("desktop-screen").style.display = DisplayStyle.Flex;
                Set("automationEnabled", true);
                Set("simulationSpeed", 2);
                Set("simulationPaused", false);
                Set("simulatedDayElapsed", .2f);
                foreach (var page in new[] { "overview", "crew", "codex", "history", "mail", "settings" })
                {
                    Call("Navigate", page);
                    Call("UpdateAutomaticSimulation", (float)Get("lastAutomationUpdateAt") + .1f);
                    Call("AdvanceDay");
                    Assert.That(game.Day, Is.EqualTo(1), page);
                    Assert.That(Get("simulatedDayElapsed"), Is.EqualTo(.2f), page);
                }
                Call("HandleNextDayButton");
                Assert.That(Get("activePage"), Is.EqualTo("schedule"));
                Assert.That(Get("simulationSpeed"), Is.EqualTo(2));
                Call("UpdateAutomaticSimulation", (float)Get("lastAutomationUpdateAt") + .1f);
                Assert.That((float)Get("simulatedDayElapsed"), Is.EqualTo(.3f).Within(.01f));
                Set("simulationPaused", true);
                Call("Navigate", "mail");
                Call("Navigate", "schedule");
                Call("UpdateAutomaticSimulation", (float)Get("lastAutomationUpdateAt") + .1f);
                Assert.That((float)Get("simulatedDayElapsed"), Is.EqualTo(.3f).Within(.01f));
            }
            finally { Object.DestroyImmediate(host); }
        }

        [Test]
        public void GanttShowsCashMarkerAndAllowsEffortOnALockedStage()
        {
            var host = new GameObject("Project detail test");
            try
            {
                var ui = host.AddComponent<ProjectWUiController>();
                var tree = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(
                    "Assets/MilestonePrototype/RemoteAssets/UI/StudioUI/ProjectWRoot.uxml").CloneTree();
                var game = Startup(1);
                game.Company.CalendarOffset = -4;
                Assert.That(game.StartResearch(0, ResearchPath.Foundation), Is.True);
                var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
                var type = typeof(ProjectWUiController);
                type.GetField("game", flags).SetValue(ui, game);
                type.GetField("root", flags).SetValue(ui, tree);
                type.GetField("appRoot", flags).SetValue(ui, tree.Q<VisualElement>("app-root"));
                type.GetMethod("BindShell", flags).Invoke(ui, null);
                tree.Q<VisualElement>("desktop-screen").style.display = DisplayStyle.Flex;
                type.GetMethod("Navigate", flags).Invoke(ui, new object[] { "schedule" });
                Assert.That(tree.Q<Label>("settlement-label").text, Does.Contain("01/24"));
                Assert.That(tree.Q<VisualElement>(className: "settlement-line").pickingMode, Is.EqualTo(PickingMode.Ignore));
                Assert.That(tree.Q<Label>(className: "settlement-value").text, Does.Contain(MilestoneSimulation.Woon(game.NextSettlement().SettlementDelta)));
                var last = game.Tasks[3];
                var estimate = game.BuildPrioritySchedule()[3];
                type.GetMethod("ShowGanttTaskDetailPopup", flags).Invoke(ui, new object[] {
                    last, estimate, ProjectWUiProjection.Project(last, estimate, game.Day, 0) });
                var buttons = tree.Q<VisualElement>("modal-host").Query<Button>().ToList();
                Assert.That(buttons.Exists(b => b.text == "이 단계에 적용"), Is.True);
                Assert.That(buttons.Exists(b => b.text == "+10%" && b.enabledSelf), Is.True);
            }
            finally { Object.DestroyImmediate(host); }
        }

        [Test]
        public void BreachDeskOffersRecoveryAndGuardsTermination()
        {
            var host = new GameObject("Contract crisis UI");
            try
            {
                var ui = host.AddComponent<ProjectWUiController>();
                var tree = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(
                    "Assets/MilestonePrototype/RemoteAssets/UI/StudioUI/ProjectWRoot.uxml").CloneTree();
                var game = Reload(DueContract(2));
                game.AcknowledgeNews();
                var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
                var type = typeof(ProjectWUiController);
                type.GetField("game", flags).SetValue(ui, game);
                type.GetField("root", flags).SetValue(ui, tree);
                type.GetField("appRoot", flags).SetValue(ui, tree.Q<VisualElement>("app-root"));
                type.GetMethod("BindShell", flags).Invoke(ui, null);
                tree.Q<VisualElement>("desktop-screen").style.display = DisplayStyle.Flex;
                type.GetMethod("OpenManagement", flags).Invoke(ui, new object[] { "dashboard" });
                var buttons = tree.Query<Button>().ToList();
                Assert.That(buttons.Exists(b => b.text == "배상 해지 검토"), Is.True);
                Assert.That(buttons.Exists(b => b.text != null && b.text.Contains("외부 지원")), Is.True);
                type.GetMethod("ConfirmTermination", flags).Invoke(ui, new object[] { game.Groups[0] });
                Assert.That(tree.Query<Button>().ToList().Exists(b => b.text == "해지 확정"), Is.True);
                Assert.That(game.Groups[0].InBreach, Is.True);
            }
            finally { Object.DestroyImmediate(host); }
        }

        [Test]
        public void DeadlinePopupAndTopBarLoadOnTheCompanyDesktop()
        {
            var host = new GameObject("Delivery UI test");
            try
            {
                var ui = host.AddComponent<ProjectWUiController>();
                var tree = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(
                    "Assets/MilestonePrototype/RemoteAssets/UI/StudioUI/ProjectWRoot.uxml").CloneTree();
                var game = Reload(DueContract());
                var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
                var type = typeof(ProjectWUiController);
                type.GetField("game", flags).SetValue(ui, game);
                type.GetField("root", flags).SetValue(ui, tree);
                type.GetField("appRoot", flags).SetValue(ui, tree.Q<VisualElement>("app-root"));
                type.GetMethod("BindShell", flags).Invoke(ui, null);
                tree.Q<VisualElement>("desktop-screen").style.display = DisplayStyle.Flex;
                type.GetMethod("Navigate", flags).Invoke(ui, new object[] { "schedule" });
                var modal = tree.Q<VisualElement>("modal-host");
                Assert.That(tree.Q<Label>("project-red").text, Is.EqualTo("1"));
                var buttons = modal.Query<Button>().ToList();
                Assert.That(buttons.Exists(b => b.text == "납기 연장 협상"), Is.True);
                Assert.That(buttons.Exists(b => b.text.Contains("등급으로 납품")), Is.True);
            }
            finally { Object.DestroyImmediate(host); }
        }

        [Test]
        public void PolicyAndLeaveModalsRestoreOnTheCompanyDesktop()
        {
            var host = new GameObject("Policy UI test");
            try
            {
                var ui = host.AddComponent<ProjectWUiController>();
                var tree = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(
                    "Assets/MilestonePrototype/RemoteAssets/UI/StudioUI/ProjectWRoot.uxml").CloneTree();
                var game = Startup(2);
                game.Company.ChoosingPolicy = true;
                var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
                var type = typeof(ProjectWUiController);
                type.GetField("game", flags).SetValue(ui, game);
                type.GetField("root", flags).SetValue(ui, tree);
                type.GetField("appRoot", flags).SetValue(ui, tree.Q<VisualElement>("app-root"));
                type.GetMethod("BindShell", flags).Invoke(ui, null);
                tree.Q<VisualElement>("desktop-screen").style.display = DisplayStyle.Flex;
                type.GetMethod("Navigate", flags).Invoke(ui, new object[] { "codex" });
                var modal = tree.Q<VisualElement>("modal-host");
                var buttons = modal.Query<Button>().ToList();
                Assert.That(buttons.Exists(b => b.text == "창업하기"), Is.True);
                Assert.That(buttons.Exists(b => b.text == "14일마다"), Is.True);
                modal.Clear();
                game.Company.ChoosingPolicy = false;
                game.Company.ChoosingResearch = true;
                type.GetMethod("ShowBlockingModalIfNeeded", flags).Invoke(ui, null);
                var research = modal.Query<Button>().ToList();
                Assert.That(research.FindAll(b => b.text.Contains("연구 시작")).Count, Is.EqualTo(1));
                Assert.That(research.Exists(b => b.text == "속도 100%"), Is.True);
                Assert.That(research.Exists(b => b.text == "완성도 260%"), Is.True);
                Assert.That(research.Exists(b => b.text.Contains("주력") && b.ClassListContains("button-primary")), Is.True);
                foreach (var industry in game.CompanyRules.Industries)
                    Assert.That(research.Exists(b => b.text.StartsWith(industry.Name)), Is.True);
                modal.Clear();
                game.Company.ChoosingResearch = false;
                game.Company.History.Add(new CompanyHistoryEntry { Headline = "흑자 전환", NewsDetail = "월간 결산" });
                game.Company.FirstUnreadNews = game.Company.History.Count;
                type.GetMethod("ShowBlockingModalIfNeeded", flags).Invoke(ui, null);
                Assert.That(modal.Query<Label>().ToList().Exists(label => label.text == "흑자 전환"), Is.True);
                modal.Clear();
                game.AcknowledgeNews();
                game.Company.LeaveWarning = "납기 지연";
                type.GetMethod("ShowBlockingModalIfNeeded", flags).Invoke(ui, null);
                Assert.That(modal.Query<Button>().ToList().Exists(b => b.text == "일정 확인"), Is.True);
            }
            finally { Object.DestroyImmediate(host); }
        }

        [Test]
        public void CompanyShellRoutesMarketAndOffersThreeTeams()
        {
            var host = new GameObject("Founding UI test");
            try
            {
                var ui = host.AddComponent<ProjectWUiController>();
                var tree = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(
                    "Assets/MilestonePrototype/RemoteAssets/UI/StudioUI/ProjectWRoot.uxml").CloneTree();
                var game = Startup(2);
                var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
                var type = typeof(ProjectWUiController);
                type.GetField("game", flags).SetValue(ui, game);
                type.GetField("root", flags).SetValue(ui, tree);
                type.GetField("appRoot", flags).SetValue(ui, tree.Q<VisualElement>("app-root"));
                type.GetMethod("BindShell", flags).Invoke(ui, null);
                tree.Q<VisualElement>("desktop-screen").style.display = DisplayStyle.Flex;
                type.GetMethod("Navigate", flags).Invoke(ui, new object[] { "codex" });
                Assert.That(tree.Q<Label>("page-title").text, Is.EqualTo("시장과 사업 기회"));
                Assert.That(tree.Query<Button>().ToList().Exists(b => b.text.Contains("연구 시작")), Is.True);
                game.Company.ChoosingTeam = true;
                type.GetMethod("ShowBlockingModalIfNeeded", flags).Invoke(ui, null);
                Assert.That(tree.Q<VisualElement>("modal-host").Query<Button>().ToList()
                    .FindAll(b => b.text.Contains("인 팀으로 창업")).Count, Is.EqualTo(3));
            }
            finally { Object.DestroyImmediate(host); }
        }

        private sealed class BulletinWindow : EditorWindow { }

        [Test]
        public void AndroidSplitScreenAllowsSmallWindowsBeforePanelScaling()
        {
            // Android can crop the activity before the panel sees a resize.
            Assert.That(PlayerSettings.Android.resizeableActivity, Is.True);
            Assert.That(PlayerSettings.Android.minimumWindowWidth, Is.InRange(1, 320));
            Assert.That(PlayerSettings.Android.minimumWindowHeight, Is.InRange(1, 240));
        }

        [UnityEngine.TestTools.UnityTest]
        public System.Collections.IEnumerator WorkspaceReflowsWithoutLosingControlsOrOpenDialog()
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) yield break;
            var window = ScriptableObject.CreateInstance<BulletinWindow>();
            var host = new GameObject("Responsive studio");
            try
            {
                var tree = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(
                    "Assets/MilestonePrototype/RemoteAssets/UI/StudioUI/ProjectWRoot.uxml").CloneTree();
                var app = tree.Q<VisualElement>("app-root");
                var ui = host.AddComponent<ProjectWUiController>();
                var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
                var type = typeof(ProjectWUiController);
                void Set(string key, object value) => type.GetField(key, flags).SetValue(ui, value);
                void Call(string key, params object[] args) => type.GetMethod(key, flags).Invoke(ui, args);
                var game = Startup(3);
                game.StartResearch(0, ResearchPath.Foundation);
                Set("game", game);
                Set("root", tree);
                Set("appRoot", app);
                Set("reduceMotion", true);
                app.AddToClassList("reduce-motion");
                Call("BindShell");
                tree.Q<VisualElement>("title-screen").style.display = DisplayStyle.None;
                tree.Q<VisualElement>("desktop-screen").style.display = DisplayStyle.Flex;
                tree.style.position = Position.Absolute;
                window.ShowUtility();
                window.rootVisualElement.Add(tree);
                var errors = new System.Collections.Generic.List<string>();
                foreach (var size in new[] { new Vector2(1920,1080), new Vector2(1280,720),
                    new Vector2(1024,768), new Vector2(960,480), new Vector2(844,390), new Vector2(667,375),
                    new Vector2(568,320), new Vector2(590,570), new Vector2(390,844) })
                {
                    tree.style.width = size.x;
                    tree.style.height = size.y;
                    Set("largeTouch", size.x < 960);
                    Call("ShowTitle");
                    yield return null;
                    yield return null;
                    foreach (var button in tree.Q("title-screen").Query<Button>().ToList())
                    {
                        var rect = button.worldBound;
                        if (rect.xMin < app.worldBound.xMin - 1 || rect.xMax > app.worldBound.xMax + 1 ||
                            rect.yMin < app.worldBound.yMin - 1 || rect.yMax > app.worldBound.yMax + 1)
                            errors.Add($"{size} title {button.text} {rect}");
                    }
                    tree.Q("title-screen").style.display = DisplayStyle.None;
                    tree.Q("desktop-screen").style.display = DisplayStyle.Flex;
                    foreach (var page in new[] { "overview", "crew", "schedule", "settings", "mail", "codex", "history" })
                    {
                        Call("Navigate", page);
                        yield return null;
                        yield return null;
                        Assert.That(app.resolvedStyle.width, Is.EqualTo(size.x).Within(1));
                        Assert.That(app.resolvedStyle.height, Is.EqualTo(size.y).Within(1));
                        float bodyHeight = tree.Q("page-scroll").resolvedStyle.height;
                        if (bodyHeight < 80) errors.Add($"{size} {page} body height {bodyHeight}");
                        if (page == "schedule") Call("ToggleCompanySpeedMenu");
                        yield return null;
                        foreach (var button in app.Query<Button>().ToList())
                        {
                            var rect = button.worldBound;
                            if (rect.width <= 0 || rect.height <= 0) continue;
                            var scroll = button.GetFirstAncestorOfType<ScrollView>();
                            if (scroll != null && scroll.mode == ScrollViewMode.Horizontal) continue;
                            var limit = scroll == null ? app.worldBound : scroll.contentViewport.worldBound;
                            if (rect.xMin < limit.xMin - 1 || rect.xMax > limit.xMax + 1 ||
                                (scroll == null && (rect.yMin < limit.yMin - 1 || rect.yMax > limit.yMax + 1)))
                                errors.Add($"{size} {page} {button.text} {rect} outside {limit}");
                        }
                    }
                }
                tree.style.width = 1280;
                tree.style.height = 720;
                yield return null;
                Call("ShowTitleOptions");
                yield return null;
                var popup = app.Q(className: "popup-window");
                tree.style.width = 390;
                tree.style.height = 360;
                yield return null;
                yield return null;
                Assert.That(app.Q(className: "popup-window"), Is.SameAs(popup));
                Assert.That(popup.worldBound.xMax, Is.LessThanOrEqualTo(app.worldBound.xMax));
                Assert.That(popup.worldBound.yMax, Is.LessThanOrEqualTo(app.worldBound.yMax));
                Assert.That(popup.Q(className: "popup-body").resolvedStyle.height, Is.Positive);
                Assert.That(errors, Is.Empty, string.Join("\n", errors));
            }
            finally { window.Close(); Object.DestroyImmediate(host); }
        }

        [UnityEngine.TestTools.UnityTest]
        public System.Collections.IEnumerator CrewNamesStayOnOneScrollableRow()
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) yield break;
            var window = ScriptableObject.CreateInstance<BulletinWindow>();
            var host = new GameObject("Crew name tabs");
            try
            {
                var tree = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(
                    "Assets/MilestonePrototype/RemoteAssets/UI/StudioUI/ProjectWRoot.uxml").CloneTree();
                var ui = host.AddComponent<ProjectWUiController>();
                var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
                var type = typeof(ProjectWUiController);
                type.GetField("game", flags).SetValue(ui, Startup(3));
                type.GetField("root", flags).SetValue(ui, tree);
                type.GetField("appRoot", flags).SetValue(ui, tree.Q<VisualElement>("app-root"));
                type.GetMethod("BindShell", flags).Invoke(ui, null);
                tree.Q<VisualElement>("desktop-screen").style.display = DisplayStyle.Flex;
                type.GetMethod("Navigate", flags).Invoke(ui, new object[] { "crew" });
                var tabs = tree.Q<ScrollView>(className: "crew-name-tabs");
                var row = tabs.Q<VisualElement>(className: "crew-name-row");
                Assert.That(row.childCount, Is.EqualTo(3));
                tabs.style.width = 180;
                window.ShowUtility();
                window.rootVisualElement.Add(tree);
                yield return null;
                yield return null;
                Assert.That(row[2].worldBound.y, Is.EqualTo(row[0].worldBound.y).Within(1));
                Assert.That(row[2].worldBound.x, Is.GreaterThan(row[1].worldBound.x));
                Assert.That(tabs.horizontalScroller.highValue, Is.Positive);
                Assert.That(tabs.verticalScroller.highValue, Is.LessThanOrEqualTo(0));
            }
            finally { window.Close(); Object.DestroyImmediate(host); }
        }

        [UnityEngine.TestTools.UnityTest]
        public System.Collections.IEnumerator TemporaryArtIsClippedAndAngled()
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) yield break;
            var window = ScriptableObject.CreateInstance<BulletinWindow>();
            try
            {
                var tree = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(
                    "Assets/MilestonePrototype/RemoteAssets/UI/StudioUI/ProjectWRoot.uxml").CloneTree();
                window.ShowUtility();
                window.rootVisualElement.Add(tree);
                var art = new VisualElement();
                art.AddToClassList("crisis-art");
                art.AddToClassList("rival-price");
                tree.Q<VisualElement>("app-root").Add(art);
                typeof(ProjectWUiController).GetMethod("AddTemporaryArtMark",
                    System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)
                    .Invoke(null, new object[] { art });
                yield return null;
                yield return null;
                Assert.That(art.resolvedStyle.backgroundImage.texture, Is.Not.Null);
                Assert.That(art.resolvedStyle.height, Is.EqualTo(188f).Within(1f));
                Assert.That(System.IO.File.ReadAllText("Assets/MilestonePrototype/RemoteAssets/UI/StudioUI/components.uss"),
                    Does.Contain(".temporary-art { overflow: hidden; }"));
                var bands = art.Q<VisualElement>(className: "temporary-bands");
                Assert.That(bands.resolvedStyle.rotate.angle.value, Is.EqualTo(-24f).Within(.1f));
                Assert.That(bands.Q<Label>().resolvedStyle.color.a, Is.InRange(.3f, .4f));
            }
            finally { window.Close(); }
        }

        [TestCase(true)]
        [TestCase(false)]
        public void RestoredRivalBulletinStopsTimeAndKeepsThreeActions(bool launch)
        {
            var host = new GameObject("Founding UI test");
            try
            {
                var ui = host.AddComponent<ProjectWUiController>();
                var tree = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(
                    "Assets/MilestonePrototype/RemoteAssets/UI/StudioUI/ProjectWRoot.uxml").CloneTree();
                var game = Startup(2);
                game.Company.Pending = new CompanyOpportunity { Id = "rival-test", Industry = 0,
                    Kind = CompanyOpportunityKind.Rival, ClientsAtRisk = 3,
                    Cost = game.Resources + 1, TargetServiceId = launch ? "service" : null };
                game = Reload(game);
                int day = game.Day;
                game.AdvanceDay();
                Assert.That(game.Day, Is.EqualTo(day));
                var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
                var type = typeof(ProjectWUiController);
                type.GetField("game", flags).SetValue(ui, game);
                type.GetField("root", flags).SetValue(ui, tree);
                type.GetField("appRoot", flags).SetValue(ui, tree.Q<VisualElement>("app-root"));
                type.GetMethod("BindShell", flags).Invoke(ui, null);
                tree.Q<VisualElement>("desktop-screen").style.display = DisplayStyle.Flex;
                type.GetMethod("ShowBlockingModalIfNeeded", flags).Invoke(ui, null);
                var dialog = tree.Q<VisualElement>(className: "crisis-bulletin");
                Assert.That(dialog, Is.Not.Null);
                string art = launch ? "rival-launch" : "rival-price";
                var picture = dialog.Q<VisualElement>(className: art);
                Assert.That(picture, Is.Not.Null);
                var stripes = picture.Query<Label>(className: "temporary-stripe").ToList();
                Assert.That(stripes.Count, Is.GreaterThan(1));
                Assert.That(stripes[0].text, Does.Contain("TEMPORARY"));
                Assert.That(stripes[0].pickingMode, Is.EqualTo(PickingMode.Ignore));
                Assert.That(AssetDatabase.LoadAssetAtPath<Texture2D>(
                    "Assets/MilestonePrototype/RemoteAssets/UI/StudioUI/" + art + ".png"), Is.Not.Null);
                Assert.That(dialog.Q<Label>(className: "crisis-headline").text, Does.Contain(launch ? "무료" : "단가"));
                Assert.That(dialog.Q<Label>(className: "crisis-risk").text, Does.Contain(launch ? "3명" : "3곳"));
                var buttons = dialog.Q<VisualElement>(className: "popup-footer").Query<Button>().ToList();
                Assert.That(buttons.Count, Is.EqualTo(3));
                Assert.That(buttons[0].enabledSelf, Is.False);
                Assert.That(buttons[1].text, Does.Contain(game.Date(11)));
                Assert.That(game.ResolveRival(1), Is.True);
                Assert.That(game.CanAdvanceDay, Is.True);
                Assert.That(game.Groups[0].HardDeadline, Is.EqualTo(11));
            }
            finally { Object.DestroyImmediate(host); }
        }

        [Test]
        public void PurposeChangesTermsWithoutChangingTheMarketOrSkippingResearch()
        {
            var data = TaskSystemDataLoader.LoadProduction();
            var students = new MilestoneSimulation(data, 731, 2, 1);
            var product = new MilestoneSimulation(data, 731, 2, 2);
            var veterans = new MilestoneSimulation(data, 731, 2, 3);
            int field = students.FirstResearchField;
            Assert.That(students.Company.Market, Is.EqualTo(veterans.Company.Market));
            Assert.That(students.Company.Clients[field], Is.EqualTo(2));
            Assert.That(veterans.Company.Technology[field], Is.EqualTo(2));
            Assert.That(veterans.Resources, Is.GreaterThan(students.Resources));
            Assert.That(veterans.EmployeeAge(veterans.Crew[0]), Is.GreaterThan(students.EmployeeAge(students.Crew[0])));
            students.PrepareFoundingPolicy();
            Assert.That(students.Company.SalesMode, Is.EqualTo(1));
            product = Reload(product);
            Assert.That(product.Company.Direction, Is.EqualTo(2));
            Assert.That(product.ServiceReady(field), Is.False);
            product.Company.Research[field].Revision = 1;
            Assert.That(product.ServiceReady(field), Is.True);
        }

        [Test]
        public void PlatformSoloBidSurvivesReloadAndThirdDeliveryChangesDirection()
        {
            var game = new MilestoneSimulation(TaskSystemDataLoader.LoadProduction(), 731, 1, 2);
            game.Company.CalendarOffset = -4;
            game.Company.NextOpportunityDay = 100;
            game.Company.RecentDirection = 1;
            game.Company.DirectionStreak = 2;
            SeedProduct(game);
            game.Crew[0].DailyOutput = 20;
            Assert.That(game.StartProspecting(0, 0), Is.True);
            game.Company.RandomState = 4;
            for (int i = 0; i < 8 && game.Company.Pending == null; i++) game.AdvanceDay();
            game = Reload(game);
            Assert.That(game.Company.Pending.SoloJob, Is.True);
            int price = game.QuotePrice(0);
            Assert.That(price, Is.InRange(30, 60));
            game.Company.RandomState = 0;
            Assert.That(game.SubmitQuote(0), Is.True);
            Assert.That(game.Tasks.Count, Is.EqualTo(2));
            Assert.That(game.Tasks[1].RequiredWork, Is.EqualTo(5));
            for (int i = 0; i < 14 && !game.Groups[1].RewardClaimed; i++) game.AdvanceDay();
            game = Reload(game);
            Assert.That(game.Company.Direction, Is.EqualTo(1));
            Assert.That(game.Company.FoundingPurpose, Is.EqualTo(2));
            Assert.That(game.Company.PendingContracts, Is.EqualTo(price));
        }

        [Test]
        public void TeamOfferIsOptionalAndCannotBeAcceptedAfterRefusalOrExpiry()
        {
            var game = Startup(3);
            Assert.That(game.EndCompany(MilestoneSimulation.TeamEnding), Is.False);
            var save = game.CreateSnapshot();
            save.Day = 1830;
            save.Resources = 5000;
            save.Company.NextOpportunityDay = 9999;
            Assert.That(game.Restore(save), Is.True);
            game.AdvanceDay();
            Assert.That(Headlines(game), Does.Contain("팀 입사"));
            game.AcknowledgeNews();
            var joined = Reload(game);
            Assert.That(joined.EndCompany(MilestoneSimulation.TeamEnding), Is.True);
            Assert.That(joined.Company.ExitProceeds, Is.Zero);
            var refused = Reload(game);
            Assert.That(refused.DeclineTeamOffer(), Is.True);
            refused = Reload(refused);
            refused.AdvanceDay();
            Assert.That(refused.IsLost, Is.False);
            Assert.That(refused.EndCompany(MilestoneSimulation.TeamEnding), Is.False);
            save = game.CreateSnapshot();
            save.Day = 2200;
            Assert.That(game.Restore(save), Is.True);
            Assert.That(game.EndCompany(MilestoneSimulation.TeamEnding), Is.False);
        }

        [Test]
        public void FoundersShareOneWorldAndKeepTheirTerms()
        {
            var draft = new MilestoneSimulation();
            draft.Company.ChoosingTeam = true;
            Assert.That(Reload(draft).CanAdvanceDay, Is.False);
            Assert.That(draft.StartProspecting(0, 0), Is.False);
            var solo = Startup(1);
            for (int size = 1; size <= 3; size++)
            {
                var game = Startup(size);
                Assert.That(game.Company.Market, Is.EqualTo(solo.Company.Market));
                Assert.That(game.Crew.Count, Is.EqualTo(size));
                Assert.That(game.Resources, Is.InRange(50, 1000));
                Assert.That(game.Company.FounderShare, Is.EqualTo(size == 1 ? 100 : size == 2 ? 60 : 40));
                Assert.That(game.Company.FoundingStory, Is.EqualTo(Startup(size).Company.FoundingStory));
                Assert.That(game.Company.NextOpportunityDay, Is.EqualTo(15));
                var restored = Reload(game);
                Assert.That(restored.TotalPayroll(), Is.EqualTo(25 * size));
                Assert.That(restored.Crew[0].Representative, Is.True);
                Assert.That(restored.Company.Clients, Is.EqualTo(game.Company.Clients));
                restored.AdvanceDay();
                Assert.That(restored.Company.Pending, Is.Null);
            }
        }

        [Test]
        public void OpeningRosterIsVariedAcrossActualRunSeeds()
        {
            var stories = new System.Collections.Generic.HashSet<string>();
            for (int run = 1; run <= 20; run++)
                for (int size = 1; size <= 3; size++)
                    stories.Add(Startup(size, run * 731).Company.FoundingStory.Split('·')[0]);
            Assert.That(stories.Count, Is.EqualTo(9));
        }

        [Test]
        public void SalesUsesWorkAndRestoresOneBindingQuote()
        {
            var game = Startup(3);
            SeedProduct(game);
            int funds = game.Resources;
            game.Company.Clients[0] = 0;
            Assert.That(game.StartProspecting(0, 2), Is.False);
            Assert.That(game.StartProspecting(0, 1), Is.True);
            Assert.That(game.StartProspecting(1, 0), Is.False);
            Assert.That(game.Resources, Is.EqualTo(funds - 2));
            Assert.That(game.Assign(game.Tasks[0].Id, 0), Is.True);
            for (int i = 0; i < 12 && game.CanAdvanceDay; i++) game.AdvanceDay();
            Assert.That(game.Company.Pending, Is.Not.Null);
            Assert.That(game.Company.Pending.Source, Is.EqualTo(CompanyOpportunitySource.Outbound));
            var restored = Reload(game);
            Assert.That(restored.CanAdvanceDay, Is.False);
            Assert.That(restored.QuoteChance(-1), Is.GreaterThan(restored.QuoteChance(1)));
            Assert.That(restored.QuotePrice(-1), Is.LessThan(restored.QuotePrice(1)));
            Assert.That(restored.SubmitQuote(-1), Is.True);
            Assert.That(restored.SubmitQuote(0), Is.False);
            game.SubmitQuote(-1);
            Assert.That(restored.Company.SalesReport, Is.EqualTo(game.Company.SalesReport));
            Assert.That(restored.Groups.Count, Is.EqualTo(game.Groups.Count));
        }

        [Test]
        public void ServiceCompetitionCanBeBeatenByDeliveringTheDefense()
        {
            var game = Startup(3, 67);
            game.Company.CalendarOffset = -4;
            SeedProduct(game);
            game.Company.NextRivalDay = 7;
            game.Company.Services.Add(new CompanyService { Id = "active", Industry = 0,
                Customers = 50, Quality = 90, LaunchDay = -30, Stage = CompanyServiceStage.Growth });
            for (int day = 1; day < 7; day++)
            {
                game.AdvanceDay();
                game.AcknowledgeNews();
            }
            Assert.That(game.Day, Is.EqualTo(7));
            Assert.That(game.Company.Pending, Is.Not.Null);
            Assert.That(game.Company.Pending.TargetServiceId, Is.EqualTo("active"));
            int customers = game.Company.Services[0].Customers;
            Assert.That(game.ResolveRival(1), Is.True);
            game = Reload(game);
            Assert.That(game.Groups[0].DefenseServiceId, Is.EqualTo("active"));
            game.Tasks[0].RequiredWork = 1;
            for (int i = 0; i < 6 && !game.Groups[0].RewardClaimed; i++) game.AdvanceDay();
            Assert.That(game.Groups[0].RewardClaimed, Is.True);
            Assert.That(game.Company.SalesReport, Does.Contain("방어"));
            Assert.That(game.Company.Services[0].Customers, Is.EqualTo(customers));
        }

        [Test]
        public void DirectContractAccruesOnDeliveryAndOpensReferrals()
        {
            var game = Startup(3);
            game.Company.CalendarOffset = -4;
            SeedProduct(game);
            game.Company.Clients[0] = 0;
            int funds = game.Resources;
            Assert.That(game.StartProspecting(0, 0), Is.True);
            for (int i = 0; i < 10 && game.CanAdvanceDay; i++) game.AdvanceDay();
            Assert.That(game.Company.Pending, Is.Not.Null);
            int payment = game.QuotePrice(-1);
            game.Company.RandomState = 1; // The next roll is 48.
            Assert.That(game.SubmitQuote(-1), Is.True);
            Assert.That(game.Groups.Count, Is.EqualTo(2));
            Assert.That(game.Resources, Is.EqualTo(funds));
            Assert.That(game.Groups[1].RewardCredits, Is.EqualTo(payment));
            game.Company.NextOpportunityDay = 100;
            foreach (var task in game.Tasks) if (task.GroupId == game.Groups[1].Id) { task.RequiredWork = 1; task.StageOpenDay = 0; }
            for (int i = 0; i < 16 && !game.Groups[1].RewardClaimed; i++) game.AdvanceDay();
            Assert.That(game.Company.Clients[0], Is.EqualTo(1));
            Assert.That(game.Company.Research[0].Revision, Is.EqualTo(1));
            Assert.That(game.Company.Research[0].Contracts, Is.EqualTo(1));
            Assert.That(game.Resources, Is.EqualTo(funds));
            Assert.That(Reload(game).NextSettlement().Receivables, Is.EqualTo(payment));
            Assert.That(game.StartProspecting(0, 2), Is.True);
        }

        [TestCase(0, 4)]
        [TestCase(1, 2)]
        [TestCase(2, 2)]
        public void RivalDefenseCostsMoneyOrActualWork(int response, int remaining)
        {
            var game = Startup(2, 17);
            game.Company.CalendarOffset = -4; // Start January 1, before the first settlement window.
            SeedProduct(game);
            game.Company.NextRivalDay = 7;
            game.Company.Clients[0] = 4;
            for (int i = 0; i < 6; i++) game.AdvanceDay();
            game = Reload(game);
            Assert.That(game.Company.Pending.Kind, Is.EqualTo(CompanyOpportunityKind.Rival));
            Assert.That(game.DecideCompanyOpportunity(true), Is.False);
            int funds = game.Resources;
            Assert.That(game.ResolveRival(response), Is.True);
            Assert.That(game.ResolveRival(response), Is.False);
            if (response == 0) Assert.That(game.Resources, Is.EqualTo(funds - game.CompanyRules.MarketingCost));
            if (response == 1)
            {
                Assert.That(game.Company.Clients[0], Is.EqualTo(4));
                game = Reload(game);
                game.Company.NextOpportunityDay = 100;
                game.Tasks[0].RequiredWork = 100;
                for (int i = 0; i < 11; i++) { game.ResolveAutomaticDecisions(); game.AdvanceDay(); }
                Assert.That(game.Groups[0].State, Is.EqualTo(WorkState.Failed));
            }
            Assert.That(game.Company.Clients[0], Is.EqualTo(remaining));
        }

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
            data.CriticalEvents = new CriticalEventDefinition[0]; // isolate fixed payroll and rent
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
            SeedProduct(game);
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
            SeedProduct(game);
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
            Assert.That(game.AnnualLeaveEntitlement(game.Crew[1]), Is.EqualTo(entitlement));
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
            snapshot.Company.CalendarOffset = 0; // Wednesday before a Friday start
            snapshot.Company.LastStoryDay = 94;
            snapshot.Company.NextOpportunityDay = 1000;
            Assert.That(game.Restore(snapshot), Is.True);
            Assert.That(game.AnnualLeaveRemaining(game.Crew[1]), Is.EqualTo(3));
            Assert.That(game.TryScheduleAnnualLeave(1), Is.True);
            Assert.That(game.TryScheduleAnnualLeave(1), Is.False);
            Assert.That(game.HasPendingPersonnelDecision, Is.False);
            Assert.That(game.AnnualLeaveRemaining(game.Crew[1]), Is.Zero);
            Assert.That(game.SystemLog.Exists(log => NotificationCenter.IsAnnualLeaveNotice(log)), Is.True);

            string json = JsonUtility.ToJson(game.CreateSnapshot());
            var restored = new MilestoneSimulation(data, 513);
            Assert.That(restored.Restore(JsonUtility.FromJson<CampaignSnapshot>(json)), Is.True);
            Assert.That(restored.AnnualLeaveRemaining(restored.Crew[1]), Is.Zero);
            Assert.That(restored.Crew[1].PlannedLeaveDays, Is.EqualTo(3));
            Assert.That(restored.Crew[1].PlannedLeaveStartDay, Is.EqualTo(96));
            for (int day = 94; day <= 98; day++)
            {
                Assert.That(restored.CanAdvanceDay, Is.True);
                restored.AdvanceDay();
            }
            Assert.That(restored.Crew[1].PersonalLeaveDays, Is.EqualTo(2));
            restored.AdvanceDay();
            restored.AdvanceDay();
            Assert.That(restored.Crew[1].PersonalLeaveDays, Is.Zero);
            Assert.That(restored.AnnualLeaveRemaining(restored.Crew[1]), Is.Zero);
            CampaignSnapshot anniversary = restored.CreateSnapshot();
            anniversary.Day = 366;
            Assert.That(restored.Restore(anniversary), Is.True);
            Assert.That(restored.AnnualLeaveRemaining(restored.Crew[1]), Is.EqualTo(15));
        }

        [TestCase(PersonnelRequestKind.Illness)]
        [TestCase(PersonnelRequestKind.FamilyEvent)]
        public void SpecialLeaveRequiresApprovalAndDoesNotConsumeAnnualLeave(PersonnelRequestKind kind)
        {
            var game = new MilestoneSimulation(513);
            game.Mail.Add(new MailEvent { Id = "special-leave", ArrivalDay = game.Day,
                IsPersonnelRequest = true, PersonnelKind = kind, PersonnelCrewIndex = 1 });
            Assert.That(game.CanAdvanceDay, Is.False);
            Assert.That(game.OpenPersonnelInterview("special-leave"), Is.True);
            Assert.That(game.ResolvePersonnelRequest("special-leave", true), Is.True);
            Assert.That(game.Crew[1].PersonalLeaveDays, Is.GreaterThan(0));
            Assert.That(game.Crew[1].ActiveAbsenceKind, Is.EqualTo(kind));
            Assert.That(game.Crew[1].AnnualLeaveUsed, Is.Zero);
            Assert.That(game.CanAdvanceDay, Is.True);
        }

        [TestCase(0, false)]
        [TestCase(54, false)]
        [TestCase(55, true)]
        public void OnlyAccumulatedHealthLossCanTriggerCompanySickLeave(int loss, bool ill)
        {
            TaskSystemData data = TaskSystemDataLoader.LoadProduction();
            data.Balance.PersonnelFirstDay = 2;
            data.Balance.PersonnelDailyTriggerChancePercent = 100;
            data.Balance.HighFatigueAccidentChance = 100;
            data.Balance.MediumFatigueAccidentChance = 100;
            var game = new MilestoneSimulation(data, 513);
            SeedProduct(game);
            game.GrantFirstClientOpportunity();
            Assert.That(game.DecideCompanyOpportunity(true), Is.True);
            game.Company.NextOpportunityDay = 1000;
            Assert.That(game.Crew[1].Health, Is.EqualTo(100));
            game.Crew[1].HealthLoss = loss;
            game.Crew[1].Mental = 10;
            game.Crew[1].Fatigue = 80;
            game.AdjustCrewFatigueLimit(1, 100);
            Assert.That(game.Assign(game.Tasks[0].Id, 1), Is.True);
            game.AdvanceDay();
            Assert.That(game.Crew[1].InjuryDays, Is.Zero);
            Assert.That(game.Crew[1].Health, Is.EqualTo(95 - loss));
            Assert.That(Reload(game).Crew[1].Health, Is.EqualTo(95 - loss));
            if (!ill)
            {
                Assert.That(game.PendingPersonnelRequest?.PersonnelKind, Is.Not.EqualTo(PersonnelRequestKind.Illness));
                return;
            }
            Assert.That(game.PendingPersonnelRequest, Is.Not.Null);
            Assert.That(game.PendingPersonnelRequest.PersonnelKind, Is.EqualTo(PersonnelRequestKind.Illness));
            Assert.That(game.PendingPersonnelRequest.PersonnelInterviewOpened, Is.True);
            Assert.That(game.CanAdvanceDay, Is.False);
        }

        [Test]
        public void RepeatedOverworkAccumulatesOncePerDayAndRestReversesIt()
        {
            var game = Startup(3);
            SeedProduct(game);
            game.GrantFirstClientOpportunity();
            Assert.That(game.DecideCompanyOpportunity(true), Is.True);
            game.Company.NextOpportunityDay = 1000;
            game.Tasks[0].RequiredWork = 100;
            game.Company.CalendarOffset = 0; // Monday
            var employee = game.Crew[0];
            employee.Fatigue = 55;
            game.AdjustCrewFatigueLimit(0, 100);
            Assert.That(game.Assign(game.Tasks[0].Id, 0), Is.True);
            for (int day = 1; day <= 2; day++)
            {
                game.AdvanceDay();
                Assert.That(employee.Health, Is.EqualTo(100 - 3 * day));
                Assert.That(game.HasPendingPersonnelDecision, Is.False);
            }
            employee.RestScheduled = true;
            game.AdvanceDay();
            Assert.That(employee.Health, Is.EqualTo(98));
        }

        [Test]
        public void RecoveryUsesSickLeaveEvenOnLastDayAndCapsAtFullHealth()
        {
            var game = Startup(2);
            var employee = game.Crew[1];
            employee.HealthLoss = 14;
            employee.PersonalLeaveDays = 1;
            employee.ActiveAbsenceKind = PersonnelRequestKind.Illness;
            game.AdvanceDay();
            Assert.That(employee.Health, Is.EqualTo(98));
            game.AdvanceDay();
            Assert.That(employee.Health, Is.EqualTo(100));
        }

        [Test]
        public void EmployeeReferencesAndRandomStreamsSurviveSaveRestore()
        {
            var game = new MilestoneSimulation(513);
            SeedProduct(game);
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
            SeedProduct(game);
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
                if (first.HasPendingCriticalChoice) first.ChooseCriticalEvent(first.ActiveCriticalNode().Choices[0].Id);
                if (second.HasPendingCriticalChoice) second.ChooseCriticalEvent(second.ActiveCriticalNode().Choices[0].Id);
                first.AdvanceDay();
                second.AdvanceDay();
            }
            Assert.That(first.Company.MarketSize, Is.EqualTo(second.Company.MarketSize));
            Assert.That(first.Company.Economy, Is.EqualTo(second.Company.Economy));
            Assert.That(first.Company.Competition, Is.EqualTo(second.Company.Competition));
            Assert.That(first.Company.MarketSize[0], Is.GreaterThan(100));
            for (int field = 0; field < first.Company.Market.Length; field++)
                Assert.That(first.Company.Market[field], Is.EqualTo(System.Math.Max(1,
                    first.Company.MarketSize[field] * first.Company.Economy[field] / first.Company.Competition[field])));
            Assert.That(first.Company.Market, Is.Not.EqualTo(first.Company.MarketSize));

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
            Assert.That(MilestoneSimulation.ProjectDurationDays(1, 6, 0), Is.InRange(36, 45));
            Assert.That(MilestoneSimulation.ProjectDurationDays(2, 6, 0), Is.InRange(60, 90));
            Assert.That(MilestoneSimulation.ProjectDurationDays(3, 6, 0), Is.InRange(120, 180));
            Assert.That(MilestoneSimulation.ProjectScaleFromRoll(99, 1), Is.EqualTo(1));
        }

        [Test]
        public void PortfolioConvergesFutureOpportunityWeightOnCompletedField()
        {
            var game = new MilestoneSimulation(73);
            SeedProduct(game);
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
            SeedProduct(game);
            SeedProduct(game, 1);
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
        public void CompanyCatalogHasPhasedStoriesAndEveryPerkHasAnOwner()
        {
            var data = TaskSystemDataLoader.LoadProduction();
            Assert.That(data.CriticalEvents.Length + 2, Is.EqualTo(25)); // two competitive threats
            Assert.That(data.PerkDefinitions.Length, Is.EqualTo(21));
            foreach (var perk in data.PerkDefinitions)
            {
                Assert.That(System.Array.Exists(data.Crew, m => System.Array.IndexOf(m.Perks, perk.Name) >= 0), Is.True, perk.Name);
                Assert.That(perk.FatigueCostMultiplier != 1 || perk.RestRecoveryMultiplier != 1 ||
                    perk.WeekendRecoveryMultiplier != 1, Is.True, perk.Name);
            }
            var names = new System.Collections.Generic.HashSet<string> { "첫 거래처", "연구실의 인연" };
            foreach (var story in data.CriticalEvents)
            {
                Assert.That(story.FateName, Is.Not.Null.And.Not.Empty);
                Assert.That(names.Add(story.FateName), Is.True);
                Assert.That(story.Nodes[0].Choices.Length, Is.GreaterThanOrEqualTo(2));
            }
            Assert.That(names.Count, Is.EqualTo(25));
        }

        [Test]
        public void FoundingContactsAndResearchDoNotCountAsDelivery()
        {
            var game = Startup(2);
            game.Company.Clients[0] = 4;
            game.Company.Technology[0] = 2;
            game.Company.NextRivalDay = 1;
            Assert.That(game.StartResearch(0, ResearchPath.Foundation), Is.True);
            game.AdvanceDay();
            Assert.That(game.Company.Pending, Is.Null);
            Assert.That(game.BusinessPhase, Is.Zero);
            foreach (var story in game.CompanyStories)
                if (MilestoneSimulation.MinimumPhase(story) > 0)
                    Assert.That(game.CanTriggerFate(story.FateName), Is.False, story.Id);
            SeedProduct(game, 1);
            var audit = System.Array.Find(game.CompanyStories, story => story.Id == "audit");
            Assert.That(game.CanTriggerFate(audit.FateName), Is.False);
            game.GrantFirstClientOpportunity();
            Assert.That(game.DecideCompanyOpportunity(true), Is.True);
            Assert.That(game.CanTriggerFate(audit.FateName), Is.True);
        }

        [TestCase("idea-keep")]
        [TestCase("idea-parallel")]
        [TestCase("idea-pivot")]
        public void DiscoveredItemSurvivesReloadAndChangesOnlySelectedPath(string option)
        {
            var game = Startup(2);
            int primary = game.Company.PrimaryIndustry;
            Assert.That(game.StartResearch(primary - 1, ResearchPath.Foundation), Is.True);
            Assert.That(game.TriggerFate("시장 골목의 발견"), Is.True);
            game = Reload(game);
            int item = game.Company.DiscoveredField;
            Assert.That(item, Is.Not.EqualTo(primary));
            Assert.That(game.ChooseCriticalEvent(option), Is.True);
            Assert.That(game.ResearchInProgress(primary - 1), Is.True);
            Assert.That(game.ResearchInProgress(item - 1), Is.EqualTo(option != "idea-keep"));
            Assert.That(game.Company.PrimaryIndustry, Is.EqualTo(option == "idea-pivot" ? item : primary));
            if (option == "idea-pivot") Assert.That(game.Groups[1].Priority, Is.Zero);
            Assert.That(game.ChooseCriticalEvent(option), Is.False);
        }

        [Test]
        public void NetworkingIsUsefulButNeverSubstitutesForFirstResearch()
        {
            var game = Startup(1);
            game.Company.Clients[0] = 0;
            Assert.That(game.ExploreMarket(true), Is.True);
            Assert.That(game.ExploreMarket(false), Is.False);
            Assert.That(game.StartProspecting(0, 2), Is.False);
            Assert.That(game.TriggerFate("복도의 인연"), Is.True);
            Assert.That(game.ChooseCriticalEvent("network-meet"), Is.True);
            game = Reload(game);
            Assert.That(game.Company.Connections, Is.EqualTo(3));
            SeedProduct(game);
            Assert.That(game.StartProspecting(0, 2), Is.True);
        }

        [Test]
        public void RepresentativeCanWorkSaturdayOrWithdrawAndRecover()
        {
            var game = Startup(2);
            game.Company.ChoosingPolicy = true;
            Assert.That(game.ChooseRepresentative(1), Is.True);
            game.Company.ChoosingPolicy = false;
            Assert.That(game.Crew[0].Representative, Is.False);
            Assert.That(game.Crew[1].PersonnelName, Does.Contain("(대표)"));
            game.Company.CalendarOffset = 5; // Saturday 10 January
            Assert.That(game.StartResearch(0, ResearchPath.Foundation), Is.True);
            var task = game.Tasks[0];
            Assert.That(game.Assign(task.Id, 1), Is.True);
            Assert.That(game.SetExecutiveMode(1), Is.True);
            Assert.That(game.BuildPrioritySchedule()[0].StartDay, Is.EqualTo(1));
            game.AdvanceDay();
            Assert.That(task.Progress, Is.Positive);
            Assert.That(game.Crew[1].Health, Is.LessThan(100));
            Assert.That(game.SetExecutiveMode(2), Is.True);
            Assert.That(task.AssignedCharacter, Is.EqualTo(-1));
            Assert.That(game.Assign(task.Id, 1), Is.False);
            Assert.That(game.Schedule(task.Id, 1, 5), Is.False);
            game = Reload(game);
            Assert.That(game.Crew[1].ManagementOnly, Is.True);
            game.AcknowledgeNews();
            game.AdvanceDay();
            Assert.That(game.Crew[1].Health, Is.EqualTo(100));
            Assert.That(game.SetExecutiveMode(0), Is.True);
        }

        [Test]
        public void RetirementHandsOffWorkAndOnlyLeaderRetirementEndsCampaign()
        {
            var game = Venture();
            game.Company.CalendarOffset = 0;
            Assert.That(game.StartResearch(0, ResearchPath.Foundation), Is.True);
            Assert.That(game.Assign(game.Tasks[0].Id, 1), Is.True);
            game.Crew[1].EntryAge = 65;
            game.AdvanceDay();
            Assert.That(game.Crew[1].Departed, Is.True);
            Assert.That(game.Tasks[0].AssignedCharacter, Is.Not.EqualTo(1));
            Assert.That(game.IsLost, Is.False);
            game.AcknowledgeNews();
            game.Crew[0].EntryAge = 65;
            game.AdvanceDay();
            Assert.That(game.Company.EndReason, Is.EqualTo("대표 정년퇴임"));
        }

        [Test]
        public void FounderCanBurnOutOnWeekend()
        {
            var game = Startup(1);
            game.Company.CalendarOffset = 5;
            game.Crew[0].HealthLoss = 99;
            game.SetExecutiveMode(1);
            game.StartResearch(0, ResearchPath.Foundation);
            game.Assign(game.Tasks[0].Id, 0);
            game.AdvanceDay();
            Assert.That(game.Company.EndReason, Does.Contain("건강"));
            Assert.That(Reload(game).IsLost, Is.True);
        }

        [Test]
        public void DecadeOpensOptionalExitAndListingRequiresAnActualAccountant()
        {
            var game = Venture();
            SeedProduct(game);
            var save = game.CreateSnapshot();
            save.Resources = 15000;
            save.Company.Office = 1;
            save.Company.CalendarOffset = -4;
            save.Day = 3652;
            save.Company.NextOpportunityDay = 9999;
            Assert.That(game.Restore(save), Is.True);
            Assert.That(game.CompanyYears, Is.EqualTo(9));
            Assert.That(game.EndCompany("엑싯"), Is.False);
            game.AdvanceDay();
            Assert.That(game.CompanyYears, Is.EqualTo(10));
            Assert.That(game.CanSellCompany, Is.True);
            Assert.That(game.CanListCompany, Is.False);
            Assert.That(game.IsLost, Is.False);
            Assert.That(game.MarketCycleIndex(0, 1), Is.EqualTo(game.MarketCycleIndex(0, game.Day)));
            Assert.That(game.MarketCycleIndex(0, 1), Is.Not.EqualTo(game.MarketCycleIndex(0, 1827)));
            var sale = Reload(game);
            Assert.That(sale.EndCompany("엑싯"), Is.True);
            Assert.That(sale.Company.ExitProceeds, Is.Positive);
            for (int i = 0; i < 2; i++) Assert.That(game.StartRecruitment(), Is.True);
            for (int day = 0; day < 30 && game.ActiveEmployees < 5; day++) { game.AcknowledgeNews(); game.AdvanceDay(); }
            Assert.That(game.RecruitAccountant(), Is.True);
            Assert.That(game.RecruitAccountant(), Is.False);
            var resumed = Venture();
            Assert.That(resumed.Restore(JsonUtility.FromJson<CampaignSnapshot>(
                JsonUtility.ToJson(game.CreateSnapshot()))), Is.True);
            game = resumed;
            Assert.That(game.AccountantPending, Is.True);
            for (int day = 0; day < 30 && !game.HasAccountant; day++) { game.AcknowledgeNews(); game.AdvanceDay(); }
            Assert.That(game.HasAccountant, Is.True);
            Assert.That(game.EndCompany("주식상장"), Is.True);
        }

        [Test]
        public void IndependenceCanTakeTheWholeExperiencedTeam()
        {
            var game = new MilestoneSimulation(731);
            SeedProduct(game);
            game.Crew[1].FoundingMember = true;
            game.Crew[2].Experience = 100;
            game.Crew[3].Experience = 80;
            var save = game.CreateSnapshot();
            save.Day = 3700;
            Assert.That(game.Restore(save), Is.True);
            Assert.That(game.TriggerFate("두 번째 창업"), Is.True);
            Assert.That(game.DepartureDescription, Does.Contain(game.Crew[3].Name));
            game.Company.RandomState = 1;
            Assert.That(game.ChooseCriticalEvent("partner-risk"), Is.True);
            Assert.That(game.ActiveEmployees, Is.EqualTo(1));
            Assert.That(game.RepresentativeIndex, Is.EqualTo(0));
        }

        [TestCase(0, 2)]
        [TestCase(1, 1)]
        public void PartnerCanLeaveAloneOrWithKeyEmployee(int seed, int remaining)
        {
            var game = Startup(3);
            SeedProduct(game);
            var save = game.CreateSnapshot();
            save.Day = 3700;
            Assert.That(game.Restore(save), Is.True);
            Assert.That(game.TriggerFate("두 번째 창업"), Is.True);
            game = Reload(game);
            game.Company.RandomState = seed;
            Assert.That(game.ChooseCriticalEvent("partner-risk"), Is.True);
            Assert.That(game.ActiveEmployees, Is.EqualTo(remaining));
            Assert.That(game.Crew[0].Departed, Is.False);
        }

        [Test]
        public void NaturalStoryStopsTimeAndUnlocksItsFateForAnotherRun()
        {
            var game = Startup(1, 6);
            game.Company.CalendarOffset = -4; // Start January 1, before the first settlement window.
            for (int day = 1; day < 10; day++) game.AdvanceDay();
            Assert.That(game.Day, Is.EqualTo(10));
            Assert.That(game.HasPendingCriticalChoice, Is.True);
            string id = game.ActiveCriticalEventId;
            game = Reload(game);
            game.AdvanceDay();
            Assert.That(game.Day, Is.EqualTo(10));
            var story = System.Array.Find(game.CompanyStories, item => item.Id == id);
            var meta = new CompanyMetaProfile();
            Assert.That(meta.DiscoverStories(game), Is.False);
            Assert.That(game.ChooseCriticalEvent(game.ActiveCriticalNode().Choices[0].Id), Is.True);
            Assert.That(meta.DiscoverStories(game), Is.True);
            meta = JsonUtility.FromJson<CompanyMetaProfile>(JsonUtility.ToJson(meta));
            Assert.That(meta.KnowsStory(id), Is.True);
            Assert.That(game.TriggerFate(story.FateName), Is.False);
            var next = Startup(2);
            Assert.That(new CompanyMetaProfile().CanInvoke(next, story.FateName), Is.False);
            Assert.That(meta.CanInvoke(next, story.FateName), Is.True);
            Assert.That(next.TriggerFate(story.FateName), Is.True);
            Assert.That(next.ActiveCriticalEventId, Is.EqualTo(id));
            Assert.That(next.TriggerFate("첫 거래처"), Is.False);
            Assert.That(Reload(next).HasPendingCriticalChoice, Is.True);
        }

        [Test]
        public void AllCompanyStoryChoicesApplyTheirAdvertisedEffectsOnce()
        {
            foreach (var story in TaskSystemDataLoader.LoadProduction().CriticalEvents)
            foreach (var choice in story.Nodes[0].Choices)
            {
                var game = Startup(3);
                game.Company.Clients[0] = 1;
                game.Company.Technology[0] = 1;
                game.Company.Office = 1;
                game.Company.Debt = 1;
                game.Company.Services.Add(new CompanyService { Id = "test", Customers = 15 });
                game.Crew[0].Fatigue = 60;
                game.Crew[1].Fatigue = 60;
                SeedProduct(game);
                game.Groups.Add(new WorkGroup { State = WorkState.Available, CompanyKind = CompanyOpportunityKind.Contract });
                var save = game.CreateSnapshot();
                save.Day = 3700;
                if (story.Id == "weekend")
                    while (!game.IsCompanyHoliday(save.Day)) save.Day++;
                save.Resources = 2000;
                Assert.That(game.Restore(save), Is.True);
                int funds = game.Resources;
                Assert.That(game.TriggerFate(story.FateName), Is.True, story.Id);
                Assert.That(game.ChooseCriticalEvent(choice.Id), Is.True, choice.Id);
                var effect = choice.Outcomes[0];
                int cost = choice.Id == "idea-pivot" || choice.Id == "idea-parallel" ? 5 : 0;
                Assert.That(game.Resources, Is.EqualTo(funds + effect.ResourceDelta - cost), choice.Id);
                Assert.That(game.Crew[0].Fatigue, Is.EqualTo(60 + effect.FatigueDelta));
                Assert.That(game.TaskSuccessChanceModifier, Is.EqualTo(effect.SuccessChanceDelta));
                Assert.That(game.ChooseCriticalEvent(choice.Id), Is.False);
                Assert.That(game.TriggerFate(story.FateName), Is.False);
            }
        }

        [Test]
        public void RecruitmentReachesEveryCompanyPerkAcrossSeeds()
        {
            var data = TaskSystemDataLoader.LoadProduction();
            var reachable = new System.Collections.Generic.HashSet<string>();
            for (int run = 1; run <= 120; run++)
            {
                var game = new MilestoneSimulation(data, run * 731, 1);
                Assert.That(game.StartRecruitment(), Is.True);
                foreach (string perk in data.Crew[game.Recruitments[0].BaselineCrewIndex].Perks)
                    reachable.Add(perk);
            }
            Assert.That(reachable.Count, Is.EqualTo(21));
        }

        [Test]
        public void MissingServiceDoesNotConsumeStoryFate()
        {
            var game = Startup(2);
            Assert.That(game.TriggerFate("새벽의 복구팀"), Is.False);
            Assert.That(game.Company.UsedCard, Is.Null.Or.Empty);
            game.Company.Services.Add(new CompanyService { Id = "service", Customers = 3 });
            Assert.That(game.TriggerFate("새벽의 복구팀"), Is.False);
            SeedProduct(game);
            var save = game.CreateSnapshot();
            save.Day = 370;
            Assert.That(game.Restore(save), Is.True);
            Assert.That(game.TriggerFate("새벽의 복구팀"), Is.True);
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

            SeedProduct(game);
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
            SeedProduct(game);
            game.GrantFirstClientOpportunity();
            Assert.That(game.CanTriggerFate("첫 거래처"), Is.False);
            Assert.That(game.TriggerFate("첫 거래처"), Is.False);
            Assert.That(game.Company.FirstClientFateUses, Is.Zero);
        }
    }
}
