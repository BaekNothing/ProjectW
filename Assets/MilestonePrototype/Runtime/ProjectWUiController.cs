using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ProjectW.Contracts;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.AddressableAssets.ResourceLocators;
using UnityEngine.ResourceManagement.AsyncOperations;
using UnityEngine.UIElements;
using PointerType = UnityEngine.UIElements.PointerType;

namespace ProjectW.MilestonePrototype
{
    public sealed partial class ProjectWUiController : MonoBehaviour
    {
        private const string CampaignSaveKey = "projectw.campaign.v1";
        private const string UiThemeKey = "projectw.ui.theme.v1";
        private const string ReduceMotionKey = "projectw.ui.reduce-motion.v1";
        private const string TouchLayoutKey = "projectw.ui.large-touch.v1";
        private const int TimelineDays = 21;
        private const float DayWidth = 64f;
        private const int NotificationHistoryLimit = 50;
        private const float NotificationBannerSeconds = 6f;
        private const string AutomationKey = "projectw.simulation.automation.v1";
        private const string SimulationSpeedKey = "projectw.simulation.speed.v1";
        private const string SimulationPausedKey = "projectw.simulation.paused.v1";

        private UIDocument document;
        private bool usingFallbackUi;
        private PanelSettings panelSettings;
        private VisualElement root;
        private VisualElement appRoot;
        private VisualElement titleScreen;
        private VisualElement desktopScreen;
        private VisualElement pageContent;
        private VisualElement modalHost;
        private Label pageEyebrow;
        private Label pageTitle;
        private Label dayLabel;
        private Label resourceLabel;
        private Label settlementLabel;
        private Label commandHint;
        private Button nextDayButton;
        private Button skipEventButton;
        private Button historyNavigationButton;
        private Button notificationButton;
        private Button automationButton;
        private VisualElement nextDayProgressTrack;
        private VisualElement nextDayProgressFill;
        private VisualElement notificationPanel;
        private VisualElement notificationToastHost;
        private MilestoneSimulation game;
        private NotificationCenter notifications;
        private readonly List<string> knownMailIds = new List<string>();
        private string lastKnownSystemLog;
        private float motionReleaseAt = float.MaxValue;
        private float notificationPanelHideAt = float.MaxValue;
        private IPatchDiagnostics diagnostics;
        private string patchVersion;
        private VisualElement deskTabs;
        private ScrollView deskScroll;
        private string focusedTaskId;
        private MailEvent focusedLetter;
        private int historyFilter;
        private int settingsView;
        private string activePage = "overview";
        private string activeStakeholderRequestId;
        private bool darkTheme;
        private bool reduceMotion;
        private bool largeTouch;
        private bool notificationPanelClosing;
        private bool skipToNextEvent;
        private bool automationEnabled;
        private bool simulationPaused;
        private bool automaticPopupPaused;
        private bool showFormerCrew;
        private int selectedCrewIndex;
        private float crewTabOffset;
        private int popupSequence;
        private int simulationSpeed = 1;
        private float simulatedDayElapsed;
        private float lastAutomationUpdateAt;
        private int lastCountdownSecond = -1;
        private ScrollView ganttTimelineScroll;
        private bool ganttFollowsToday = true;
        private bool showEndedWorks;
        private float ganttVisibleDay = 1f;
        private int ganttRenderedStartDay = 1;
        private bool sheetDataLoading;
        private string sheetDataStatus = "시트 데이터를 아직 불러오지 않았습니다.";
        private readonly Dictionary<string, Texture2D> crewPortraitTextures =
            new Dictionary<string, Texture2D>();
        private bool crewPortraitAssetsLoaded;
        private bool patchCatalogLoaded;
        private Action markStartupHealthy;

        public void Initialize(string version, IPatchDiagnostics patchDiagnostics, string dataPath,
            Action markHealthy = null)
        {
            patchVersion = version;
            diagnostics = patchDiagnostics;
            markStartupHealthy = markHealthy;
            game = new MilestoneSimulation();
            if (ProjectWSaveStore.TryLoadCampaign(CampaignSaveKey, out CampaignSnapshot snapshot))
                game.Restore(snapshot);
            InitializeCompanyProfile();
            notifications = new NotificationCenter(NotificationHistoryLimit, NotificationBannerSeconds);
            ResetNotificationTracking();

            darkTheme = PlayerPrefs.GetInt(UiThemeKey, 0) == 1;
            reduceMotion = PlayerPrefs.GetInt(ReduceMotionKey, 0) == 1;
            largeTouch = PlayerPrefs.GetInt(TouchLayoutKey, 0) == 1;
            automationEnabled = game.IsCompany || PlayerPrefs.GetInt(AutomationKey, 1) == 1;
            game.SetAutomaticOperations(automationEnabled);
            simulationSpeed = ProjectWUiProjection.NormalizeSimulationSpeed(PlayerPrefs.GetInt(SimulationSpeedKey, 1));
            simulationPaused = PlayerPrefs.GetInt(SimulationPausedKey, 0) == 1;
            lastAutomationUpdateAt = Time.unscaledTime;
            StartCoroutine(InitializeUi(dataPath));
        }

        private IEnumerator InitializeUi(string dataPath)
        {
            yield return LoadPatchCatalog(dataPath);

            VisualTreeAsset template = null;
            if (patchCatalogLoaded)
            {
                AsyncOperationHandle<VisualTreeAsset> handle =
                    Addressables.LoadAssetAsync<VisualTreeAsset>(PatchableUiCatalog.RootAddress);
                yield return handle;
                if (handle.Status == AsyncOperationStatus.Succeeded) template = handle.Result;
                else Debug.LogWarning("Remote StudioUI failed to load; using the APK fallback UI.");
            }

            BuildDocument(template);
            BindShell();
            BuildNotificationUi();
            ShowTitle();
            markStartupHealthy?.Invoke();
            markStartupHealthy = null;
            yield return LoadCrewPortraitAssets();
        }

        private IEnumerator LoadPatchCatalog(string dataPath)
        {
#if !UNITY_EDITOR
            if (!string.IsNullOrWhiteSpace(dataPath) && Directory.Exists(dataPath))
            {
                string catalogPath = Directory.GetFiles(dataPath, "catalog*.bin").FirstOrDefault() ??
                                     Directory.GetFiles(dataPath, "catalog*.json").FirstOrDefault();
                if (!string.IsNullOrEmpty(catalogPath))
                {
                    Addressables.InternalIdTransformFunc = location =>
                    {
                        string internalId = location.InternalId;
                        int query = internalId.IndexOf('?');
                        if (query >= 0) internalId = internalId.Substring(0, query);
                        int slash = Math.Max(internalId.LastIndexOf('/'), internalId.LastIndexOf('\\'));
                        string localPath = Path.Combine(dataPath,
                            slash >= 0 ? internalId.Substring(slash + 1) : internalId);
                        return File.Exists(localPath) ? localPath : location.InternalId;
                    };

                    AsyncOperationHandle<IResourceLocator> initialization =
                        Addressables.InitializeAsync(false);
                    yield return initialization;
                    if (initialization.Status != AsyncOperationStatus.Succeeded)
                    {
                        Debug.LogWarning("Addressables initialization failed; APK fallbacks remain active.");
                        yield break;
                    }

                    Addressables.ClearResourceLocators();
                    AsyncOperationHandle<IResourceLocator> catalog =
                        Addressables.LoadContentCatalogAsync(catalogPath, false);
                    yield return catalog;
                    if (catalog.Status != AsyncOperationStatus.Succeeded)
                    {
                        Debug.LogWarning("Patch content catalog failed to load; APK fallbacks remain active.");
                        yield break;
                    }
                    patchCatalogLoaded = true;
                }
            }
#endif
            yield break;
        }

        private IEnumerator LoadCrewPortraitAssets()
        {
            var handles = new AsyncOperationHandle<Texture2D>[CrewPortraitCatalog.AssetCount];
            for (int index = 0; index < handles.Length; index++)
                handles[index] = Addressables.LoadAssetAsync<Texture2D>(
                    CrewPortraitCatalog.AddressForAsset(index));
            for (int index = 0; index < handles.Length; index++) yield return handles[index];

            bool complete = true;
            for (int index = 0; index < handles.Length; index++)
            {
                if (handles[index].Status != AsyncOperationStatus.Succeeded)
                {
                    complete = false;
                    continue;
                }
                crewPortraitTextures[CrewPortraitCatalog.AddressForAsset(index)] = handles[index].Result;
            }
            crewPortraitAssetsLoaded = complete;
            Debug.Log(complete
                ? "Layered office crew portraits loaded from the active content catalog."
                : "Some crew portrait layers failed; complete or text fallbacks remain active.");
            if (pageContent != null && desktopScreen != null &&
                desktopScreen.style.display == DisplayStyle.Flex &&
                (activePage == "crew" || activePage == "schedule")) Navigate(activePage);
        }

        private void BuildDocument(VisualTreeAsset template)
        {
            usingFallbackUi = template == null;
            if (usingFallbackUi)
                template = Resources.Load<VisualTreeAsset>(PatchableUiCatalog.FallbackResource);
            if (template == null)
                throw new InvalidOperationException("The patchable StudioUI and APK fallback UI are missing.");

            panelSettings = Resources.Load<PanelSettings>("StudioUI/ProjectWPanelSettings");
            if (panelSettings == null || panelSettings.themeStyleSheet == null)
                throw new InvalidOperationException(
                    "StudioUI/ProjectWPanelSettings.asset with a runtime theme is required.");

            var documentHost = new GameObject("StudioUI Document");
            documentHost.transform.SetParent(transform, false);
            documentHost.SetActive(false);
            document = documentHost.AddComponent<UIDocument>();
            document.panelSettings = panelSettings;
            document.sortingOrder = 100;
            document.visualTreeAsset = template;
            documentHost.SetActive(true);
            root = document.rootVisualElement;
            root.style.flexGrow = 1f;
            appRoot = root.Q<VisualElement>("app-root");
            if (appRoot == null) throw new InvalidOperationException("UI element 'app-root' is required.");
            appRoot.style.flexGrow = 1f;
            if (appRoot.parent != null) appRoot.parent.style.flexGrow = 1f;
            ApplyTheme();
            ApplyMotionPreference();
        }

        private void BindShell()
        {
            titleScreen = Require<VisualElement>("title-screen");
            desktopScreen = Require<VisualElement>("desktop-screen");
            pageContent = Require<VisualElement>("page-content");
            modalHost = Require<VisualElement>("modal-host");
            pageEyebrow = Require<Label>("page-eyebrow");
            pageTitle = Require<Label>("page-title");
            dayLabel = Require<Label>("day-label");
            resourceLabel = Require<Label>("resource-label");
            settlementLabel = desktopScreen.Q<Label>("settlement-label");
            BuildCashIndicator();
            commandHint = Require<Label>("command-hint");
            nextDayButton = Require<Button>("next-day-button");
            skipEventButton = ActionButton("□ 다음 이벤트까지", "secondary");
            BuildSimulationControls(nextDayButton.parent);

            Button startButton = Require<Button>("start-button");
            startButton.clicked += EnterDesktop;
            Require<Button>("title-options-button").clicked += ShowTitleOptions;
            BuildCompanyTitleActions();
            Require<Button>("theme-button").clicked += ToggleTheme;
            nextDayButton.clicked += HandleNextDayButton;
            AddPlanNavigation();
            deskTabs = root.Q<VisualElement>("desk-tabs");
            deskScroll = root.Q<VisualElement>("page-scroll") as ScrollView;
            AddBoilingLine(root.Q<VisualElement>(className: "desk-sheet"),
                BoilingLineMode.Frame, "boiling-line-frame", 1.35f, 1.6f);
            AddBoilingLine(root.Q<VisualElement>(className: "title-card"),
                BoilingLineMode.Frame, "boiling-line-title", 1.15f, 1.35f);
            AddBoilingLine(root.Q<VisualElement>(className: "topbar"),
                BoilingLineMode.Horizontal, "boiling-line-topbar", 0.85f, 1.3f);
            AddBoilingLine(Require<Button>("nav-mail").parent,
                BoilingLineMode.Vertical, "boiling-line-sidebar", 0.85f, 1.3f);
            AddBoilingLine(nextDayButton.parent,
                BoilingLineMode.Horizontal, "boiling-line-command", 0.85f, 1.3f);
            skipEventButton.clicked += () =>
            {
                skipToNextEvent = !skipToNextEvent;
                RefreshChrome();
            };

            foreach (Button button in root.Query<Button>(className: "nav-button").ToList())
            {
                if (button == historyNavigationButton) continue;
                string destination = button.name.Replace("nav-", string.Empty);
                button.clicked += () => Navigate(destination);
            }
            historyNavigationButton.clicked += () => Navigate("history");
            appRoot.RegisterCallback<GeometryChangedEvent>(_ => ApplyViewport());
            ApplyViewport();
        }

        private void ApplyViewport()
        {
            float width = appRoot.resolvedStyle.width;
            float height = appRoot.resolvedStyle.height;
            if (!(width > 0 && height > 0)) return;
            appRoot.EnableInClassList("compact", width < 1280);
            appRoot.EnableInClassList("top-navigation", width < 960 || height < 480);
            appRoot.EnableInClassList("narrow", width < 540 || (width < 600 && height >= 480));
            appRoot.EnableInClassList("short", height < 640);
            appRoot.EnableInClassList("large-touch", largeTouch);
            if (notificationPanel != null)
                notificationPanel.style.maxHeight = Math.Min(520f, Math.Max(1f, height - 96f));
        }

        private Button TouchLayoutButton()
        {
            string Caption() => largeTouch ? "큰 터치 버튼 · 켜짐" : "큰 터치 버튼 · 꺼짐";
            var button = ActionButton(Caption(), "secondary");
            button.clicked += () =>
            {
                largeTouch = !largeTouch;
                PlayerPrefs.SetInt(TouchLayoutKey, largeTouch ? 1 : 0);
                PlayerPrefs.Save();
                ApplyViewport();
                button.text = Caption();
            };
            return button;
        }

        private void BuildSimulationControls(VisualElement commandBar)
        {
            VisualElement commandCopy = commandHint.parent;
            automationButton = ActionButton(string.Empty, "secondary");
            automationButton.clicked += ToggleAutomation;
            nextDayProgressTrack = Box("progress-track");
            nextDayProgressFill = Box("progress-fill");
            nextDayProgressTrack.Add(nextDayProgressFill);
            nextDayButton.Add(nextDayProgressTrack);

            commandBar.Clear();
            commandBar.Add(commandCopy);
            if (!game.IsCompany) { commandBar.Add(skipEventButton); commandBar.Add(automationButton); }
            else BuildCompanySpeedMenu(commandBar);
            commandBar.Add(nextDayButton);
            RefreshSimulationControls();
        }

        private bool OnSchedule => activePage == "schedule";

        private void HandleNextDayButton()
        {
            if (!OnSchedule) { Navigate("schedule"); return; }
            if (game.IsCompany) { ToggleCompanySpeedMenu(); return; }
            if (!automationEnabled)
            {
                AdvanceDay();
                return;
            }

            int nextSpeed = ProjectWUiProjection.NextAutomaticSpeed(
                simulationSpeed, simulationPaused, out bool nextPaused);
            ChangeSimulationSpeed(nextSpeed, nextPaused);
            RefreshSimulationControls();
            RefreshChrome();
        }

        private void ChangeSimulationSpeed(int speed, bool paused)
        {
            simulatedDayElapsed = ProjectWUiProjection.RescaleDayElapsed(simulatedDayElapsed, simulationSpeed, speed);
            simulationSpeed = speed;
            simulationPaused = paused;
            SaveSimulationSpeed();
            lastCountdownSecond = -1;
            lastAutomationUpdateAt = Time.unscaledTime;
        }

        private void SaveSimulationSpeed()
        {
            PlayerPrefs.SetInt(SimulationSpeedKey, simulationSpeed);
            PlayerPrefs.SetInt(SimulationPausedKey, simulationPaused ? 1 : 0);
            PlayerPrefs.Save();
        }

        private void ToggleAutomation()
        {
            automationEnabled = !automationEnabled;
            simulationPaused = false;
            simulationSpeed = 1;
            simulatedDayElapsed = 0f;
            lastCountdownSecond = -1;
            lastAutomationUpdateAt = Time.unscaledTime;
            PlayerPrefs.SetInt(AutomationKey, automationEnabled ? 1 : 0);
            SaveSimulationSpeed();
            game.SetAutomaticOperations(automationEnabled);
            if (automationEnabled) game.ResolveAutomaticDecisions();
            RefreshSimulationControls();
            RefreshChrome();
        }

        private void RefreshSimulationControls()
        {
            if (automationButton == null) return;
            automationButton.text = automationEnabled ? "☑ AUTO" : "□ AUTO";
            automationButton.EnableInClassList("is-selected", automationEnabled);
            nextDayProgressTrack.style.display = automationEnabled
                ? DisplayStyle.Flex
                : DisplayStyle.None;
        }

        private void AddPlanNavigation()
        {
            Button overview = Require<Button>("nav-overview");
            Button schedule = Require<Button>("nav-schedule");
            Button crew = Require<Button>("nav-crew");
            Button mail = Require<Button>("nav-mail");
            Button codex = Require<Button>("nav-codex");
            Button settings = Require<Button>("nav-settings");
            VisualElement sidebar = mail.parent;
            Label label = sidebar.Q<Label>(className: "sidebar-label");
            VisualElement spacer = sidebar.Q<VisualElement>(className: "sidebar-spacer");
            VisualElement note = sidebar.Q<VisualElement>(className: "sidebar-note");
            historyNavigationButton = new Button { text = "작업 기록" };
            historyNavigationButton.AddToClassList("nav-button");

            if (game.IsCompany)
            {
                overview.text = "경영관리";
                schedule.text = "업무 일정";
                crew.text = "인사 · 조직";
                historyNavigationButton.text = "업무 기록";
                codex.text = "시장 · 기회";
                if (label != null) label.text = "MANAGEMENT";
                Label noteTitle = note?.Q<Label>(className: "eyebrow");
                Label noteBody = note?.Q<Label>(className: "sidebar-note-text");
                if (noteTitle != null) noteTitle.text = "OPERATING MODEL";
                if (noteBody != null) noteBody.text = "경영 현황을 확인하고 업무 일정에서 실행을 관리합니다.";
            }

            sidebar.Clear();
            if (label != null) sidebar.Add(label);
            sidebar.Add(overview);
            sidebar.Add(schedule);
            sidebar.Add(crew);
            sidebar.Add(historyNavigationButton);
            sidebar.Add(mail);
            sidebar.Add(codex);
            if (spacer != null) sidebar.Add(spacer);
            sidebar.Add(settings);
            if (note != null) sidebar.Add(note);
        }

        private void BuildNotificationUi()
        {
            notificationButton = ActionButton("알림 0", "secondary");
            notificationButton.clicked += ToggleNotificationHistory;
            Require<Button>("theme-button").parent.Add(notificationButton);

            notificationToastHost = Box("notification-toast-host");
            notificationToastHost.style.position = Position.Absolute;
            notificationToastHost.style.right = 22f;
            notificationToastHost.style.top = 80f;
            notificationToastHost.style.width = 420f;
            desktopScreen.Add(notificationToastHost);

            notificationPanel = Box("section-card");
            AddBoilingLine(notificationPanel, BoilingLineMode.Frame,
                "boiling-line-frame", 1.4f, 1.65f);
            notificationPanel.AddToClassList("notification-panel");
            notificationPanel.style.position = Position.Absolute;
            notificationPanel.style.right = 18f;
            notificationPanel.style.top = 80f;
            notificationPanel.style.width = 420f;
            notificationPanel.style.maxHeight = 520f;
            notificationPanel.style.display = DisplayStyle.None;
            desktopScreen.Add(notificationPanel);
            RefreshNotificationUi();
        }

        private void ToggleNotificationHistory()
        {
            bool show = notificationPanel.style.display == DisplayStyle.None || notificationPanelClosing;
            if (show)
            {
                notificationPanelClosing = false;
                notificationPanelHideAt = float.MaxValue;
                notificationPanel.RemoveFromClassList("motion-panel-exit");
                notificationPanel.style.display = DisplayStyle.Flex;
                RebuildNotificationHistory();
                QueueEntrance(notificationPanel, "motion-panel-enter");
                return;
            }

            if (reduceMotion)
            {
                notificationPanel.style.display = DisplayStyle.None;
                return;
            }

            notificationPanelClosing = true;
            notificationPanel.AddToClassList("motion-panel-exit");
            notificationPanelHideAt = Time.unscaledTime + 0.11f;
        }

        private void RebuildNotificationHistory()
        {
            notificationPanel.Clear();
            AddBoilingLine(notificationPanel, BoilingLineMode.Frame,
                "boiling-line-frame", 0.95f, 1.25f);
            var header = Box("page-toolbar");
            header.Add(Text($"알림 이력 · {notifications.Count}", "section-title"));
            Button clear = ActionButton("모두 지우기", "secondary");
            clear.SetEnabled(notifications.Count > 0);
            clear.clicked += () =>
            {
                ShowNotificationClearConfirmation();
            };
            header.Add(clear);
            notificationPanel.Add(header);

            var scroll = CreatePopupScroll();
            scroll.AddToClassList("notification-history-body");
            scroll.style.flexGrow = 1f;
            if (notifications.Count == 0) scroll.Add(Empty("아직 도착한 알림이 없습니다."));
            for (int index = 0; index < notifications.Count; index++)
            {
                NotificationEntry entry = notifications.Get(index);
                NotificationEntry selectedEntry = entry;
                scroll.Add(CompactListRow(entry.Title, entry.Category == "활동" ? string.Empty : $"{game.Date(entry.Day)}",
                    entry.Important ? "!!중요!!" : entry.Category,
                    entry.Important ? "error" : "neutral",
                    () => ShowNotificationDetailPopup(selectedEntry)));
            }
            notificationPanel.Add(scroll);
        }

        private void ShowNotificationDetailPopup(NotificationEntry entry)
        {
            var overlay = Box("modal-overlay");
            var dialog = CreatePopupLayout(entry.Category == "활동" ? "운영 알림" : entry.Title, $"{game.Date(entry.Day)} · {entry.Category}",
                out ScrollView scroll, out VisualElement footer);
            if (entry.Important) scroll.Add(Badge("!!중요!!", "error"));
            scroll.Add(Text(entry.Message, "body"));
            Button close = ActionButton("닫기", "primary");
            close.clicked += () => ClosePopup(overlay);
            footer.Add(close);
            ShowFloatingPopup(overlay, dialog);
        }

        private void ResetNotificationTracking()
        {
            motion.Reset(game.Day, game.Resources);
            HideBanner(true);
            if (cashDelta != null) cashDelta.style.display = DisplayStyle.None;
            knownMailIds.Clear();
            foreach (MailEvent mail in game.Mail)
                if (mail.ArrivalDay <= game.Day) knownMailIds.Add(mail.Id);
            lastKnownSystemLog = game.SystemLog.Count == 0
                ? null
                : game.SystemLog[game.SystemLog.Count - 1];
        }

        private void CaptureNotifications()
        {
            float now = Time.unscaledTime;
            bool added = false;
            foreach (MailEvent mail in game.Mail)
            {
                if (mail.ArrivalDay > game.Day || knownMailIds.Contains(mail.Id)) continue;
                knownMailIds.Add(mail.Id);
                if (game.IsWeeklyFieldIncidentMail(mail) || !game.IsMailVisibleInInbox(mail)) continue;
                bool important = NotificationCenter.ShowMailCard(mail);
                notifications.Add("메일", mail.Subject, mail.Body, game.Day, now, important);
                if (important) motion.QueueAlert();
                added = true;
            }

            int firstNewLog = 0;
            if (!string.IsNullOrEmpty(lastKnownSystemLog))
            {
                int lastKnownIndex = game.SystemLog.LastIndexOf(lastKnownSystemLog);
                firstNewLog = lastKnownIndex >= 0 ? lastKnownIndex + 1 : 0;
            }
            for (int index = firstNewLog; index < game.SystemLog.Count; index++)
            {
                string log = game.SystemLog[index];
                bool annualNotice = NotificationCenter.IsAnnualLeaveNotice(log);
                if (!annualNotice && !NotificationCenter.IsImportantActivityLog(log)) continue;
                bool important = NotificationCenter.ShowActivityCard(log);
                notifications.Add("활동", log, log, game.Day, now, important || annualNotice, important);
                if (important) motion.QueueAlert();
                else if (annualNotice) motion.QueueNotice();
                added = true;
            }
            lastKnownSystemLog = game.SystemLog.Count == 0
                ? null
                : game.SystemLog[game.SystemLog.Count - 1];

            if (added) RefreshNotificationUi();
        }

