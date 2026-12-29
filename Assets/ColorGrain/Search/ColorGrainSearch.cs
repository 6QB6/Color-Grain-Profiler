using System;
using System.Collections.Generic;
using System.IO;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.XR;
using UnityEngine.XR.Interaction.Toolkit.Inputs;

namespace ColorGrain.Search
{
    // Ten-minute open-loop color foraging task. The display never reacts to gaze or to
    // buttons while the task runs: everything on screen is a function of the task clock.
    // The participant's found-it press is only recorded.
    [DefaultExecutionOrder(100)]
    public sealed class ColorGrainSearch : MonoBehaviour
    {
        private enum Stage
        {
            Participant, Instructions, Align, Validation, ValidationResult, HeadSync, Intro, Task, Pause, Complete, Error
        }

        private enum Step { PreValidation, PreHeadSync, Practice, Main, PostValidation, PostHeadSync, Done }

        private const string IdCharacters = "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789_-";
        private const string LookInstructions =
            "화면에는 여러 개의 원이 나타납니다.\n"
            + "주변과 색이 조금 다른 원을 찾아주세요.\n";
        private const string ResponseInstructions =
            "찾으면 그 원을 잠깐 바라보면서\n"
            + "조준 없이 컨트롤러 트리거를 한 번 당기고 다음 원을 찾아주세요.\n";
        private const string NoResponseInstructions =
            "찾으면 그 원을 잠깐 바라보고 다음 원을 찾아주세요.\n"
            + "버튼은 누르지 않습니다.\n";
        private const string RampInstructions =
            "색은 서서히 달라집니다.\n"
            + "확실해질 때까지 기다리지 말고, 다르다고 느끼면 바로 찾은 것입니다.\n";
        private const string SizeInstructions = "가끔은 색이 아니라 크기가 조금 큰 원도 있습니다.\n";
        private const string SearchInstructions = "화면 전체를 자유롭게 탐색해주세요.";
        private static readonly Vector3 AlignmentBackground = new Vector3(.16f, .16f, .16f);
        private static readonly string[] StageNames = Enum.GetNames(typeof(Stage));
        private static readonly string[] StepNames = Enum.GetNames(typeof(Step));

        [SerializeField] private GameObject rigPrefab = null;
        [SerializeField] private Shader searchShader = null;
        [SerializeField] private Font koreanFont = null;
        [SerializeField] private StudySettings settings = new StudySettings();
        [SerializeField] private SearchSettings search = new SearchSettings();
        [SerializeField, Tooltip("Optional. Found in the scene when left empty.")]
        private GazeSource gazeSource = null;
        [SerializeField] private bool forceEditorDebug = false;
        [SerializeField] private bool displayColorCalibrated = false;
        [SerializeField, TextArea] private string displayCalibrationNotes = "";

        private readonly List<XRDisplaySubsystem> displays = new List<XRDisplaySubsystem>();
        private Camera eyeCamera;
        private GameObject rigContainer;
        private SearchPanel panel;
        private InputAction stick;
        private InputAction confirm;
        private InputAction alignPause;
        private InputAction response;
        private Keyboard keyboard;
        private SearchLog log;
        private NeonRemote neon;
        private SearchPlan plan;
        private SearchPhasePlan phase;
        private SearchEvaluator evaluator;
        private SearchMosaic.Image mosaic;
        private Vector3[] itemSrgb;
        private float[] itemDiameters;
        private Stage stage = Stage.Participant;
        private Step step = Step.PreValidation;
        private Action afterAlign;
        private bool production;
        private bool wasHeadTracked;
        private bool panelPositioned;
        private bool summaryWritten;
        private int idSelection;
        private int lastMenuDirection;
        private float nextMenuStep;
        private string participantId = "";
        private string feedback = "";
        private string axisLabel = "";
        private float feedbackUntil;

        // Task clock. It only advances while the stimulus is on screen.
        private double segmentStartMs;
        private double accumulatedSeconds;
        private double taskSeconds;
        private bool breakTaken;
        private bool firstFrameOfSegment;
        private float arrayVisibility;
        private int lastBlock;

        // Validation and head synchronization.
        private ValidationRecord validation;
        private double stageStartMs;
        private int validationIndex;
        private bool validationSampling;
        private float[] errorSums;
        private int[] errorCounts;

        // Bookkeeping for the run summary.
        private double lastFrameMs;
        private double nextFlushMs;
        private double nextNeonCheckMs;
        private int loggedFrames;
        private int taskFrames;
        private int longTaskFrames;
        private int clampedFrames;
        private int gazeSamples;
        private int clockSamples;
        private int responses;

