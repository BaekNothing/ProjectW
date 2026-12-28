using NUnit.Framework;

namespace ProjectW.MilestonePrototype.Tests
{
    public sealed class NotificationCenterTests
    {
        [TestCase("DAY 03  민수: 조사 대성공 +2일 (피로 +3 / 불만 +0)", true)]
        [TestCase("DAY 03  민수: 조사 실패 +0일 (피로 +3 / 불만 +1)", true)]
        [TestCase("DAY 03  민수 → 조사", true)]
        [TestCase("DAY 03  조직 자동 배정: 민수 → 조사", true)]
        [TestCase("DAY 03  병렬 지원 배치: 민수 → 조사", true)]
        [TestCase("DAY 03  완료: 조사", true)]
        [TestCase("DAY 06  특이사항 없이 하루가 지났습니다.", true)]
        [TestCase("DAY 07  민수: 주말 휴식 · 피로 12/멘탈 회복", true)]
        [TestCase("DAY 07  민수: 승인된 휴가 시작 · 2일", false)]
        [TestCase("DAY 03  사고: 민수가 2일 부상", false)]
        [TestCase("DAY 03  시작 예약 불발: 조사", false)]
        [TestCase("DAY 03  우선순위 선점: 민수의 조사 중단 → 긴급 작업", false)]
        [TestCase("DAY 03  하드 마감 실패: 조사", false)]
        [TestCase("DAY 03  채용 완료: 민수", false)]
        public void RoutineScheduleLogsAreExcludedFromActivityNotifications(string log, bool expected)
        {
            Assert.That(NotificationCenter.IsRoutineScheduleLog(log), Is.EqualTo(expected));
        }

        [Test]
        public void NewestNotificationComesFirstAndOldestIsDiscardedAtCapacity()
        {
            var center = new NotificationCenter(2, 6f);

            center.Add("메일", "첫 번째", "A", 1, 0f);
            center.Add("활동", "두 번째", "B", 2, 1f);
            center.Add("메일", "세 번째", "C", 3, 2f);

            Assert.That(center.Count, Is.EqualTo(2));
            Assert.That(center.Get(0).Title, Is.EqualTo("세 번째"));
            Assert.That(center.Get(1).Title, Is.EqualTo("두 번째"));
        }

        [Test]
        public void BannerExpiresButEntryRemainsInHistory()
        {
            var center = new NotificationCenter(10, 6f);
            center.Add("메일", "새 메일", "내용", 4, 10f);

            Assert.That(center.ActiveBannerCount(15.99f, 3), Is.EqualTo(1));
            Assert.That(center.ActiveBannerCount(16f, 3), Is.Zero);
            Assert.That(center.Count, Is.EqualTo(1));
        }

        [Test]
        public void ActiveBannerListSkipsExpiredEntriesAndHonorsMaximum()
        {
            var center = new NotificationCenter(10, 5f);
            center.Add("활동", "만료", "old", 1, 0f);
            center.Add("메일", "표시 1", "new", 2, 5f);
            center.Add("활동", "표시 2", "newest", 2, 6f);

            Assert.That(center.ActiveBannerCount(7f, 1), Is.EqualTo(1));
            Assert.That(center.ActiveBannerAt(7f, 0).Title, Is.EqualTo("표시 2"));
            Assert.That(center.ActiveBannerAt(7f, 1).Title, Is.EqualTo("표시 1"));
            Assert.That(center.NextExpiry(7f), Is.EqualTo(10f));
        }

        [Test]
        public void HistoryOnlyEntryRemainsAvailableWithoutCreatingBanner()
        {
            var center = new NotificationCenter(10, 6f);
            center.Add("활동", "운영 업데이트", "DAY 03  완료: 조사", 3, 10f, false);

            Assert.That(center.Count, Is.EqualTo(1));
            Assert.That(center.Get(0).Message, Does.Contain("완료:"));
            Assert.That(center.ActiveBannerCount(10f, 3), Is.Zero);
        }
    }
}