        private void RefreshNotificationUi()
        {
            notificationButton.text = $"알림 {notifications.Count}";
            if (notifications.Count == 0)
            {
                motion.ClearAlerts();
                HideBanner(true);
            }
            if (notificationPanel.style.display == DisplayStyle.Flex) RebuildNotificationHistory();
        }

        private T Require<T>(string elementName) where T : VisualElement
        {
            T element = root.Q<T>(elementName);
            if (element == null) throw new InvalidOperationException($"UI element '{elementName}' is required.");
            return element;
        }

        private void ShowTitle()
        {
            titleScreen.style.display = DisplayStyle.Flex;
            desktopScreen.style.display = DisplayStyle.None;
            modalHost.Clear();
        }

        private void EnterDesktop()
        {
            titleScreen.style.display = DisplayStyle.None;
            desktopScreen.style.display = DisplayStyle.Flex;
            Navigate(activePage);
            lastAutomationUpdateAt = Time.unscaledTime;
        }

        private void Navigate(string page)
        {
            CaptureGanttPosition();
            if (deskScroll != null && activePage != page)
                deskScroll.scrollOffset = new Vector2(0f, 0f);
            if (activePage != page)
            {
                lastAutomationUpdateAt = Time.unscaledTime;
                if (companySpeedMenu != null) companySpeedMenu.style.display = DisplayStyle.None;
            }
            activePage = page;
            if (deskTabs != null)
            {
                deskTabs.Clear();
                bool management = game.IsCompany && page == "overview";
                deskTabs.style.display = management ? DisplayStyle.Flex : DisplayStyle.None;
                root.Q<VisualElement>(className: "page-header").EnableInClassList("has-section-tabs", management);
            }
            int unread = game.UnreadMailCount();
            Require<Button>("nav-mail").text = unread > 0 ? $"메일  {unread}" : "메일";
            foreach (Button button in root.Query<Button>(className: "nav-button").ToList())
                button.EnableInClassList("is-selected",
                    button == historyNavigationButton ? page == "history" :
                    button.name == "nav-" + page);

            candidateChip = stampingChip = null;
            candidateResult = TaskOutcome.None;
            burst = deadlinePen = null;
            highlightedWork = null;
            pageContent.Clear();
            TaskScheduleEstimate[] schedule = null;
            switch (page)
            {
                case "overview": BuildOverview(); break;
                case "crew": BuildCrew(); break;
                case "history": BuildHistory(); break;
                case "mail": BuildMail(); break;
                case "codex":
                    if (game.IsCompany) BuildCompanyOpportunities();
                    else BuildCodex();
                    break;
                case "settings": BuildSettings(); break;
                default:
                    schedule = game.BuildPrioritySchedule();
                    BuildSchedule(schedule);
                    break;
            }
            var counts = desktopScreen.Q<VisualElement>("project-counts");
            if (counts != null)
            {
                counts.style.display = game.IsCompany ? DisplayStyle.Flex : DisplayStyle.None;
                if (game.IsCompany)
                {
                    ProjectWUiProjection.ProjectCounts(game, schedule ?? game.BuildPrioritySchedule(),
                        out int green, out int yellow, out int red);
                    counts.Q<Label>("project-green").text = green.ToString();
                    counts.Q<Label>("project-yellow").text = yellow.ToString();
                    counts.Q<Label>("project-red").text = red.ToString();
                }
            }
            RefreshChrome();
            ShowBlockingModalIfNeeded();
            FinishDeskPage();
        }

        private void RefreshChrome()
        {
            bool popupPaused = automationEnabled && HasOpenPopup();
            dayLabel.text = game.IsCompanyHoliday(game.Day) ? game.Date(game.Day) + " · 전사 휴일" :
                $"{game.Date(game.Day)} · {MilestoneSimulation.WeekdayName(game.CurrentWeekday)}요일";
            resourceLabel.text = game.IsCompany ? MilestoneSimulation.Woon(game.Resources) : $"RESOURCES  {game.Resources:N0}";
            if (settlementLabel != null)
            {
                settlementLabel.style.display = game.IsCompany ? DisplayStyle.Flex : DisplayStyle.None;
                if (game.IsCompany)
                {
                    int delta = game.NextSettlement().SettlementDelta;
                    string sign = delta > 0 ? "+" : "";
                    string crisis = game.CrisisSummary();
                    settlementLabel.EnableInClassList("is-deficit", delta < 0 || crisis.Length > 0);
                    settlementLabel.text = crisis.Length > 0 ? crisis : $"{game.Date(game.NextPayrollDay)} 예상 {sign}{MilestoneSimulation.Woon(delta)} · {game.CashRunway()}";
                }
            }
            nextDayButton.SetEnabled(!game.IsLost && !popupPaused &&
                (automationEnabled || game.CanAdvanceDay));
            nextDayButton.text = !OnSchedule ? "일정으로 →" : automationEnabled
                ? simulationPaused || popupPaused ? "일시정지" : $"{simulationSpeed}×"
                : !game.CanAdvanceDay
                    ? "결정 필요"
                    : skipToNextEvent
                        ? $"{game.Date(game.NextEventDay)}까지  →"
                        : "다음날로  →";
            float remaining = Math.Max(0f,
                ProjectWUiProjection.SecondsPerDay(simulationSpeed) - simulatedDayElapsed);
            commandHint.text = popupPaused
                ? "팝업 확인 중 · 자동 진행 일시정지"
                : !OnSchedule
                ? "시간 정지 · 업무 일정 화면에서만 날짜가 진행됩니다."
                : automationEnabled && simulationPaused
                ? "자동 진행 일시정지 · 배속을 선택하면 재개합니다."
                : !game.CanAdvanceDay
                    ? "미결정 항목을 처리하면 시간 진행을 재개합니다."
                    : automationEnabled
                        ? $"다음 날까지 {remaining:0}초 · {simulationSpeed}× · 자동 배치"
                        : skipToNextEvent
                            ? $"수동 진행 · {game.NextEventSummary} {game.Date(game.NextEventDay)}까지"
                            : "수동 진행 · 다음날로 버튼을 누르면 하루가 진행됩니다.";
            skipEventButton.text = skipToNextEvent
                ? $"☑ 다음 이벤트까지 · {game.NextEventSummary} {game.Date(game.NextEventDay)}"
                : "□ 다음 이벤트까지";
            skipEventButton.EnableInClassList("is-selected", skipToNextEvent);
            skipEventButton.SetEnabled(!automationEnabled && !game.IsLost);
            UpdateNextDayProgress();
        }

        private void UpdateNextDayProgress()
        {
            if (nextDayProgressTrack == null || nextDayProgressFill == null) return;
            nextDayProgressTrack.style.display = automationEnabled
                ? DisplayStyle.Flex
                : DisplayStyle.None;
            nextDayProgressFill.style.width = Length.Percent(
                ProjectWUiProjection.DayProgress01(simulatedDayElapsed, simulationSpeed) * 100f);
        }

        private void BuildOverview()
        {
            if (game.IsCompany) { BuildCompanyOverview(); return; }
            SetPageHeader("LIVE OPERATIONS", "프로젝트 대시보드");
            DashboardProjection dashboard = ProjectWUiProjection.Dashboard(game);
            var grid = Box("metric-grid");
            grid.Add(Metric("전체 작업 진척률", $"{dashboard.ProgressPercent}%", "PROGRESS"));
            grid.Add(Metric($"지연 예상 {dashboard.DelayedTaskCount}건", $"{dashboard.DelayRatePercent}%", "DELAY RATE"));
            grid.Add(Metric("완료 수익 / 예정", $"{dashboard.EarnedRevenue} / {dashboard.PipelineRevenue}", "REVENUE"));
            grid.Add(Metric($"{game.Date(game.NextPayrollDay)} 지급", dashboard.ForecastCost.ToString(), "PAYROLL COST"));
            grid.Add(Metric("가동 / 전체 인원", $"{dashboard.ActiveCrew} / {dashboard.TotalCrew}", "WORKFORCE"));
            grid.Add(Metric("예상 손익", Signed(dashboard.ForecastProfit), "FORECAST"));
            WorkTask planning = game.PlanningTask;
            CrewMember planner = game.ActivePlanner;
            grid.Add(Metric("일거리 생산",
                planning == null ? "0%" : $"{planning.Completion * 100f:0}%",
                planner == null
                    ? "기획 담당 필요"
                    : $"{planner.Name} · 후보 {game.ReadyMadeProposals.Count}건"));
            pageContent.Add(grid);

            var panels = Box("card-grid");
            var health = Section("운영 상태", "핵심 KPI를 같은 0–100 축에서 비교합니다.");
            health.Add(DashboardBar("진척률", dashboard.ProgressPercent,
                $"{dashboard.ProgressPercent}%", "success"));
            health.Add(DashboardBar("지연율", dashboard.DelayRatePercent,
                $"{dashboard.DelayedTaskCount}/{dashboard.IncompleteTaskCount}건", "warning"));
            health.Add(DashboardBar("인력 가동률", dashboard.UtilizationPercent,
                $"{dashboard.ActiveCrew}/{dashboard.TotalCrew}명", "accent"));
            health.Add(DashboardBar("가용 인력", dashboard.TotalCrew == 0 ? 0 :
                dashboard.AvailableCrew * 100 / dashboard.TotalCrew,
                $"{dashboard.AvailableCrew}명", "neutral"));
            panels.Add(health);

            var finance = Section("수익과 비용", "진행 중 Work 보상과 다음 정기 급여를 비교합니다.");
            int financeMax = Math.Max(1, Math.Max(dashboard.PipelineRevenue, dashboard.ForecastCost));
            finance.Add(DashboardBar("예정 수익", dashboard.PipelineRevenue * 100 / financeMax,
                dashboard.PipelineRevenue.ToString(), "success"));
            finance.Add(DashboardBar("예정 비용", dashboard.ForecastCost * 100 / financeMax,
                dashboard.ForecastCost.ToString(), "error"));
            finance.Add(Text($"순예상 {Signed(dashboard.ForecastProfit)} · 누적 확정 수익 {dashboard.EarnedRevenue}",
                dashboard.ForecastProfit >= 0 ? "summary-title" : "error-text"));
            panels.Add(finance);
            pageContent.Add(panels);

            var section = Section("인원 현황",
                $"자동 배정 공백 {dashboard.StaffingGapCount}건 · {(automationEnabled ? "FULL AUTO" : "AUTO OFF")}");
            foreach (CrewMember crew in game.Crew)
            {
                var row = Box("summary-row");
                row.Add(Text(crew.Name, "summary-title"));
                row.Add(Badge(crew.Condition, ConditionIntent(crew)));
                row.Add(Text($"피로 {crew.Fatigue} · 신뢰 {crew.Trust} · {crew.Specialty}", "muted"));
                section.Add(row);
            }
            pageContent.Add(section);
        }

        private static VisualElement DashboardBar(string label, int percent, string value, string intent)
        {
            var group = Box("progress-group");
            var header = Box("progress-header");
            header.Add(Text(label, "muted"));
            header.Add(Badge(value, intent));
            group.Add(header);
            var track = Box("progress-track");
            var fill = Box("progress-fill");
            fill.style.width = Length.Percent(Math.Max(0, Math.Min(100, percent)));
            fill.AddToClassList("badge-" + intent);
            track.Add(fill);
            group.Add(track);
            return group;
        }

        private static string Signed(int value) => value > 0 ? $"+{value}" : value.ToString();

        private void BuildSchedule(TaskScheduleEstimate[] estimates)
        {
            SetPageHeader("TASK SYSTEM", "일정과 우선순위");
            var toolbar = Box("page-toolbar");
            toolbar.Add(Text(ganttFollowsToday ? "오늘 자동 추적" : "수동 탐색", "muted"));
            var actions = Box("button-row");
            actions.AddToClassList("schedule-actions");
            Button endedToggle = ActionButton("종료된 일 포함", showEndedWorks ? "primary" : "secondary");
            endedToggle.clicked += () =>
            {
                showEndedWorks = !showEndedWorks;
                Navigate("schedule");
            };
            actions.Add(endedToggle);
            Button today = ActionButton("오늘로", "secondary");
            today.clicked += () =>
            {
                ganttFollowsToday = true;
                Navigate("schedule");
            };
            actions.Add(today);
            CompanyAction(actions, "업무 기록", () => Navigate("history"));
            toolbar.Add(actions);
            pageContent.Add(toolbar);

            var gantt = Box("gantt-frame");
            List<WorkGroup> works = game.Groups.Where(game.IsWorkVisible)
                .Where(group => ProjectWUiProjection.MatchesSchedule(group.State, showEndedWorks))
                .OrderBy(group => group.Priority).ThenBy(group => group.Id).ToList();
            if (!string.IsNullOrEmpty(focusedTaskId))
            {
                WorkTask selected = game.Tasks.FirstOrDefault(item => item.Id == focusedTaskId);
                if (selected != null && works.Any(work => work.Id == selected.GroupId))
                    AddTaskInspector(selected, estimates.FirstOrDefault(item => item != null && item.TaskId == selected.Id));
                else focusedTaskId = null;
            }
            int earliestStartedDay = 0;
            foreach (WorkTask task in game.Tasks)
            {
                if (task.StartedDay <= 0 || !works.Any(work => work.Id == task.GroupId)) continue;
                if (earliestStartedDay == 0 || task.StartedDay < earliestStartedDay)
                    earliestStartedDay = task.StartedDay;
            }
            if (showEndedWorks)
                foreach (WorkGroup work in works)
                {
                    if (!ProjectWUiProjection.IsTerminalWork(work.State)) continue;
                    List<WorkTask> tasks = WorkTasks(work.Id);
                    int historyStart = MilestoneRules.WorkHistoryStartDay(tasks);
                    if (historyStart <= 0) historyStart = ScheduleTerminalDay(work, tasks);
                    if (earliestStartedDay == 0 || historyStart < earliestStartedDay)
                        earliestStartedDay = historyStart;
                }
            int startDay = ProjectWUiProjection.ActiveHistoryStartDay(game.Day, earliestStartedDay);
            int timelineDays = ProjectWUiProjection.ActiveHistoryDayCount(startDay, game.Day,
                TimelineDays, TimelineDays - 4);
            if (game.IsCompany)
                foreach (WorkGroup work in works)
                    if (work.CompanyPlannedDurationDays > 0 && !ProjectWUiProjection.IsTerminalWork(work.State))
                        timelineDays = Math.Max(timelineDays, work.HardDeadline - startDay + 1);
            if (game.IsCompany) timelineDays = Math.Max(timelineDays, game.NextPayrollDay - startDay + 2);
            ganttRenderedStartDay = startDay;

            var body = Box("gantt-body");
            var labels = Box("gantt-labels");
            labels.Add(Text("WORK / TASK", "gantt-fixed-header"));
            var timelineScroll = new ScrollView(ScrollViewMode.Horizontal);
            timelineScroll.AddToClassList("gantt-horizontal");
            var timeline = Box("gantt-timeline");
            timeline.style.width = timelineDays * DayWidth;
            var dates = Box("gantt-date-row");
            dates.style.width = timelineDays * DayWidth;
            for (int offset = 0; offset < timelineDays; offset++)
            {
                int day = startDay + offset;
                string weekday = game.IsCompanyHoliday(day) ? "휴일" : MilestoneSimulation.WeekdayName(game.WeekdayOn(day));
                Label cell = Text($"{game.Date(day)}\n{weekday}", "gantt-date-cell");
                cell.style.width = DayWidth;
                cell.style.left = offset * DayWidth;
                cell.EnableInClassList("is-today", day == game.Day);
                cell.EnableInClassList("is-weekend", game.IsDayOff(day));
                cell.EnableInClassList("is-saturday", game.WeekdayOn(day) == Weekday.Saturday);
                cell.EnableInClassList("is-holiday", game.IsDayOff(day) && game.WeekdayOn(day) != Weekday.Saturday);
                dates.Add(cell);
            }
            timeline.Add(dates);

            foreach (WorkGroup work in works)
            {
                AddWorkRow(labels, timeline, work, startDay, timelineDays);
                List<WorkTask> tasks = WorkTasks(work.Id);
                int terminalDay = ScheduleTerminalDay(work, tasks);
                foreach (WorkTask task in tasks)
                    AddTaskRow(labels, timeline, task,
                        estimates.FirstOrDefault(item => item != null && item.TaskId == task.Id),
                        startDay, timelineDays, terminalDay);
            }
            if (game.IsCompany && settlementLabel != null)
                AddSettlementMarkers(timeline, startDay, timelineDays);
            timelineScroll.Add(timeline);
            body.Add(labels);
            body.Add(timelineScroll);
            gantt.Add(body);
            AddBoilingLine(gantt, BoilingLineMode.Frame,
                "boiling-line-frame", 1.1f, 1.35f);
            if (works.Count == 0)
            {
                pageContent.Add(Empty(showEndedWorks ? "표시할 업무가 없습니다." : "진행 중인 업무가 없습니다."));
                if (game.IsCompany) CompanyAction(pageContent, "시장 · 기회 보기", () => Navigate("codex"));
            }
            pageContent.Add(gantt);

            ganttTimelineScroll = timelineScroll;
            RegisterGanttPanTracking(timelineScroll);
            float scrollX = ganttFollowsToday
                ? Math.Max(0f, (game.Day - startDay - 3) * DayWidth)
                : Math.Max(0f, (ganttVisibleDay - startDay) * DayWidth);
            Vector2 scrollOffset = new Vector2(scrollX, 0f);
            timelineScroll.scrollOffset = scrollOffset;
            // The newly attached viewport can clamp the first assignment before layout settles.
            timelineScroll.schedule.Execute(() => timelineScroll.scrollOffset = scrollOffset);
        }

        private int ScheduleTerminalDay(WorkGroup work, List<WorkTask> tasks) =>
            ProjectWUiProjection.IsTerminalWork(work.State)
                ? Math.Max(1, Math.Min(game.Day, MilestoneRules.WorkHistoryEndDay(work, tasks, game.Day)))
                : 0;

        private void CaptureGanttPosition()
        {
            if (activePage != "schedule" || ganttFollowsToday || ganttTimelineScroll == null) return;
            ganttVisibleDay = ganttRenderedStartDay +
                Math.Max(0f, ganttTimelineScroll.scrollOffset.x) / DayWidth;
        }

        private void RegisterGanttPanTracking(ScrollView source)
        {
            bool pressed = false;
            bool moved = false;
            int pointerId = -1;
            Vector3 pointerStart = Vector3.zero;
            source.RegisterCallback<PointerDownEvent>(pointerEvent =>
            {
                pressed = true;
                moved = false;
                pointerId = pointerEvent.pointerId;
                pointerStart = pointerEvent.position;
            });
            source.RegisterCallback<PointerMoveEvent>(pointerEvent =>
            {
                if (!pressed || pointerEvent.pointerId != pointerId) return;
                Vector3 delta = pointerEvent.position - pointerStart;
                if (delta.x * delta.x + delta.y * delta.y < 36f) return;
                moved = true;
                ganttFollowsToday = false;
                Vector2 offset = source.scrollOffset;
                ganttVisibleDay = ganttRenderedStartDay + Math.Max(0f, offset.x) / DayWidth;
            });
            source.RegisterCallback<PointerUpEvent>(pointerEvent =>
            {
                if (!pressed || pointerEvent.pointerId != pointerId) return;
                pressed = false;
                pointerId = -1;
                if (!moved) return;
                Vector2 offset = source.scrollOffset;
                ganttVisibleDay = ganttRenderedStartDay + Math.Max(0f, offset.x) / DayWidth;
            });
        }

        private void AddWorkRow(VisualElement labels, VisualElement timeline, WorkGroup work,
            int startDay, int timelineDays)
        {
            var label = Box("gantt-work-label");
            var title = Box("gantt-label-title-row");
            AddClientMark(title, work.ClientId);
            title.Add(Text(work.Name, "gantt-work-title"));
            bool risk = DeskMotionState.DeadlineRisk(work, game.Day);
            Label due = Badge(ProjectWUiProjection.WorkDeadlineLabel(work, game.CalendarOffset), risk ? "error" : DeadlineIntent(work));
            if (risk)
            {
                var pen = new BoilingLineElement(BoilingLineMode.Pen, 0f, 1.7f);
                pen.AddToClassList("deadline-pen");
                due.Add(pen);
                if (!reduceMotion && deadlinePen == null && motion.PreviousDay < game.Day &&
                    !DeskMotionState.DeadlineRisk(work, motion.PreviousDay))
                {
                    penAt = Time.unscaledTime;
                    deadlinePen = pen;
                    highlightedWork = label;
                    label.AddToClassList("deadline-highlight");
                }
                else pen.SetProgress(1f);
            }
            title.Add(due);
            label.Add(title);
            label.Add(Text($"{WorkStateLabel(work.State)} · 우선순위 {work.Priority + 1}", "caption"));
            labels.Add(label);

            var row = TimelineRow(startDay, timelineDays, true);
            AddDeadlineMarker(row, work.SoftDeadline, startDay, timelineDays, "soft");
            if (!work.PortfolioTarget) AddDeadlineMarker(row, work.HardDeadline, startDay, timelineDays, "hard");
            timeline.Add(row);
        }

        private void AddTaskRow(VisualElement labels, VisualElement timeline, WorkTask task,
            TaskScheduleEstimate estimate, int startDay, int timelineDays, int terminalDay)
        {
            var label = Box("gantt-task-label");
            var labelCopy = Box("gantt-task-copy");
            Button inspect = new Button { text = task.Name };
            inspect.AddToClassList("gantt-task-title");
            inspect.EnableInClassList("is-selected", task.Id == focusedTaskId);
            inspect.clicked += () =>
            {
                focusedTaskId = task.Id;
                if (deskScroll != null) deskScroll.scrollOffset = new Vector2(0f, 0f);
                Navigate("schedule");
            };
            labelCopy.Add(inspect);
            string owner = task.AssignedCharacter >= 0 && task.AssignedCharacter < game.Crew.Count
                ? game.Crew[task.AssignedCharacter].Name
                : task.ScheduledWorker >= 0 && task.ScheduledWorker < game.Crew.Count
                    ? $"{game.Crew[task.ScheduledWorker].Name} · 예약"
                    : AutomaticOwner(task);
            string status = task.State == TaskState.Locked && !string.IsNullOrEmpty(task.PrerequisiteId)
                ? task.IntegrationGate ? "전체 완료 대기" : task.PrerequisitePercent > 0
                    ? "선행 " + task.PrerequisitePercent + "% 대기" : "선행 대기"
                : StateLabel(task.State);
            if (game.IsCompany && owner == "미배정" && estimate != null && estimate.WorkerIndex >= 0 &&
                estimate.WorkerIndex < game.Crew.Count && terminalDay == 0 && task.State != TaskState.Complete)
                owner = game.Crew[estimate.WorkerIndex].Name + " 예상";
            labelCopy.Add(Text($"{status} · {owner}", "caption"));
            int portraitCrewIndex = TaskPortraitCrewIndex(task);
            if (portraitCrewIndex >= 0) label.Add(BuildCrewPortrait(game.Crew[portraitCrewIndex], "is-small"));
            label.Add(labelCopy);
            if (game.IsCompany && terminalDay == 0 && task.State != TaskState.Complete && task.State != TaskState.Failed)
            {
                var workload = Box("gantt-workload");
                workload.Add(Text($"남은 {task.RemainingWork:0.#}인일", "workload-text"));
                if (estimate != null && estimate.WorkerIndex >= 0 && estimate.ExpectedDailyOutput > 0f)
                {
                    int percent = (int)(estimate.ExpectedDailyOutput * 100f + .5f);
                    var efficiency = Text($"효율 {percent}%", "workload-text");
                    efficiency.AddToClassList(ProjectWUiProjection.EfficiencyClass(percent));
                    workload.Add(efficiency);
                }
                label.Add(workload);
            }
            label.EnableInClassList("is-complete", task.State == TaskState.Complete);
            labels.Add(label);

            var row = TimelineRow(startDay, timelineDays, false);
            GanttBarProjection projection = ProjectWUiProjection.Project(task, estimate, game.Day, terminalDay);
            float left = (projection.StartDay - startDay) * DayWidth + 5f;
            float width = (projection.EndDayExclusive - projection.StartDay) * DayWidth - 10f;
            var bar = new Button();
            bar.AddToClassList("gantt-bar");
            bar.style.left = left;
            bar.style.width = Math.Max(20f, width);
            bar.EnableInClassList("is-complete", task.State == TaskState.Complete);
            bar.EnableInClassList("is-active", task.State == TaskState.Active);
            bar.clicked += () => ShowGanttTaskDetailPopup(task, estimate, projection);
            var progress = Box("gantt-bar-progress");
            progress.style.width = Length.Percent(projection.Elapsed01 * 100f);
            bar.Add(progress);
            int ownerIndex = task.AssignedCharacter >= 0 ? task.AssignedCharacter : task.ScheduledWorker;
            CrewMember worker = terminalDay == 0 && task.State != TaskState.Complete &&
                task.State != TaskState.Failed && ownerIndex >= 0 && ownerIndex < game.Crew.Count
                ? game.Crew[ownerIndex] : null;
            AddGanttAbsences(bar, projection, task, worker, game.Day, game.VacationDays, game.IsCompany, game.CalendarOffset);
            bar.Add(Text($"{projection.Progress01 * 100f:0}%", "gantt-bar-text"));
            if (terminalDay == 0 || task.StartedDay > 0 || task.CompletedDay > 0) row.Add(bar);
            if (task.Records != null) AddOutcomeChips(row, task, startDay, timelineDays);
            timeline.Add(row);
        }