        private static bool LinuxDesktop => Application.platform == RuntimePlatform.LinuxEditor
            || Application.platform == RuntimePlatform.LinuxPlayer;
        private bool CanUseDebug => LinuxDesktop || Application.isEditor || Debug.isDebugBuild;

#if UNITY_EDITOR_LINUX
        // Same reason as in ColorGrainExperiment: XR Management must not start in the Linux Editor.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void SkipLinuxEditorXR()
        {
            UnityEngine.XR.Management.XRGeneralSettings.Instance = null;
        }
#endif
        private float Distance => settings.viewingDistanceMetres;
        private string RootDirectory => Path.Combine(Application.persistentDataPath, "ColorGrainExperiment");
        private string ConfirmHint => production ? settings.confirmLabel : "Enter";
        private string TaskInstructions => LookInstructions + (search.Ramp ? RampInstructions : "")
            + (search.responseBindings.Length > 0 ? ResponseInstructions : NoResponseInstructions)
            + (search.sizeTargetFraction > 0f ? SizeInstructions : "") + SearchInstructions;
        private string AlignHint => production ? settings.alignPauseLabel : "R";

        private void Awake()
        {
            try
            {
                settings.Validate();
                search.Validate();
                axisLabel = SearchProtocol.AxisLabel(search);
                if (rigPrefab == null || searchShader == null || koreanFont == null)
                    throw new InvalidOperationException("The scene requires the XR rig, search shader and Korean font.");
                if (GraphicsSettings.currentRenderPipeline is not UniversalRenderPipelineAsset)
                    throw new InvalidOperationException("ColorGrainSearch requires URP.");

                eyeCamera = CreateFixedRig();
                panel = new SearchPanel(transform, Distance, search, searchShader, koreanFont);
                stick = CreateAction("Select character", InputActionType.Value, settings.stickBinding, "Axis");
                confirm = CreateAction("Confirm", InputActionType.Button, settings.confirmBinding, "Button");
                alignPause = CreateAction("Align or pause", InputActionType.Button, settings.alignPauseBinding, "Button");
                if (search.responseBindings.Length > 0)
                {
                    response = new InputAction("Found target", InputActionType.Button, expectedControlType: "Button");
                    foreach (string binding in search.responseBindings)
                        response.AddBinding(binding);
                    response.Enable();
                }
                if (search.background == SearchBackground.Mosaic)
                {
                    mosaic = SearchMosaic.Render(search, settings.paletteSrgb, Distance);
                    panel.SetMosaic(mosaic);
                }
                if (gazeSource == null)
                    gazeSource = FindObjectOfType<GazeSource>();
                if (gazeSource != null)
                    gazeSource.SampleReady += OnGaze;
                lastFrameMs = SearchClock.UnixMs;
                Debug.Log("ColorGrainSearch data: " + RootDirectory);
            }
            catch (Exception exception)
            {
                Fail(exception);
            }
        }

        private Camera CreateFixedRig()
        {
            rigContainer = new GameObject("Tracked XR Rig");
            rigContainer.transform.SetParent(transform, false);
            rigContainer.SetActive(false);
            GameObject rig = Instantiate(rigPrefab, rigContainer.transform, false);
            Camera camera = rig.GetComponentInChildren<Camera>(true);
            if (camera == null)
                throw new InvalidOperationException("The XR Origin prefab has no camera.");
            foreach (MonoBehaviour behaviour in rig.GetComponentsInChildren<MonoBehaviour>(true))
                if (behaviour != null && behaviour is not TrackedPoseDriver && behaviour is not XROrigin
                    && behaviour is not InputActionManager && behaviour is not UniversalAdditionalCameraData)
                    behaviour.enabled = false;
            foreach (CharacterController controller in rig.GetComponentsInChildren<CharacterController>(true))
                controller.enabled = false;

            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.black;
            camera.allowHDR = false;
            camera.allowMSAA = false;
            camera.allowDynamicResolution = false;
            var data = camera.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = false;
            data.allowHDROutput = false;
            data.antialiasing = AntialiasingMode.None;
            data.dithering = false;
            data.renderShadows = false;
            rigContainer.SetActive(true);
            return camera;
        }

        private static InputAction CreateAction(string name, InputActionType type, string binding, string control)
        {
            var action = new InputAction(name, type, binding, expectedControlType: control);
            action.Enable();
            return action;
        }

        private void Update()
        {
            if (panel == null || stage == Stage.Error)
                return;
            try
            {
                RefreshKeyboard();
                Tick();
            }
            catch (Exception exception)
            {
                Fail(exception);
            }
        }

