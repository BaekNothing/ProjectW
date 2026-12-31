using NUnit.Framework;
using UnityEditor;
using UnityEngine.UIElements;

namespace ProjectW.MilestonePrototype.Tests
{
    public sealed class ProjectWUiProjectionTests
    {
        [Test]
        public void GanttClipsLeaveAndMergesActualDaysWithRemainingAbsence()
        {
            var bar = new Button();
            var task = new WorkTask();
            var worker = new CrewMember { PlannedLeaveStartDay = 11 };
            var span = new GanttBarProjection(10, 15, .4f, .5f);
            ProjectWUiController.AddGanttAbsences(bar, span, task, worker, 10, 3);
            Assert.That(bar.childCount, Is.EqualTo(1));
            Assert.That(bar[0].style.left.value.value, Is.EqualTo(58f));
            Assert.That(bar[0].style.width.value.value, Is.EqualTo(192f));
            Assert.That(bar[0].Q<Label>().text, Is.EqualTo("휴가"));
            Assert.That(bar[0].pickingMode, Is.EqualTo(PickingMode.Ignore));
            bar.Clear();
            worker.PlannedLeaveStartDay = 15;
            ProjectWUiController.AddGanttAbsences(bar, span, task, worker, 10, 3);
            Assert.That(bar.childCount, Is.Zero);

            task.Records = new System.Collections.Generic.List<TaskRecord>
            {
                new TaskRecord { Day = 10, Kind = RecordKind.Absence, Text = "병가" }
            };
            worker.ActiveAbsenceKind = PersonnelRequestKind.Illness;
            worker.PersonalLeaveDays = 1;
            ProjectWUiController.AddGanttAbsences(bar, span, task, worker, 11, 3);
            Assert.That(bar.childCount, Is.EqualTo(1));
            Assert.That(bar[0].style.left.value.value, Is.Zero);
            Assert.That(bar[0].style.width.value.value, Is.EqualTo(122f));
            Assert.That(bar[0].Q<Label>().text, Is.EqualTo("병가"));
            bar.Clear();
            worker.PersonalLeaveDays = 0;
            worker.InjuryDays = 4;
            ProjectWUiController.AddGanttAbsences(bar, span, task, worker, 13, 3);
            Assert.That(bar.childCount, Is.EqualTo(2));
            Assert.That(bar[1].style.width.value.value, Is.EqualTo(122f));
            Assert.That(bar[1].Q<Label>().text, Is.EqualTo("부상"));
        }