        public static void AddGanttAbsences(VisualElement bar, GanttBarProjection span, WorkTask task,
            CrewMember worker, int today, int vacationDays, bool companyLeave = false, int calendarOffset = 0)
        {
            // Records are chronological. Merge adjacent days across the history/forecast boundary.
            int recordIndex = 0;
            int start = span.StartDay;
            string previous = null;
            for (int day = start; day <= span.EndDayExclusive; day++)
            {
                string reason = null;
                if (day < span.EndDayExclusive && day < today && task.Records != null)
                {
                    while (recordIndex < task.Records.Count)
                    {
                        TaskRecord record = task.Records[recordIndex];
                        if (record != null && record.Day > day) break;
                        recordIndex++;
                        if (record != null && record.Day == day && record.Kind == RecordKind.Absence)
                            reason = companyLeave && record.Text == "부상" ? "건강 회복" : record.Text;
                    }
                }
                else if (day < span.EndDayExclusive && day >= today && worker != null && !worker.Departed)
                {
                    bool annual = companyLeave && worker.ActiveAbsenceKind == PersonnelRequestKind.Vacation;
                    if (day - today < worker.InjuryDays) reason = companyLeave ? "건강 회복" : "부상";
                    else if (annual ? IsAnnualLeaveDay(today, worker.PersonalLeaveDays, day, calendarOffset) : day - today < worker.PersonalLeaveDays)
                        reason = worker.ActiveAbsenceKind == PersonnelRequestKind.Vacation && !companyLeave
                            ? "휴가" : MilestoneSimulation.AbsenceLabel(worker.ActiveAbsenceKind);
                    else if (worker.PlannedLeaveStartDay > 0 && day >= worker.PlannedLeaveStartDay &&
                        (companyLeave ? IsAnnualLeaveDay(worker.PlannedLeaveStartDay,
                            worker.PlannedLeaveDays > 0 ? worker.PlannedLeaveDays : vacationDays, day, calendarOffset)
                            : day - worker.PlannedLeaveStartDay < vacationDays)) reason = companyLeave ? "연차" : "휴가";
                }
                if (reason == previous) continue;
                if (previous != null)
                {
                    // Account for the bar's 5px inset and 1px border at each end.
                    float left = Math.Max(0f, (start - span.StartDay) * DayWidth - 6f);
                    float right = (day - span.StartDay) * DayWidth - (day == span.EndDayExclusive ? 12f : 6f);
                    var segment = Box("gantt-absence");
                    segment.pickingMode = PickingMode.Ignore;
                    segment.style.left = left;
                    segment.style.width = right - left;
                    if (day < span.EndDayExclusive || day - start > 1)
                    {
                        var caption = Text(previous, "gantt-absence-label");
                        caption.pickingMode = PickingMode.Ignore;
                        segment.Add(caption);
                    }
                    bar.Add(segment);
                }
                start = day;
                previous = reason;
            }
        }

        private static bool IsAnnualLeaveDay(int startDay, int leaveDays, int day, int calendarOffset)
        {
            if (day < startDay || GameCalendar.IsDayOff(day, calendarOffset)) return false;
            for (int date = startDay; date < day && leaveDays > 0; date++)
                if (!GameCalendar.IsDayOff(date, calendarOffset)) leaveDays--;
            return leaveDays > 0;
        }

        private void AddTaskInspector(WorkTask task, TaskScheduleEstimate estimate)
        {
            WorkGroup work = game.Groups.FirstOrDefault(item => item.Id == task.GroupId);
            int terminalDay = work == null ? 0 : ScheduleTerminalDay(work, WorkTasks(work.Id));
            GanttBarProjection projection = ProjectWUiProjection.Project(task, estimate, game.Day, terminalDay);
            var inspector = Box("management-actions");
            inspector.AddToClassList("desk-note");
            inspector.Add(Text(task.Name, "summary-title"));
            int slack = task.Deadline == int.MaxValue ? 0 : task.Deadline - (projection.EndDayExclusive - 1);
            if (work != null && work.PortfolioTarget) inspector.Add(Badge("기초 연구 · 마감 제한 없음", "neutral"));
            else inspector.Add(Badge(task.Deadline == int.MaxValue ? "상시" :
                $"마감 {game.Date(task.Deadline)} · 여유 {slack}일", task.Deadline != int.MaxValue && slack <= 0 ? "warning" : "neutral"));
            int index = TaskPortraitCrewIndex(task);
            if (index >= 0)
            {
                string kind = task.AssignedCharacter == index ? "담당" : task.ScheduledWorker == index ? "예약" : "배치 예상";
                CompanyAction(inspector, kind + " · " + game.Crew[index].Name, () =>
                {
                    selectedCrewIndex = index;
                    if (game.Crew[index].Departed) showFormerCrew = true;
                    Navigate("crew");
                });
            }
            CompanyAction(inspector, "작업 상세", () => ShowGanttTaskDetailPopup(task, estimate, projection));
            CompanyAction(inspector, "접기", () => { focusedTaskId = null; Navigate("schedule"); });
            pageContent.Add(inspector);
        }

