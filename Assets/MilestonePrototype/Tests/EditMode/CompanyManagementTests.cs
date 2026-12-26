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
        }

        [Test]
        public void OpportunityIsBlockingAndCreatesWorkOnAcceptance()
        {
            var game = new MilestoneSimulation();
            game.AdvanceDay();
            Assert.That(game.Company.Pending, Is.Not.Null);
            Assert.That(game.CanAdvanceDay, Is.False);
            int day = game.Day;
            game.AdvanceDay();
            Assert.That(game.Day, Is.EqualTo(day));
            Assert.That(game.DecideCompanyOpportunity(true), Is.True);
            Assert.That(game.Groups.Count, Is.EqualTo(1));
            Assert.That(game.Tasks.Count, Is.EqualTo(3));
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
    }
}
