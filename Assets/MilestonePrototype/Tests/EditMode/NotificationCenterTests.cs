using NUnit.Framework;

namespace ProjectW.MilestonePrototype.Tests
{
    public sealed class NotificationCenterTests
    {
        [Test]
        public void AnnualLeaveNoticeWaitsBehindImportantAlerts()
        {
            const string notice = "DAY 31  연차 사용: 민수 · D33부터 1근무일";
            var center = new NotificationCenter(50, 6f);
            center.Add("활동", "퇴사", "퇴사", 31, 0f, true);
            center.Add("활동", notice, notice, 31, 0f, true, false);
            Assert.That(NotificationCenter.IsAnnualLeaveNotice(notice), Is.True);
            Assert.That(center.LatestNotice.Important, Is.False);
            Assert.That(center.LatestImportant.Title, Is.EqualTo("퇴사"));

            var motion = new DeskMotionState();
            motion.QueueNotice();
            motion.QueueAlert();
            Assert.That(motion.PresentAlerts(0f, false, 6f), Is.True);
            Assert.That(motion.ShowingNotice, Is.False);
            Assert.That(motion.PresentAlerts(1f, false, 6f), Is.False);
            Assert.That(motion.PresentAlerts(6f, false, 6f), Is.True);
            Assert.That(motion.ShowingNotice, Is.True);
        }
        [Test]
        public void RoutineHistoryDoesNotDisplaceAnInjuryCard()
        {
            const string injury = "DAY 03  사고: 민수가 2일 부상";
            const string routine = "DAY 03  시작 예약 불발: 조사";
            var center = new NotificationCenter(10, 5f);
            center.Add("활동", injury, injury, 3, 1f, NotificationCenter.ShowActivityCard(injury));
            center.Add("활동", routine, routine, 3, 2f, NotificationCenter.ShowActivityCard(routine));
            Assert.That(center.Count, Is.EqualTo(2));
            Assert.That(center.Get(0).Important, Is.False);
            Assert.That(center.Get(1).Important, Is.True);
            Assert.That(center.LatestImportant.Title, Is.EqualTo(injury));
            Assert.That(center.ActiveBannerCount(3f, 5), Is.EqualTo(1));
            center.Clear();
            Assert.That(center.LatestImportant, Is.Null);
        }

        [TestCase("DAY 03  민수: 조사 대성공 +2일 (피로 +3 / 불만 +0)", false)]
        [TestCase("DAY 03  민수: 조사 실패 +0일 (피로 +3 / 불만 +1)", false)]
        [TestCase("DAY 03  민수 → 조사", false)]
        [TestCase("DAY 03  조직 자동 배정: 민수 → 조사", false)]
        [TestCase("DAY 03  병렬 지원 배치: 민수 → 조사", false)]
        [TestCase("DAY 03  완료: 조사", false)]
        [TestCase("DAY 06  특이사항 없이 하루가 지났습니다.", false)]
        [TestCase("DAY 07  민수: 주말 휴식 · 피로 12/멘탈 회복", false)]
        [TestCase("DAY 07  민수: 승인된 휴가 시작 · 2일", false)]
        [TestCase("DAY 03  사고: 민수가 2일 부상", true)]
        [TestCase("DAY 03  시작 예약 불발: 조사", true)]
        [TestCase("DAY 03  우선순위 선점: 민수의 조사 중단 → 긴급 작업", false)]
        [TestCase("DAY 03  하드 마감 실패: 조사", true)]
        [TestCase("DAY 03  채용 완료: 민수", false)]
        [TestCase("DAY 30  급여 지급: 월 기본급 합계 100", false)]
        [TestCase("DAY 03  보상: 조사 +100", false)]
        [TestCase("DAY 03  관계: 민수 ↔ 영희 · 신뢰 상승", false)]
        [TestCase("DAY 03  제한 마감: 조사 · 품질 감점", true)]
        [TestCase("DAY 03  퇴사: 민수 · 담당 업무 인수인계", true)]
        [TestCase("DAY 03  질병 악화: 민수 · 3일 부상", true)]
        [TestCase("DAY 03  지급 불능: 미지급액 100 · 급여", true)]
        [TestCase("DAY 03  연구 실패: 조사", true)]
        [TestCase("DAY 03  서비스 실패: 조사 · 고객 소진으로 서비스 종료", true)]
        [TestCase("DAY 03  부도: 지급 불능 상태가 지속되어 기업 운영 종료", true)]
        public void OnlyImportantNegativeActivityLogsGenerateNotifications(string log, bool expected)
        {
            Assert.That(NotificationCenter.IsImportantActivityLog(log), Is.EqualTo(expected));
        }

        [TestCase(PersonnelRequestKind.JobChange, true)]
        [TestCase(PersonnelRequestKind.Illness, true)]
        [TestCase(PersonnelRequestKind.FamilyEvent, true)]
        [TestCase(PersonnelRequestKind.Vacation, false)]
        [TestCase(PersonnelRequestKind.SalaryIncrease, false)]
        public void OnlySeriousPersonnelRequestsGenerateNotifications(PersonnelRequestKind kind, bool expected)
        {
            var mail = new MailEvent { IsPersonnelRequest = true, PersonnelKind = kind };
            Assert.That(NotificationCenter.IsImportantMail(mail), Is.EqualTo(expected));
        }