        private void Tick()
        {
            double now = SearchClock.UnixMs;
            float deltaMs = (float)(now - lastFrameMs);
            lastFrameMs = now;

            bool tracked = !LinuxDesktop && HeadTracked();
            if ((!tracked && log == null) || (log != null && !production))
                FitDesktopView();
            if (!panelPositioned || (stage == Stage.Participant && tracked && !wasHeadTracked))
            {
                panel.Recenter(eyeCamera.transform);
                panelPositioned = true;
            }
            wasHeadTracked = tracked;
            ServiceNeon(now);

            bool debugKeys = log == null || !production;
            bool enter = debugKeys && keyboard != null
                && (keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame);
            bool pressedConfirm = !LinuxDesktop && confirm.WasPressedThisFrame();
            bool pressedAlignPause = (!LinuxDesktop && alignPause.WasPressedThisFrame())
                || (debugKeys && keyboard != null && (keyboard.escapeKey.wasPressedThisFrame || keyboard.rKey.wasPressedThisFrame));
            bool accept = pressedConfirm || enter;
            // The found-it press. Space stands in for the trigger in keyboard debugging.
            bool pressedResponse = response != null && ((!LinuxDesktop && response.WasPressedThisFrame())
                || (debugKeys && keyboard != null && keyboard.spaceKey.wasPressedThisFrame));
            // A phase can end during this frame, so remember which one the press belongs to.
            SearchPhasePlan pressedIn = pressedResponse && stage == Stage.Task ? phase : null;

            bool running = stage == Stage.Align || stage == Stage.Validation || stage == Stage.HeadSync
                || stage == Stage.Task;
            if (running && ((production && !tracked) || (pressedAlignPause && stage != Stage.Align)))
                Interrupt(production && !tracked ? "tracking_lost" : "paused_by_operator");

            switch (stage)
            {
                case Stage.Participant:
                    ParticipantScreen(tracked, LinuxDesktop ? 0f : ReadStick(), enter, pressedConfirm, pressedAlignPause);
                    break;
                case Stage.Instructions:
                    if (accept)
                    {
                        step = Step.PreValidation;
                        BeginAlignment(EnterStep);
                    }
                    else
                        panel.ShowText(TaskInstructions + "\n\n먼저 시선 추적을 확인하고 "
                            + $"{Duration(search.practiceSeconds)} 동안 연습합니다.\n{ConfirmHint}  계속", "");
                    break;
                case Stage.Align:
                    AlignScreen(tracked, accept, pressedAlignPause);
                    break;
                case Stage.Validation:
                    ValidationScreen(now);
                    break;
                case Stage.ValidationResult:
                    if (accept)
                    {
                        step++;
                        EnterStep();
                    }
                    else if (pressedAlignPause)
                        BeginValidation();
                    else
                        panel.ShowText(ValidationMessage() + $"\n\n{ConfirmHint}  계속   {AlignHint}  다시 검증", "");
                    break;
                case Stage.HeadSync:
                    if (now - stageStartMs >= 1000.0 * search.headSyncSeconds)
                    {
                        Mark("head_sync.end");
                        step++;
                        EnterStep();
                    }
                    else
                        panel.ShowText("고개를 위아래로 세 번, 좌우로 세 번\n천천히 움직여 주세요.", "");
                    break;
                case Stage.Intro:
                    if (accept)
                        BeginAlignment(BeginTask);
                    else
                        panel.ShowText(step == Step.Practice
                            ? TaskInstructions + $"\n\n{Duration(search.practiceSeconds)} 동안 연습합니다.\n{ConfirmHint}  시작"
                            : TaskInstructions + $"\n\n본 과제는 {Duration(search.mainSeconds)}입니다."
                                + (plan.main.pauseAtSeconds > 0f ? " 중간에 한 번 쉽니다." : "")
                                + $"\n{ConfirmHint}  시작", "");
                    break;
                case Stage.Task:
                    RunTask(now, deltaMs);
                    break;
                case Stage.Pause:
                    if (accept && (!production || tracked))
                        BeginAlignment(afterAlign);
                    else
                        panel.ShowText(production && !tracked ? "헤드셋 추적을 기다리고 있습니다."
                            : $"잠시 쉬어 가세요.\n{ConfirmHint}  다시 정렬하고 계속", "");
                    break;
                case Stage.Complete:
                    panel.ShowText("과제가 끝났고 기록을 저장했습니다.\n참여해 주셔서 감사합니다.", "");
                    break;
            }

            panel.Apply();
            if (log == null || stage == Stage.Participant || stage == Stage.Error)
                return;
            if (pressedIn != null)
                LogResponse(now, pressedIn);
            LogFrame(now, deltaMs);
            if (now >= nextFlushMs)
            {
                log.Flush(false);
                nextFlushMs = now + 1000.0 * search.flushIntervalSeconds;
            }
        }

