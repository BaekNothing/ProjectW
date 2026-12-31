using System;
using System.Linq;

namespace ProjectW.MilestonePrototype
{
    public readonly struct GanttBarProjection
    {
        public readonly int StartDay;
        public readonly int EndDayExclusive;
        public readonly float Progress01;
        public readonly float Elapsed01;

        public GanttBarProjection(int startDay, int endDayExclusive, float progress01, float elapsed01)
        {
            StartDay = startDay;
            EndDayExclusive = Math.Max(startDay + 1, endDayExclusive);
            Progress01 = Math.Max(0f, Math.Min(1f, progress01));
            Elapsed01 = Math.Max(0f, Math.Min(1f, elapsed01));
        }
    }

    public sealed class DashboardProjection
    {
        public int ProgressPercent;
        public int DelayRatePercent;
        public int DelayedTaskCount;
        public int IncompleteTaskCount;
        public int EarnedRevenue;
        public int PipelineRevenue;
        public int ForecastCost;
        public int ForecastProfit;
        public int ActiveCrew;
        public int AvailableCrew;
        public int TotalCrew;
        public int UtilizationPercent;
        public int StaffingGapCount;
    }

    public static class ProjectWUiProjection
    {
        public static string EfficiencyClass(int percent) =>
            percent >= 100 ? "eff-high" : percent >= 75 ? "eff-mid" : "eff-low";

        public static WorkGroup NearestCompanyWork(MilestoneSimulation game)
        {
            WorkGroup nearest = null;
            foreach (WorkGroup work in game.Groups)
            {
                if (work == null || string.IsNullOrEmpty(work.CompanyOpportunityId) ||
                    work.State == WorkState.Complete || work.State == WorkState.Failed ||
                    work.PortfolioTarget || work.HardDeadline == int.MaxValue) continue;
                if (nearest == null || work.HardDeadline < nearest.HardDeadline) nearest = work;
            }
            return nearest;
        }

        public static bool MatchesHistory(WorkState state, int filter) =>
            filter == 0 || (filter == 1 && state == WorkState.InProgress) ||
            (filter == 2 && state == WorkState.Complete) || (filter == 3 && state == WorkState.Failed);

        public static bool IsTerminalWork(WorkState state) =>
            state == WorkState.Complete || state == WorkState.Failed;

        public static bool MatchesSchedule(WorkState state, bool includeEnded) =>
            includeEnded || !IsTerminalWork(state);

        public const float BaseSecondsPerDay = 4f;

        public static float SecondsPerDay(int speed) =>
            BaseSecondsPerDay / Math.Max(1, speed);

        public static int NormalizeSimulationSpeed(int speed) =>
            speed == 1 || speed == 2 || speed == 4 || speed == 8 ? speed : 1;

        public static float RescaleDayElapsed(float elapsedSeconds, int previousSpeed, int nextSpeed) =>
            DayProgress01(elapsedSeconds, previousSpeed) * SecondsPerDay(nextSpeed);

        public static float ActiveFrameElapsed(float elapsedSeconds) =>
            elapsedSeconds > 2f ? 0f : Math.Max(0f, elapsedSeconds);

        public static int NextAutomaticSpeed(int speed, bool paused, out bool nextPaused)
        {
            nextPaused = false;
            if (paused) return 1;
            if (speed == 1) return 2;
            if (speed == 2) return 4;
            if (speed == 4) return 8;
            nextPaused = true;
            return 8;
        }

        public static float DayProgress01(float elapsedSeconds, int speed) =>
            Math.Max(0f, Math.Min(1f, elapsedSeconds / SecondsPerDay(speed)));

        public static bool ShouldAdvanceAutomatically(
            bool automationEnabled, bool simulationPaused, bool popupVisible, bool isLost) =>
            automationEnabled && !simulationPaused && !popupVisible && !isLost;

        public static bool IsStakeholderPlanVisible(StakeholderRequestState request) =>
            request != null && request.PlanningStarted;

        public static int TimelineStartDay(int today, int planningHorizon, int pastDays = 3) =>
            Math.Max(1, Math.Min(Math.Max(1, planningHorizon), today) - Math.Max(0, pastDays));

        public static int ActiveHistoryStartDay(int today, int earliestStartedDay, int pastDays = 3)
        {
            int todayStart = Math.Max(1, today - Math.Max(0, pastDays));
            return earliestStartedDay > 0 ? Math.Min(todayStart, earliestStartedDay) : todayStart;
        }

        public static int ActiveHistoryDayCount(int startDay, int today, int minimumDays = 21,
            int futureDays = 17) =>
            Math.Max(Math.Max(1, minimumDays), today + Math.Max(0, futureDays) - startDay + 1);

        public static float CenteredPopupOffset(float viewportSize, float popupSize,
            float inset = 8f) =>
            Math.Max(Math.Max(0f, inset), (viewportSize - popupSize) * .5f);

        public static GanttBarProjection Project(WorkTask task, TaskScheduleEstimate estimate, int today,
            int terminalDay = 0)
        {
            if (task == null) throw new ArgumentNullException(nameof(task));

            bool hasStarted = task.StartedDay > 0;
            if (terminalDay > 0)
            {
                int historicalStart = hasStarted ? task.StartedDay : terminalDay;
                int historicalEnd = task.CompletedDay > 0 ? task.CompletedDay : terminalDay;
                return new GanttBarProjection(historicalStart, historicalEnd + 1,
                    task.Completion, hasStarted ? 1f : 0f);
            }
            int start = task.StartedDay > 0
                ? task.StartedDay
                : estimate != null && estimate.StartDay > 0 ? estimate.StartDay : Math.Max(1, today);
            int end = task.CompletedDay > 0
                ? task.CompletedDay + 1
                : estimate != null && estimate.CompletionDay >= start
                    ? estimate.CompletionDay + 1
                    : (hasStarted ? Math.Max(start, today) : start) +
                      Math.Max(1, (int)Math.Ceiling(task.RemainingWork));
            if (hasStarted && task.CompletedDay <= 0)
                end = Math.Max(end, Math.Max(start + 1, today + 1));
            float elapsed = task.CompletedDay > 0
                ? 1f
                : hasStarted
                    ? (Math.Min(today + 1, end) - start) / (float)Math.Max(1, end - start)
                    : 0f;
            return new GanttBarProjection(start, end, task.Completion, elapsed);
        }