        [UnityEngine.TestTools.UnityTest]
        public System.Collections.IEnumerator StudioPaletteKeepsPrimaryActionsLegibleAcrossThemes()
        {
            var tree = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(
                "Assets/MilestonePrototype/RemoteAssets/UI/StudioUI/ProjectWRoot.uxml").CloneTree();
            var root = tree.Q<VisualElement>("app-root");
            var action = root.Q<Button>("next-day-button");
            Assert.That(action.ClassListContains("button-primary"), Is.True);
            if (UnityEngine.SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
                yield break;

            var window = UnityEngine.ScriptableObject.CreateInstance<PopupTestWindow>();
            try
            {
                window.ShowUtility();
                window.rootVisualElement.Add(tree);
                var copy = new Label("업무 일정");
                copy.AddToClassList("body");
                root.Add(copy);
                yield return null;
                yield return null;
                Assert.That(root.resolvedStyle.backgroundColor, Is.EqualTo(UnityEngine.Color.white));
                Assert.That(copy.resolvedStyle.color, Is.EqualTo(UnityEngine.Color.black));
                Assert.That(root.Q<VisualElement>(className: "topbar").resolvedStyle.backgroundColor,
                    Is.EqualTo(UnityEngine.Color.white));
                Assert.That(action.resolvedStyle.backgroundColor.g, Is.EqualTo(109f / 255f).Within(.005f));
                Assert.That(action.resolvedStyle.color, Is.EqualTo(UnityEngine.Color.white));

                root.RemoveFromClassList("theme-light");
                root.AddToClassList("theme-dark");
                yield return null;
                yield return null;
                Assert.That(root.resolvedStyle.backgroundColor.grayscale, Is.LessThan(.25f));
                Assert.That(copy.resolvedStyle.color.grayscale, Is.GreaterThan(.85f));
                Assert.That(action.resolvedStyle.color.grayscale, Is.LessThan(.25f));
            }
            finally { window.Close(); }
        }

        [UnityEngine.TestTools.UnityTest]
        public System.Collections.IEnumerator DeskMotionStartsVisibleAndSettlesWithReducedMotion()
        {
            var tree = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(
                "Assets/MilestonePrototype/RemoteAssets/UI/StudioUI/ProjectWRoot.uxml").CloneTree();
            var root = tree.Q<VisualElement>("app-root");
            Assert.That(root, Is.Not.Null);
            if (UnityEngine.SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
                yield break;

            var window = UnityEngine.ScriptableObject.CreateInstance<PopupTestWindow>();
            try
            {
                window.ShowUtility();
                window.rootVisualElement.Add(tree);
                var overlay = new VisualElement();
                overlay.AddToClassList("modal-overlay");
                overlay.AddToClassList("motion-modal-enter");
                var popup = ProjectWUiController.CreatePopupLayout("사업 기회", "", out _, out _);
                overlay.Add(popup);
                root.Add(overlay);
                var toast = new VisualElement();
                toast.AddToClassList("notification-toast-host");
                toast.AddToClassList("motion-toast-enter");
                root.Add(toast);
                var chip = new Button();
                chip.AddToClassList("gantt-outcome-chip");
                chip.AddToClassList("is-great");
                chip.AddToClassList("stamp-start");
                root.Add(chip);
                yield return null;
                yield return null;
                Assert.That(chip.resolvedStyle.opacity, Is.GreaterThan(.5f));
                Assert.That(chip.resolvedStyle.scale.value.x, Is.GreaterThan(1.3f));
                Assert.That(popup.resolvedStyle.scale.value.x, Is.LessThan(.9f));
                Assert.That(toast.resolvedStyle.translate.y, Is.LessThan(-30f));
                Assert.That(System.Linq.Enumerable.ElementAt(popup.resolvedStyle.transitionTimingFunction, 1).mode, Is.EqualTo(EasingMode.EaseOutBack));
                root.AddToClassList("reduce-motion");
                yield return null;
                yield return null;
                foreach (var element in new VisualElement[] { chip, popup, toast })
                {
                    Assert.That(element.resolvedStyle.opacity, Is.EqualTo(1f));
                    Assert.That(element.resolvedStyle.scale.value.x, Is.EqualTo(1f));
                    Assert.That(element.resolvedStyle.translate.y, Is.Zero);
                    Assert.That(System.Linq.Enumerable.First(element.resolvedStyle.transitionDuration).value, Is.Zero);
                }
            }
            finally { window.Close(); }
        }

        private sealed class PopupTestWindow : EditorWindow { }

        [UnityEngine.TestTools.UnityTest]
        public System.Collections.IEnumerator PopupButtonReleaseRequiresNewPressBeforeScrolling()
        {
            if (UnityEngine.SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
                yield break;
            var window = UnityEngine.ScriptableObject.CreateInstance<PopupTestWindow>();
            try
            {
                window.ShowUtility();
                var dialog = ProjectWUiController.CreatePopupLayout("Test", "", out var body, out _);
                window.rootVisualElement.Add(dialog);
                body.style.height = 120;
                int clicks = 0;
                int moves = 0;
                var button = new Button(() => clicks++);
                button.style.height = 50;
                button.RegisterCallback<PointerMoveEvent>(_ => moves++, TrickleDown.TrickleDown);
                body.Add(button);
                body.Add(new VisualElement { style = { height = 600 } });
                yield return null;
                yield return null;

                var touch = new UnityEngine.Touch { fingerId = 0, position = button.worldBound.center,
                    phase = UnityEngine.TouchPhase.Began };
                void Send(EventBase evt)
                {
                    using (evt)
                    {
                        evt.target = button;
                        button.SendEvent(evt);
                    }
                }
                Send(PointerDownEvent.GetPooled(touch, UnityEngine.EventModifiers.None));
                touch.phase = UnityEngine.TouchPhase.Ended;
                Send(PointerUpEvent.GetPooled(touch, UnityEngine.EventModifiers.None));
                Assert.That(clicks, Is.EqualTo(1));
                var offset = body.scrollOffset;
                touch.position += UnityEngine.Vector2.up * 80;
                touch.phase = UnityEngine.TouchPhase.Moved;
                Send(PointerMoveEvent.GetPooled(touch, UnityEngine.EventModifiers.None));
                Assert.That(moves, Is.Zero);
                Assert.That(body.scrollOffset, Is.EqualTo(offset));

                touch.position = button.worldBound.center;
                touch.phase = UnityEngine.TouchPhase.Began;
                Send(PointerDownEvent.GetPooled(touch, UnityEngine.EventModifiers.None));
                touch.phase = UnityEngine.TouchPhase.Moved;
                touch.position += UnityEngine.Vector2.up * 20;
                Send(PointerMoveEvent.GetPooled(touch, UnityEngine.EventModifiers.None));
                Assert.That(moves, Is.EqualTo(1));
                touch.phase = UnityEngine.TouchPhase.Canceled;
                Send(PointerCancelEvent.GetPooled(touch, UnityEngine.EventModifiers.None));
                touch.phase = UnityEngine.TouchPhase.Moved;
                Send(PointerMoveEvent.GetPooled(touch, UnityEngine.EventModifiers.None));
                Assert.That(moves, Is.EqualTo(1));
            }
            finally { window.Close(); }
        }

        [UnityEngine.TestTools.UnityTest]
        public System.Collections.IEnumerator PopupWrapsAndScrollsWithoutMovingActions()
        {
            var dialog = ProjectWUiController.CreatePopupLayout("사업 기회", "실시간 콘텐츠 기술 연구",
                out var body, out var footer);
            Assert.That(body.mode, Is.EqualTo(ScrollViewMode.Vertical));
            Assert.That(body.parent, Is.SameAs(dialog));
            Assert.That(footer.parent, Is.SameAs(dialog));
            Assert.That(dialog.IndexOf(footer), Is.GreaterThan(dialog.IndexOf(body)));
            if (UnityEngine.SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
                yield break; // EditorWindow needs a graphics device for layout and painting.

            var window = UnityEngine.ScriptableObject.CreateInstance<PopupTestWindow>();
            try
            {
                window.position = new UnityEngine.Rect(0, 0, 800, 800);
                window.ShowUtility();
                var root = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(
                    "Assets/MilestonePrototype/RemoteAssets/UI/StudioUI/ProjectWRoot.uxml").CloneTree();
                window.rootVisualElement.Add(root);
                dialog.style.width = 560;
                dialog.style.height = 420;
                dialog.style.flexShrink = 0;
                root.Q<VisualElement>("modal-host").Add(dialog);
                var label = new Label("내부 기획 · 게임 · 시장 수요 67 · 규모 1단계 · 예상 19일 · 요구 생산력 6 · 비용 15,000,000 WN · 보상 25,000,000 WN");
                label.AddToClassList("body");
                body.Add(label);
                for (int i = 0; i < 30; i++) body.Add(new Label("사업 상세 내용"));
                var button = new Button { text = "수락" };
                button.AddToClassList("ds-button");
                footer.Add(button);
                yield return null;
                yield return null;
                float wideHeight = label.layout.height;
                dialog.style.width = 340;
                yield return null;
                yield return null;
                Assert.That(label.layout.height, Is.GreaterThan(wideHeight));
                Assert.That(body.verticalScroller.resolvedStyle.visibility, Is.EqualTo(Visibility.Hidden));
                Assert.That(body.worldBound.yMax, Is.LessThanOrEqualTo(button.worldBound.yMin));
                float y = button.worldBound.y;
                body.scrollOffset = new UnityEngine.Vector2(0, 120);
                yield return null;
                Assert.That(body.scrollOffset.y, Is.GreaterThan(0));
                Assert.That(button.worldBound.y, Is.EqualTo(y).Within(1));
            }
            finally { window.Close(); }
        }

        [Test]
        public void DeskKeepsManagementTabsAndTimeControlsOutsideTheScrollingBody()
        {
            const string path = "Assets/MilestonePrototype/RemoteAssets/UI/StudioUI/ProjectWRoot.uxml";
            var template = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(path);
            Assert.That(template, Is.Not.Null);
            Assert.That(AssetDatabase.GetDependencies(path), Does.Contain(
                "Assets/MilestonePrototype/RemoteAssets/UI/StudioUI/studio-office.png"));
            var root = template.CloneTree();
            var scroll = root.Q<ScrollView>("page-scroll");
            var sheet = root.Q<VisualElement>(className: "desk-sheet");
            Assert.That(sheet.Contains(root.Q<VisualElement>("desk-tabs")), Is.True);
            Assert.That(scroll.Contains(root.Q<VisualElement>("desk-tabs")), Is.False);
            Assert.That(scroll.Contains(root.Q<VisualElement>("page-content")), Is.True);
            Assert.That(sheet.Contains(root.Q<Button>("next-day-button")), Is.False);
            Assert.That(root.Query<Button>(className: "nav-button").ToList().Count, Is.EqualTo(6),
                "The seventh entry (work history) is added during binding.");
        }

        [Test]
        public void DeskDeadlineIgnoresFinishedWorkAndNonContractTasks()
        {
            var game = new MilestoneSimulation();
            game.Groups.Clear();
            game.Groups.Add(new WorkGroup { CompanyOpportunityId = "old", HardDeadline = 1, State = WorkState.Complete });
            game.Groups.Add(new WorkGroup { CompanyOpportunityId = "lost", HardDeadline = 2, State = WorkState.Failed });
            game.Groups.Add(new WorkGroup { HardDeadline = 3 });
            Assert.That(ProjectWUiProjection.NearestCompanyWork(game), Is.Null);
            var nearest = new WorkGroup { CompanyOpportunityId = "due", HardDeadline = 6, State = WorkState.InProgress };
            game.Groups.Add(new WorkGroup { CompanyOpportunityId = "later", HardDeadline = 12 });
            game.Groups.Add(nearest);
            Assert.That(ProjectWUiProjection.NearestCompanyWork(game), Is.SameAs(nearest));
        }

        [TestCase(WorkState.Available, 0, true)]
        [TestCase(WorkState.InProgress, 1, true)]
        [TestCase(WorkState.Complete, 1, false)]
        [TestCase(WorkState.Complete, 2, true)]
        [TestCase(WorkState.Failed, 2, false)]
        [TestCase(WorkState.Failed, 3, true)]
        public void HistoryFilterSeparatesActiveCompletedAndFailed(WorkState state, int filter, bool matches)
        {
            Assert.That(ProjectWUiProjection.MatchesHistory(state, filter), Is.EqualTo(matches));
        }

        [Test]
        public void StakeholderPlanAppearsOnlyAfterPlanningStarts()
        {
            var request = new StakeholderRequestState();

            Assert.That(ProjectWUiProjection.IsStakeholderPlanVisible(request), Is.False);
            request.PlanningStarted = true;
            Assert.That(ProjectWUiProjection.IsStakeholderPlanVisible(request), Is.True);
            Assert.That(ProjectWUiProjection.IsStakeholderPlanVisible(null), Is.False);
        }

        [TestCase(1, 90, 1)]
        [TestCase(4, 90, 1)]
        [TestCase(20, 90, 17)]
        [TestCase(100, 90, 87)]
        public void TimelineStartsWithThreePastDaysAndStaysInPlanningRange(
            int today, int horizon, int expected)
        {
            Assert.That(ProjectWUiProjection.TimelineStartDay(today, horizon), Is.EqualTo(expected));
        }

        [TestCase(20, 0, 17)]
        [TestCase(20, 14, 14)]
        [TestCase(3, 1, 1)]
        public void ActiveHistoryStartsAtEarliestVisibleWorkOrThreeDaysBeforeToday(
            int today, int earliestStartedDay, int expected)
        {
            Assert.That(ProjectWUiProjection.ActiveHistoryStartDay(today, earliestStartedDay),
                Is.EqualTo(expected));
        }

        [TestCase(17, 20, 21)]
        [TestCase(4, 20, 34)]
        public void ActiveHistoryRangeKeepsForwardPlanningWindow(
            int startDay, int today, int expectedDays)
        {
            Assert.That(ProjectWUiProjection.ActiveHistoryDayCount(startDay, today),
                Is.EqualTo(expectedDays));
        }

        [TestCase(1200f, 560f, 320f)]
        [TestCase(620f, 560f, 30f)]
        [TestCase(300f, 560f, 8f)]
        public void PopupStartsCenteredAndClampsToViewportInset(
            float viewportSize, float popupSize, float expected)
        {
            Assert.That(ProjectWUiProjection.CenteredPopupOffset(viewportSize, popupSize),
                Is.EqualTo(expected));
        }

        [Test]
        public void CompletedTaskUsesRecordedHistoryInsteadOfMovingWithToday()
        {
            var task = new WorkTask
            {
                RequiredWork = 4f,
                Progress = 4f,
                StartedDay = 6,
                CompletedDay = 9,
                State = TaskState.Complete
            };

            GanttBarProjection projection = ProjectWUiProjection.Project(task, null, 30);

            Assert.That(projection.StartDay, Is.EqualTo(6));
            Assert.That(projection.EndDayExclusive, Is.EqualTo(10));
            Assert.That(projection.Progress01, Is.EqualTo(1f));
            Assert.That(projection.Elapsed01, Is.EqualTo(1f));
        }

        [TestCase(WorkState.InProgress, false, true)]
        [TestCase(WorkState.Complete, false, false)]
        [TestCase(WorkState.Failed, false, false)]
        [TestCase(WorkState.Complete, true, true)]
        [TestCase(WorkState.Failed, true, true)]
        public void ScheduleEndedWorkToggleFiltersTerminalStates(WorkState state, bool includeEnded, bool expected)
        {
            Assert.That(ProjectWUiProjection.MatchesSchedule(state, includeEnded), Is.EqualTo(expected));
        }

        [Test]
        public void FailedTaskHistoricalBarStopsAtTermination()
        {
            var task = new WorkTask { RequiredWork = 8f, Progress = 3f, StartedDay = 4, State = TaskState.Failed };

            GanttBarProjection projection = ProjectWUiProjection.Project(task, null, 30, 10);

            Assert.That(projection.StartDay, Is.EqualTo(4));
            Assert.That(projection.EndDayExclusive, Is.EqualTo(11));
            Assert.That(projection.Progress01, Is.EqualTo(.375f));
        }

        [Test]
        public void UnstartedTaskUsesPriorityScheduleProjection()
        {
            var task = new WorkTask { RequiredWork = 3f, Progress = 0f };
            var estimate = new TaskScheduleEstimate { StartDay = 12, CompletionDay = 15 };

            GanttBarProjection projection = ProjectWUiProjection.Project(task, estimate, 4);

            Assert.That(projection.StartDay, Is.EqualTo(12));
            Assert.That(projection.EndDayExclusive, Is.EqualTo(16));
            Assert.That(projection.Progress01, Is.Zero);
            Assert.That(projection.Elapsed01, Is.Zero);
        }

        [Test]
        public void ActiveTaskFillsThroughTodayAndExtendsForecastForRemainingWork()
        {
            var task = new WorkTask
            {
                RequiredWork = 10f,
                Progress = 1f,
                StartedDay = 1,
                State = TaskState.Active
            };
            var estimate = new TaskScheduleEstimate { StartDay = 2, CompletionDay = 10 };

            GanttBarProjection projection = ProjectWUiProjection.Project(task, estimate, 2);

            Assert.That(projection.StartDay, Is.EqualTo(1));
            Assert.That(projection.EndDayExclusive, Is.EqualTo(11));
            Assert.That(projection.Progress01, Is.EqualTo(.1f));
            Assert.That(projection.Elapsed01, Is.EqualTo(.2f));
        }

        [Test]
        public void ActiveTaskWithoutEstimateStillIncludesTodayBeforeRemainingForecast()
        {
            var task = new WorkTask
            {
                RequiredWork = 8f,
                Progress = 6f,
                StartedDay = 2,
                State = TaskState.Active
            };

            GanttBarProjection projection = ProjectWUiProjection.Project(task, null, 8);

            Assert.That(projection.StartDay, Is.EqualTo(2));
            Assert.That(projection.EndDayExclusive, Is.EqualTo(10));
            Assert.That(projection.Elapsed01, Is.EqualTo(.875f));
        }

        [TestCase(20, 0, "01/24")]
        [TestCase(20, -4, "01/20")]
        [TestCase(20, 345, "01/04")]
        public void DeadlineLabelUsesSessionCalendar(int deadline, int offset, string expected)
        {
            Assert.That(ProjectWUiProjection.WorkDeadlineLabel(
                new WorkGroup { HardDeadline = deadline }, offset), Is.EqualTo(expected));
        }

        [TestCase(1, 4f)]
        [TestCase(2, 2f)]
        [TestCase(4, 1f)]
        [TestCase(8, .5f)]
        public void SimulationSpeedUsesFourSecondBaseDay(int speed, float expectedSeconds)
        {
            Assert.That(ProjectWUiProjection.SecondsPerDay(speed), Is.EqualTo(expectedSeconds));
        }

        [TestCase(1, 1)]
        [TestCase(2, 2)]
        [TestCase(4, 4)]
        [TestCase(8, 8)]
        [TestCase(0, 1)]
        [TestCase(3, 1)]
        public void SavedSimulationSpeedRestoresSupportedValues(int savedSpeed, int expected)
        {
            Assert.That(ProjectWUiProjection.NormalizeSimulationSpeed(savedSpeed), Is.EqualTo(expected));
        }

        [TestCase(3.5f, 1, 8, .4375f)]
        [TestCase(.4375f, 8, 1, 3.5f)]
        [TestCase(1.5f, 2, 2, 1.5f)]
        [TestCase(30f, 1, 8, .5f)]
        public void ChangingSpeedPreservesOnlyCurrentDayProgress(float elapsed, int previousSpeed,
            int nextSpeed, float expected)
        {
            Assert.That(ProjectWUiProjection.RescaleDayElapsed(elapsed, previousSpeed, nextSpeed),
                Is.EqualTo(expected).Within(.0001f));
        }

        [TestCase(.1f, .1f)]
        [TestCase(2f, 2f)]
        [TestCase(30f, 0f)]
        [TestCase(-1f, 0f)]
        public void DayClockDiscardsInactiveFrameGaps(float elapsed, float expected)
        {
            Assert.That(ProjectWUiProjection.ActiveFrameElapsed(elapsed), Is.EqualTo(expected));
        }

        [TestCase(1, false, 2, false)]
        [TestCase(2, false, 4, false)]
        [TestCase(4, false, 8, false)]
        [TestCase(8, false, 8, true)]
        [TestCase(8, true, 1, false)]
        public void AutomaticButtonCyclesSpeedPauseAndResumeAtOne(
            int speed, bool paused, int expectedSpeed, bool expectedPaused)
        {
            int nextSpeed = ProjectWUiProjection.NextAutomaticSpeed(speed, paused, out bool nextPaused);

            Assert.That(nextSpeed, Is.EqualTo(expectedSpeed));
            Assert.That(nextPaused, Is.EqualTo(expectedPaused));
        }

        [TestCase(0f, 1, 0f)]
        [TestCase(2f, 1, .5f)]
        [TestCase(4f, 1, 1f)]
        [TestCase(30f, 8, 1f)]
        public void AutomaticDayProgressIsClampedToTheCurrentDay(
            float elapsedSeconds, int speed, float expected)
        {
            Assert.That(ProjectWUiProjection.DayProgress01(elapsedSeconds, speed),
                Is.EqualTo(expected));
        }

        [TestCase(true, false, false, false, true)]
        [TestCase(true, true, false, false, false)]
        [TestCase(true, false, true, false, false)]
        [TestCase(true, false, false, true, false)]
        [TestCase(false, false, false, false, false)]
        public void AutomaticTimeStopsForPausePopupLossOrAutoOff(
            bool automationEnabled, bool simulationPaused, bool popupVisible, bool isLost,
            bool expected)
        {
            Assert.That(ProjectWUiProjection.ShouldAdvanceAutomatically(
                automationEnabled, simulationPaused, popupVisible, isLost), Is.EqualTo(expected));
        }

        [Test]
        public void DashboardCombinesProgressDelayFinanceAndWorkforce()
        {
            var game = new MilestoneSimulation(TaskSystemDataLoader.Load(), 1);

            DashboardProjection dashboard = ProjectWUiProjection.Dashboard(game);

            Assert.That(dashboard.TotalCrew, Is.EqualTo(game.Crew.Count));
            Assert.That(dashboard.ProgressPercent, Is.InRange(0, 100));
            Assert.That(dashboard.DelayRatePercent, Is.InRange(0, 100));
            Assert.That(dashboard.ForecastCost, Is.EqualTo(game.TotalPayroll()));
            Assert.That(dashboard.ForecastProfit,
                Is.EqualTo(dashboard.PipelineRevenue - dashboard.ForecastCost));
        }
    }
}