        private void ParticipantScreen(bool tracked, float input, bool enter, bool pressedConfirm, bool align)
        {
            if (SceneSwitch.Available(SceneSwitch.ProfilerScene) && SceneSwitch.Requested(keyboard))
            {
                SceneSwitch.Load(SceneSwitch.ProfilerScene);
                return;
            }
            if (align)
                panel.Recenter(eyeCamera.transform);

            if (keyboard != null && keyboard.backspaceKey.wasPressedThisFrame && participantId.Length > 0)
                participantId = participantId.Substring(0, participantId.Length - 1);
            float keyboardMenu = KeyboardAxis();
            int direction = input + keyboardMenu > .5f ? 1 : input + keyboardMenu < -.5f ? -1 : 0;
            if (direction != 0 && (direction != lastMenuDirection || Time.unscaledTime >= nextMenuStep))
            {
                int choiceCount = IdCharacters.Length + 2;
                idSelection = (idSelection + direction + choiceCount) % choiceCount;
                nextMenuStep = Time.unscaledTime + (direction == lastMenuDirection ? .11f : .32f);
            }
            lastMenuDirection = direction;

            if (pressedConfirm && idSelection == 1 && participantId.Length > 0)
                participantId = participantId.Substring(0, participantId.Length - 1);
            else if (pressedConfirm && idSelection >= 2)
                AppendId(IdCharacters[idSelection - 2]);

            bool headset = tracked && !(forceEditorDebug && Application.isEditor);
            string choice = idSelection == 0 ? "시작" : idSelection == 1 ? "지우기" : IdCharacters[idSelection - 2].ToString();
            if (enter || (pressedConfirm && idSelection == 0))
            {
                if (participantId.Length == 0)
                    ShowFeedback("참가자 ID를 입력하세요.");
                else if (!headset && !CanUseDebug)
                    ShowFeedback("추적 중인 헤드셋이 필요합니다.");
                else
                {
                    OpenParticipant(headset);
                    if (stage != Stage.Participant)
                        return;
                }
            }

            string mode = headset ? "VR 본 실험" : CanUseDebug ? "키보드 디버그" : "헤드셋 연결 대기";
            string other = SceneSwitch.Available(SceneSwitch.ProfilerScene)
                ? $"\n{SceneSwitch.Hint}  색 조절 과제(Profiler)로 전환" : "";
            panel.ShowText($"시선 과제  |  {axisLabel}  |  참가자 ID  |  {mode}\n{(participantId.Length == 0 ? "_" : participantId)}\n"
                + $"<  {choice}  >\n스틱 좌우  선택   {settings.confirmLabel}  추가 또는 시작\n키보드 입력 후 Enter로 시작"
                + other, CurrentFeedback());
        }

        private void OpenParticipant(bool headset)
        {
            SearchLog opened = null;
            try
            {
                string mode = headset ? "study" : "debug";
                string directory = SearchLog.ParticipantDirectory(RootDirectory, mode, participantId);
                float[] radii = SearchLog.ReadReferenceRadii(RootDirectory, search, out string radiiSource);
                int runIndex = SearchLog.NextRunIndex(directory);
                string runId = SearchLog.NewRunId(runIndex);
                SearchPlan made = SearchProtocol.MakePlan(participantId, mode, runId, runIndex, settings, search,
                    radii, radiiSource);
                List<string> problems = SearchProtocol.Verify(made);
                if (problems.Count > 0)
                    throw new InvalidOperationException("The search plan failed verification: " + problems[0]);

                opened = new SearchLog(directory, runIndex, runId);
                opened.WriteJson("plan.json", made);
                opened.WriteJson("run.json", BuildRunMetadata(headset, opened));
                log = opened;
                plan = made;
                production = headset;
                itemSrgb = new Vector3[plan.items.Length];
                itemDiameters = new float[plan.items.Length];
                panel.SetLayout(plan.items, plan.validationPointsDegrees, search.MaxDiscDiameterDegrees,
                    search.validationDotDegrees);
                if (!production)
                    eyeCamera.GetUniversalAdditionalCameraData().allowXRRendering = false;
                if (mosaic != null)
                    log.WriteJson("background.json", SearchMosaic.Describe(mosaic, plan));
                log.Event(Time.frameCount, "plan", SearchProtocol.Summary(plan));
                Debug.Log("ColorGrainSearch plan: " + SearchProtocol.Summary(plan));
                nextFlushMs = SearchClock.UnixMs + 1000.0 * search.flushIntervalSeconds;
                stage = Stage.Instructions;
                feedback = "";
            }
            catch (ArgumentException exception)
            {
                opened?.Dispose();
                Debug.LogWarning(exception.Message);
                ShowFeedback("ID 또는 설정을 확인하세요. 자세한 내용은 로그에 있습니다.");
            }
            catch
            {
                opened?.Dispose();
                throw;
            }
        }

