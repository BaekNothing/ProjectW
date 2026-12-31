using NUnit.Framework;

namespace ProjectW.MilestonePrototype.Tests
{
    public sealed class CompanyContractsTests
    {
        [TestCase(0, 0)]
        [TestCase(3, 15)]
        [TestCase(7, 55)]
        [TestCase(14, 195)]
        [TestCase(21, 405)]
        [TestCase(30, 675)]
        public void DamagesAccumulateByBracket(int days, int amount)
        {
            Assert.That(MilestoneSimulation.TotalDamages(1000, days), Is.EqualTo(amount));
        }

        [Test]
        public void NoChargeBeforeDeadlineAndMinimumUnitAfter()
        {
            Assert.That(MilestoneSimulation.DailyDamages(90, -1), Is.Zero);
            Assert.That(MilestoneSimulation.DailyDamages(90, 1), Is.EqualTo(1));
        }
    }
}
