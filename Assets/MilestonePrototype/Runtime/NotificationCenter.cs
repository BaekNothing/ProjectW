using System;

namespace ProjectW.MilestonePrototype
{
    public sealed class NotificationEntry
    {
        public string Category;
        public string Title;
        public string Message;
        public int Day;
        public float ExpiresAt;
        public bool Important;
    }

    public sealed class NotificationCenter
    {
        private readonly NotificationEntry[] history;
        private readonly float bannerDurationSeconds;
        private int count;

        public NotificationCenter(int historyCapacity, float bannerDurationSeconds)
        {
            if (historyCapacity <= 0) throw new ArgumentOutOfRangeException(nameof(historyCapacity));
            if (bannerDurationSeconds <= 0f)
                throw new ArgumentOutOfRangeException(nameof(bannerDurationSeconds));

            history = new NotificationEntry[historyCapacity];
            this.bannerDurationSeconds = bannerDurationSeconds;
        }

        public int Count => count;
        public NotificationEntry LatestImportant { get; private set; }
        public NotificationEntry LatestNotice { get; private set; }

        public static bool IsAnnualLeaveNotice(string log)
        {
            if (string.IsNullOrEmpty(log)) return false;
            int separator = log.IndexOf("  ", StringComparison.Ordinal);
            return separator >= 0 && log.IndexOf("연차 사용:", separator + 2, StringComparison.Ordinal) == separator + 2;
        }

        // History is broader than the subset that may interrupt the user's view.
        public static bool ShowMailCard(MailEvent mail) =>
            mail != null && (mail.IsCritical || mail.IsPersonnelRequest && IsImportantMail(mail));

        public static bool ShowActivityCard(string log)
        {
            if (string.IsNullOrEmpty(log)) return false;
            int separator = log.IndexOf("  ", StringComparison.Ordinal);
            if (separator < 0) return false;
            int start = separator + 2;
            return log.IndexOf("기업 방문 보류", start, StringComparison.Ordinal) == start ||
                log.IndexOf("사고:", start, StringComparison.Ordinal) == start ||
                log.IndexOf("질병 악화:", start, StringComparison.Ordinal) == start ||
                log.IndexOf("퇴사:", start, StringComparison.Ordinal) == start ||
                log.IndexOf("납기 위험 · ", start, StringComparison.Ordinal) == start ||
                log.IndexOf("하드 마감 실패:", start, StringComparison.Ordinal) == start ||
                log.IndexOf("지급 불능:", start, StringComparison.Ordinal) == start ||
                log.IndexOf("부도:", start, StringComparison.Ordinal) == start;
        }

        public static bool IsImportantActivityLog(string log)
        {
            if (string.IsNullOrEmpty(log)) return false;
            int separator = log.IndexOf("  ", StringComparison.Ordinal);
            if (separator < 0) return false;
            int start = separator + 2;
            return log.IndexOf("기업 방문 보류", start, StringComparison.Ordinal) == start ||
                log.IndexOf("사고:", start, StringComparison.Ordinal) == start ||
                log.IndexOf("납기 위험 · ", start, StringComparison.Ordinal) == start ||
                log.IndexOf("소프트 마감 초과:", start, StringComparison.Ordinal) == start ||
                log.IndexOf("하드 마감 실패:", start, StringComparison.Ordinal) == start ||
                log.IndexOf("제한 마감:", start, StringComparison.Ordinal) == start ||
                log.IndexOf("시작 예약 불발:", start, StringComparison.Ordinal) == start ||
                log.IndexOf("요청 계획 반려 ", start, StringComparison.Ordinal) == start ||
                log.IndexOf("제안 승인 취소:", start, StringComparison.Ordinal) == start ||
                log.IndexOf("돌발임무 거절:", start, StringComparison.Ordinal) == start ||
                log.IndexOf("퇴사:", start, StringComparison.Ordinal) == start ||
                log.IndexOf("질병 악화:", start, StringComparison.Ordinal) == start ||
                log.IndexOf("연구 실패:", start, StringComparison.Ordinal) == start ||
                log.IndexOf("서비스 실패:", start, StringComparison.Ordinal) == start ||
                log.IndexOf("지급 불능:", start, StringComparison.Ordinal) == start ||
                log.IndexOf("부도:", start, StringComparison.Ordinal) == start ||
                log.IndexOf(": 일정 외 검진으로 당일 작업 중단", start, StringComparison.Ordinal) >= 0;
        }

        public static bool IsImportantMail(MailEvent mail)
        {
            if (mail == null) return false;
            if (mail.IsCritical) return true;
            if (mail.IsPersonnelRequest)
                return mail.PersonnelKind == PersonnelRequestKind.JobChange ||
                    mail.PersonnelKind == PersonnelRequestKind.Illness || mail.PersonnelKind == PersonnelRequestKind.FamilyEvent;
            if (mail.IsBossRequest) return mail.Risk == RiskLevel.High;
            if (mail.IsWeeklyFieldReport && mail.WeeklyFieldItems != null)
            {
                foreach (WeeklyFieldDecisionItem item in mail.WeeklyFieldItems)
                    if (item != null && item.Risk == RiskLevel.High &&
                        (item.ResourceDelta < 0 || item.DeadlineDelta < 0)) return true;
                return false;
            }
            return !mail.IsProposal && mail.Risk == RiskLevel.High &&
                (mail.ResourceDelta < 0 || mail.DeadlineDelta < 0);
        }

        public NotificationEntry Get(int index)
        {
            if (index < 0 || index >= count) throw new ArgumentOutOfRangeException(nameof(index));
            return history[index];
        }

        public void Add(string category, string title, string message, int day, float now)
        {
            Add(category, title, message, day, now, true);
        }

        public void Add(string category, string title, string message, int day, float now,
            bool showBanner)
        {
            Add(category, title, message, day, now, showBanner, showBanner);
        }

        public void Add(string category, string title, string message, int day, float now,
            bool showBanner, bool important)
        {
            int last = Math.Min(count, history.Length - 1);
            for (int index = last; index > 0; index--)
                history[index] = history[index - 1];

            history[0] = new NotificationEntry
            {
                Category = category ?? string.Empty,
                Title = title ?? string.Empty,
                Message = message ?? string.Empty,
                Day = day,
                Important = important,
                ExpiresAt = showBanner ? now + bannerDurationSeconds : now
            };
            if (showBanner && important) LatestImportant = history[0];
            else if (showBanner) LatestNotice = history[0];
            if (count < history.Length) count++;
        }

        public int ActiveBannerCount(float now, int maximum)
        {
            int active = 0;
            for (int index = 0; index < count && active < maximum; index++)
                if (history[index].ExpiresAt > now) active++;
            return active;
        }

        public NotificationEntry ActiveBannerAt(float now, int activeIndex)
        {
            int found = 0;
            for (int index = 0; index < count; index++)
            {
                if (history[index].ExpiresAt <= now) continue;
                if (found == activeIndex) return history[index];
                found++;
            }

            throw new ArgumentOutOfRangeException(nameof(activeIndex));
        }

        public float NextExpiry(float now)
        {
            float next = float.MaxValue;
            for (int index = 0; index < count; index++)
                if (history[index].ExpiresAt > now && history[index].ExpiresAt < next)
                    next = history[index].ExpiresAt;
            return next;
        }

        public void Clear()
        {
            Array.Clear(history, 0, history.Length);
            LatestImportant = null;
            LatestNotice = null;
            count = 0;
        }
    }
}