        private SearchRunMetadata BuildRunMetadata(bool headset, SearchLog opened)
        {
            UnityEngine.XR.InputDevice head = InputDevices.GetDeviceAtXRNode(XRNode.Head);
            return new SearchRunMetadata
            {
                participantId = participantId, dataMode = headset ? "study" : "debug", runId = opened.RunId,
                runIndex = opened.RunIndex, startedUtc = StudyProtocol.UtcNow(), startedUnixMs = SearchClock.UnixMs,
                applicationVersion = Application.version, unityVersion = Application.unityVersion,
                platform = Application.platform.ToString(),
                hmdModel = headset ? (string.IsNullOrEmpty(head.name) ? XRSettings.loadedDeviceName : head.name) : "none",
                xrDisplay = headset ? XRSettings.loadedDeviceName : "none",
                displayRefreshRate = headset ? RefreshRate() : 0f,
                renderPipeline = GraphicsSettings.currentRenderPipeline.name,
                graphicsApi = SystemInfo.graphicsDeviceType.ToString(),
                urpRenderScale = ((UniversalRenderPipelineAsset)GraphicsSettings.currentRenderPipeline).renderScale,
                projectColorSpace = QualitySettings.activeColorSpace.ToString(),
                stereoMode = headset ? XRSettings.stereoRenderingMode.ToString() : "mono",
                eyeTextureWidth = headset ? XRSettings.eyeTextureWidth : 0,
                eyeTextureHeight = headset ? XRSettings.eyeTextureHeight : 0,
                hdr = eyeCamera.allowHDR, postProcessing = eyeCamera.GetUniversalAdditionalCameraData().renderPostProcessing,
                msaaAllowed = eyeCamera.allowMSAA, dynamicResolutionAllowed = eyeCamera.allowDynamicResolution,
                displayColorCalibrated = headset && displayColorCalibrated, displayCalibrationNotes = displayCalibrationNotes,
                inputMode = headset ? "XR Input System" : "desktop keyboard",
                gazeSource = gazeSource != null ? gazeSource.Description : "none",
                neonHost = NeonHost() ?? ""
            };
        }

        // The Companion address can arrive late, when the gaze source discovers the phone.
        private string NeonHost()
        {
            if (!string.IsNullOrWhiteSpace(search.neonHost))
                return search.neonHost.Trim();
            string discovered = gazeSource != null ? gazeSource.CompanionHost : null;
            return string.IsNullOrWhiteSpace(discovered) ? null : discovered;
        }

        private void ServiceNeon(double now)
        {
            if (log == null)
                return;
            if (neon == null && now >= nextNeonCheckMs)
            {
                nextNeonCheckMs = now + 2000.0;
                string host = NeonHost();
                if (host != null)
                {
                    neon = new NeonRemote(host, search.neonHttpPort, search.neonTimeEchoPort);
                    neon.StartClockLoop(search.clockSyncIntervalSeconds);
                    neon.StartRecording();
                    log.Event(Time.frameCount, "neon_remote", host);
                }
            }
            if (neon == null)
                return;
            while (neon.ClockSamples.TryDequeue(out ClockSample sample))
            {
                log.Sync(sample);
                clockSamples++;
            }
            while (neon.Messages.TryDequeue(out RemoteMessage message))
                log.Remote(message);
        }

        // Writes the same marker to the local event log and to the Companion recording.
        private void Mark(string name, string detail = "")
        {
            log.Event(Time.frameCount, name, detail);
            neon?.SendEvent("cgs." + name);
        }

        private static string Duration(float seconds) => seconds >= 90f
            ? $"{Mathf.RoundToInt(seconds / 60f)}분" : $"{Mathf.RoundToInt(seconds)}초";

        private void BeginAlignment(Action next)
        {
            afterAlign = next;
            feedback = "";
            panel.Recenter(eyeCamera.transform);
            stage = Stage.Align;
        }

        private void FitDesktopView()
        {
            float halfHeight = Mathf.Tan(search.panelHeightDegrees * .5f * Mathf.Deg2Rad);
            float halfWidth = Mathf.Tan(search.panelWidthDegrees * .5f * Mathf.Deg2Rad);
            float view = Mathf.Max(halfHeight, halfWidth / Mathf.Max(.01f, eyeCamera.aspect));
            eyeCamera.fieldOfView = 2f * Mathf.Atan(1.18f * view) * Mathf.Rad2Deg;
        }

        private void AlignScreen(bool tracked, bool accept, bool recenter)
        {
            if (recenter)
                panel.Recenter(eyeCamera.transform);

            AlignmentRecord measurement = panel.Measure(eyeCamera, production && tracked);
            bool aligned = Mathf.Abs(measurement.actualEyeToPanelMetres - Distance) <= StudyProtocol.DistanceToleranceMetres
                && measurement.angleFromPanelNormalDegrees <= StudyProtocol.AlignmentToleranceDegrees
                && measurement.gazeOffsetDegrees <= StudyProtocol.AlignmentToleranceDegrees;
            if (accept && !aligned)
                ShowFeedback("고개를 정면에 맞추고 다시 정렬하세요.");
            if (accept && aligned)
            {
                measurement.runId = log.RunId;
                measurement.practice = step == Step.Practice;
                measurement.operatorConfirmedOutlineVisible = production;
                log.Event(Time.frameCount, "alignment", JsonUtility.ToJson(measurement));
                afterAlign();
                return;
            }

            string hint = production
                ? $"원의 검은 테두리가 양쪽 눈에서 이어져 보일 때만 {ConfirmHint}로 확인하세요."
                : "디버그  |  Enter로 계속";
            string metrics = $"거리 {measurement.actualEyeToPanelMetres:F2} / {Distance:F2} m"
                + $"   |   예상 최소 선 두께 {measurement.estimatedMinimumOutlinePixels:F2} px";
            string status = CurrentFeedback();
            panel.ShowStimulus(AlignmentBackground,
                string.IsNullOrEmpty(status) ? $"{metrics}\n{hint}   {AlignHint}  다시 정렬" : status);
            panel.SetItems(new Vector3(.8f, .8f, .8f), search.discDiameterDegrees, 1f);
            panel.SetMarker(-1, 0f);
        }