        private void ShowGanttTaskDetailPopup(WorkTask task, TaskScheduleEstimate estimate,
            GanttBarProjection projection)
        {
            if (task == null) return;
            WorkGroup work = game.Groups.FirstOrDefault(item => item.Id == task.GroupId);
            string workName = work == null ? "소속 작업 없음" : work.Name;
            string owner = task.AssignedCharacter >= 0 && task.AssignedCharacter < game.Crew.Count
                ? game.Crew[task.AssignedCharacter].Name
                : task.ScheduledWorker >= 0 && task.ScheduledWorker < game.Crew.Count
                    ? game.Crew[task.ScheduledWorker].Name + " · 예약"
                    : AutomaticOwner(task);
            bool ended = work != null && ProjectWUiProjection.IsTerminalWork(work.State);
            string schedule = task.CompletedDay > 0
                ? $"{game.Date(task.StartedDay)}–{game.Date(task.CompletedDay)} · 실제"
                : ended && task.StartedDay <= 0 ? "미착수 · 종료"
                : $"{game.Date(projection.StartDay)}–{game.Date(projection.EndDayExclusive - 1)} · {(ended ? "종료" : "예상")}";
            string deadline = task.Deadline == int.MaxValue ? "상시" : $"{game.Date(task.Deadline)}";

            var overlay = Box("modal-overlay");
            var dialog = CreatePopupLayout(task.Name, $"{workName} · {StateLabel(task.State)}",
                out ScrollView scroll, out VisualElement footer);
            if (game.IsCompany && work != null && work.HasDeliverable)
            {
                if (work.AcceptedPartial && task.Progress < task.EffectiveRequiredWork)
                    scroll.Add(Text($"현 상태 납품 · 진행률 {task.Completion * 100:0}% · 산출물 {task.OutputQuality}점", "summary-title"));
                else if (task.OutputQuality > 0)
                    scroll.Add(Text($"투입 {task.EffortPercent}% · 산출물 {task.OutputQuality}점", "summary-title"));
                else if (!ended && task.State != TaskState.Complete && task.State != TaskState.Failed)
                {
                    var effort = new EffortSelection { Value = task.EffortPercent };
                    var preview = Text("", "body");
                    void Preview()
                    {
                        float total = task.RequiredWork * effort.Value / 100f + task.ContextCostDays;
                        preview.text = $"기본 {task.RequiredWork:0.#}인일 · 적용 후 {total:0.#}인일 · 남은 {total - task.Progress:0.#}인일" +
                            (work.PortfolioTarget ? " · 목표일 초과 가능" : work.CompanyKind == CompanyOpportunityKind.Research ? " · 연구 기한 연동" : " · 납기 고정");
                    }
                    AddEffortPicker(scroll, effort, Preview, task);
                    Preview();
                    scroll.Add(preview);
                    CompanyAction(scroll, "이 단계에 적용", () =>
                    {
                        if (!game.SetTaskEffort(task, effort.Value)) return;
                        ClosePopup(overlay);
                        SaveAndRefresh("schedule");
                    });
                }
            }
            scroll.Add(Badge(StateLabel(task.State),
                task.State == TaskState.Complete ? "success" :
                task.State == TaskState.Failed ? "error" :
                task.State == TaskState.Active ? "accent" : "neutral"));
            if (task.ForcedCompletionPenalty > 0f)
                scroll.Add(Badge($"제한 마감 · 품질 감점 {task.ForcedCompletionPenalty * 100f:0}%",
                    "warning"));

            var metrics = Box("metric-grid");
            metrics.Add(Metric("실제 진척", $"{task.Completion * 100f:0}%",
                $"{Math.Min(task.Progress, task.EffectiveRequiredWork):0.#}/{task.EffectiveRequiredWork:0.#}인일"));
            metrics.Add(Metric("남은 작업", $"{task.RemainingWork:0.#}인일",
                estimate != null && estimate.ExpectedDailyOutput > 0f
                    ? $"예상 일일 산출 {estimate.ExpectedDailyOutput:0.#}"
                    : "현재 산출 기준"));
            metrics.Add(Metric("일정", schedule, estimate?.StartReason ?? "현재 기록 기준"));
            if (work != null && work.PortfolioTarget)
                metrics.Add(Metric("연구 목표일", game.Date(work.SoftDeadline), "초과해도 계속 연구"));
            else metrics.Add(Metric("마감", deadline,
                task.Deadline != int.MaxValue && projection.EndDayExclusive - 1 > task.Deadline
                    ? $"예상 {projection.EndDayExclusive - 1 - task.Deadline}일 지연"
                    : "예상 범위 내"));
            scroll.Add(metrics);
            if (game.IsCompany && work != null && work.HasDeliverable &&
                work.CompanyKind == CompanyOpportunityKind.Contract && !work.RewardClaimed && work.State != WorkState.Failed)
            {
                scroll.Add(Text(game.ContractForecast(work, game.BuildPrioritySchedule()), "body"));
                if (work.InBreach)
                    CompanyAction(scroll, "계약 불이행 · 비상 대응", () => { ClosePopup(overlay); OpenManagement("dashboard"); });
            }

            var assignment = Section("배치", owner);
            assignment.Add(Text($"필요 역할  {RoleLabel(task.RequiredRole)} · " +
                                (task.IsParallelAssignment ? "병행 작업" : "주 작업"), "body"));
            assignment.Add(Text($"기본 {task.RequiredWork:0.#}인일 · 인수인계/전환 +{task.ContextCostDays:0.#}인일 · " +
                                $"담당 변경 {task.SplitCount}회", "caption"));
            scroll.Add(assignment);

            WorkTask prerequisite = string.IsNullOrEmpty(task.PrerequisiteId)
                ? null
                : game.Tasks.FirstOrDefault(item => item.Id == task.PrerequisiteId);
            var dependency = Section("선행 조건",
                task.IntegrationGate ? "앞선 모든 작업 완료 후 착수" : prerequisite == null ? "없음" :
                prerequisite.Name + (task.PrerequisitePercent > 0
                    ? " · " + task.PrerequisitePercent + "% 도달 후 병렬 착수" : " · 완료 후 착수"));
            if (task.IntegrationGate)
                foreach (WorkTask input in game.Tasks)
                    if (input.GroupId == task.GroupId && input != task)
                        dependency.Add(Text($"{input.Name} · {StateLabel(input.State)} · {input.Completion * 100f:0}%", "body"));
            if (prerequisite != null && !task.IntegrationGate)
                dependency.Add(Text($"{StateLabel(prerequisite.State)} · " +
                                    $"진척 {prerequisite.Completion * 100f:0}%", "body"));
            scroll.Add(dependency);

            var history = Section("최근 산출 기록", "최신 기록부터 표시합니다.");
            int recordsAdded = 0;
            if (task.Records != null)
                for (int index = task.Records.Count - 1; index >= 0 && recordsAdded < 8; index--)
                {
                    TaskRecord record = task.Records[index];
                    if (record == null) continue;
                    history.Add(Text($"{game.Date(record.Day)} · {record.Actor} · " +
                                     $"{(record.Kind == RecordKind.Output ? $"+{record.Output:0.#}인일" : record.Text)}",
                        record.Kind == RecordKind.Issue ? "warning-text" : "muted"));
                    recordsAdded++;
                }
            if (recordsAdded == 0) history.Add(Text("아직 기록된 산출이 없습니다.", "muted"));
            scroll.Add(history);

            Button close = ActionButton("닫기", "secondary");
            close.clicked += () => ClosePopup(overlay);
            footer.Add(close);
            ShowFloatingPopup(overlay, dialog);
        }

        private static string TaskOutcomeMark(TaskOutcome outcome) =>
            outcome == TaskOutcome.GreatSuccess ? "★" :
            outcome == TaskOutcome.Success ? "✓" : "!";

        private static string TaskOutcomeIntent(TaskOutcome outcome) =>
            outcome == TaskOutcome.GreatSuccess ? "great" :
            outcome == TaskOutcome.Success ? "success" : "failure";

        private static string TaskOutcomeLabel(TaskOutcome outcome) =>
            outcome == TaskOutcome.GreatSuccess ? "대성공" :
            outcome == TaskOutcome.Success ? "성공" : "실패";

        private void ShowTaskOutcomePopup(WorkTask task, TaskRecord record)
        {
            if (task == null || record == null) return;
            var overlay = Box("modal-overlay");
            var dialog = CreatePopupLayout("작업 결과", $"{game.Date(record.Day)} · {task.Name}",
                out ScrollView scroll, out VisualElement footer);
            foreach (TaskRecord entry in task.Records)
            {
                if (entry == null || entry.Day != record.Day || entry.Kind != RecordKind.Output ||
                    entry.Outcome == TaskOutcome.None) continue;
                scroll.Add(Badge(TaskOutcomeLabel(entry.Outcome),
                    entry.Outcome == TaskOutcome.Failure ? "error" : "success"));
                scroll.Add(Text($"{entry.Actor} · 산출 +{entry.Output:0.#}인일", "summary-title"));
                scroll.Add(Text(entry.Parallel ? "병행 작업으로 수행" : "주 작업으로 수행", "body"));
                scroll.Add(Text(string.IsNullOrEmpty(entry.Text) ? "기록된 설명 없음" : entry.Text, "muted"));
            }
            WorkGroup work = game.Groups.FirstOrDefault(item => item.Id == task.GroupId);
            if (task.Deadline != int.MaxValue && work?.PortfolioTarget != true)
                CompanyAction(footer, $"{game.Date(task.Deadline)} 마감 · 배치 확인", () =>
                {
                    ClosePopup(overlay);
                    focusedTaskId = task.Id;
                    if (deskScroll != null) deskScroll.scrollOffset = new Vector2(0f, 0f);
                    Navigate("schedule");
                });
            Button close = ActionButton("닫기", "secondary");
            close.clicked += () => ClosePopup(overlay);
            footer.Add(close);
            ShowFloatingPopup(overlay, dialog);
        }

        private void AddSettlementMarkers(VisualElement timeline, int startDay, int days)
        {
            const float width = 200f;
            for (int day = GameCalendar.SettlementDay(startDay, game.CalendarOffset);
                 day < startDay + days; day = GameCalendar.SettlementDay(day + 1, game.CalendarOffset))
            {
                float center = (day - startDay + .5f) * DayWidth;
                var line = Box("settlement-line");
                line.style.left = center;
                line.pickingMode = PickingMode.Ignore;
                timeline.Add(line);

                int amount = game.SettlementAmount(day);
                string prefix = day >= game.Day ? "예상 " : "정산 ";
                var note = Box("settlement-note");
                note.style.width = width;
                note.style.left = Math.Max(0f, Math.Min(center - width * .5f, days * DayWidth - width));
                note.pickingMode = PickingMode.Ignore;
                var coin = Text("W", "settlement-coin");
                coin.pickingMode = PickingMode.Ignore;
                var value = Text(prefix + (amount > 0 ? "+" : "") + MilestoneSimulation.Woon(amount), "settlement-value");
                value.pickingMode = PickingMode.Ignore;
                note.Add(coin);
                note.Add(value);
                timeline.Add(note);
            }
        }

        private VisualElement TimelineRow(int startDay, int timelineDays, bool workRow)
        {
            var row = Box(workRow ? "timeline-work-row" : "timeline-task-row");
            row.style.width = timelineDays * DayWidth;
            for (int offset = 0; offset < timelineDays; offset++)
            {
                int day = startDay + offset;
                var cell = Box("timeline-cell");
                cell.style.left = offset * DayWidth;
                cell.style.width = DayWidth;
                cell.EnableInClassList("is-today", day == game.Day);
                cell.EnableInClassList("is-weekend", game.IsDayOff(day));
                row.Add(cell);
            }
            return row;
        }

        private void AddDeadlineMarker(VisualElement row, int day, int startDay,
            int timelineDays, string kind)
        {
            int offset = day - startDay;
            if (offset < 0 || offset >= timelineDays) return;
            var marker = Box("deadline-marker");
            marker.AddToClassList("is-" + kind);
            marker.style.left = offset * DayWidth + DayWidth * .5f;
            row.Add(marker);
        }

        private string AutomaticOwner(WorkTask task)
        {
            if (task.State == TaskState.Complete || task.State == TaskState.Failed)
                return task.LastWorker >= 0 && task.LastWorker < game.Crew.Count
                    ? game.Crew[task.LastWorker].Name + " · 이전 담당" : "미배정";
            int worker = game.PreviewAutomaticAssignee(task.Id, out string source);
            return worker >= 0 && worker < game.Crew.Count
                ? $"{game.Crew[worker].Name} · {source}"
                : "미배정";
        }

        private int TaskPortraitCrewIndex(WorkTask task)
        {
            if (task.AssignedCharacter >= 0 && task.AssignedCharacter < game.Crew.Count)
                return task.AssignedCharacter;
            if (task.State == TaskState.Complete || task.State == TaskState.Failed)
                return task.LastWorker >= 0 && task.LastWorker < game.Crew.Count ? task.LastWorker : -1;
            if (task.ScheduledWorker >= 0 && task.ScheduledWorker < game.Crew.Count)
                return task.ScheduledWorker;
            int preview = game.PreviewAutomaticAssignee(task.Id, out _);
            return preview >= 0 && preview < game.Crew.Count ? preview : -1;
        }

        private void BuildCrew()
        {
            SetPageHeader("STAFFING", "조직과 직원");
            EnsureSelectedCrewVisible();

            var toolbar = Box("page-toolbar");
            var rosterCopy = Box("summary-row");
            rosterCopy.Add(Text($"재직 {game.ActiveEmployees}명", "section-title"));
            CompanyAction(rosterCopy, "업무 일정", () => Navigate("schedule"));
            toolbar.Add(rosterCopy);
            var toolbarActions = Box("button-row");
            toolbarActions.AddToClassList("crew-toolbar-actions");
            Button formerToggle = ActionButton("퇴사자 포함", showFormerCrew ? "primary" : "secondary");
            formerToggle.AddToClassList("former-crew-toggle");
            formerToggle.clicked += () =>
            {
                showFormerCrew = !showFormerCrew;
                Navigate("crew");
            };
            Button recruit = ActionButton("추가모집", "primary");
            recruit.clicked += ShowRecruitmentPopup;
            toolbarActions.Add(formerToggle);
            toolbarActions.Add(recruit);
            toolbar.Add(toolbarActions);
            pageContent.Add(toolbar);

            var nameTabs = new ScrollView(ScrollViewMode.Horizontal);
            nameTabs.AddToClassList("crew-name-tabs");
            var nameTabRow = Box("crew-name-row");
            for (int index = 0; index < game.Crew.Count; index++)
            {
                int crewIndex = index;
                CrewMember crew = game.Crew[index];
                if (crew.Departed && !showFormerCrew) continue;
                Button tab = ActionButton(crew.PersonnelName + (crew.Departed ? " · 퇴사" : string.Empty),
                    selectedCrewIndex == crewIndex ? "primary" : "secondary");
                tab.clicked += () =>
                {
                    crewTabOffset = nameTabs.scrollOffset.x;
                    selectedCrewIndex = crewIndex;
                    Navigate("crew");
                };
                nameTabRow.Add(tab);
            }
            nameTabs.Add(nameTabRow);
            pageContent.Add(nameTabs);
            if (crewTabOffset > 0f)
                nameTabs.schedule.Execute(() => nameTabs.scrollOffset = new Vector2(crewTabOffset, 0f));

            if (selectedCrewIndex >= 0 && selectedCrewIndex < game.Crew.Count)
                pageContent.Add(BuildCrewPersonnelCard(selectedCrewIndex));
            else
                pageContent.Add(Empty("표시할 승무원이 없습니다. 추가모집으로 새 승무원을 채용할 수 있습니다."));
        }

        private void EnsureSelectedCrewVisible()
        {
            if (selectedCrewIndex >= 0 && selectedCrewIndex < game.Crew.Count &&
                (showFormerCrew || !game.Crew[selectedCrewIndex].Departed)) return;
            selectedCrewIndex = -1;
            for (int index = 0; index < game.Crew.Count; index++)
                if (showFormerCrew || !game.Crew[index].Departed)
                {
                    selectedCrewIndex = index;
                    return;
                }
        }

        private VisualElement BuildCrewPersonnelCard(int crewIndex)
        {
            CrewMember crew = game.Crew[crewIndex];
            CrewOperatingPolicy policy = game.CrewPolicy(crewIndex);
            var card = Section(crew.PersonnelName, $"{crew.Personality} · {RoleLabel(crew.Specialty)} 담당");
            if (game.IsCompany && !crew.Representative && !crew.Departed)
            {
                card.Add(Text("팀장에게 위임하면 전체 자동 배정을 꺼도 해당 직무를 팀원 우선으로 배정합니다.", "caption"));
                CompanyAction(card, RoleLabel(crew.Specialty) + (crew.TeamLead ? " 팀장 위임 해제" : " 팀장으로 지정"),
                    () => { if (game.ToggleLead(crew)) SaveAndRefresh("crew"); });
            }
            if (game.IsCompany && crew.Representative && !crew.Departed)
            {
                string health = crew.Health <= 20 ? "위험" : crew.Health <= 40 ? "주의" : crew.Health <= 70 ? "회복 필요" : "양호";
                card.Add(Text($"대표 건강 · {health}   /   만 {game.EmployeeAge(crew)}세 · 만 65세 또는 건강 소진 시 은퇴", "body"));
                var modes = Box("company-section-tabs");
                for (int i = 0; i < 3; i++)
                {
                    int executiveMode = i;
                    PolicyChoice(modes, i == 0 ? "평일 실무" : i == 1 ? "주말 추가 근무" : "경영 전담 · 회복",
                        crew.ExecutiveMode == executiveMode, () => { if (game.SetExecutiveMode(executiveMode)) SaveAndRefresh("crew"); });
                }
                card.Add(modes);
                card.Add(Text("경영 전담 시 신규 영업 상담 완료 시점의 기본 수주율 +10%p (상한 적용)", "caption"));
                int allowance = game.CurrentBaseSalary(crew);
                card.Add(Text($"대표 월 수당 · {MilestoneSimulation.Woon(allowance)} · 매월 24일 지급", "summary-title"));
                var pay = Box("management-actions");
                void Amount(string label, int value) => CompanyAction(pay, label, () =>
                {
                    if (game.SetRepresentativeAllowance(value)) SaveAndRefresh("crew");
                }, value >= 0 && value <= MilestoneSimulation.MaxRepresentativeAllowance && value != allowance);
                Amount("무급", 0);
                Amount("−100만", allowance - 10);
                Amount("−10만", allowance - 1);
                Amount("+10만", allowance + 1);
                Amount("+100만", allowance + 10);
                card.Add(pay);
                card.Add(Text("주말 근무는 건강을 더 소모합니다. 경영 전담은 현재 배정과 예약을 해제하고 의사결정만 맡습니다. 1인 기업은 실무 복귀 전까지 작업이 멈춥니다.", "muted"));
            }
            card.style.width = Length.Percent(100f);

            var identity = Box("page-toolbar");
            identity.Add(BuildCrewPortrait(crew, "is-large"));
            var identityCopy = Box("summary-row");
            identityCopy.Add(Badge(crew.Condition, ConditionIntent(crew)));
            if (game.IsCompany) identityCopy.Add(Text($"만 {game.EmployeeAge(crew)}세 · 정년 65세", "muted"));
            identityCopy.Add(Text(crew.Departed ? "퇴사자 인사기록" : "재직 승무원 인사기록", "eyebrow"));
            identityCopy.Add(Text(string.IsNullOrEmpty(crew.Memo) ? "등록된 인사 메모가 없습니다." : crew.Memo, "body"));
            identity.Add(identityCopy);
            if (!crew.Departed && crew.RecruitmentQuality != RecruitmentQuality.None)
                identity.Add(Badge(MilestoneSimulation.RecruitmentQualityLabel(crew.RecruitmentQuality),
                    crew.RecruitmentQuality == RecruitmentQuality.Exceptional ? "success" :
                    crew.RecruitmentQuality == RecruitmentQuality.Developing ? "warning" : "neutral"));
            identity.AddToClassList("desk-identity");
            var personnel = Box("card-grid");
            personnel.Add(identity);

            var metrics = Box("metric-grid");
            metrics.Add(Metric("근속", game.CrewTenureDays(crew) + "일",
                crew.Departed ? $"{game.Date(crew.EmploymentEndDay)} 퇴사" : $"{game.Date(crew.EmploymentStartDay)} 입사"));
            metrics.Add(Metric(crew.Representative ? "월 수당" : "현재 기본급", game.IsCompany ? MilestoneSimulation.Woon(game.CurrentBaseSalary(crew)) : game.CurrentBaseSalary(crew).ToString(),
                crew.Representative ? "직접 책정" : crew.SalaryAdjustment == 0 ? "조정 없음" : $"조정 {crew.SalaryAdjustment:+#;-#;0}"));
            metrics.Add(Metric("운영 모드", policy.Mode.ToString(), crew.ManagementOnly ? "경영 전담" : crew.RestScheduled ? "휴식 예약됨" : "근무 가능"));
            metrics.Add(Metric("경험", crew.Experience.ToString(), $"일 생산성 {crew.DailyOutput:0.##}"));
            var detailGrid = Box("card-grid");
            var condition = Section("상태와 관계", "현재 업무 지속 가능성과 조직 관계");
            condition.Add(Progress("피로", crew.Fatigue));
            condition.Add(Progress("불만", crew.Dissatisfaction));
            condition.Add(Progress("신뢰", crew.Trust));
            condition.Add(Progress("멘탈", crew.Mental));
            if (game.IsCompany && !crew.Departed && !crew.Representative)
                condition.Add(Text($"연차 잔여 {game.AnnualLeaveRemaining(crew)} / {game.AnnualLeaveEntitlement(crew)}일", "summary-title"));
            if (game.IsCompany && !crew.Departed && !crew.Representative && MilestoneSimulation.PrioritizesAnnualLeave(crew))
                condition.Add(Text((crew.Personality == "대담함" ? "대담함" : "칼퇴주의") +
                    " · 마감이 늦어져도 연차를 사용합니다.", "muted"));
            if (!crew.Representative) condition.Add(Text(crew.PlannedLeaveStartDay > 0
                ? $"{game.Date(crew.PlannedLeaveStartDay)} 계획 {(game.IsCompany ? "연차" : "휴가")} · {Math.Max(1, crew.PlannedLeaveDays > 0 ? crew.PlannedLeaveDays : game.VacationDays)}일"
                : crew.PersonalLeaveDays > 0 ? $"현재 {MilestoneSimulation.AbsenceLabel(crew.ActiveAbsenceKind)} 중 · {crew.PersonalLeaveDays}일 남음" : "예정된 휴가 없음", "caption"));
            personnel.Add(condition);
            card.Add(personnel);

            var profile = Section("인사 프로필", "전문 영역과 보유 특성");
            profile.Add(Text($"전문 영역  {RoleLabel(crew.Specialty)} · 숙련도 {crew.Skill}", "body"));
            if (game.IsCompany && crew.Perks != null && crew.Perks.Length > 0)
            {
                foreach (string perk in crew.Perks)
                    profile.Add(Text(perk + " · " + game.PerkDescription(perk), "muted"));
            }
            else profile.Add(Text("특성  " + CrewPerksText(crew), "body"));
            profile.Add(Text(CrewStatsText(crew), "caption"));
            detailGrid.Add(profile);


            var competencies = Section("역량 상세", "등급과 수치를 함께 표시합니다.");
            var competencyGrid = Box("metric-grid");
            for (int index = 0; index < CrewMember.CompetencyCount; index++)
            {
                int value = crew.Competencies != null && index < crew.Competencies.Length
                    ? crew.Competencies[index] : CrewMember.MinimumCompetency;
                competencyGrid.Add(Metric(CompetencyName(index), CrewMember.CompetencyGrade(value), value + " / 7"));
            }
            competencies.Add(competencyGrid);


            var assignments = Section("현재 배치", "진행·예약·계획에 포함된 업무");
            int assignmentCount = 0;
            foreach (WorkTask task in game.Tasks)
            {
                if (task == null || (task.AssignedCharacter != crewIndex && task.PlannedCharacter != crewIndex && task.ScheduledWorker != crewIndex) ||
                    task.State == TaskState.Complete || task.State == TaskState.Failed) continue;
                string assignmentKind = task.AssignedCharacter == crewIndex ? "진행" :
                    task.ScheduledWorker == crewIndex ? "예약" : "계획";
                string due = task.Deadline == int.MaxValue ? "상시" : $"마감 {game.Date(task.Deadline)}";
                CompanyAction(assignments, $"{assignmentKind} · {task.Name} · {due}",
                    () => { focusedTaskId = task.Id; Navigate("schedule"); });
                assignmentCount++;
            }
            if (assignmentCount == 0) assignments.Add(Empty(crew.Departed ? "퇴사 시점에 모든 배치가 해제되었습니다." : "현재 배치된 업무가 없습니다."));
            detailGrid.Add(assignments);

            var actions = Box("button-row");
            Button mode = ActionButton("모드 변경", "secondary");
            mode.clicked += () => { CycleMode(crewIndex); SaveAndRefresh("crew"); };
            Button rest = ActionButton(crew.RestScheduled ? "휴식 예약됨" : "휴식 예약", "secondary");
            rest.clicked += () => { game.Rest(crewIndex); SaveAndRefresh("crew"); };
            mode.SetEnabled(!crew.Departed);
            rest.SetEnabled(!crew.Departed);
            Button relationships = ActionButton("관계 보기", "secondary");
            relationships.clicked += () => ShowCrewRelationshipsPopup(crewIndex);
            Button history = ActionButton("업무기록 · 업적", "primary");
            history.clicked += () => ShowCrewHistory(crewIndex);
            actions.Add(mode);
            actions.Add(rest);
            actions.Add(relationships);
            actions.Add(history);
            card.Add(actions);
            card.Add(detailGrid);
            card.Add(metrics);
            card.Add(competencies);
            return card;
        }

        private VisualElement BuildCrewPortrait(CrewMember crew, string sizeClass)
        {
            int version = crew.PortraitVersion > 0 ? crew.PortraitVersion : CrewPortraitCatalog.CurrentVersion;
            return BuildCrewPortrait(version, crew.PortraitSeed, crew.Fatigue, crew.InjuryDays,
                string.IsNullOrEmpty(crew.PortraitLabel) ? crew.Name : crew.PortraitLabel, sizeClass);
        }

        private VisualElement BuildCrewPortrait(int version, int seed, int fatigue, int injuryDays,
            string fallback, string sizeClass)
        {
            var portrait = Box("crew-portrait");
            portrait.AddToClassList(sizeClass);
            if (version == CrewPortraitCatalog.CurrentVersion && seed > 0 && crewPortraitAssetsLoaded)
            {
                string[] addresses = CrewPortraitCatalog.LayerAddresses(seed, fatigue, injuryDays);
                bool layered = true;
                foreach (string address in addresses)
                    if (!crewPortraitTextures.ContainsKey(address)) layered = false;
                if (layered)
                {
                    CrewPortraitRecipe recipe = CrewPortraitCatalog.Recipe(seed);
                    for (int layerIndex = 0; layerIndex < addresses.Length; layerIndex++)
                    {
                        string address = addresses[layerIndex];
                        var layer = Box("crew-portrait-layer");
                        layer.style.backgroundImage = new StyleBackground(crewPortraitTextures[address]);
                        if (layerIndex == 0 || layerIndex == 3)
                            layer.style.unityBackgroundImageTintColor = new StyleColor(
                                CrewHairTints[recipe.HairColor - 1]);
                        portrait.Add(layer);
                    }
                    return portrait;
                }
            }

            string completeAddress = CrewPortraitCatalog.CompleteAddress(seed);
            if (crewPortraitTextures.TryGetValue(completeAddress, out Texture2D complete))
            {
                var layer = Box("crew-portrait-layer");
                layer.style.backgroundImage = new StyleBackground(complete);
                portrait.Add(layer);
                return portrait;
            }
            portrait.Add(Text(string.IsNullOrEmpty(fallback) ? "NO PHOTO" : fallback,
                "crew-portrait-fallback"));
            return portrait;
        }

        private static readonly Color[] CrewHairTints =
        {
            new Color(238f / 255f, 112f / 255f, 94f / 255f, 1f),
            new Color(103f / 255f, 68f / 255f, 66f / 255f, 1f),
            new Color(76f / 255f, 124f / 255f, 134f / 255f, 1f),
            new Color(222f / 255f, 160f / 255f, 68f / 255f, 1f),
            new Color(48f / 255f, 52f / 255f, 70f / 255f, 1f),
            new Color(166f / 255f, 126f / 255f, 168f / 255f, 1f),
            new Color(148f / 255f, 55f / 255f, 76f / 255f, 1f),
            new Color(82f / 255f, 48f / 255f, 62f / 255f, 1f)
        };

        private static string CrewPerksText(CrewMember crew)
        {
            if (crew.Perks == null || crew.Perks.Length == 0) return "등록 없음";
            string value = string.Empty;
            for (int index = 0; index < crew.Perks.Length; index++)
            {
                if (index > 0) value += " · ";
                value += crew.Perks[index];
            }
            return value;
        }

        private void ShowRecruitmentPopup()
        {
            var overlay = Box("modal-overlay");
            var dialog = CreatePopupLayout("추가모집", "언제든 추가 채용하거나 특정 퇴사자의 후임 조건으로 모집할 수 있습니다.",
                out ScrollView scroll, out VisualElement footer);

            Label feedback = Badge("채용 조건을 선택하면 후보와 합류 예정일이 표시됩니다.", "neutral");
            scroll.Add(feedback);

            var recruitActions = Box("button-row");
            Button additional = ActionButton("추가 인력 채용", "primary");
            additional.clicked += () =>
            {
                if (game.StartRecruitment())
                {
                    RecruitmentRequest started = game.Recruitments[game.Recruitments.Length - 1];
                    ShowRecruitmentFeedback(feedback, additional, started, "추가 인력");
                }
                else ShowRecruitmentFailure(feedback);
                SaveAndRefresh("crew");
            };
            recruitActions.Add(additional);
            for (int index = 0; index < game.Crew.Count; index++)
            {
                CrewMember former = game.Crew[index];
                if (!former.Departed) continue;
                string formerName = former.Name;
                bool active = HasActiveRecruitmentFor(formerName);
                Button replacement = ActionButton(active
                    ? formerName + " 후임 채용 중"
                    : formerName + " 퇴사자 후임", "secondary");
                replacement.SetEnabled(!active);
                replacement.clicked += () =>
                {
                    if (game.StartRecruitment(formerName))
                    {
                        RecruitmentRequest started = game.Recruitments[game.Recruitments.Length - 1];
                        ShowRecruitmentFeedback(feedback, replacement, started,
                            formerName + " 퇴사자 후임");
                        replacement.SetEnabled(false);
                    }
                    else ShowRecruitmentFailure(feedback);
                    SaveAndRefresh("crew");
                };
                recruitActions.Add(replacement);
            }
            scroll.Add(recruitActions);

            int activeRecruitments = 0;
            foreach (RecruitmentRequest request in game.Recruitments)
            {
                if (request == null || request.Completed) continue;
                string condition = string.IsNullOrEmpty(request.ReplacementCrewName)
                    ? "추가 인력" : request.ReplacementCrewName + " 퇴사자 후임";
                string candidate = string.IsNullOrEmpty(request.CandidateName)
                    ? "후보 확인 중" : request.CandidateName;
                var candidateRow = Box("recruitment-candidate-row");
                candidateRow.Add(BuildCrewPortrait(
                    request.PortraitVersion > 0 ? request.PortraitVersion : CrewPortraitCatalog.CurrentVersion,
                    request.PortraitSeed, 0, 0, candidate, "is-medium"));
                candidateRow.Add(Text($"채용 진행 · {candidate} · {condition} · " +
                                      $"{game.Date(request.CompletionDay)} 합류 예정", "muted"));
                scroll.Add(candidateRow);
                activeRecruitments++;
            }
            if (activeRecruitments == 0) scroll.Add(Empty("현재 진행 중인 채용이 없습니다."));
            Button close = ActionButton("닫기", "secondary");
            close.clicked += () => ClosePopup(overlay);
            footer.Add(close);
            ShowFloatingPopup(overlay, dialog);
        }

        private void ShowRecruitmentFeedback(Label feedback, Button button,
            RecruitmentRequest request, string condition)
        {
            feedback.text = $"✓ 채용 접수 완료 · {request.CandidateName} · {condition} · " +
                            $"{game.Date(request.CompletionDay)} 합류 예정";
            feedback.EnableInClassList("badge-neutral", false);
            feedback.EnableInClassList("badge-error", false);
            feedback.EnableInClassList("badge-success", true);
            button.text = $"✓ {request.CandidateName} 접수 완료";
        }

        private static void ShowRecruitmentFailure(Label feedback)
        {
            feedback.text = "채용 접수에 실패했습니다. 진행 중 조건과 캠페인 상태를 확인하세요.";
            feedback.EnableInClassList("badge-neutral", false);
            feedback.EnableInClassList("badge-success", false);
            feedback.EnableInClassList("badge-error", true);
        }

        private bool HasActiveRecruitmentFor(string formerName)
        {
            foreach (RecruitmentRequest request in game.Recruitments)
                if (request != null && !request.Completed &&
                    request.ReplacementCrewName == formerName) return true;
            return false;
        }

        private void CycleMode(int crewIndex)
        {
            CrewOperatingMode current = game.CrewPolicy(crewIndex).Mode;
            game.SetCrewOperatingMode(crewIndex,
                (CrewOperatingMode)(((int)current + 1) % Enum.GetValues(typeof(CrewOperatingMode)).Length));
        }

        private static void AddViewTab(VisualElement row, string text, bool selected, Action select)
        {
            Button tab = ActionButton(text, selected ? "primary" : "secondary");
            tab.clicked += select;
            row.Add(tab);
        }

        private void FilterHistory(int filter)
        {
            historyFilter = filter;
            Navigate("history");
        }

        private void BuildHistory()
        {
            SetPageHeader("WORK LEDGER", "작업 기록");
            var summary = Box("metric-grid");
            summary.Add(Metric("진행 중", game.Groups.Count(group =>
                group.Id != MilestoneSimulation.PlanningWorkId && group.State == WorkState.InProgress).ToString(), "ACTIVE"));
            summary.Add(Metric("완료", game.Groups.Count(group =>
                group.Id != MilestoneSimulation.PlanningWorkId && group.State == WorkState.Complete).ToString(), "DONE"));
            summary.Add(Metric("실패", game.Groups.Count(group =>
                group.Id != MilestoneSimulation.PlanningWorkId && group.State == WorkState.Failed).ToString(), "FAILED"));
            summary.Add(Metric("기록 이벤트", game.Tasks.Sum(task => task.Records?.Count ?? 0).ToString(), "EVENTS"));
            pageContent.Add(summary);

            var filters = Box("desk-views");
            AddViewTab(filters, "전체", historyFilter == 0, () => FilterHistory(0));
            AddViewTab(filters, "진행 중", historyFilter == 1, () => FilterHistory(1));
            AddViewTab(filters, "완료", historyFilter == 2, () => FilterHistory(2));
            AddViewTab(filters, "실패", historyFilter == 3, () => FilterHistory(3));
            pageContent.Add(filters);
            int visible = 0;
            foreach (WorkGroup work in game.Groups
                         .Where(group => group.Id != MilestoneSimulation.PlanningWorkId)
                         .OrderByDescending(group => MilestoneRules.WorkHistoryLatestDay(
                             group, WorkTasks(group.Id), game.Day)))
            {
                List<WorkTask> tasks = WorkTasks(work.Id);
                if (!ProjectWUiProjection.MatchesHistory(work.State, historyFilter) ||
                    !MilestoneRules.HasWorkHistory(work, tasks)) continue;
                visible++;
                int endDay = MilestoneRules.WorkHistoryEndDay(work, tasks, game.Day);
                int completedTasks = tasks.Count(task => task.State == TaskState.Complete);
                WorkGroup selectedWork = work;
                List<WorkTask> selectedTasks = tasks;
                pageContent.Add(CompactListRow(work.Name,
                    $"{game.Date(endDay)} · 작업 {completedTasks}/{tasks.Count}" +
                        (work.FinalQuality > 0 ? " · 산출물 " + MilestoneSimulation.QualityGrade(work.FinalQuality) + "등급" : ""),
                    WorkStateLabel(work.State), work.State == WorkState.Complete ? "success" :
                    work.State == WorkState.Failed ? "error" : "accent",
                    () => ShowWorkHistoryPopup(selectedWork, selectedTasks)));
            }
            if (visible == 0) pageContent.Add(Empty("조건에 맞는 업무 기록이 없습니다."));
        }

        private void ShowWorkHistoryPopup(WorkGroup work, List<WorkTask> tasks)
        {
            var overlay = Box("modal-overlay");
            var dialog = CreatePopupLayout("작업 기록", work.Name,
                out ScrollView scroll, out VisualElement footer);
            scroll.Add(BuildWorkHistoryCard(work, tasks));
            Button close = ActionButton("닫기", "primary");
            close.clicked += () => ClosePopup(overlay);
            footer.Add(close);
            ShowFloatingPopup(overlay, dialog);
        }

        private VisualElement BuildWorkHistoryCard(WorkGroup work, List<WorkTask> tasks)
        {
            int startDay = MilestoneRules.WorkHistoryStartDay(tasks);
            int endDay = MilestoneRules.WorkHistoryEndDay(work, tasks, game.Day);
            float required = tasks.Where(task => task.Required).Sum(task => task.EffectiveRequiredWork);
            float output = tasks.Where(task => task.Required).Sum(task => Math.Min(task.Progress, task.EffectiveRequiredWork));
            int completedTasks = tasks.Count(task => task.State == TaskState.Complete);
            var card = Section(work.Name, WorkHistoryEvaluation(work, endDay));
            if (work.FinalQuality > 0)
            {
                string sign = work.QualityAdjustment > 0 ? "+" : "";
                card.Add(Text($"산출물 {MilestoneSimulation.QualityGrade(work.FinalQuality)}등급 · {work.FinalQuality}점", "summary-title"));
                card.Add(Text($"가중 평균 {work.BaseQuality}점 · 보정 {sign}{work.QualityAdjustment}%", "body"));
                foreach (WorkTask stage in tasks)
                    if (stage.OutputQuality > 0) card.Add(Text($"{stage.Name} · 투입 {stage.EffortPercent}% · {stage.OutputQuality}점", "muted"));
            }
            AddClientBadge(card, work.ClientId);
            card.Add(Badge(WorkStateLabel(work.State), work.State == WorkState.Complete ? "success" :
                work.State == WorkState.Failed ? "error" : "accent"));
            if (work.RewardClaimed) card.Add(Badge(game.IsCompany ? $"보상 +{MilestoneSimulation.Woon(work.RewardCredits)}" : $"보상 +{work.RewardCredits}", "success"));
            var metrics = Box("metric-grid");
            metrics.Add(Metric("진척", required <= 0f ? "0%" : $"{output / required * 100f:0}%",
                $"{output:0.#}/{required:0.#}인일 · 작업 {completedTasks}/{tasks.Count}"));
            metrics.Add(Metric("기간", startDay > 0 ? $"{game.Date(startDay)}–{game.Date(endDay)}" : "미시작",
                $"{MilestoneRules.WorkHistoryElapsedDays(work, tasks, game.Day)}일"));
            metrics.Add(Metric("시작", WorkStarter(tasks), "STARTED BY"));
            metrics.Add(Metric("마무리", WorkCloser(tasks, work), "CLOSED BY"));
            card.Add(metrics);

            var participants = Box("summary-row");
            participants.Add(Text("참여자 · 기여도", "summary-title"));
            float totalContribution = TotalRecordedOutput(tasks);
            int participantCount = 0;
            for (int crewIndex = 0; crewIndex < game.Crew.Count; crewIndex++)
            {
                float contribution = CrewRecordedOutput(tasks, crewIndex);
                int touched = CrewTouchedTaskCount(tasks, crewIndex);
                if (contribution <= 0f && touched == 0) continue;
                participantCount++;
                float share = totalContribution <= 0f ? 0f : contribution / totalContribution * 100f;
                participants.Add(Text($"{game.Crew[crewIndex].Name}  {share:0}% · {contribution:0.#}인일 · {touched}개 작업",
                    "body"));
                participants.Add(Progress(string.Empty, (int)Math.Min(100f, share)));
            }
            if (participantCount == 0)
                participants.Add(Text(MilestoneRules.WorkHistoryParticipants(tasks, game.Crew), "muted"));
            card.Add(participants);

            var timeline = Box("summary-row");
            timeline.Add(Text("최근 작업 이력", "summary-title"));
            int added = 0;
            for (int day = endDay; day >= Math.Max(startDay, endDay - 30) && added < 12; day--)
                foreach (WorkTask task in tasks)
                {
                    if (task.Records == null) continue;
                    foreach (TaskRecord record in task.Records)
                    {
                        if (record == null || record.Day != day) continue;
                        timeline.Add(Text($"{game.Date(record.Day)} · {record.Actor} · {task.Name} · {record.Text}",
                            record.Kind == RecordKind.Issue ? "warning-text" : "muted"));
                        added++;
                        if (added >= 12) break;
                    }
                    if (added >= 12) break;
                }
            if (added == 0) timeline.Add(Text("세부 이벤트가 아직 없습니다.", "muted"));
            card.Add(timeline);
            return card;
        }

        private void ShowCrewRelationshipsPopup(int crewIndex)
        {
            if (crewIndex < 0 || crewIndex >= game.Crew.Count) return;
            CrewMember crew = game.Crew[crewIndex];
            var overlay = Box("modal-overlay");
            var dialog = CreatePopupLayout(crew.Name + " · 승무원 관계",
                "호감은 각자의 시선, 협업은 두 사람이 함께 쌓은 호흡입니다.",
                out ScrollView scroll, out VisualElement footer);
            int relationshipCount = 0;
            for (int otherIndex = 0; otherIndex < game.Crew.Count; otherIndex++)
            {
                if (otherIndex == crewIndex) continue;
                CrewMember other = game.Crew[otherIndex];
                CrewRelationship relationship = game.Relationship(crewIndex, otherIndex);
                if (relationship == null) continue;
                var row = Section(other.Name, game.RelationshipSummary(crewIndex, otherIndex));
                row.Add(Progress(crew.Name + "의 호감", game.Affinity(crewIndex, otherIndex)));
                row.Add(Progress(other.Name + "의 호감", game.Affinity(otherIndex, crewIndex)));
                row.Add(Progress("협업", game.Teamwork(crewIndex, otherIndex)));
                row.Add(Text(string.IsNullOrEmpty(relationship.LastReason)
                    ? "아직 함께한 관계 기록이 없습니다."
                    : $"최근 {game.Date(relationship.LastChangedDay)} · {relationship.LastReason}", "caption"));
                scroll.Add(row);
                relationshipCount++;
            }
            if (relationshipCount == 0) scroll.Add(Empty("표시할 동료 관계가 없습니다."));
            Button close = ActionButton("닫기", "secondary");
            close.clicked += () => ClosePopup(overlay);
            footer.Add(close);
            ShowFloatingPopup(overlay, dialog);
        }

        private void ShowCrewHistory(int crewIndex)
        {
            if (crewIndex < 0 || crewIndex >= game.Crew.Count) return;
            CrewMember crew = game.Crew[crewIndex];
            int tasks = 0;
            int completions = 0;
            int successes = 0;
            int greatSuccesses = 0;
            int failures = 0;
            int parallelDays = 0;
            float output = 0f;
            foreach (WorkTask task in game.Tasks)
            {
                bool touched = false;
                if (task.Records != null)
                    foreach (TaskRecord record in task.Records)
                    {
                        if (!RecordBelongsToCrew(record, crewIndex)) continue;
                        touched = true;
                        output += record.Output;
                        if (record.Outcome == TaskOutcome.GreatSuccess) greatSuccesses++;
                        else if (record.Outcome == TaskOutcome.Success) successes++;
                        else if (record.Outcome == TaskOutcome.Failure) failures++;
                        if (record.Parallel && record.Output > 0f) parallelDays++;
                        if (record.Text == "작업 완료") completions++;
                    }
                if (touched) tasks++;
            }

            var overlay = Box("modal-overlay");
            var dialog = CreatePopupLayout(crew.Name + " · 업무기록", $"{crew.Specialty} · {crew.Personality}",
                out ScrollView scroll, out VisualElement footer);
            var metrics = Box("metric-grid");
            metrics.Add(Metric("누적 기여", $"{output:0.#}인일", "OUTPUT"));
            metrics.Add(Metric("참여 작업", tasks.ToString(), "TASKS"));
            metrics.Add(Metric("마무리", completions.ToString(), "CLOSED"));
            metrics.Add(Metric("성과", $"대성공 {greatSuccesses} · 성공 {successes}", $"실패 {failures}"));
            scroll.Add(metrics);

            var achievements = Box("summary-row");
            achievements.Add(Text("업적", "summary-title"));
            int achievementCount = 0;
            if (completions > 0) { achievements.Add(Badge("첫 완수", "success")); achievementCount++; }
            if (completions >= 5) { achievements.Add(Badge("마감 해결사", "success")); achievementCount++; }
            if (greatSuccesses >= 3) { achievements.Add(Badge("대성공 제조기", "accent")); achievementCount++; }
            if (parallelDays >= 3) { achievements.Add(Badge("멀티태스커", "accent")); achievementCount++; }
            if (output >= 20f) { achievements.Add(Badge("핵심 기여자", "accent")); achievementCount++; }
            if (CrewWorkedOnPlanning(crewIndex)) { achievements.Add(Badge("일거리 개척자", "success")); achievementCount++; }
            if (achievementCount == 0) achievements.Add(Text("첫 업적을 향해 업무 중입니다.", "muted"));
            scroll.Add(achievements);

            var ledger = Box("summary-row");
            ledger.Add(Text("최근 업무", "summary-title"));
            int added = 0;
            for (int taskIndex = game.Tasks.Count - 1; taskIndex >= 0 && added < 12; taskIndex--)
            {
                WorkTask task = game.Tasks[taskIndex];
                if (task.Records == null) continue;
                for (int recordIndex = task.Records.Count - 1; recordIndex >= 0 && added < 12; recordIndex--)
                {
                    TaskRecord record = task.Records[recordIndex];
                    if (!RecordBelongsToCrew(record, crewIndex)) continue;
                    ledger.Add(Text($"{game.Date(record.Day)} · {task.Name} · {record.Text}",
                        record.Kind == RecordKind.Issue ? "warning-text" : "muted"));
                    added++;
                }
            }
            if (added == 0) ledger.Add(Text("아직 작업 기록이 없습니다.", "muted"));
            scroll.Add(ledger);
            var personnelLedger = Box("summary-row");
            personnelLedger.Add(Text("인사·근무 일지", "summary-title"));
            int firstHistory = Math.Max(0, crew.History.Count - 10);
            for (int historyIndex = crew.History.Count - 1; historyIndex >= firstHistory; historyIndex--)
                personnelLedger.Add(Text(crew.History[historyIndex], "muted"));
            if (crew.History.Count == 0)
                personnelLedger.Add(Text("아직 인사 기록이 없습니다.", "muted"));
            scroll.Add(personnelLedger);
            Button close = ActionButton("닫기", "secondary");
            close.clicked += () => ClosePopup(overlay);
            footer.Add(close);
            ShowFloatingPopup(overlay, dialog);
        }

        private void BuildProposals()
        {
            SetPageHeader("PROPOSAL DESK", "업무제안");
            var candidates = Section("자동 생성 제안", "기획 담당자가 탐색하고 작성한 새 일거리 후보입니다.");
            foreach (ReadyMadeProposal proposal in game.ReadyMadeProposals.OrderBy(item => item.ExpiresDay))
            {
                ReadyMadeProposal selectedProposal = proposal;
                candidates.Add(CompactListRow(ProposalTitle(proposal),
                    $"{game.Date(proposal.ExpiresDay)} · 비용 {proposal.CostCredits} · 수익 {proposal.RewardCredits}",
                    proposal.Risk.ToString(), proposal.ExpiresDay <= game.Day + 1 ? "warning" : "accent",
                    () => ShowProposalCandidatePopup(selectedProposal)));
            }
            if (game.ReadyMadeProposals.Count == 0)
                candidates.Add(Empty("기획 담당자가 다음 후보 묶음을 만들고 있습니다."));
            pageContent.Add(candidates);

            var lifecycle = Section("제안 처리 이력", "후보 생성, 보완 요청, 승인 결과를 메일과 분리해 관리합니다.");
            int count = 0;
            foreach (MailEvent mail in game.Mail.Where(game.IsProposalVisible)
                         .OrderBy(item => item.Read).ThenByDescending(item => item.ArrivalDay))
            {
                count++;
                MailEvent selectedMail = mail;
                lifecycle.Add(CompactListRow(mail.Subject, $"{game.Date(mail.ArrivalDay)} · {mail.From}",
                    ProposalStageLabel(mail), mail.ProposalStage == ProposalStage.Accepted ? "success" :
                    mail.ProposalStage == ProposalStage.Question ? "warning" : "neutral",
                    () => ShowProposalHistoryPopup(selectedMail)));
            }
            if (count == 0) lifecycle.Add(Empty("아직 제안 처리 이력이 없습니다."));
            pageContent.Add(lifecycle);
        }

        private void ShowProposalCandidatePopup(ReadyMadeProposal proposal)
        {
            var overlay = Box("modal-overlay");
            var dialog = CreatePopupLayout(ProposalTitle(proposal), $"기획 {proposal.PlannerName} · {game.Date(proposal.ExpiresDay)}까지",
                out ScrollView scroll, out VisualElement footer);
            scroll.Add(Badge(proposal.Risk.ToString(), proposal.ExpiresDay <= game.Day + 1 ? "warning" : "accent"));
            var metrics = Box("metric-grid");
            metrics.Add(Metric("공수", $"{proposal.TotalWork:0.#}인일", "WORK"));
            metrics.Add(Metric("비용", proposal.CostCredits.ToString(), "COST"));
            metrics.Add(Metric("수익", proposal.RewardCredits.ToString(), "REVENUE"));
            metrics.Add(Metric("납기", $"{proposal.SoftDurationDays}/{proposal.HardDurationDays}일", "SOFT / HARD"));
            scroll.Add(metrics);
            Button submit = ActionButton("제안서 제출", "primary");
            string proposalId = proposal.Id;
            submit.SetEnabled(game.Resources >= proposal.CostCredits);
            submit.clicked += () =>
            {
                game.SubmitReadyMadeProposal(proposalId);
                ClosePopup(overlay);
                SaveAndRefresh("proposals");
            };
            footer.Add(submit);
            Button close = ActionButton("닫기", "secondary");
            close.clicked += () => ClosePopup(overlay);
            footer.Add(close);
            ShowFloatingPopup(overlay, dialog);
        }

        private void ShowProposalHistoryPopup(MailEvent mail)
        {
            var overlay = Box("modal-overlay");
            var dialog = CreatePopupLayout(mail.Subject, $"{game.Date(mail.ArrivalDay)} · {mail.From}",
                out ScrollView scroll, out VisualElement footer);
            scroll.Add(Badge(ProposalStageLabel(mail), mail.ProposalStage == ProposalStage.Accepted ? "success" :
                mail.ProposalStage == ProposalStage.Question ? "warning" : "neutral"));
            scroll.Add(Text(mail.Body, "body"));
            if (mail.ProposalStage == ProposalStage.Question && !mail.Resolved)
            {
                var actions = Box("button-row");
                AddProposalResponse(actions, mail.Id, ProposalPitch.Stability, "안정성 보완");
                AddProposalResponse(actions, mail.Id, ProposalPitch.Growth, "성장성 보완");
                AddProposalResponse(actions, mail.Id, ProposalPitch.Efficiency, "효율성 보완");
                AddProposalResponse(actions, mail.Id, ProposalPitch.Decline, "보류");
                footer.Add(actions);
            }
            Button close = ActionButton("닫기", "secondary");
            close.clicked += () => ClosePopup(overlay);
            footer.Add(close);
            ShowFloatingPopup(overlay, dialog);
        }

        private void AddProposalResponse(VisualElement host, string mailId, ProposalPitch pitch, string label)
        {
            Button action = ActionButton(label, pitch == ProposalPitch.Decline ? "secondary" : "primary");
            action.clicked += () =>
            {
                game.RespondToProposal(mailId, pitch);
                foreach (Button button in host.Query<Button>().ToList()) button.SetEnabled(false);
                SaveAndRefresh("proposals");
            };
            host.Add(action);
        }

        private void BuildMail()
        {
            SetPageHeader("MESSAGE DESK", "메일");
            var columns = Box("card-grid");
            var list = Section("수신함", $"읽지 않은 메일 {game.UnreadMailCount()}건");
            int count = 0;
            MailEvent selected = null;
            foreach (MailEvent mail in game.Mail.Where(game.IsMailVisibleInInbox)
                         .OrderBy(item => item.Read).ThenByDescending(item => item.ArrivalDay))
            {
                count++;
                if (mail == focusedLetter) selected = mail;
                Button letter = ActionButton(mail.Subject, mail == focusedLetter ? "primary" : "secondary");
                letter.AddToClassList("desk-letter");
                letter.clicked += () => OpenLetter(mail);
                list.Add(letter);
                string state = mail.Resolved ? "완료" : mail.IsCritical ? "중요" : mail.Read ? "읽음" : "새 메일";
                list.Add(Text($"{game.Date(mail.ArrivalDay)} · {mail.From} · {state}", "muted"));
            }
            if (count == 0) list.Add(Empty("도착한 메일이 없습니다."));
            columns.Add(list);
            var reader = Section(selected == null ? "메일 읽기" : selected.Subject,
                selected == null ? "목록에서 메일을 선택하세요." : $"{game.Date(selected.ArrivalDay)} · {selected.From}");
            reader.AddToClassList("desk-note");
            if (selected != null)
            {
                AddClientMark(reader, selected.ClientId);
                reader.Add(Text(selected.Body, "body"));
                if (!string.IsNullOrEmpty(selected.Instruction))
                    reader.Add(Text(selected.Instruction, "muted"));
                if (selected.IsPersonnelRequest && !selected.Resolved)
                    CompanyAction(reader, "인사 면담 열기", () => ShowPersonnelInterviewModal(selected));
            }
            columns.Add(reader);
            pageContent.Add(columns);
        }

        private void OpenLetter(MailEvent mail)
        {
            focusedLetter = mail;
            if (!mail.Read)
            {
                mail.Read = true;
                ProjectWSaveStore.SaveCampaign(CampaignSaveKey, game.CreateSnapshot());
            }
            if (deskScroll != null) deskScroll.scrollOffset = new Vector2(0f, 0f);
            Navigate("mail");
        }

        private void BuildStakeholderMailView(StakeholderRequestState request)
        {
            StakeholderRequestDefinition definition = game.StakeholderDefinition(request.Id);
            WorkGroup work = game.Groups.FirstOrDefault(group => group.Id == request.WorkId);
            if (definition == null || work == null) return;

            string status = request.FitScore >= 0
                ? $"납품 완료 · {request.FitScore}점"
                : request.PlanFailed ? "요청 실패"
                : request.PlanConfirmed ? "실행 중"
                : request.PendingPlanReviewDay > 0 ? $"계획 검토 중 · {game.Date(request.PendingPlanReviewDay)} 답변"
                : request.PlanningStarted ? "계획 중" : "요청 검토";
            var board = Section(definition.Stakeholder, $"{definition.PlannedWeeks}주 요청 · {status}");
            board.Add(Text("요청", "caption"));
            board.Add(Text(definition.Brief, "body"));
            var metrics = Box("metric-grid");
            metrics.Add(Metric("명확도", $"{request.Clarity}%", "CLARITY"));
            metrics.Add(Metric("남은 일정", $"{Math.Max(0, work.HardDeadline - game.Day + 1)}일", "DEADLINE"));
            metrics.Add(Metric("소프트 마감", $"{game.Date(work.SoftDeadline)}", "TARGET"));
            metrics.Add(Metric("누적 점수", game.CampaignFitScore.ToString(), "SCORE"));
            board.Add(metrics);

            var guidance = Box("summary-row");
            guidance.Add(Text("현재 확인된 요구", "summary-title"));
            int revealed = 0;
            foreach (StakeholderGuidanceDefinition item in definition.Guidance)
            {
                if (item.MinimumClarity > request.Clarity) continue;
                guidance.Add(Text("• " + item.Text, "muted"));
                revealed++;
            }
            if (revealed < definition.Guidance.Length)
                guidance.Add(Text($"추가 정보 {definition.Guidance.Length - revealed}건 미확인", "caption"));
            board.Add(guidance);

            if (!request.PlanConfirmed && !request.PlanFailed && request.FitScore < 0)
            {
                var clarification = Box("button-row");
                if (!string.IsNullOrEmpty(request.PendingClarificationId))
                    clarification.Add(Badge($"{game.Date(request.PendingClarificationDay)} 교감 예정", "accent"));
                if (request.PendingPlanReviewDay > 0)
                    clarification.Add(Badge($"{game.Date(request.PendingPlanReviewDay)} 계획 검토 중", "accent"));
                foreach (StakeholderClarificationDefinition option in definition.Clarifications)
                {
                    StakeholderClarificationDefinition selected = option;
                    Button action = ActionButton(
                        $"{option.Name} 요청 · {option.LeadDays}일 / 명확도 +{option.ClarityGain}",
                        "secondary");
                    action.SetEnabled(string.IsNullOrEmpty(request.PendingClarificationId) &&
                                      request.PendingPlanReviewDay <= 0);
                    action.clicked += () =>
                    {
                        game.RequestStakeholderClarification(request.Id, selected.Id);
                        SaveAndRefresh("mail");
                    };
                    clarification.Add(action);
                }
                board.Add(clarification);
            }

            Button plan = ActionButton(request.PlanningStarted || request.FitScore >= 0
                ? "계획으로  →"
                : "계획하기  →", "primary");
            plan.clicked += () =>
            {
                if (!request.PlanningStarted && request.FitScore < 0)
                    game.StartStakeholderPlanning(request.Id);
                activeStakeholderRequestId = request.Id;
                SaveAndRefresh("plan");
            };
            board.Add(plan);
            board.Add(Text("작업 블록과 담당자는 별도의 계획 탭에서 정합니다.", "caption"));
            pageContent.Add(board);
        }

        private void BuildPlan()
        {
            SetPageHeader("DELIVERY PLAN", "작업 계획");
            if (!string.IsNullOrEmpty(activeStakeholderRequestId))
            {
                StakeholderRequestState active = game.StakeholderState(activeStakeholderRequestId);
                if (ProjectWUiProjection.IsStakeholderPlanVisible(active))
                {
                    var toolbar = Box("page-toolbar");
                    Button back = ActionButton("← 계획 목록", "secondary");
                    back.clicked += () =>
                    {
                        activeStakeholderRequestId = null;
                        Navigate("plan");
                    };
                    toolbar.Add(back);
                    Button mail = ActionButton("메일로  →", "secondary");
                    mail.clicked += () => Navigate("mail");
                    toolbar.Add(mail);
                    pageContent.Add(toolbar);
                    BuildStakeholderPlanBoard(active);
                    return;
                }
                activeStakeholderRequestId = null;
            }

            var list = Section("요청별 계획", "메일에서 계획하기를 시작한 요청을 관리합니다.");
            int count = 0;
            foreach (StakeholderRequestState request in game.StakeholderRequests
                         .Where(ProjectWUiProjection.IsStakeholderPlanVisible)
                         .OrderByDescending(item => item.FitScore < 0).ThenBy(item => item.Id))
            {
                StakeholderRequestDefinition definition = game.StakeholderDefinition(request.Id);
                WorkGroup work = game.Groups.FirstOrDefault(group => group.Id == request.WorkId);
                if (definition == null || work == null) continue;
                count++;
                string requestId = request.Id;
                list.Add(CompactListRow(definition.Stakeholder,
                    $"명확도 {request.Clarity}% · {game.Date(work.HardDeadline)}",
                    request.FitScore >= 0 ? "완료" : request.PlanFailed ? "실패" :
                    request.PlanConfirmed ? "승인·실행" : request.PendingPlanReviewDay > 0 ? "검토 대기" :
                    request.PlanRejectionCount > 0 ? "수정 요청" : "계획 중",
                    request.FitScore >= 0 ? "success" : request.PlanFailed ? "error" :
                    request.PlanConfirmed ? "accent" : "neutral",
                    () =>
                    {
                        activeStakeholderRequestId = requestId;
                        Navigate("plan");
                    }));
            }
            if (count == 0)
                list.Add(Empty("진행 중인 요청 계획이 없습니다. 메일에서 요청을 열고 계획하기를 선택하세요."));
            pageContent.Add(list);
        }

        private void BuildStakeholderPlanBoard(StakeholderRequestState request)
        {
            StakeholderRequestDefinition definition = game.StakeholderDefinition(request.Id);
            WorkGroup work = game.Groups.FirstOrDefault(group => group.Id == request.WorkId);
            if (definition == null || work == null) return;
            if (game.UsesCatalogPlanning(request.Id))
            {
                BuildCatalogPlanBoard(request, definition, work);
                return;
            }

            string status = request.FitScore >= 0
                ? $"납품 완료 · {request.FitScore}점"
                : request.PlanFailed ? "요청 실패"
                : request.PlanConfirmed ? "승인·실행 중"
                : request.PendingPlanReviewDay > 0 ? $"검토 대기 · {game.Date(request.PendingPlanReviewDay)} 답변"
                : request.PlanRejectionCount > 0 ? "반려 후 수정 중" : "작성 중";
            var board = Section(definition.Stakeholder + " 계획", status);
            var metrics = Box("metric-grid");
            metrics.Add(Metric("명확도", $"{request.Clarity}%", "CLARITY"));
            metrics.Add(Metric("남은 일정", $"{Math.Max(0, work.HardDeadline - game.Day + 1)}일", "DEADLINE"));
            metrics.Add(Metric("소프트 마감", $"{game.Date(work.SoftDeadline)}", "TARGET"));
            int projectedCompletion = game.StakeholderPlanProjectedCompletionDay(request.Id);
            metrics.Add(Metric("예상 완료", projectedCompletion > 0 ? $"{game.Date(projectedCompletion)}" : "미정", "FORECAST"));
            board.Add(metrics);

            var guidance = Box("summary-row");
            guidance.Add(Text("계획에 반영할 확인 정보", "summary-title"));
            int revealed = 0;
            foreach (StakeholderGuidanceDefinition item in definition.Guidance)
            {
                if (item.MinimumClarity > request.Clarity) continue;
                guidance.Add(Text("• " + item.Text, "muted"));
                revealed++;
            }
            if (revealed < definition.Guidance.Length)
                guidance.Add(Text($"추가 정보 {definition.Guidance.Length - revealed}건 미확인", "caption"));
            board.Add(guidance);

            if (request.PlanSubmissionCount > 0)
            {
                var review = Box("summary-row");
                bool pendingReview = request.PendingPlanReviewDay > 0;
                review.Add(Badge(request.PlanConfirmed ? "승인" : request.PlanFailed ? "실패" :
                        pendingReview ? "검토 중" : "반려",
                    request.PlanConfirmed ? "success" : request.PlanFailed ? "error" :
                    pendingReview ? "accent" : "warning"));
                review.Add(Text($"검토 {request.PlanSubmissionCount}회 · 반려 " +
                                $"{request.PlanRejectionCount}/{definition.MaxPlanRejections}", "summary-title"));
                review.Add(Text(request.LastPlanReviewMessage, "muted"));
                board.Add(review);
            }

            if (!request.PlanConfirmed && !request.PlanFailed && request.FitScore < 0)
                board.Add(BuildAvailableTaskBlocks(request, definition));

            foreach (WorkTask task in game.Tasks.Where(item => item.StakeholderRequestId == request.Id)
                         .OrderByDescending(item => item.ContributionWeight))
                board.Add(BuildStakeholderTaskCard(request, task));

            if (!request.PlanConfirmed && !request.PlanFailed && request.FitScore < 0)
            {
                Button submit = ActionButton(request.PendingPlanReviewDay > 0
                    ? $"검토 대기 · {game.Date(request.PendingPlanReviewDay)}"
                    : "계획서 보내기", "primary");
                submit.SetEnabled(game.CanSubmitStakeholderPlan(request.Id));
                submit.clicked += () =>
                {
                    game.SubmitStakeholderPlan(request.Id);
                    SaveAndRefresh("plan");
                };
                board.Add(submit);
                board.Add(Text(request.PendingPlanReviewDay > 0
                        ? "검토 결과가 도착할 때까지 계획과 담당자를 변경하거나 다시 제출할 수 없습니다."
                        : $"모든 슬롯과 담당자를 채우고 추가 정보 대기가 없어야 보낼 수 있습니다. " +
                          $"답변에는 1일 이상이 걸리며, 예상 완료가 소프트 마감 {game.Date(work.SoftDeadline)} 이내이고 내용 이견이 없어야 승인됩니다.",
                    "caption"));
            }
            pageContent.Add(board);
        }

        private void BuildCatalogPlanBoard(
            StakeholderRequestState request, StakeholderRequestDefinition definition, WorkGroup work)
        {
            string status = request.FitScore >= 0 ? $"납품 완료 · {request.FitScore}점" :
                request.PlanFailed ? "요청 실패" : request.PlanConfirmed ? "승인·실행 중" :
                request.PendingPlanReviewDay > 0 ? $"검토 대기 · {game.Date(request.PendingPlanReviewDay)}" :
                request.PlanRejectionCount > 0 ? "반려 후 수정 중" : "범위 설계 중";
            var board = Section(string.IsNullOrEmpty(definition.ProjectName)
                    ? definition.Stakeholder + " 프로젝트" : definition.ProjectName, status);
            List<WorkTask> tasks = game.Tasks.Where(item =>
                    item.StakeholderRequestId == request.Id).ToList();
            int selectedTasks = tasks.Count(item => item.ScopeIncluded);
            int selectedOptions = tasks.Sum(item => item.SelectedOptionIds?.Length ?? 0);
            int totalOptions = definition.Tasks.Sum(item => item.Options?.Length ?? 0);
            int projectedCompletion = game.StakeholderPlanProjectedCompletionDay(request.Id);

            var summary = Box("metric-grid");
            summary.Add(Metric("총 공수", $"{game.StakeholderPlanTotalWork(request.Id):0.#}인일", "EFFORT"));
            summary.Add(Metric("포함 작업", $"{selectedTasks}/{tasks.Count}", "SCOPE"));
            summary.Add(Metric("확장 사양", $"{selectedOptions}/{totalOptions}", "OPTIONS"));
            summary.Add(Metric("예상 완료", projectedCompletion > 0
                ? $"{game.Date(projectedCompletion)}" : "미정", $"마감 {game.Date(work.SoftDeadline)}"));
            board.Add(summary);

            var schedule = Box("summary-row");
            schedule.Add(Badge(status, request.PlanConfirmed ? "success" :
                request.PendingPlanReviewDay > 0 ? "accent" : "neutral"));
            if (projectedCompletion > work.SoftDeadline)
                schedule.Add(Badge($"{projectedCompletion - work.SoftDeadline}일 초과", "error"));
            else if (projectedCompletion > 0)
                schedule.Add(Badge($"{work.SoftDeadline - projectedCompletion}일 여유", "success"));
            schedule.Add(Text($"명확도 {request.Clarity}% · 미확인 정보는 구현 위험과 검수 반려로 이어질 수 있습니다.",
                "caption"));
            board.Add(schedule);

            var taskGrid = Box("card-grid");
            foreach (WorkTask task in tasks)
                taskGrid.Add(BuildCatalogTaskCard(request, task));
            board.Add(taskGrid);

            var risks = Box("catalog-risk-panel");
            risks.Add(Text("현재 계획 위험", "summary-title"));
            bool hasVisibleRisk = false;
            if (selectedTasks < definition.MinimumSelectedTasks)
            {
                risks.Add(Text($"• 최소 {definition.MinimumSelectedTasks}개 작업을 범위에 포함해야 합니다.", "error-text"));
                hasVisibleRisk = true;
            }
            foreach (WorkTask task in tasks.Where(item => item.ScopeIncluded))
            {
                if (task.PlannedCharacter < 0 && !request.PlanConfirmed)
                {
                    risks.Add(Text("• " + task.Name + ": 담당자 미배정", "warning-text"));
                    hasVisibleRisk = true;
                }
                StakeholderTaskDefinition taskDefinition = game.StakeholderTargetTaskDefinition(task);
                if (taskDefinition?.Options == null) continue;
                foreach (StakeholderOptionDefinition option in taskDefinition.Options)
                {
                    if (!game.IsStakeholderOptionSelected(task, option.Id) || option.ConflictingOptionIds == null) continue;
                    foreach (string conflictId in option.ConflictingOptionIds)
                        if (game.IsStakeholderOptionSelected(task, conflictId))
                        {
                            risks.Add(Text($"• {task.Name}: {option.Name} 확장 사양 충돌", "error-text"));
                            hasVisibleRisk = true;
                        }
                }
            }
            if (!hasVisibleRisk)
                risks.Add(Text("현재 드러난 치명적 위험이 없습니다. 미확인 가정은 별도로 확인하세요.", "muted"));
            board.Add(risks);

            if (!request.PlanConfirmed && !request.PlanFailed && request.FitScore < 0)
            {
                Button submit = ActionButton(request.PendingPlanReviewDay > 0
                    ? $"검토 대기 · {game.Date(request.PendingPlanReviewDay)}" : "고객에게 계획서 보내기", "primary");
                submit.SetEnabled(game.CanSubmitStakeholderPlan(request.Id));
                submit.clicked += () =>
                {
                    game.SubmitStakeholderPlan(request.Id);
                    SaveAndRefresh("plan");
                };
                board.Add(submit);
                board.Add(Text(request.PendingPlanReviewDay > 0
                    ? "검토 중에는 범위, 확장 사양, 담당자를 변경할 수 없습니다."
                    : "포함한 모든 작업에 담당자를 지정하고 진행 중인 확인 요청이 없어야 제출할 수 있습니다.", "caption"));
            }
            pageContent.Add(board);
        }

        private VisualElement BuildCatalogTaskCard(
            StakeholderRequestState request, WorkTask task)
        {
            StakeholderTaskDefinition definition = game.StakeholderTargetTaskDefinition(task);
            bool editable = !request.PlanConfirmed && !request.PlanFailed &&
                            request.PendingPlanReviewDay <= 0 && request.FitScore < 0;
            var card = Box("metric-card");
            card.AddToClassList("catalog-task-card");
            card.style.width = Length.Percent(30f);
            int worker = StakeholderWorkerIndex(request, task);
            bool conflict = CatalogTaskHasConflict(task, definition);

            var heading = Box("summary-row");
            heading.Add(Text(definition?.Name ?? task.Name, "summary-title"));
            heading.Add(Badge(task.ScopeIncluded ? "범위 포함" : "범위 제외",
                task.ScopeIncluded ? "success" : "neutral"));
            card.Add(heading);

            var scopeActions = Box("button-row");
            Button toggle = ActionButton(task.ScopeIncluded ? "ON" : "OFF",
                task.ScopeIncluded ? "primary" : "secondary");
            toggle.SetEnabled(editable);
            toggle.clicked += () =>
            {
                game.SetStakeholderTaskIncluded(task.Id, !task.ScopeIncluded);
                SaveAndRefresh("plan");
            };
            scopeActions.Add(toggle);
            Button detail = ActionButton("상세", "secondary");
            detail.clicked += () => ShowCatalogTaskDetail(task, null);
            scopeActions.Add(detail);
            card.Add(scopeActions);
            card.Add(Text(task.ScopeIncluded
                ? $"기본 {definition?.RequiredWork ?? 0f:0.#}인일 · 확장 +{Math.Max(0f, task.RequiredWork - (definition?.RequiredWork ?? 0f)):0.#}인일"
                : "공수·담당자·일정에서 제외", task.ScopeIncluded ? "body" : "muted"));
            if (definition?.RequiredInformation != null)
                card.Add(Text($"필요 정보 {definition.RequiredInformation.Length}건", "caption"));

            if (definition?.Options != null)
                foreach (StakeholderOptionDefinition option in definition.Options)
                {
                    bool selected = game.IsStakeholderOptionSelected(task, option.Id);
                    var optionRow = Box("button-row");
                    Button optionToggle = ActionButton((selected ? "☑ " : "☐ ") + option.Name,
                        selected ? "primary" : "secondary");
                    optionToggle.SetEnabled(editable && task.ScopeIncluded);
                    optionToggle.clicked += () =>
                    {
                        game.SetStakeholderOption(task.Id, option.Id, !selected);
                        SaveAndRefresh("plan");
                    };
                    optionRow.Add(optionToggle);
                    Button optionDetail = ActionButton($"+{option.AdditionalWork:0.#}일 · 상세", "secondary");
                    optionDetail.clicked += () => ShowCatalogTaskDetail(task, option);
                    optionRow.Add(optionDetail);
                    card.Add(optionRow);
                }

            var assignment = Box("assignment-row");
            Button picker = ActionButton(worker >= 0 && worker < game.Crew.Count
                ? "담당 · " + game.Crew[worker].Name : "담당자 선택", worker >= 0 ? "primary" : "secondary");
            picker.AddToClassList("assignment-selector");
            picker.SetEnabled(editable && task.ScopeIncluded);
            picker.clicked += () => ShowWorkerPicker(task);
            assignment.Add(picker);
            if (worker >= 0 && worker < game.Crew.Count)
            {
                int crewIndex = worker;
                Button workerDetail = ActionButton(WorkerAssignmentSummary(task, crewIndex), "secondary");
                workerDetail.AddToClassList("assignment-summary");
                workerDetail.clicked += () => ShowWorkerDetailPopup(task.Id, crewIndex);
                assignment.Add(workerDetail);
            }
            else if (task.ScopeIncluded)
            {
                Label missing = Text("미배정 · 제출 전 담당자가 필요합니다.", "warning-text");
                missing.AddToClassList("assignment-summary");
                assignment.Add(missing);
            }
            card.Add(assignment);
            if (conflict)
                card.Add(Text("선택한 확장 사양이 서로 충돌합니다.", "error-text"));
            return card;
        }

        private bool CatalogTaskHasConflict(
            WorkTask task, StakeholderTaskDefinition definition)
        {
            if (task == null || definition?.Options == null) return false;
            foreach (StakeholderOptionDefinition option in definition.Options)
            {
                if (!game.IsStakeholderOptionSelected(task, option.Id) ||
                    option.ConflictingOptionIds == null) continue;
                foreach (string conflictId in option.ConflictingOptionIds)
                    if (game.IsStakeholderOptionSelected(task, conflictId)) return true;
            }
            return false;
        }

        private void ShowCatalogTaskDetail(WorkTask task, StakeholderOptionDefinition option)
        {
            StakeholderTaskDefinition definition = game.StakeholderTargetTaskDefinition(task);
            if (definition == null) return;
            var overlay = Box("modal-overlay");
            var dialog = CreatePopupLayout(option == null ? definition.Name : option.Name,
                option == null ? definition.Description : option.Description,
                out ScrollView scroll, out VisualElement footer);
            scroll.Add(Text(option == null
                ? $"기본 공수 {definition.RequiredWork:0.#}인일 · 주요 능력 {RoleLabel(definition.RequiredRole)}"
                : $"추가 공수 {option.AdditionalWork:0.#}인일", "body"));
            string[] information = option == null ? definition.RequiredInformation : option.RequiredInformation;
            if (information != null && information.Length > 0)
            {
                scroll.Add(Text("필요 정보", "summary-title"));
                foreach (string item in information) scroll.Add(Text("• " + item, "muted"));
            }
            if (option?.RiskNotes != null && option.RiskNotes.Length > 0)
            {
                scroll.Add(Text("새로운 위험", "summary-title"));
                foreach (string risk in option.RiskNotes) scroll.Add(Text("• " + risk, "warning-text"));
            }
            Button close = ActionButton("닫기", "secondary");
            close.clicked += () => ClosePopup(overlay);
            footer.Add(close);
            ShowFloatingPopup(overlay, dialog);
        }

        private VisualElement BuildStakeholderTaskCard(StakeholderRequestState request, WorkTask task)
        {
            StakeholderTaskDefinition selectedDefinition = game.StakeholderTaskDefinition(task);
            StakeholderInterpretationDefinition selectedBlock = game.StakeholderTaskBlock(task);
            StakeholderTaskDefinition target = game.StakeholderTargetTaskDefinition(task);
            bool insightRevealed = request.Clarity >= (task.ContributionWeight >= 60 ? 40 : 70);
            var card = Box("task-slot-card");
            card.Add(Badge(insightRevealed ? $"중요도 {task.ContributionWeight}%" : "중요도 미확인",
                insightRevealed && task.ContributionWeight >= 60 ? "accent" : "neutral"));
            card.Add(Text(StakeholderSlotLabel(task), "summary-title"));
            card.Add(Text(insightRevealed && target != null
                    ? $"요청 힌트 · {target.Name}"
                    : "필요한 작업과 우선순위가 아직 명확하지 않습니다.",
                insightRevealed ? "body" : "muted"));

            Button blockPicker = ActionButton(selectedBlock == null
                ? "작업 블록 선택  ▼"
                : selectedBlock.Name + "  ▼", selectedBlock == null ? "secondary" : "primary");
            blockPicker.SetEnabled(!request.PlanConfirmed && !request.PlanFailed &&
                                   request.PendingPlanReviewDay <= 0 && request.FitScore < 0);
            blockPicker.clicked += () => ShowTaskBlockPicker(request, task);
            card.Add(blockPicker);

            if (selectedDefinition != null && selectedBlock != null)
                card.Add(Text($"{selectedBlock.Description} · {RoleLabel(selectedDefinition.RequiredRole)} · " +
                              $"{selectedDefinition.RequiredWork:0.#}일",
                    "muted"));
            else
                card.Add(Text("이 슬롯은 아직 비어 있습니다.", "caption"));

            card.Add(Text("담당자", "caption"));
            var assignment = Box("assignment-row");
            int assignedWorker = StakeholderWorkerIndex(request, task);
            string crewName = assignedWorker >= 0 && assignedWorker < game.Crew.Count
                ? game.Crew[assignedWorker].Name : "담당자 선택";
            Button workerPicker = ActionButton(crewName + "  ▼",
                assignedWorker >= 0 ? "primary" : "secondary");
            workerPicker.AddToClassList("assignment-selector");
            workerPicker.SetEnabled(request.FitScore < 0 && !request.PlanFailed &&
                                    request.PendingPlanReviewDay <= 0 && selectedBlock != null);
            workerPicker.clicked += () => ShowWorkerPicker(task);
            assignment.Add(workerPicker);
            if (assignedWorker >= 0 && assignedWorker < game.Crew.Count)
            {
                int crewIndex = assignedWorker;
                Button info = ActionButton(WorkerAssignmentSummary(task, crewIndex), "secondary");
                info.AddToClassList("assignment-summary");
                info.clicked += () => ShowWorkerDetailPopup(task.Id, crewIndex);
                assignment.Add(info);
            }
            else
            {
                Label emptyInfo = Text(selectedBlock == null
                    ? "작업 블록을 먼저 선택하세요."
                    : "담당자를 고르면 예상 효율이 표시됩니다.", "muted");
                emptyInfo.AddToClassList("assignment-summary");
                assignment.Add(emptyInfo);
            }
            card.Add(assignment);
            if (request.FitScore >= 0)
                card.Add(Text($"부합도 {game.StakeholderTaskFit(task.Id)}점 × {task.ContributionWeight}%", "body"));
            return card;
        }

        private VisualElement BuildAvailableTaskBlocks(
            StakeholderRequestState request, StakeholderRequestDefinition definition)
        {
            var pool = Section("사용 가능한 작업 블록",
                "아래 블록 중 원하는 것을 각 빈 슬롯에 배치합니다. 한 블록은 한 번만 사용할 수 있습니다.");
            foreach (StakeholderTaskDefinition taskBlock in definition.Tasks)
                foreach (StakeholderInterpretationDefinition interpretation in taskBlock.Interpretations)
                {
                    bool used = game.IsStakeholderTaskBlockInUse(
                        request.Id, taskBlock.Id, interpretation.Id, null);
                    var row = Box("task-block-row");
                    row.Add(Badge(used ? "배치됨" : "사용 가능", used ? "success" : "neutral"));
                    row.Add(Text(interpretation.Name, "summary-title"));
                    row.Add(Text(interpretation.Description, "muted"));
                    row.Add(Text($"{RoleLabel(taskBlock.RequiredRole)} · {taskBlock.RequiredWork:0.#}일", "caption"));
                    pool.Add(row);
                }
            return pool;
        }

        private void ShowTaskBlockPicker(StakeholderRequestState request, WorkTask task)
        {
            StakeholderRequestDefinition definition = game.StakeholderDefinition(request.Id);
            if (definition == null || request.PlanConfirmed || request.PlanFailed ||
                request.PendingPlanReviewDay > 0) return;
            var overlay = Box("modal-overlay");
            var dialog = CreatePopupLayout(StakeholderSlotLabel(task) + " · 작업 블록 선택",
                "선택한 블록의 작업량과 요구 역량이 이 슬롯에 적용됩니다.",
                out ScrollView scroll, out VisualElement footer);
            if (!string.IsNullOrEmpty(task.SelectedTaskBlockId))
            {
                Button clear = ActionButton("슬롯 비우기", "danger");
                clear.clicked += () =>
                {
                    game.SelectStakeholderTaskBlock(task.Id, string.Empty, string.Empty);
                    SaveAndRefresh("plan");
                };
                scroll.Add(clear);
            }
            foreach (StakeholderTaskDefinition taskBlock in definition.Tasks)
                foreach (StakeholderInterpretationDefinition interpretation in taskBlock.Interpretations)
                {
                    StakeholderTaskDefinition selectedDefinition = taskBlock;
                    StakeholderInterpretationDefinition selectedInterpretation = interpretation;
                    bool current = task.SelectedTaskBlockId == taskBlock.Id &&
                                   task.SelectedInterpretationId == interpretation.Id;
                    bool used = game.IsStakeholderTaskBlockInUse(
                        request.Id, taskBlock.Id, interpretation.Id, task.Id);
                    Button choice = ActionButton(
                        $"{interpretation.Name} · {RoleLabel(taskBlock.RequiredRole)} · {taskBlock.RequiredWork:0.#}일",
                        current ? "primary" : "secondary");
                    choice.SetEnabled(!used);
                    choice.clicked += () =>
                    {
                        game.SelectStakeholderTaskBlock(task.Id,
                            selectedDefinition.Id, selectedInterpretation.Id);
                        SaveAndRefresh("plan");
                    };
                    scroll.Add(choice);
                    scroll.Add(Text(interpretation.Description, "caption"));
                }
            Button close = ActionButton("닫기", "secondary");
            close.clicked += () => ClosePopup(overlay);
            footer.Add(close);
            ShowFloatingPopup(overlay, dialog);
        }

        private void ShowWorkerPicker(WorkTask task)
        {
            if (task == null || string.IsNullOrEmpty(task.SelectedTaskBlockId)) return;
            StakeholderRequestState request = game.StakeholderState(task.StakeholderRequestId);
            if (request == null || request.PlanFailed || request.PendingPlanReviewDay > 0) return;
            int assignedWorker = StakeholderWorkerIndex(request, task);
            var overlay = Box("modal-overlay");
            var dialog = CreatePopupLayout(task.Name + " · 담당자 선택",
                "스탯이나 전문 영역이 맞지 않아도 배정할 수 있지만 효율과 불만에 영향을 줍니다.",
                out ScrollView scroll, out VisualElement footer);
            if (assignedWorker >= 0)
            {
                Button clear = ActionButton("미배정", "danger");
                clear.clicked += () =>
                {
                    game.AssignStakeholderTask(task.Id, -1);
                    SaveAndRefresh("plan");
                };
                scroll.Add(clear);
            }
            for (int crewIndex = 0; crewIndex < game.Crew.Count; crewIndex++)
            {
                int selectedCrew = crewIndex;
                CrewMember crew = game.Crew[crewIndex];
                string blocked = game.StakeholderAssignmentBlockReason(task.Id, crewIndex);
                Button choice = ActionButton(
                    $"{crew.Name} · {RoleLabel(crew.Specialty)} · {WorkerAssignmentSummary(task, crewIndex)}",
                    assignedWorker == crewIndex ? "primary" : "secondary");
                choice.SetEnabled(string.IsNullOrEmpty(blocked));
                choice.clicked += () =>
                {
                    game.AssignStakeholderTask(task.Id, selectedCrew);
                    SaveAndRefresh("plan");
                };
                scroll.Add(choice);
                if (!string.IsNullOrEmpty(blocked)) scroll.Add(Text(blocked, "caption"));
            }
            Button close = ActionButton("닫기", "secondary");
            close.clicked += () => ClosePopup(overlay);
            footer.Add(close);
            ShowFloatingPopup(overlay, dialog);
        }

        private string WorkerAssignmentSummary(WorkTask task, int crewIndex)
        {
            CrewMember crew = game.Crew[crewIndex];
            string grade = "요구 스탯 없음";
            if (task.RequiredCompetencies != null && task.RequiredCompetencies.Length > 0)
            {
                int competency = task.RequiredCompetencies[0];
                int actual = competency >= 0 && competency < crew.Competencies.Length
                    ? crew.Competencies[competency] : CrewMember.MinimumCompetency;
                grade = CompetencyName(competency) + " " + CrewMember.CompetencyGrade(actual) + "급";
            }
            bool parallel = game.Tasks.Any(item => item != task &&
                ((item.AssignedCharacter == crewIndex && !item.IsParallelAssignment) ||
                 item.PlannedCharacter == crewIndex) &&
                item.State != TaskState.Complete && item.State != TaskState.Failed);
            float efficiency = game.AssignmentEfficiencyMultiplier(task.Id, crewIndex);
            float relationshipEfficiency = game.RelationshipEfficiencyMultiplier(task.Id, crewIndex);
            int dissatisfaction = game.AssignmentDissatisfactionGain(task.Id, crewIndex, parallel);
            return $"{grade} · {(crew.Specialty == task.RequiredRole ? "전문 일치" : "전문 불일치")} · " +
                   $"효율 {efficiency * relationshipEfficiency * 100f:0}% · " +
                   $"협업 ×{relationshipEfficiency:0.00} · 불만 +{dissatisfaction}";
        }

        private static string StakeholderSlotLabel(WorkTask task) => task.ContributionWeight >= 60
            ? "작업 슬롯 1"
            : task.ContributionWeight >= 30 ? "작업 슬롯 2" : "작업 슬롯 3";

        private static int StakeholderWorkerIndex(StakeholderRequestState request, WorkTask task) =>
            request != null && request.PlanConfirmed ? task.AssignedCharacter : task.PlannedCharacter;

        private static string RoleLabel(WorkRole role) => role == WorkRole.Tech
            ? "기술"
            : role == WorkRole.Analysis ? "분석" : role == WorkRole.Management ? "관리" : "적응";

        private void BuildCodex()
        {
            SetPageHeader("KNOWLEDGE", "코덱스");
            var list = Section("운영 지식", "현재 구현된 규칙과 발견한 정보를 확인합니다.");
            foreach (CodexEntry entry in game.Codex.Take(40))
            {
                CodexEntry selectedEntry = entry;
                list.Add(CompactListRow(entry.Name, string.Empty, entry.Category, "neutral",
                    () => ShowCodexDetailPopup(selectedEntry)));
            }
            pageContent.Add(list);
        }

        private void ShowCodexDetailPopup(CodexEntry entry)
        {
            var overlay = Box("modal-overlay");
            var dialog = CreatePopupLayout(entry.Name, entry.Category,
                out ScrollView scroll, out VisualElement footer);
            scroll.Add(Text(entry.Description, "body"));
            Button close = ActionButton("닫기", "primary");
            close.clicked += () => ClosePopup(overlay);
            footer.Add(close);
            ShowFloatingPopup(overlay, dialog);
        }

        private void BuildSettings()
        {
            SetPageHeader("SYSTEM", "설정");
            var views = Box("desk-views");
            AddViewTab(views, "화면 · 모션", settingsView == 0, () => OpenSettings(0));
            AddViewTab(views, "데이터 · 업데이트", settingsView == 1, () => OpenSettings(1));
            AddViewTab(views, "진행 상황", settingsView == 2, () => OpenSettings(2));
            pageContent.Add(views);
            if (settingsView == 1) { BuildDataSettings(); return; }
            if (settingsView == 2) { BuildProgressSettings(); return; }
            var appearance = Section("화면", "명확한 계층과 접근 가능한 대비를 유지합니다.");
            Button theme = ActionButton(darkTheme ? "라이트 테마 사용" : "다크 테마 사용", "secondary");
            theme.clicked += ToggleTheme;
            appearance.Add(theme);
            appearance.Add(TouchLayoutButton());
            Button motion = ActionButton(reduceMotion ? "기본 모션 사용" : "모션 줄이기", "secondary");
            motion.clicked += ToggleReducedMotion;
            appearance.Add(motion);
            appearance.Add(Text(reduceMotion
                ? "현재 상태 변화는 이동·확대 없이 즉시 표시됩니다."
                : "입력 반응은 70ms, 화면 전환은 최대 240ms의 짧은 모션을 사용합니다.", "caption"));
            pageContent.Add(appearance);
            var motionNote = Section("보일링라인", "창 가장자리의 움직임은 화면이 응답 중이라는 표시입니다.");
            motionNote.AddToClassList("desk-note");
            motionNote.Add(Text("게임 시간의 진행 여부와 배속은 하단에 표시됩니다. 모션을 줄이면 선이 멈춥니다.", "body"));
            pageContent.Add(motionNote);
        }

        private void OpenSettings(int view)
        {
            settingsView = view;
            Navigate("settings");
        }

        private void BuildProgressSettings()
        {

            var progress = Section("진행 상황", "화면과 패치 설정은 유지하고 현재 캠페인만 처음부터 다시 시작합니다.");
            Button resetProgress = ActionButton("진행상황 리셋", "danger");
            resetProgress.clicked += ShowProgressResetConfirmation;
            progress.Add(resetProgress);
            pageContent.Add(progress);
        }

        private void BuildDataSettings()
        {
            var data = Section("게임 데이터", "공개 ProjectW 밸런싱 시트의 승인된 행을 검증한 뒤 로컬 개발 오버라이드로 사용합니다.");
            data.Add(Text(sheetDataStatus, sheetDataLoading ? "muted" : "body"));
            Button importSheet = ActionButton(sheetDataLoading ? "시트 불러오는 중" : "시트 데이터 불러오기", "primary");
            importSheet.SetEnabled(!sheetDataLoading);
            importSheet.clicked += ShowSheetImportConfirmation;
            data.Add(importSheet);
            Button resetData = ActionButton("앱 기본 데이터로 돌아오기", "secondary");
            resetData.SetEnabled(!sheetDataLoading);
            resetData.clicked += ShowDataOverrideResetConfirmation;
            data.Add(resetData);
            data.Add(Text("데이터 전환은 현재 캠페인을 초기화합니다. HotUpdate DLL이나 패치 버전은 바뀌지 않습니다.", "caption"));
            pageContent.Add(data);

            var update = Section("업데이트", "설치된 패치는 다음 재시작부터 적용됩니다.");
            update.Add(Text($"실행 버전  {patchVersion}", "body"));
            update.Add(Text($"설치 버전  {diagnostics?.InstalledVersion ?? "none"}", "body"));
            update.Add(Text(diagnostics?.Status ?? "진단 정보 없음", "muted"));
            Button request = ActionButton(diagnostics != null && diagnostics.UpdateInProgress ? "업데이트 확인 중" : "업데이트 확인", "primary");
            request.SetEnabled(diagnostics != null && !diagnostics.UpdateInProgress);
            request.clicked += () => { diagnostics?.RequestUpdate(); Navigate("settings"); };
            update.Add(request);
            pageContent.Add(update);
        }

        private void ShowSheetImportConfirmation()
        {
            var overlay = Box("modal-overlay");
            var dialog = CreatePopupLayout("시트 데이터를 불러올까요?", "승인된 시트 행으로 게임 데이터를 교체하고 현재 캠페인을 처음부터 시작합니다.",
                out _, out VisualElement footer);
            Button confirm = ActionButton("불러오기 확인", "danger");
            confirm.clicked += () =>
            {
                ClosePopup(overlay);
                StartCoroutine(ImportSheetData());
            };
            Button cancel = ActionButton("취소", "secondary");
            cancel.clicked += () => ClosePopup(overlay);
            footer.Add(confirm);
            footer.Add(cancel);
            ShowModal(overlay, dialog);
        }

        private IEnumerator ImportSheetData()
        {
            sheetDataLoading = true;
            sheetDataStatus = "Google Sheets 표를 내려받고 검증하는 중입니다.";
            Navigate("settings");
            var result = new TaskSystemSheetImporter.DownloadResult();
            yield return TaskSystemSheetImporter.Download(result);
            sheetDataLoading = false;
            if (result.Data == null)
            {
                sheetDataStatus = "시트 불러오기 실패 · " +
                                  (string.IsNullOrWhiteSpace(result.Error) ? "알 수 없는 오류" : result.Error);
                Navigate("settings");
                yield break;
            }

            try
            {
                TaskSystemDataLoader.SaveOverride(result.Data);
                ResetCampaignForDataChange();
                sheetDataStatus = "시트 데이터 적용 완료 · 승인된 행으로 새 캠페인을 시작했습니다.";
            }
            catch (Exception exception)
            {
                sheetDataStatus = "시트 데이터 저장 실패 · " + exception.Message;
            }
            Navigate("settings");
        }

        private void ShowDataOverrideResetConfirmation()
        {
            var overlay = Box("modal-overlay");
            var dialog = CreatePopupLayout("앱 기본 데이터로 돌아갈까요?", "로컬 시트 오버라이드를 삭제하고 현재 패치의 task-system.json으로 새 캠페인을 시작합니다.",
                out _, out VisualElement footer);
            Button confirm = ActionButton("기본 데이터 복원", "danger");
            confirm.clicked += () =>
            {
                TaskSystemDataLoader.DeleteOverride();
                ResetCampaignForDataChange();
                sheetDataStatus = "앱 기본 데이터 복원 완료 · 현재 패치 데이터를 사용합니다.";
                ClosePopup(overlay);
                Navigate("settings");
            };
            Button cancel = ActionButton("취소", "secondary");
            cancel.clicked += () => ClosePopup(overlay);
            footer.Add(confirm);
            footer.Add(cancel);
            ShowModal(overlay, dialog);
        }

        private void ResetCampaignForDataChange()
        {
            if (game != null && game.IsCompany && !game.IsLost) { game.EndCompany("중단"); SaveCompanyRecord(); }
            ProjectWSaveStore.Delete(CampaignSaveKey);
            game = new MilestoneSimulation();
            InitializeCompanyProfile();
            game.SetAutomaticOperations(automationEnabled);
            activeStakeholderRequestId = null;
            notifications.Clear();
            ResetNotificationTracking();
            RefreshNotificationUi();
            simulatedDayElapsed = 0f;
            lastAutomationUpdateAt = Time.unscaledTime;
        }

        private void ShowTitleOptions()
        {
            var overlay = Box("modal-overlay");
            var dialog = CreatePopupLayout("시작 옵션", "캠페인 데이터와 화면 환경을 관리합니다.",
                out ScrollView scroll, out VisualElement footer);
            Button theme = ActionButton(darkTheme ? "라이트 테마" : "다크 테마", "secondary");
            theme.clicked += ToggleTheme;
            Button motion = ActionButton(reduceMotion ? "기본 모션" : "모션 줄이기", "secondary");
            motion.clicked += ToggleReducedMotion;
            Button reset = ActionButton("캠페인 초기화", "danger");
            reset.clicked += ShowResetConfirmation;
            Button close = ActionButton("닫기", "primary");
            close.clicked += () => ClosePopup(overlay);
            scroll.Add(theme);
            scroll.Add(TouchLayoutButton());
            scroll.Add(motion);
            scroll.Add(reset);
            footer.Add(close);
            ShowModal(overlay, dialog);
        }

        private void ShowNotificationClearConfirmation()
        {
            var overlay = Box("modal-overlay");
            var dialog = CreatePopupLayout("알림 이력을 지울까요?", "현재 표시된 알림 이력이 모두 삭제됩니다.",
                out _, out VisualElement footer);
            Button confirm = ActionButton("알림 이력 삭제", "danger");
            confirm.clicked += () =>
            {
                notifications.Clear();
                ClosePopup(overlay);
                RefreshNotificationUi();
            };
            Button cancel = ActionButton("취소", "secondary");
            cancel.clicked += () => ClosePopup(overlay);
            footer.Add(confirm);
            footer.Add(cancel);
            ShowModal(overlay, dialog);
        }

        private void ShowResetConfirmation()
        {
            var overlay = Box("modal-overlay");
            var dialog = CreatePopupLayout("캠페인을 초기화할까요?", "진행 상황은 되돌릴 수 없습니다. 화면 설정은 유지됩니다.",
                out _, out VisualElement footer);
            Button confirm = ActionButton("초기화 확인", "danger");
            confirm.clicked += () =>
            {
                if (game.IsCompany && !game.IsLost) { game.EndCompany("중단"); SaveCompanyRecord(); }
                ProjectWSaveStore.Delete(CampaignSaveKey);
                game = new MilestoneSimulation();
                InitializeCompanyProfile();
                game.SetAutomaticOperations(automationEnabled);
                notifications.Clear();
                ResetNotificationTracking();
                RefreshNotificationUi();
                modalHost.Clear();
                ShowTitle();
            };
            Button cancel = ActionButton("취소", "secondary");
            cancel.clicked += () => ClosePopup(overlay);
            footer.Add(confirm);
            footer.Add(cancel);
            ShowModal(overlay, dialog);
        }

        private void ShowProgressResetConfirmation()
        {
            var overlay = Box("modal-overlay");
            var dialog = CreatePopupLayout("진행 상황을 리셋할까요?", "현재 캠페인의 날짜, 작업, 인원 상태와 메일 기록이 초기화됩니다.",
                out _, out VisualElement footer);
            Button confirm = ActionButton("진행상황 리셋 확인", "danger");
            confirm.clicked += () =>
            {
                if (game.IsCompany && !game.IsLost) { game.EndCompany("중단"); SaveCompanyRecord(); }
                ProjectWSaveStore.Delete(CampaignSaveKey);
                game = new MilestoneSimulation();
                InitializeCompanyProfile();
                game.SetAutomaticOperations(automationEnabled);
                activeStakeholderRequestId = null;
                notifications.Clear();
                ResetNotificationTracking();
                RefreshNotificationUi();
                ClosePopup(overlay);
                Navigate("overview");
            };
            Button cancel = ActionButton("취소", "secondary");
            cancel.clicked += () => ClosePopup(overlay);
            footer.Add(confirm);
            footer.Add(cancel);
            ShowModal(overlay, dialog);
        }

        private void AdvanceDay()
        {
            if (!OnSchedule) return;
            if (!game.CanAdvanceDay) { ShowBlockingModalIfNeeded(); return; }
            if (skipToNextEvent) game.AdvanceToNextEvent();
            else game.AdvanceDay();
            simulatedDayElapsed = 0f;
            lastAutomationUpdateAt = Time.unscaledTime;
            SaveAndRefresh(activePage);
        }

        private void ShowBlockingModalIfNeeded()
        {
            if (desktopScreen == null || desktopScreen.style.display != DisplayStyle.Flex) return;
            if (game.IsCompany && game.Company.ChoosingTeam) { ShowFounders(); return; }
            if (game.IsCompany && game.Company.ChoosingPolicy) { ShowPolicy(); return; }
            if (game.IsCompany && game.Company.Ended) { ShowCompanyEnd(); return; }
            if (game.IsCompany && game.Company.ChoosingResearch) { ShowResearchSelection(); return; }
            if (game.IsCompany && game.PendingDelivery != null) { ShowDeliveryReview(game.PendingDelivery); return; }
            if (game.IsCompany && game.Company.FirstUnreadNews > 0) { ShowBusinessNews(); return; }
            if (game.IsCompany && game.Company.Pending != null) { ShowCompanyOpportunity(); return; }
            if (game.IsLost)
            {
                ShowGameOverModal();
                return;
            }
            if (game.IsCompany && game.HasPendingCriticalChoice) { ShowCompanyStory(); return; }
            if (game.IsCompany && !string.IsNullOrEmpty(game.Company.LeaveWarning))
            {
                ShowLeaveWarning();
                return;
            }
            ShowIncidentModalIfNeeded();
        }

        private void ShowDeliveryReview(WorkGroup work)
        {
            if (HasOpenPopup()) return;
            WorkTask last = game.Tasks.FirstOrDefault(task => task.Id == work.ReviewTaskId);
            if (last == null) return;
            var overlay = Box("modal-overlay");
            var dialog = CreatePopupLayout("납기일 · 마지막 작업이 남았습니다", game.Date(game.Day) + " · " + work.Name,
                out ScrollView scroll, out VisualElement footer);
            string grade = MilestoneSimulation.QualityGrade(work.DueQuality);
            string target = MilestoneSimulation.QualityGrade(work.ExpectedQuality);
            scroll.Add(Text($"지금 납품하면 {grade}등급 · {work.DueQuality}점     /     고객 기대 {target}등급 · {work.ExpectedQuality}점 이상", "summary-title"));
            scroll.Add(Text($"{last.Name} · {last.Completion * 100:0}% 진행 · 남은 작업 {last.RemainingWork:0.#}인일", "body"));
            scroll.Add(Text($"오늘 납품 · 현재 등급 확정 · {game.Date(game.NextPayrollDay)}에 {MilestoneSimulation.Woon(work.RewardCredits)} 입금 예정", "body"));
            scroll.Add(Text(work.DueQuality < work.ExpectedQuality ? "기대 미달로 이 분야 견적 수주율 −15%p" : "기대 충족 · 납기 지연 없음", "muted"));
            scroll.Add(Text($"연장 협상 · {game.Date(work.ExtensionDay)}까지 작업을 계속하고 완성본으로 다시 평가합니다.", "body"));
            scroll.Add(Text($"목표 투입 {last.EffortPercent}% · 납기일과 동일한 품질 보정 {work.QualityAdjustment:+#;-#;0}% 적용", "muted"));
            scroll.Add(Text("지연으로 이 분야 견적 수주율 −10%p · 기대 충족 시 5%p 회복 · 연장 기한 초과 시 강제 야근 및 매일 0.5~3% 지체상금", "muted"));
            void Decide(bool extend)
            {
                if (!game.ResolveDelivery(work, extend)) return;
                ClosePopup(overlay);
                SaveAndRefresh(activePage);
            }
            CompanyAction(footer, grade + "등급으로 납품", () => Decide(false));
            CompanyAction(footer, "납기 연장 협상", () => Decide(true));
            ShowModal(overlay, dialog);
        }

        private void ShowLeaveWarning()
        {
            const string key = "leave-risk";
            if (modalHost.Q<VisualElement>(key) != null) return;
            var overlay = Box("modal-overlay");
            overlay.name = key;
            var dialog = CreatePopupLayout("연차로 인한 납기 지연 예상", "자동 진행 일시정지 · 현재 배정 기준",
                out ScrollView scroll, out VisualElement footer);
            AddLeaveRisk(scroll, game.Company.LeaveWarning, game.Company.LeaveHardRisk);
            void Dismiss(bool schedule)
            {
                if (schedule) focusedTaskId = game.Company.LeaveTaskId;
                game.Company.LeaveWarning = null;
                game.Company.LeaveTaskId = null;
                game.Company.LeaveHardRisk = false;
                ClosePopup(overlay);
                SaveAndRefresh(schedule ? "schedule" : activePage);
            }
            CompanyAction(footer, "일정 확인", () => Dismiss(true));
            CompanyAction(footer, "확인", () => Dismiss(false));
            ShowModal(overlay, dialog);
        }

        private static void AddLeaveRisk(VisualElement parent, string warning, bool hard)
        {
            if (string.IsNullOrEmpty(warning)) return;
            parent.Add(Badge(hard ? "하드 마감 초과 예상" : "소프트 마감 초과 예상", hard ? "error" : "warning"));
            parent.Add(Text(warning, "body"));
        }

        private void ShowGameOverModal()
        {
            const string popupName = "game-over";
            if (modalHost.Q<VisualElement>(popupName) != null) return;
            modalHost.Clear();
            var overlay = Box("modal-overlay");
            overlay.name = popupName;
            var dialog = CreatePopupLayout("진행 불능", "운영 자원이 모두 소진되어 캠페인을 계속할 수 없습니다.",
                out ScrollView scroll, out VisualElement footer);
            scroll.Add(Badge("GAME OVER", "error"));
            Button title = ActionButton("타이틀로 돌아가기", "primary");
            title.clicked += () =>
            {
                modalHost.Clear();
                ShowTitle();
            };
            footer.Add(title);
            ShowModal(overlay, dialog);
        }

        private void ShowIncidentModalIfNeeded()
        {
            MailEvent personnel = game.PendingPersonnelRequest;
            if (personnel != null)
            {
                ShowPersonnelInterviewModal(personnel);
                return;
            }
            MailEvent offer = game.PendingIncidentOffer;
            if (offer == null) return;
            string popupName = "incident-" + offer.Id;
            if (modalHost.Q<VisualElement>(popupName) != null) return;
            WorkGroup work = game.Groups.FirstOrDefault(group => group.Id == offer.TargetWorkId);
            if (work == null) return;

            var overlay = Box("modal-overlay");
            overlay.name = popupName;
            var dialog = CreatePopupLayout("돌발 임무 결정", work.Name,
                out ScrollView scroll, out VisualElement footer);
            scroll.Add(Badge("즉시 결정", "error"));
            scroll.Add(Text($"현재 자원 {game.Resources} · 거절 비용 {work.HardPenaltyCredits}", "body"));
            scroll.Add(Text($"마감 {game.Date(work.SoftDeadline)} / {game.Date(work.HardDeadline)}", "muted"));
            Button accept = ActionButton("일함 / 승인", "primary");
            accept.clicked += () => { game.AcceptIncidentWork(offer.Id); ClosePopup(overlay); SaveAndRefresh(activePage); };
            Button decline = ActionButton("거절", "danger");
            decline.clicked += () => { game.DeclineIncidentWork(offer.Id); ClosePopup(overlay); SaveAndRefresh(activePage); };
            footer.Add(accept);
            footer.Add(decline);
            ShowModal(overlay, dialog);
        }

        private void ShowPersonnelInterviewModal(MailEvent request)
        {
            if (request.PersonnelCrewIndex < 0 || request.PersonnelCrewIndex >= game.Crew.Count) return;
            string popupName = "personnel-" + request.Id;
            if (modalHost.Q<VisualElement>(popupName) != null) return;
            CrewMember crew = game.Crew[request.PersonnelCrewIndex];
            var overlay = Box("modal-overlay");
            overlay.name = popupName;
            bool leaveApproval = game.IsCompany && (request.PersonnelKind == PersonnelRequestKind.Illness || request.PersonnelKind == PersonnelRequestKind.FamilyEvent);
            if (leaveApproval && !request.PersonnelInterviewOpened) game.OpenPersonnelInterview(request.Id);
            var dialog = CreatePopupLayout(leaveApproval ? "휴가 승인" : "인사 면담", crew.Name + " · " +
                MilestoneSimulation.PersonnelRequestName(request.PersonnelKind),
                out ScrollView scroll, out VisualElement footer);
            scroll.Add(Badge("자동 진행 일시정지", request.PersonnelKind == PersonnelRequestKind.JobChange
                ? "error" : "warning"));
            scroll.Add(Text(request.Body, "body"));
            if (leaveApproval)
            {
                string warning = game.SpecialLeaveImpact(request, out bool hard);
                AddLeaveRisk(scroll, warning, hard);
            }
            scroll.Add(Text($"현재 상태 · 신뢰 {crew.Trust} · 불만 {crew.Dissatisfaction} · " +
                            $"피로 {crew.Fatigue} · 기본급 {game.CurrentBaseSalary(crew)}", "muted"));

            if (!request.PersonnelInterviewOpened)
            {
                Button interview = ActionButton("면담 시작", "primary");
                string mailId = request.Id;
                interview.clicked += () =>
                {
                    game.OpenPersonnelInterview(mailId);
                    ClosePopup(overlay);
                    SaveAndRefresh(activePage);
                };
                footer.Add(interview);
                scroll.Add(Text("면담을 시작하면 요청의 영향과 선택지를 검토합니다.", "caption"));
                ShowModal(overlay, dialog);
                return;
            }

            var effects = Box("personnel-effect-stack");
            effects.Add(Text("결정 영향", "summary-title"));
            effects.Add(Text(PersonnelApprovalEffect(request.PersonnelKind), "body"));
            effects.Add(Text(PersonnelRejectionEffect(request.PersonnelKind), "warning-text"));
            scroll.Add(effects);
            Button approve = ActionButton("요청 승인", "primary");
            approve.SetEnabled(game.CanApprovePersonnelRequest(request));
            string requestId = request.Id;
            approve.clicked += () =>
            {
                game.ResolvePersonnelRequest(requestId, true);
                ClosePopup(overlay);
                SaveAndRefresh(activePage);
            };
            Button reject = ActionButton("요청 거절", "danger");
            reject.clicked += () =>
            {
                game.ResolvePersonnelRequest(requestId, false);
                ClosePopup(overlay);
                SaveAndRefresh(activePage);
            };
            footer.Add(approve);
            footer.Add(reject);
            ShowModal(overlay, dialog);
        }

        private string PersonnelApprovalEffect(PersonnelRequestKind kind)
        {
            switch (kind)
            {
                case PersonnelRequestKind.JobChange:
                    return "승인 · 잔류 비용과 급여 인상 반영, 신뢰 회복, 이직 철회";
                case PersonnelRequestKind.Illness:
                    return "승인 · 치료비 지출, 즉시 병가, 피로와 관계 회복";
                case PersonnelRequestKind.Vacation:
                    return "승인 · 며칠 뒤 계획 휴가, 신뢰와 만족 회복";
                case PersonnelRequestKind.FamilyEvent:
                    return "승인 · 경조사 휴가 3일, 연차 차감 없음, 신뢰 회복";
                default:
                    return "승인 · 다음 급여부터 인상분 반영, 신뢰와 만족 회복";
            }
        }

        private static string PersonnelRejectionEffect(PersonnelRequestKind kind)
        {
            switch (kind)
            {
                case PersonnelRequestKind.JobChange:
                    return "거절 · 즉시 퇴사, 진행·예약·계획 배치 해제";
                case PersonnelRequestKind.Illness:
                    return "거절 · 건강 악화로 더 긴 업무 공백, 신뢰·멘탈 하락";
                case PersonnelRequestKind.Vacation:
                    return "거절 · 휴가는 취소되지만 불만과 이직 위험 상승";
                case PersonnelRequestKind.FamilyEvent:
                    return "거절 · 휴가는 취소되고 신뢰와 만족이 하락";
                default:
                    return "거절 · 급여는 유지되지만 불만과 이직 위험 상승";
            }
        }

        private void ToggleTheme()
        {
            darkTheme = !darkTheme;
            PlayerPrefs.SetInt(UiThemeKey, darkTheme ? 1 : 0);
            PlayerPrefs.Save();
            ApplyTheme();
            if (desktopScreen != null && desktopScreen.style.display == DisplayStyle.Flex)
                Navigate(activePage);
        }

        private void ApplyTheme()
        {
            if (appRoot == null) return;
            appRoot.EnableInClassList("theme-dark", darkTheme);
            appRoot.EnableInClassList("theme-light", !darkTheme);
        }

        private void ToggleReducedMotion()
        {
            reduceMotion = !reduceMotion;
            PlayerPrefs.SetInt(ReduceMotionKey, reduceMotion ? 1 : 0);
            PlayerPrefs.Save();
            ApplyMotionPreference();
            if (desktopScreen != null && desktopScreen.style.display == DisplayStyle.Flex)
                Navigate(activePage);
        }

        private void ApplyMotionPreference()
        {
            if (appRoot == null) return;
            BoilingLineElement.SetReducedMotion(reduceMotion);
            appRoot.EnableInClassList("reduce-motion", reduceMotion);
            if (!reduceMotion) return;
            cashDelta?.RemoveFromClassList("cash-fade");
            ReleaseEntranceClasses();
            if (notificationPanelClosing)
            {
                notificationPanelClosing = false;
                notificationPanelHideAt = float.MaxValue;
                notificationPanel.style.display = DisplayStyle.None;
                notificationPanel.RemoveFromClassList("motion-panel-exit");
            }
        }

        private void SaveAndRefresh(string page)
        {
            CaptureNotifications();
            ProjectWSaveStore.SaveCampaign(CampaignSaveKey, game.CreateSnapshot());
            Navigate(page);
            lastAutomationUpdateAt = Time.unscaledTime;
        }

        private void Update()
        {
            float now = Time.unscaledTime;
            TrackCompanyPlayTime(now);
            UpdateAutomaticSimulation(now);
            if (motionReleaseAt != float.MaxValue && now >= motionReleaseAt)
                ReleaseEntranceClasses();
            if (notificationPanelClosing && now >= notificationPanelHideAt)
            {
                notificationPanelClosing = false;
                notificationPanelHideAt = float.MaxValue;
                notificationPanel.RemoveFromClassList("motion-panel-exit");
                notificationPanel.style.display = DisplayStyle.None;
            }
            TickDeskMotion(now);
        }

        private void UpdateAutomaticSimulation(float now)
        {
            float elapsed = ProjectWUiProjection.ActiveFrameElapsed(now - lastAutomationUpdateAt);
            lastAutomationUpdateAt = now;
            if (game == null || desktopScreen == null || companyAppPaused ||
                desktopScreen.style.display != DisplayStyle.Flex)
                return;

            bool popupVisible = HasOpenPopup();
            if (automaticPopupPaused != popupVisible)
            {
                automaticPopupPaused = popupVisible;
                RefreshChrome();
            }
            if (!OnSchedule || !ProjectWUiProjection.ShouldAdvanceAutomatically(
                    automationEnabled, simulationPaused, popupVisible, game.IsLost))
            {
                UpdateNextDayProgress();
                return;
            }

            if (!game.IsCompany) game.ResolveAutomaticDecisions();
            if (!game.CanAdvanceDay)
            {
                RefreshChrome();
                ShowBlockingModalIfNeeded();
                return;
            }

            simulatedDayElapsed += elapsed;
            UpdateNextDayProgress();
            float duration = ProjectWUiProjection.SecondsPerDay(simulationSpeed);
            int countdown = (int)Math.Ceiling(Math.Max(0f, duration - simulatedDayElapsed));
            if (countdown != lastCountdownSecond)
            {
                lastCountdownSecond = countdown;
                RefreshChrome();
            }
            if (simulatedDayElapsed < duration) return;

            simulatedDayElapsed = 0f;
            lastCountdownSecond = -1;
            game.AdvanceDay();
            SaveAndRefresh(activePage);
        }

        private bool HasOpenPopup() =>
            modalHost != null &&
            modalHost.Q<VisualElement>(className: "live-popup") != null;

        private void ShowWorkerDetailPopup(string taskId, int crewIndex)
        {
            WorkTask task = game.Tasks.FirstOrDefault(item => item.Id == taskId);
            if (task == null || crewIndex < 0 || crewIndex >= game.Crew.Count)
                return;
            CrewMember crew = game.Crew[crewIndex];
            bool parallel = game.Tasks.Any(item => item != task &&
                ((item.AssignedCharacter == crewIndex && !item.IsParallelAssignment) ||
                 item.PlannedCharacter == crewIndex) &&
                item.State != TaskState.Complete && item.State != TaskState.Failed);
            float efficiency = game.AssignmentEfficiencyMultiplier(task.Id, crewIndex);
            int dissatisfaction = game.AssignmentDissatisfactionGain(
                task.Id, crewIndex, parallel);
            int activeTasks = game.Tasks.Count(item =>
                (item.AssignedCharacter == crewIndex || item.PlannedCharacter == crewIndex) &&
                item.State != TaskState.Complete && item.State != TaskState.Failed);

            var overlay = Box("modal-overlay");
            var dialog = CreatePopupLayout(crew.Name + " · 담당자 상세",
                $"{task.Name} · 전문 영역 {(crew.Specialty == task.RequiredRole ? "일치" : "불일치")}",
                out ScrollView scroll, out VisualElement footer);
            if (task.RequiredCompetencies != null)
                for (int index = 0; index < task.RequiredCompetencies.Length; index++)
                {
                    int competency = task.RequiredCompetencies[index];
                    int actual = competency >= 0 && competency < crew.Competencies.Length
                        ? crew.Competencies[competency] : CrewMember.MinimumCompetency;
                    int required = task.MinimumCompetencies != null &&
                                   index < task.MinimumCompetencies.Length
                        ? task.MinimumCompetencies[index] : 4;
                    scroll.Add(Text($"{CompetencyName(competency)}  {CrewMember.CompetencyGrade(actual)}급 " +
                                    $"/ 요구 {CrewMember.CompetencyGrade(required)}급",
                        actual >= required ? "body" : "muted"));
                }
            scroll.Add(Text($"예상 효율  {efficiency * 100f:0}%", "summary-title"));
            scroll.Add(Text($"예상 불만  +{dissatisfaction}/일 · 현재 {crew.Dissatisfaction}",
                dissatisfaction > 0 ? "muted" : "body"));
            scroll.Add(Text($"현재·계획 작업 {activeTasks}개 · {(parallel ? "강제 병행 예상" : "주 작업 배정")}", "caption"));
            Button close = ActionButton("닫기", "secondary");
            close.clicked += () => ClosePopup(overlay);
            footer.Add(close);
            ShowFloatingPopup(overlay, dialog);
        }

        private static string CrewStatsText(CrewMember crew)
        {
            return $"개발 {CrewMember.CompetencyGrade(crew.Competencies[0])} · " +
                   $"연구 {CrewMember.CompetencyGrade(crew.Competencies[1])} · " +
                   $"운영 {CrewMember.CompetencyGrade(crew.Competencies[2])} · " +
                   $"디자인 {CrewMember.CompetencyGrade(crew.Competencies[3])} · " +
                   $"품질 {CrewMember.CompetencyGrade(crew.Competencies[4])} · " +
                   $"사업 {CrewMember.CompetencyGrade(crew.Competencies[5])}";
        }

        private static string CompetencyName(int competency)
        {
            switch (competency)
            {
                case 0: return "소프트웨어 개발";
                case 1: return "분석·연구";
                case 2: return "사업 운영";
                case 3: return "디자인";
                case 4: return "품질·검증";
                default: return "기획·영업";
            }
        }

        private void SetPageHeader(string eyebrow, string title)
        {
            pageEyebrow.text = eyebrow;
            pageTitle.text = title;
        }

        private static ScrollView CreatePopupScroll()
        {
            var scroll = new ScrollView(ScrollViewMode.Vertical);
            // A touch ID can be reused at a distant position before the next down.
            // Observe releases before a button click can replace the row or open another popup.
            int activeTouch = -1;
            scroll.RegisterCallback<PointerDownEvent>(evt =>
            {
                if (evt.pointerType == PointerType.touch && evt.isPrimary)
                    activeTouch = evt.pointerId;
            }, TrickleDown.TrickleDown);
            scroll.RegisterCallback<PointerUpEvent>(evt =>
            {
                if (evt.pointerId == activeTouch) activeTouch = -1;
            }, TrickleDown.TrickleDown);
            scroll.RegisterCallback<PointerCancelEvent>(evt =>
            {
                if (evt.pointerId == activeTouch) activeTouch = -1;
            }, TrickleDown.TrickleDown);
            scroll.RegisterCallback<PointerMoveEvent>(evt =>
            {
                if (evt.pointerType != PointerType.touch || !evt.isPrimary) return;
                if (evt.pointerId != activeTouch || evt.pressedButtons == 0)
                    evt.StopPropagation();
            }, TrickleDown.TrickleDown);
            return scroll;
        }

        // All popup-wide actions belong to the footer. Item controls stay with their rows.
        public static VisualElement CreatePopupLayout(string title, string subtitle,
            out ScrollView body, out VisualElement footer)
        {
            var dialog = Section(title, null);
            dialog.AddToClassList("popup-window");
            body = CreatePopupScroll();
            body.AddToClassList("popup-body");
            body.style.flexGrow = 1f;
            if (!string.IsNullOrEmpty(subtitle)) body.Add(Text(subtitle, "muted"));
            dialog.Add(body);
            footer = Box("popup-footer");
            dialog.Add(footer);
            return dialog;
        }

        private void ShowModal(VisualElement overlay, VisualElement dialog)
        {
            ShowPopup(overlay, dialog, true);
        }

        private void ShowFloatingPopup(VisualElement overlay, VisualElement dialog)
        {
            ShowPopup(overlay, dialog, false);
        }

        private void ShowPopup(VisualElement overlay, VisualElement dialog, bool blocking)
        {
            popupSequence++;
            if (string.IsNullOrEmpty(overlay.name)) overlay.name = "popup-" + popupSequence;
            overlay.EnableInClassList("is-floating", !blocking);
            if (!blocking) overlay.pickingMode = PickingMode.Ignore;

            float viewportWidth = root.resolvedStyle.width;
            float viewportHeight = root.resolvedStyle.height;
            float popupWidth = viewportWidth > 0f ? Math.Min(560f, Math.Max(280f, viewportWidth - 32f)) : 560f;
            float popupHeight = viewportHeight > 0f ? Math.Min(620f, Math.Max(260f, viewportHeight - 32f)) : 520f;
            float popupLeft = ProjectWUiProjection.CenteredPopupOffset(viewportWidth, popupWidth);
            float popupTop = ProjectWUiProjection.CenteredPopupOffset(viewportHeight, popupHeight);
            overlay.AddToClassList("live-popup");
            AddBoilingLine(dialog, BoilingLineMode.Frame, "boiling-line-popup", 1.6f, 1.6f);
            dialog.style.position = Position.Absolute;
            dialog.style.left = popupLeft;
            dialog.style.top = popupTop;
            dialog.style.width = popupWidth;
            dialog.style.height = popupHeight;

            // The overlay spans the viewport. Keep the same dialog and pending choice on resize.
            bool manuallyPlaced = false;
            overlay.RegisterCallback<GeometryChangedEvent>(_ =>
            {
                viewportWidth = overlay.resolvedStyle.width;
                viewportHeight = overlay.resolvedStyle.height;
                if (!(viewportWidth > 0 && viewportHeight > 0)) return;
                popupWidth = Math.Min(manuallyPlaced ? popupWidth : 560f, Math.Max(1f, viewportWidth - 16f));
                popupHeight = Math.Min(manuallyPlaced ? popupHeight : 620f, Math.Max(1f, viewportHeight - 16f));
                popupLeft = manuallyPlaced ? Math.Max(8f, Math.Min(popupLeft, viewportWidth - popupWidth - 8f))
                    : ProjectWUiProjection.CenteredPopupOffset(viewportWidth, popupWidth);
                popupTop = manuallyPlaced ? Math.Max(8f, Math.Min(popupTop, viewportHeight - popupHeight - 8f))
                    : ProjectWUiProjection.CenteredPopupOffset(viewportHeight, popupHeight);
                dialog.style.left = popupLeft;
                dialog.style.top = popupTop;
                dialog.style.width = popupWidth;
                dialog.style.height = popupHeight;
            });

            VisualElement dragHandle = Box("popup-drag-region");
            bool dragging = false;
            int dragPointerId = -1;
            Vector3 dragStart = Vector3.zero;
            float dragLeftStart = popupLeft;
            float dragTopStart = popupTop;
            dragHandle.RegisterCallback<PointerDownEvent>(pointerEvent =>
            {
                dragging = true;
                dragPointerId = pointerEvent.pointerId;
                dragStart = pointerEvent.position;
                dragLeftStart = popupLeft;
                dragTopStart = popupTop;
                dragHandle.AddToClassList("is-active");
                dialog.AddToClassList("is-dragging");
                dragHandle.CapturePointer(dragPointerId);
            });
            dragHandle.RegisterCallback<PointerMoveEvent>(pointerEvent =>
            {
                if (!dragging || pointerEvent.pointerId != dragPointerId) return;
                manuallyPlaced = true;
                Vector3 delta = pointerEvent.position - dragStart;
                viewportWidth = root.resolvedStyle.width;
                viewportHeight = root.resolvedStyle.height;
                popupLeft = Math.Max(8f, Math.Min(dragLeftStart + delta.x,
                    Math.Max(8f, viewportWidth - popupWidth - 8f)));
                popupTop = Math.Max(8f, Math.Min(dragTopStart + delta.y,
                    Math.Max(8f, viewportHeight - popupHeight - 8f)));
                dialog.style.left = popupLeft;
                dialog.style.top = popupTop;
            });
            dragHandle.RegisterCallback<PointerUpEvent>(pointerEvent =>
            {
                if (!dragging || pointerEvent.pointerId != dragPointerId) return;
                dragging = false;
                dragHandle.RemoveFromClassList("is-active");
                dialog.RemoveFromClassList("is-dragging");
                dragHandle.ReleasePointer(dragPointerId);
                dragPointerId = -1;
            });
            dialog.Q<VisualElement>(className: "section-title").Add(dragHandle);

            void AddResizeBorder(string edgeClass, bool resizeFromLeft,
                bool resizeWidth, bool resizeHeight)
            {
                VisualElement resizeBorder = Box("popup-resize-border");
                resizeBorder.AddToClassList(edgeClass);
                bool resizing = false;
                int resizePointerId = -1;
                Vector3 resizeStart = Vector3.zero;
                float leftStart = popupLeft;
                float widthStart = popupWidth;
                float heightStart = popupHeight;
                resizeBorder.RegisterCallback<PointerDownEvent>(pointerEvent =>
                {
                    resizing = true;
                    resizePointerId = pointerEvent.pointerId;
                    resizeStart = pointerEvent.position;
                    leftStart = popupLeft;
                    widthStart = popupWidth;
                    heightStart = popupHeight;
                    resizeBorder.CapturePointer(resizePointerId);
                });
                resizeBorder.RegisterCallback<PointerMoveEvent>(pointerEvent =>
                {
                    if (!resizing || pointerEvent.pointerId != resizePointerId) return;
                    manuallyPlaced = true;
                    Vector3 delta = pointerEvent.position - resizeStart;
                    viewportWidth = root.resolvedStyle.width;
                    viewportHeight = root.resolvedStyle.height;
                    if (resizeWidth && resizeFromLeft)
                    {
                        float rightStart = leftStart + widthStart;
                        float minimumWidth = Math.Min(360f, Math.Max(1f, rightStart - 8f));
                        popupLeft = Math.Max(8f, Math.Min(leftStart + delta.x,
                            rightStart - minimumWidth));
                        popupWidth = rightStart - popupLeft;
                        dialog.style.left = popupLeft;
                        dialog.style.width = popupWidth;
                    }
                    else if (resizeWidth)
                    {
                        float maximumWidth = Math.Max(1f, viewportWidth - popupLeft - 8f);
                        float minimumWidth = Math.Min(360f, maximumWidth);
                        popupWidth = Math.Max(minimumWidth,
                            Math.Min(maximumWidth, widthStart + delta.x));
                        dialog.style.width = popupWidth;
                    }
                    if (resizeHeight)
                    {
                        float maximumHeight = Math.Max(1f, viewportHeight - popupTop - 8f);
                        float minimumHeight = Math.Min(320f, maximumHeight);
                        popupHeight = Math.Max(minimumHeight,
                            Math.Min(maximumHeight, heightStart + delta.y));
                        dialog.style.height = popupHeight;
                    }
                });
                resizeBorder.RegisterCallback<PointerUpEvent>(pointerEvent =>
                {
                    if (!resizing || pointerEvent.pointerId != resizePointerId) return;
                    resizing = false;
                    resizeBorder.ReleasePointer(resizePointerId);
                    resizePointerId = -1;
                });
                dialog.Add(resizeBorder);
            }

            AddResizeBorder("is-left", true, true, false);
            AddResizeBorder("is-right", false, true, false);
            AddResizeBorder("is-bottom", false, false, true);
            AddResizeBorder("is-corner", false, true, true);
            overlay.Add(dialog);
            modalHost.Add(overlay);
            enteringPopup?.RemoveFromClassList("motion-modal-enter");
            enteringPopup = overlay;
            QueueEntrance(overlay, "motion-modal-enter");
        }

        private void ClosePopup(VisualElement overlay)
        {
            if (overlay == null) return;
            if (reduceMotion) { overlay.RemoveFromHierarchy(); return; }
            // Release the simulation gate immediately. Only the disabled visual fades out.
            closingPopup?.RemoveFromHierarchy();
            closingPopup = overlay;
            overlay.name = string.Empty;
            overlay.RemoveFromClassList("live-popup");
            overlay.SetEnabled(false);
            overlay.AddToClassList("motion-modal-exit");
            closeAt = Time.unscaledTime + .13f;
        }

        private void QueueEntrance(VisualElement element, string className)
        {
            if (reduceMotion || element == null) return;
            element.RemoveFromClassList(className);
            element.AddToClassList(className);
            motionReleaseAt = Time.unscaledTime + 0.035f;
        }

        private void ReleaseEntranceClasses()
        {
            motionReleaseAt = float.MaxValue;
            enteringPopup?.RemoveFromClassList("motion-modal-enter");
            enteringPopup = null;
            cashDelta?.RemoveFromClassList("cash-enter");
            notificationToastHost?.RemoveFromClassList("motion-toast-enter");
            notificationPanel?.RemoveFromClassList("motion-panel-enter");
        }

        private static VisualElement Box(string className)
        {
            var element = new VisualElement();
            element.AddToClassList(className);
            return element;
        }

        private static void AddBoilingLine(VisualElement element, BoilingLineMode mode,
            string variantClass, float amplitude, float strokeWidth)
        {
            if (element == null) return;
            var line = new BoilingLineElement(mode, amplitude, strokeWidth);
            line.AddToClassList("boiling-line");
            line.AddToClassList(variantClass);
            element.Add(line);
        }

        private static Label Text(string value, string className)
        {
            var label = new Label(value);
            label.AddToClassList(className);
            return label;
        }

        private static VisualElement Section(string title, string subtitle)
        {
            var section = Box("section-card");
            AddBoilingLine(section, BoilingLineMode.Frame,
                "boiling-line-frame", 0.95f, 1.25f);
            section.Add(Text(title, "section-title"));
            if (!string.IsNullOrEmpty(subtitle)) section.Add(Text(subtitle, "muted"));
            return section;
        }

        private static VisualElement Metric(string title, string value, string caption)
        {
            var card = Box("metric-card");
            card.Add(Text(caption, "eyebrow"));
            card.Add(Text(value, "metric-value"));
            card.Add(Text(title, "muted"));
            return card;
        }

        private static Label Badge(string value, string intent)
        {
            Label badge = Text(value, "badge");
            badge.AddToClassList("badge-" + intent);
            return badge;
        }

        private static VisualElement CompactListRow(string title, string meta,
            string badgeText, string badgeIntent, Action open)
        {
            var row = Box("summary-row");
            if (!string.IsNullOrEmpty(badgeText)) row.Add(Badge(badgeText, badgeIntent));
            Button detail = ActionButton(title + (string.IsNullOrEmpty(meta) ? string.Empty : "  ·  " + meta),
                "secondary");
            detail.style.flexGrow = 1f;
            detail.clicked += open;
            row.Add(detail);
            return row;
        }

        private static VisualElement Progress(string label, int value)
        {
            var group = Box("progress-group");
            var header = Box("progress-header");
            header.Add(Text(label, "muted"));
            header.Add(Text(value.ToString(), "caption"));
            group.Add(header);
            var track = Box("progress-track");
            var fill = Box("progress-fill");
            fill.style.width = Length.Percent(Math.Max(0, Math.Min(100, value)));
            track.Add(fill);
            group.Add(track);
            return group;
        }

        private static Label Empty(string message) => Text(message, "empty-state");

        private static Button ActionButton(string label, string variant)
        {
            var button = new Button { text = label };
            button.AddToClassList("ds-button");
            button.AddToClassList("button-" + variant);
            return button;
        }

        private List<WorkTask> WorkTasks(string workId) =>
            game.Tasks.Where(task => task.GroupId == workId).ToList();

        private bool RecordBelongsToCrew(TaskRecord record, int crewIndex)
        {
            if (record == null || crewIndex < 0 || crewIndex >= game.Crew.Count) return false;
            return record.CrewIndex == crewIndex ||
                   (record.CrewIndex < 0 && record.Actor == game.Crew[crewIndex].Name);
        }

        private float CrewRecordedOutput(List<WorkTask> tasks, int crewIndex)
        {
            float total = 0f;
            foreach (WorkTask task in tasks)
                if (task.Records != null)
                    foreach (TaskRecord record in task.Records)
                        if (RecordBelongsToCrew(record, crewIndex)) total += record.Output;
            return total;
        }

        private float TotalRecordedOutput(List<WorkTask> tasks)
        {
            float total = 0f;
            foreach (WorkTask task in tasks)
                if (task.Records != null)
                    foreach (TaskRecord record in task.Records)
                        if (record != null && record.Output > 0f) total += record.Output;
            return total;
        }

        private int CrewTouchedTaskCount(List<WorkTask> tasks, int crewIndex)
        {
            int count = 0;
            foreach (WorkTask task in tasks)
            {
                bool touched = false;
                if (task.Records != null)
                    foreach (TaskRecord record in task.Records)
                        if (RecordBelongsToCrew(record, crewIndex)) { touched = true; break; }
                if (touched) count++;
            }
            return count;
        }

        private string WorkStarter(List<WorkTask> tasks)
        {
            int earliest = int.MaxValue;
            string actor = "기록 없음";
            foreach (WorkTask task in tasks)
                if (task.Records != null)
                    foreach (TaskRecord record in task.Records)
                        if (record != null && record.Day > 0 && record.Actor != "SYSTEM" &&
                            record.Day < earliest)
                        {
                            earliest = record.Day;
                            actor = record.Actor;
                        }
            return actor;
        }

        private string WorkCloser(List<WorkTask> tasks, WorkGroup work)
        {
            if (work.State == WorkState.Failed) return work.LateDays > 0 ? "배상 해지" : "마감 실패";
            int latest = 0;
            string actor = work.State == WorkState.Complete ? "SYSTEM" : "진행 중";
            foreach (WorkTask task in tasks)
                if (task.CompletedDay >= latest && task.CompletedDay > 0 &&
                    task.LastWorker >= 0 && task.LastWorker < game.Crew.Count)
                {
                    latest = task.CompletedDay;
                    actor = game.Crew[task.LastWorker].Name;
                }
            return actor;
        }

        private static string WorkHistoryEvaluation(WorkGroup work, int endDay)
        {
            if (work.LateDays > 0)
                return (work.InBreach ? "비상근무" : work.State == WorkState.Failed ? "배상 해지" : "지연 납품") +
                    " · " + work.LateDays + "일 · 지체상금 " + MilestoneSimulation.Woon(work.Damages);
            if (work.State == WorkState.Failed) return "하드 마감 초과 · 미완료 종료";
            if (work.State != WorkState.Complete) return "진행 중 · 결과 평가 대기";
            if (work.PortfolioTarget) return "기초 연구 완료";
            if (work.AcceptedPartial) return "납기일 현 상태 납품";
            if (work.DeliveryExtended) return "연장 협의 후 납품";
            if (endDay <= work.SoftDeadline) return "소프트 마감 내 완료 · 우수";
            if (endDay <= work.HardDeadline) return "하드 마감 내 완료 · 보통";
            return "마감 후 완료 · 지연";
        }

        private bool CrewWorkedOnPlanning(int crewIndex)
        {
            foreach (WorkTask task in game.Tasks)
            {
                if (task.GroupId != MilestoneSimulation.PlanningWorkId || task.Records == null) continue;
                foreach (TaskRecord record in task.Records)
                    if (RecordBelongsToCrew(record, crewIndex)) return true;
            }
            return false;
        }

        private string ProposalTitle(ReadyMadeProposal proposal)
        {
            RandomTaskTarget target = game.ProposalTargets.FirstOrDefault(item => item.Id == proposal.TargetId);
            string title = target?.Text ?? proposal.TargetId;
            var actions = new List<string>();
            if (proposal.ActionIds != null)
                foreach (string actionId in proposal.ActionIds)
                {
                    RandomTaskAction action = game.ProposalActions.FirstOrDefault(item => item.Id == actionId);
                    if (action != null) actions.Add(action.Text);
                }
            return actions.Count == 0 ? title : title + " · " + string.Join(", ", actions);
        }

        private static string ProposalStageLabel(MailEvent mail)
        {
            if (mail.Resolved && mail.ProposalStage == ProposalStage.Declined) return "보류";
            switch (mail.ProposalStage)
            {
                case ProposalStage.Accepted: return "승인";
                case ProposalStage.Question: return mail.Resolved ? "보완 제출" : "보완 요청";
                case ProposalStage.Declined: return "거절";
                case ProposalStage.Draft: return "작성 중";
                default: return mail.Read ? "확인" : "NEW";
            }
        }

        private static string WorkStateLabel(WorkState state)
        {
            switch (state)
            {
                case WorkState.InProgress: return "진행 중";
                case WorkState.Complete: return "완료";
                case WorkState.Failed: return "실패";
                case WorkState.Locked: return "잠김";
                default: return "대기";
            }
        }

        private static string ConditionIntent(CrewMember crew) =>
            crew.Departed || crew.InjuryDays > 0 || crew.Fatigue >= 80 ? "error" :
            crew.PersonalLeaveDays > 0 || crew.Fatigue >= 55 ? "warning" : "success";

        private static string DeadlineIntent(WorkGroup work) =>
            work.Id == MilestoneSimulation.PlanningWorkId ? "accent" :
            work.State == WorkState.Failed ? "error" : work.SoftDeadlineMissed ? "warning" : "neutral";

        private static string StateLabel(TaskState state)
        {
            switch (state)
            {
                case TaskState.Active: return "진행 중";
                case TaskState.Complete: return "완료";
                case TaskState.Locked: return "잠김";
                case TaskState.Failed: return "실패";
                default: return "대기";
            }
        }

        private void OnDestroy()
        {
        }
    }
}
