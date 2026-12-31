using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace ProjectW.MilestonePrototype
{
    // This state lives only for the current UI session. Never serialize playback into a campaign.
    public sealed class DeskMotionState
    {
        public int PreviousDay { get; private set; }
        public int CashChange { get; private set; }
        public float CashUntil { get; private set; }
        public int WaitingAlerts { get; private set; }
        public int WaitingNotices { get; private set; }
        public int ShowingAlerts { get; private set; }
        public bool ShowingNotice { get; private set; }
        public float BannerUntil { get; private set; }
        private int cash;
        private float nextStamp;

        public void Reset(int day, int balance)
        {
            PreviousDay = day;
            cash = balance;
            CashChange = 0;
            CashUntil = nextStamp = 0f;
            ClearAlerts();
        }

        public void ClearAlerts()
        {
            WaitingAlerts = WaitingNotices = ShowingAlerts = 0;
            ShowingNotice = false;
            BannerUntil = 0f;
        }

        public void QueueAlert() => WaitingAlerts = Math.Min(50, WaitingAlerts + 1);
        public void QueueNotice() => WaitingNotices = Math.Min(50, WaitingNotices + 1);

        public void DismissBanner()
        {
            ShowingAlerts = 0;
            ShowingNotice = false;
            BannerUntil = 0f;
        }

        public bool PresentAlerts(float now, bool covered, float seconds)
        {
            if (covered || now >= BannerUntil) DismissBanner();
            if (covered) return false;
            if (WaitingAlerts > 0)
            {
                ShowingAlerts = Math.Min(50, (ShowingNotice ? 0 : ShowingAlerts) + WaitingAlerts);
                WaitingAlerts = 0;
                ShowingNotice = false;
            }
            else if (WaitingNotices > 0 && (ShowingAlerts == 0 || ShowingNotice))
            {
                ShowingAlerts = Math.Min(50, ShowingAlerts + WaitingNotices);
                WaitingNotices = 0;
                ShowingNotice = true;
            }
            else return false;
            BannerUntil = now + seconds;
            return true;
        }

        public bool UpdateCash(int balance, float now)
        {
            if (balance == cash) return false;
            CashChange = (now < CashUntil ? CashChange : 0) + balance - cash;
            cash = balance;
            CashUntil = now + 1.15f;
            return true;
        }

        public static int Priority(TaskOutcome outcome) =>
            outcome == TaskOutcome.Failure ? 3 : outcome == TaskOutcome.GreatSuccess ? 2 :
            outcome == TaskOutcome.Success ? 1 : 0;

        public bool NewOutput(int day, int today) => day >= PreviousDay && day < today;

        public bool FinishPage(int today, float now, bool stamp)
        {
            bool play = stamp && today > PreviousDay && now >= nextStamp;
            PreviousDay = today;
            if (play) nextStamp = now + 0.6f;
            return play;
        }

        public static bool DeadlineRisk(WorkGroup work, int today) =>
            work.Id != MilestoneSimulation.PlanningWorkId && !work.PortfolioTarget && work.HardDeadline > 0 &&
            work.HardDeadline - today <= 1 && !ProjectWUiProjection.IsTerminalWork(work.State);
    }

    public sealed partial class ProjectWUiController
    {
        private readonly DeskMotionState motion = new DeskMotionState();
        private VisualElement enteringPopup;
        private VisualElement closingPopup;
        private float closeAt;
        private BoilingLineElement burst;
        private BoilingLineElement deadlinePen;
        private float penAt;
        private VisualElement highlightedWork;
        private Button candidateChip;
        private TaskOutcome candidateResult;
        private Button stampingChip;
        private float stampAt;
        private int stampPhase;
        private Label cashDelta;
        private bool bannerVisible;
        private float clearToastAt = float.MaxValue;

        private void BuildCashIndicator()
        {
            cashDelta = Text(string.Empty, "cash-delta");
            cashDelta.pickingMode = PickingMode.Ignore;
            cashDelta.style.display = DisplayStyle.None;
            desktopScreen.Add(cashDelta);
        }

        private void FinishDeskPage()
        {
            float now = Time.unscaledTime;
            if (cashDelta != null && game.IsCompany && motion.UpdateCash(game.Resources, now))
            {
                int change = motion.CashChange;
                cashDelta.text = (change > 0 ? "+" : "−") + MilestoneSimulation.Woon(change < 0 ? -change : change);
                cashDelta.EnableInClassList("is-debit", change < 0);
                cashDelta.RemoveFromClassList("cash-fade");
                cashDelta.style.display = change == 0 ? DisplayStyle.None : DisplayStyle.Flex;
                QueueEntrance(cashDelta, "cash-enter");
            }
            if (motion.FinishPage(game.Day, now, candidateChip != null && !reduceMotion && !HasOpenPopup()))
            {
                stampingChip = candidateChip;
                stampAt = now;
                stampPhase = 0;
                stampingChip.AddToClassList("stamp-start");
                if (candidateResult == TaskOutcome.GreatSuccess)
                {
                    burst = new BoilingLineElement(BoilingLineMode.Burst, 0f, 1.9f);
                    burst.AddToClassList("stamp-rays");
                    stampingChip.Add(burst);
                }
            }
        }

        private void TickDeskMotion(float now)
        {
            if (closingPopup != null && (reduceMotion || now >= closeAt))
            {
                closingPopup.RemoveFromHierarchy();
                closingPopup = null;
            }
            if (cashDelta != null && cashDelta.style.display == DisplayStyle.Flex)
            {
                if (now >= motion.CashUntil) cashDelta.style.display = DisplayStyle.None;
                else if (!reduceMotion && now >= motion.CashUntil - .22f) cashDelta.AddToClassList("cash-fade");
            }
            if (highlightedWork != null && (reduceMotion || now >= penAt + .07f))
            {
                highlightedWork.RemoveFromClassList("deadline-highlight");
                highlightedWork = null;
            }
            if (deadlinePen != null)
            {
                float progress = reduceMotion ? 1f : (now - penAt) / .36f;
                deadlinePen.SetProgress(progress);
                if (progress >= 1f) deadlinePen = null;
            }
            if (burst != null)
            {
                float progress = reduceMotion ? 1f : (now - stampAt - .12f) / .34f;
                burst.SetProgress(progress);
                if (progress >= 1f) { burst.RemoveFromHierarchy(); burst = null; }
            }
            if (stampingChip != null)
            {
                float elapsed = reduceMotion ? 1f : now - stampAt;
                if (stampPhase == 0 && elapsed >= .035f)
                {
                    stampingChip.RemoveFromClassList("stamp-start");
                    if (candidateResult != TaskOutcome.Success) stampingChip.AddToClassList("stamp-press");
                    stampPhase = 1;
                }
                if (stampPhase == 1 && elapsed >= .15f)
                {
                    stampingChip.RemoveFromClassList("stamp-press");
                    if (candidateResult == TaskOutcome.GreatSuccess) stampingChip.AddToClassList("stamp-bounce");
                    stampPhase = 2;
                }
                if (elapsed >= .23f)
                {
                    stampingChip.RemoveFromClassList("stamp-bounce");
                    stampingChip = null;
                }
            }
            if (notificationToastHost == null) return;
            if (now >= clearToastAt)
            {
                notificationToastHost.Clear();
                clearToastAt = float.MaxValue;
            }
            if (!bannerVisible && motion.WaitingAlerts == 0 && motion.WaitingNotices == 0) return;
            bool covered = HasOpenPopup() || notificationPanel.style.display == DisplayStyle.Flex ||
                desktopScreen.style.display != DisplayStyle.Flex;
            if (motion.PresentAlerts(now, covered, NotificationBannerSeconds))
                PresentBanner();
            else if (bannerVisible && motion.ShowingAlerts == 0)
                HideBanner(covered);
        }

        private void HideBanner(bool immediate)
        {
            motion.DismissBanner();
            bannerVisible = false;
            if (notificationToastHost == null) return;
            if (immediate || reduceMotion) notificationToastHost.Clear();
            else
            {
                notificationToastHost.AddToClassList("motion-toast-exit");
                clearToastAt = Time.unscaledTime + .14f;
            }
        }

        private void PresentBanner()
        {
            NotificationEntry newest = motion.ShowingNotice ? notifications.LatestNotice : notifications.LatestImportant;
            if (newest == null) return;
            int count = motion.ShowingAlerts;
            clearToastAt = float.MaxValue;
            notificationToastHost.RemoveFromClassList("motion-toast-exit");
            notificationToastHost.Clear();
            var toast = Box("section-card");
            toast.AddToClassList("desk-note");
            toast.Add(Badge(motion.ShowingNotice ? "연차" : "!!중요!!", motion.ShowingNotice ? "neutral" : "error"));
            var banner = new Button();
            banner.AddToClassList("alert-letter");
            banner.text = count > 1 ? $"{(motion.ShowingNotice ? "연차 알림" : "중요 알림")} {count}건 · 이력 보기" : newest.Title;
            banner.clicked += () =>
            {
                HideBanner(true);
                if (count > 1) ToggleNotificationHistory();
                else ShowNotificationDetailPopup(newest);
            };
            toast.Add(banner);
            if (count > 1) toast.Add(Text(newest.Title, "alert-summary"));
            Button dismiss = ActionButton("닫기", "secondary");
            dismiss.AddToClassList("alert-dismiss");
            dismiss.clicked += () => HideBanner(false);
            toast.Add(dismiss);
            AddBoilingLine(toast, BoilingLineMode.Frame, "boiling-line-frame", 1.4f, 1.55f);
            notificationToastHost.Add(toast);
            if (!bannerVisible) QueueEntrance(notificationToastHost, "motion-toast-enter");
            bannerVisible = true;
        }

        private void AddOutcomeChips(VisualElement row, WorkTask task, int startDay, int days)
        {
            // Output records are appended in day order. Other events can intervene on the same day.
            TaskRecord best = null;
            int count = 0;
            foreach (TaskRecord record in task.Records)
            {
                if (record == null || record.Kind != RecordKind.Output || record.Outcome == TaskOutcome.None ||
                    record.Day < startDay || record.Day >= startDay + days) continue;
                if (best != null && best.Day != record.Day)
                {
                    AddOutcomeChip(row, task, best, count, startDay);
                    count = 0;
                    best = null;
                }
                if (best == null || DeskMotionState.Priority(record.Outcome) > DeskMotionState.Priority(best.Outcome))
                    best = record;
                count++;
            }
            if (best != null) AddOutcomeChip(row, task, best, count, startDay);
        }

        private void AddOutcomeChip(VisualElement row, WorkTask task, TaskRecord record, int count, int startDay)
        {
            var chip = new Button();
            chip.text = TaskOutcomeMark(record.Outcome) + (count > 1 ? count.ToString() : string.Empty);
            chip.AddToClassList("gantt-outcome-chip");
            chip.AddToClassList("is-" + TaskOutcomeIntent(record.Outcome));
            chip.style.left = (record.Day - startDay) * DayWidth + DayWidth * .5f - 22f;
            chip.clicked += () => ShowTaskOutcomePopup(task, record);
            chip.Add(Box("gantt-outcome-tail"));
            row.Add(chip);
            if (motion.NewOutput(record.Day, game.Day) &&
                DeskMotionState.Priority(record.Outcome) > DeskMotionState.Priority(candidateResult))
            {
                candidateChip = chip;
                candidateResult = record.Outcome;
            }
        }
    }
}