        private void EnterStep()
        {
            switch (step)
            {
                case Step.PreValidation:
                case Step.PostValidation:
                    BeginValidation();
                    break;
                case Step.PreHeadSync:
                case Step.PostHeadSync:
                    stageStartMs = SearchClock.UnixMs;
                    stage = Stage.HeadSync;
                    Mark("head_sync.start", step == Step.PreHeadSync ? "pre" : "post");
                    break;
                case Step.Practice:
                    phase = plan.practice;
                    stage = Stage.Intro;
                    break;
                case Step.Main:
                    phase = plan.main;
                    stage = Stage.Intro;
                    break;
                default:
                    Mark("complete");
                    neon?.StopRecording();
                    WriteSummary(true);
                    stage = Stage.Complete;
                    break;
            }
        }

        private void BeginValidation()
        {
            int count = plan.validationPointsDegrees.Length;
            validation = new ValidationRecord
            {
                label = step == Step.PreValidation ? "pre" : "post", points = new ValidationPoint[count]
            };
            errorSums = new float[count];
            errorCounts = new int[count];
            validationIndex = -1;
            validationSampling = false;
            stageStartMs = SearchClock.UnixMs;
            stage = Stage.Validation;
            Mark("validation.start", validation.label);
        }

        private void ValidationScreen(double now)
        {
            float fade = search.validationFadeSeconds;
            float perPoint = search.validationDotSeconds + 2f * fade;
            double elapsed = (now - stageStartMs) / 1000.0;
            int index = (int)(elapsed / perPoint);
            if (index != validationIndex)
            {
                if (validationIndex >= 0)
                    validation.points[validationIndex].offsetUnixMs = now;
                if (index >= validation.points.Length)
                {
                    FinishValidation();
                    return;
                }
                validationIndex = index;
                Vector2 point = plan.validationPointsDegrees[index];
                validation.points[index] = new ValidationPoint
                {
                    index = index, xDegrees = point.x, yDegrees = point.y, onsetUnixMs = now
                };
                Mark("validation.point." + index);
            }

            float local = (float)(elapsed - index * perPoint);
            float visibility = 1f;
            if (fade > 0f && local < fade)
                visibility = SearchProtocol.Smooth(local / fade);
            else if (fade > 0f && local > perPoint - fade)
                visibility = 1f - SearchProtocol.Smooth((local - (perPoint - fade)) / fade);
            // The eyes need time to land, so only the second half of the visible period counts.
            validationSampling = local >= fade + .5f * search.validationDotSeconds && local <= perPoint - fade;

            panel.ShowStimulus(plan.backgroundSrgb, "");
            panel.SetItems(plan.backgroundSrgb, search.discDiameterDegrees, 0f);
            panel.SetMarker(index, visibility);
        }

        private void FinishValidation()
        {
            validationSampling = false;
            float sum = 0f;
            int points = 0;
            for (int i = 0; i < validation.points.Length; i++)
            {
                ValidationPoint point = validation.points[i];
                point.sampleCount = errorCounts[i];
                point.meanErrorDegrees = errorCounts[i] > 0 ? errorSums[i] / errorCounts[i] : -1f;
                if (errorCounts[i] > 0)
                {
                    sum += point.meanErrorDegrees;
                    points++;
                }
            }
            validation.realTimeGaze = points > 0;
            validation.meanErrorDegrees = points > 0 ? sum / points : -1f;
            log.WriteJson("validation_" + validation.label + ".json", validation);
            Mark("validation.end", validation.label);
            panel.SetMarker(-1, 0f);
            stage = Stage.ValidationResult;
        }

        private string ValidationMessage() => validation.realTimeGaze
            ? $"시선 검증 평균 오차  {validation.meanErrorDegrees:F1}°"
            : "실시간 시선 입력이 없습니다.\n검증 오차는 녹화 자료로 나중에 계산합니다.";

        private void BeginTask()
        {
            evaluator = new SearchEvaluator(plan, phase);
            accumulatedSeconds = 0.0;
            taskSeconds = 0.0;
            breakTaken = phase.pauseAtSeconds <= 0f;
            lastBlock = -1;
            Mark(phase.phase + ".start");
            ResumeClock();
        }

        private void ResumeTask()
        {
            Mark(phase.phase + ".resume", accumulatedSeconds.ToString("F3", System.Globalization.CultureInfo.InvariantCulture));
            ResumeClock();
        }