        public static string WorkDeadlineLabel(WorkGroup work, int calendarOffset)
        {
            if (work == null) return string.Empty;
            if (work.Id == MilestoneSimulation.PlanningWorkId) return "상시";
            if (work.PortfolioTarget) return "목표 " + GameCalendar.Date(work.SoftDeadline, calendarOffset);
            return GameCalendar.Date(work.HardDeadline, calendarOffset);
        }

        public static void ProjectCounts(MilestoneSimulation game, TaskScheduleEstimate[] schedule,
            out int green, out int yellow, out int red)
        {
            green = yellow = red = 0;
            foreach (WorkGroup work in game.Groups)
            {
                if (!work.HasDeliverable || IsTerminalWork(work.State) || !game.IsWorkVisible(work)) continue;
                int end = 0;
                bool unstaffed = false;
                foreach (WorkTask task in game.Tasks)
                {
                    if (task.GroupId != work.Id || !task.Required || task.State == TaskState.Complete) continue;
                    TaskScheduleEstimate estimate = MilestoneSimulation.FindPriorityEstimate(schedule, schedule.Length, task.Id);
                    if (estimate == null || estimate.WorkerIndex < 0) { unstaffed = true; break; }
                    end = Math.Max(end, estimate.CompletionDay);
                }
                if (unstaffed || end == 0 || (!work.PortfolioTarget && end > work.HardDeadline)) red++;
                else if (end > work.SoftDeadline - 3) yellow++;
                else green++;
            }
        }

        public static DashboardProjection Dashboard(MilestoneSimulation game)
        {
            if (game == null) throw new ArgumentNullException(nameof(game));

            TaskScheduleEstimate[] estimates = game.BuildPrioritySchedule();
            float requiredWork = 0f;
            float completedWork = 0f;
            int incomplete = 0;
            int delayed = 0;
            var activeCrew = new bool[game.Crew.Count];

            foreach (WorkTask task in game.Tasks)
            {
                WorkGroup group = game.Groups.FirstOrDefault(item => item.Id == task.GroupId);
                bool planningTask = MilestoneSimulation.IsPlanningPipelineTask(task);
                if (group == null || !game.IsWorkVisible(group) || task.State == TaskState.Failed ||
                    !task.Required && !planningTask) continue;

                if (planningTask)
                {
                    if (task.AssignedCharacter >= 0 && task.AssignedCharacter < activeCrew.Length)
                        activeCrew[task.AssignedCharacter] = true;
                    continue;
                }

                requiredWork += Math.Max(0f, task.EffectiveRequiredWork);
                float quality = task.State == TaskState.Complete
                    ? 1f - Math.Max(0f, Math.Min(1f, task.ForcedCompletionPenalty))
                    : 1f;
                completedWork += Math.Min(Math.Max(0f, task.Progress),
                    Math.Max(0f, task.EffectiveRequiredWork)) * quality;
                if (task.State != TaskState.Complete)
                {
                    incomplete++;
                    TaskScheduleEstimate estimate = estimates.FirstOrDefault(item =>
                        item != null && item.TaskId == task.Id);
                    int completionDay = estimate == null ? game.Day : estimate.CompletionDay;
                    if (!group.PortfolioTarget && completionDay > task.Deadline) delayed++;
                }
                if (task.AssignedCharacter >= 0 && task.AssignedCharacter < activeCrew.Length &&
                    task.State != TaskState.Complete)
                    activeCrew[task.AssignedCharacter] = true;
            }

            int active = 0;
            for (int index = 0; index < activeCrew.Length; index++)
                if (activeCrew[index]) active++;
            int totalCrew = game.Crew.Count;
            int earned = game.Groups.Where(group => group.RewardClaimed)
                .Sum(group => Math.Max(0, group.RewardCredits));
            int pipeline = game.Groups.Where(group => game.IsWorkVisible(group) &&
                    group.State != WorkState.Complete && group.State != WorkState.Failed)
                .Sum(group => Math.Max(0, group.RewardCredits));
            int payroll = game.TotalPayroll();

            return new DashboardProjection
            {
                ProgressPercent = requiredWork <= 0f ? 0 :
                    Math.Max(0, Math.Min(100, (int)(completedWork * 100f / requiredWork + .5f))),
                DelayRatePercent = incomplete == 0 ? 0 :
                    Math.Max(0, Math.Min(100, delayed * 100 / incomplete)),
                DelayedTaskCount = delayed,
                IncompleteTaskCount = incomplete,
                EarnedRevenue = earned,
                PipelineRevenue = pipeline,
                ForecastCost = payroll,
                ForecastProfit = pipeline - payroll,
                ActiveCrew = active,
                AvailableCrew = game.Crew.Count(member => member.Available),
                TotalCrew = totalCrew,
                UtilizationPercent = totalCrew == 0 ? 0 : active * 100 / totalCrew,
                StaffingGapCount = game.StaffingGapCount()
            };
        }
    }
}