        [Test]
        public void CriticalAndNegativeHighRiskMailNotifyWhileRoutineMailDoesNot()
        {
            Assert.That(NotificationCenter.IsImportantMail(new MailEvent { IsCritical = true }), Is.True);
            Assert.That(NotificationCenter.IsImportantMail(new MailEvent { IsMedicalReport = true }), Is.False);
            Assert.That(NotificationCenter.IsImportantMail(new MailEvent { IsProposal = true, Risk = RiskLevel.High }), Is.False);
            Assert.That(NotificationCenter.IsImportantMail(new MailEvent { Risk = RiskLevel.High, ResourceDelta = -5 }), Is.True);
            Assert.That(NotificationCenter.IsImportantMail(new MailEvent { Risk = RiskLevel.High, ResourceDelta = 5 }), Is.False);
        }

        [Test]
        public void WeeklyDigestNotifiesOnlyForSeriousNegativeItems()
        {
            var item = new WeeklyFieldDecisionItem { Risk = RiskLevel.High, DeadlineDelta = -2 };
            var mail = new MailEvent { IsWeeklyFieldReport = true, WeeklyFieldItems = new[] { item } };
            Assert.That(NotificationCenter.IsImportantMail(mail), Is.True);
            item.DeadlineDelta = 2;
            Assert.That(NotificationCenter.IsImportantMail(mail), Is.False);
        }

        [Test]
        public void PendingLettersWaitForModalAndReceiveSixSecondsAfterRelease()
        {
            var motion = new DeskMotionState();
            motion.QueueAlert();
            motion.QueueAlert();
            Assert.That(motion.PresentAlerts(20f, true, 6f), Is.False);
            Assert.That(motion.WaitingAlerts, Is.EqualTo(2));
            Assert.That(motion.PresentAlerts(40f, false, 6f), Is.True);
            Assert.That(motion.ShowingAlerts, Is.EqualTo(2));
            motion.QueueAlert();
            Assert.That(motion.PresentAlerts(42f, false, 6f), Is.True);
            Assert.That(motion.ShowingAlerts, Is.EqualTo(3));
            motion.PresentAlerts(47f, false, 6f);
            Assert.That(motion.ShowingAlerts, Is.EqualTo(3));
            motion.PresentAlerts(48f, false, 6f);
            Assert.That(motion.ShowingAlerts, Is.Zero);
        }

        [Test]
        public void AlreadyShownLettersAreNotReplayedAfterPopupOrReset()
        {
            var motion = new DeskMotionState();
            motion.QueueAlert();
            motion.PresentAlerts(0f, false, 6f);
            motion.PresentAlerts(1f, true, 6f);
            Assert.That(motion.ShowingAlerts, Is.Zero);
            Assert.That(motion.PresentAlerts(2f, false, 6f), Is.False);
            motion.QueueAlert();
            motion.Reset(1, 500);
            Assert.That(motion.PresentAlerts(3f, false, 6f), Is.False);
        }

        [Test]
        public void StampUsesOnlyNewOutputAndCannotReplayDuringNavigationOrSpeedBurst()
        {
            var motion = new DeskMotionState();
            motion.Reset(24, 50);
            Assert.That(motion.NewOutput(23, 24), Is.False);
            Assert.That(motion.NewOutput(24, 25), Is.True);
            Assert.That(motion.FinishPage(25, 1f, true), Is.True);
            Assert.That(motion.NewOutput(24, 25), Is.False);
            Assert.That(motion.FinishPage(26, 1.2f, true), Is.False);
            Assert.That(motion.FinishPage(26, 2f, true), Is.False);
            Assert.That(motion.FinishPage(27, 3f, true), Is.True);
            Assert.That(DeskMotionState.Priority(TaskOutcome.Failure),
                Is.GreaterThan(DeskMotionState.Priority(TaskOutcome.GreatSuccess)));
            Assert.That(DeskMotionState.Priority(TaskOutcome.GreatSuccess),
                Is.GreaterThan(DeskMotionState.Priority(TaskOutcome.Success)));
        }

        [Test]
        public void DeadlinePenStartsAtOneDayAndClearsForTerminalWork()
        {
            var work = new WorkGroup { Id = "contract", HardDeadline = 30, State = WorkState.InProgress };
            Assert.That(DeskMotionState.DeadlineRisk(work, 28), Is.False);
            Assert.That(DeskMotionState.DeadlineRisk(work, 29), Is.True);
            Assert.That(DeskMotionState.DeadlineRisk(work, 31), Is.True);
            work.State = WorkState.Complete;
            Assert.That(DeskMotionState.DeadlineRisk(work, 31), Is.False);
        }

        [Test]
        public void BalanceFeedbackSumsRapidChangesWithoutCreatingNotifications()
        {
            var motion = new DeskMotionState();
            motion.Reset(5, 100);
            Assert.That(motion.UpdateCash(100, 1f), Is.False);
            motion.UpdateCash(180, 1.2f);
            motion.UpdateCash(160, 2f);
            Assert.That(motion.CashChange, Is.EqualTo(60));
            motion.UpdateCash(140, 4f);
            Assert.That(motion.CashChange, Is.EqualTo(-20));
            Assert.That(motion.WaitingAlerts, Is.Zero);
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