        // The array fades in from the alignment screen first. The task clock starts after that.
        private void ResumeClock()
        {
            segmentStartMs = SearchClock.UnixMs + 1000.0 * search.arrayFadeSeconds;
            firstFrameOfSegment = true;
            stage = Stage.Task;
        }

        private void RunTask(double now, float deltaMs)
        {
            double sinceStart = (now - segmentStartMs) / 1000.0;
            double seconds = accumulatedSeconds + Math.Max(0.0, sinceStart);
            float visibility = sinceStart >= 0.0 || search.arrayFadeSeconds <= 0f ? 1f
                : SearchProtocol.Smooth(1f + (float)sinceStart / search.arrayFadeSeconds);
            if (!breakTaken && seconds >= phase.pauseAtSeconds)
            {
                // Planned break: no target is on screen here and the clock stops exactly on the boundary.
                breakTaken = true;
                accumulatedSeconds = taskSeconds = phase.pauseAtSeconds;
                afterAlign = ResumeTask;
                Mark(phase.phase + ".break");
                log.Flush(true);
                stage = Stage.Pause;
                panel.ShowText($"잠시 쉬어 가세요.\n{ConfirmHint}  다시 정렬하고 계속", "");
                return;
            }
            if (seconds >= phase.durationSeconds)
            {
                taskSeconds = phase.durationSeconds;
                Mark(phase.phase + ".end");
                log.Flush(true);
                evaluator = null;
                step++;
                EnterStep();
                return;
            }

            taskSeconds = seconds;
            evaluator.Evaluate((float)seconds, itemSrgb, itemDiameters);
            // With the mosaic option the pattern fades in together with the discs.
            panel.ShowStimulus(Vector3.Lerp(AlignmentBackground, plan.backgroundSrgb, visibility), "",
                mosaic != null ? visibility : 0f);
            panel.SetItems(itemSrgb, itemDiameters, visibility);
            panel.SetMarker(-1, 0f);
            arrayVisibility = visibility;

            if (evaluator.BlockIndex != lastBlock)
            {
                lastBlock = evaluator.BlockIndex;
                Mark(phase.phase + ".block." + lastBlock, "color " + phase.blocks[lastBlock].colorId);
            }
            taskFrames++;
            if (!firstFrameOfSegment && deltaMs > search.longFrameMilliseconds)
                longTaskFrames++;
            if (evaluator.ClampedChannels > 0)
                clampedFrames++;
            firstFrameOfSegment = false;
        }

        // Unplanned stop. The task clock is frozen; other steps start over after realignment.
        private void Interrupt(string reason)
        {
            if (stage == Stage.Task)
            {
                accumulatedSeconds = taskSeconds;
                afterAlign = ResumeTask;
                Mark(phase.phase + ".interrupted", reason);
            }
            else
            {
                // An alignment keeps its pending continuation. Validation and head
                // synchronization start over.
                if (stage != Stage.Align || afterAlign == null)
                    afterAlign = EnterStep;
                log.Event(Time.frameCount, "interrupted", reason);
            }
            log.Flush(true);
            stage = Stage.Pause;
        }

        private void LogFrame(double now, float deltaMs)
        {
            Transform head = eyeCamera.transform;
            bool inTask = stage == Stage.Task && evaluator != null;
            log.Frame(Time.frameCount, now, Time.realtimeSinceStartupAsDouble, deltaMs, StageNames[(int)stage],
                StepNames[(int)step], inTask ? phase.phase : "", taskSeconds, inTask ? evaluator : null,
                inTask ? phase.blocks[evaluator.BlockIndex].colorId : 0, inTask ? arrayVisibility : 0f, head,
                Vector3.Distance(head.position, panel.Transform.position));
            if (inTask)
                log.TargetStates(Time.frameCount, phase.phase, evaluator);
            loggedFrames++;
        }

        // Records a found-it press. Nothing on screen changes. The press is not aimed, so the
        // analysis assigns it to whatever the participant was looking at.
        private void LogResponse(double now, SearchPhasePlan pressedIn)
        {
            bool inTask = stage == Stage.Task && evaluator != null && phase == pressedIn;
            InputControl control = response.activeControl;
            log.Response(Time.frameCount, now, Time.realtimeSinceStartupAsDouble,
                control != null ? control.device.lastUpdateTime : -1.0,
                control != null ? control.path : "keyboard", pressedIn.phase, taskSeconds,
                inTask ? evaluator : null, inTask ? phase.blocks[evaluator.BlockIndex].colorId : 0,
                inTask ? arrayVisibility : 0f);
            neon?.SendEvent("cgs.response");
            responses++;
        }

        private void OnGaze(GazeSource.Sample sample)
        {
            if (log == null || panel == null || stage == Stage.Participant || stage == Stage.Error)
                return;
            Transform head = eyeCamera.transform;
            Vector3 origin = head.TransformPoint(sample.originHead);
            Vector3 direction = head.TransformDirection(sample.directionHead);
            bool onPanel = panel.TryPanelDegrees(origin, direction, out Vector2 degrees);
            log.Gaze(Time.frameCount, SearchClock.UnixMs, sample, onPanel, degrees);
            gazeSamples++;

            if (stage == Stage.Validation && validationSampling && validationIndex >= 0 && sample.worn)
            {
                Vector3 toMarker = panel.WorldPoint(plan.validationPointsDegrees[validationIndex]) - origin;
                errorSums[validationIndex] += Vector3.Angle(direction, toMarker);
                errorCounts[validationIndex]++;
            }
        }

        private void WriteSummary(bool completed)
        {
            if (log == null || summaryWritten)
                return;
            summaryWritten = completed;
            log.WriteJson("summary.json", new SearchRunSummary
            {
                finishedUtc = StudyProtocol.UtcNow(), completed = completed, frames = loggedFrames,
                taskFrames = taskFrames, longTaskFrames = longTaskFrames,
                longFrameMilliseconds = search.longFrameMilliseconds, clampedChannelFrames = clampedFrames,
                gazeSamples = gazeSamples, clockSamples = clockSamples, responses = responses
            });
            log.Flush(true);
        }

        private float RefreshRate()
        {
            SubsystemManager.GetSubsystems(displays);
            foreach (XRDisplaySubsystem display in displays)
                if (display.running && display.TryGetDisplayRefreshRate(out float rate))
                    return rate;
            return 0f;
        }

        private void ShowFeedback(string message)
        {
            feedback = message;
            feedbackUntil = Time.unscaledTime + 3f;
        }

        private string CurrentFeedback() => Time.unscaledTime < feedbackUntil ? feedback : "";

        private void Fail(Exception exception)
        {
            Debug.LogException(exception, this);
            try
            {
                log?.Event(Time.frameCount, "error", exception.Message);
                WriteSummary(false);
            }
            catch (Exception secondary)
            {
                Debug.LogException(secondary, this);
            }
            stage = Stage.Error;
            if (panel == null)
                return;
            panel.Recenter(eyeCamera.transform);
            panel.ShowText("과제를 계속할 수 없습니다.\n연구자에게 알려 주세요.\n자세한 내용은 Unity 로그에 기록했습니다.", "");
        }

        private bool HeadTracked()
        {
            UnityEngine.XR.InputDevice head = InputDevices.GetDeviceAtXRNode(XRNode.Head);
            if (!head.isValid || !head.TryGetFeatureValue(UnityEngine.XR.CommonUsages.isTracked, out bool tracked) || !tracked)
                return false;
            SubsystemManager.GetSubsystems(displays);
            return displays.Exists(display => display.running);
        }

        private float ReadStick()
        {
            float value = stick.ReadValue<float>();
            float magnitude = Mathf.Abs(value);
            return magnitude <= settings.stickDeadzone ? 0f
                : Mathf.Sign(value) * Mathf.Clamp01((magnitude - settings.stickDeadzone) / (1f - settings.stickDeadzone));
        }

        private float KeyboardAxis()
        {
            if (keyboard == null)
                return 0f;
            return (keyboard.rightArrowKey.isPressed ? 1f : 0f) - (keyboard.leftArrowKey.isPressed ? 1f : 0f);
        }

        private void RefreshKeyboard()
        {
            if (keyboard == Keyboard.current)
                return;
            if (keyboard != null)
                keyboard.onTextInput -= AppendId;
            keyboard = Keyboard.current;
            if (keyboard != null)
                keyboard.onTextInput += AppendId;
        }

        private void AppendId(char input)
        {
            if (stage != Stage.Participant || participantId.Length >= 24)
                return;
            char character = char.ToUpperInvariant(input);
            if (IdCharacters.IndexOf(character) >= 0 && (participantId.Length > 0 || char.IsLetterOrDigit(character)))
                participantId += character;
        }

        private void OnApplicationPause(bool paused)
        {
            if (paused)
                Suspend();
        }

        private void OnApplicationQuit() => Suspend();

        private void Suspend()
        {
            if (log == null || stage == Stage.Error)
                return;
            try
            {
                if (stage == Stage.Align || stage == Stage.Validation || stage == Stage.HeadSync || stage == Stage.Task)
                    Interrupt("suspended");
                WriteSummary(stage == Stage.Complete);
            }
            catch (Exception exception)
            {
                Fail(exception);
            }
        }

        private void OnDestroy()
        {
            if (keyboard != null)
                keyboard.onTextInput -= AppendId;
            if (gazeSource != null)
                gazeSource.SampleReady -= OnGaze;
            stick?.Dispose();
            confirm?.Dispose();
            alignPause?.Dispose();
            response?.Dispose();
            neon?.Dispose();
            log?.Dispose();
            panel?.Dispose();
            if (rigContainer != null)
                Destroy(rigContainer);
        }
    }
}
