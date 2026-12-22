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

namespace ColorGrain
{
    [DefaultExecutionOrder(100)]
    public sealed class ColorGrainExperiment : MonoBehaviour
    {
        private enum Stage { SelectAxisSpace, Participant, Instructions, Align, Trial, Pause, SessionEnd, Complete, Error }
        private const string IdCharacters = "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789_-";
        private const string ParticipantInstructions =
            "가운데 원과 바깥 고리를 비교하세요.\n두 색이 확실히 다르게 느껴지는 지점을 찾으세요.";

        [SerializeField] private GameObject rigPrefab = null;
        [SerializeField] private Shader stimulusShader = null;
        [SerializeField] private Font koreanFont = null;
        [SerializeField] private StudySettings settings = new StudySettings();
        [SerializeField, Min(0f), Tooltip("Cycles per second for each mosaic tile's color. Zero keeps tile colors fixed.")]
        private float mosaicColorCyclesPerSecond = .035f;
        [SerializeField] private bool forceEditorDebug = false;
        [SerializeField] private bool displayColorCalibrated = false;
        [SerializeField, TextArea] private string displayCalibrationNotes = "";

        private readonly List<XRDisplaySubsystem> displays = new List<XRDisplaySubsystem>();
        private readonly List<XRInputSubsystem> tracking = new List<XRInputSubsystem>();
        private Camera eyeCamera;
        private GameObject rigContainer;
        private ExperimentPanel panel;
        private InputAction stick;
        private InputAction confirm;
        private InputAction gamut;
        private InputAction alignPause;
        private Keyboard keyboard;
        private StudyStorage storage;
        private TrialCheckpoint trial;
        private Stage stage = Stage.SelectAxisSpace;
        private AxisSpace axisSpace;
        private bool production;
        private bool wasHeadTracked;
        private bool panelPositioned;
        private int idSelection;
        private int lastMenuDirection;
        private float nextMenuStep;
        private string participantId = "";
        private string feedback = "";
        private float feedbackUntil;
        private int finishedSession;

        private bool Practice => trial != null && trial.dataMode == "practice";
        // In Play mode the host OS matters, even when the selected build target differs.
        private static bool LinuxDesktop => Application.platform == RuntimePlatform.LinuxEditor
            || Application.platform == RuntimePlatform.LinuxPlayer;
        private bool CanUseDebug => LinuxDesktop || Application.isEditor || Debug.isDebugBuild;

#if UNITY_EDITOR_LINUX
        // XR Management checks Instance at AfterAssembliesLoaded. Leave the shared
        // Standalone settings asset intact for Windows and for cross-builds.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void SkipLinuxEditorXR()
        {
            UnityEngine.XR.Management.XRGeneralSettings.Instance = null;
        }
#endif
        private float Distance => settings.viewingDistanceMetres;
        private string RootDirectory => Path.Combine(Application.persistentDataPath, "ColorGrainExperiment");
        private string ConfirmHint => production ? settings.confirmLabel : "Enter";
        private string AlignHint => production ? settings.alignPauseLabel : "R";
        private string PauseMessage => $"일시 정지\n{ConfirmHint}  다시 정렬하고 계속\n지금 종료해도 기록은 보존됩니다.";

        private void Awake()
        {
            try
            {
                settings.Validate();
                if (rigPrefab == null || stimulusShader == null || koreanFont == null)
                    throw new InvalidOperationException("The scene requires the XR rig, stimulus shader and Korean font.");
                if (GraphicsSettings.currentRenderPipeline is not UniversalRenderPipelineAsset)
                    throw new InvalidOperationException("ColorGrainExperiment requires URP.");

                eyeCamera = CreateFixedRig();
                panel = new ExperimentPanel(transform, settings, stimulusShader, koreanFont);
                stick = CreateAction("Adjust color", InputActionType.Value, settings.stickBinding, "Axis");
                confirm = CreateAction("Confirm point", InputActionType.Button, settings.confirmBinding, "Button");
                gamut = CreateAction("Cannot find within gamut", InputActionType.Button, settings.gamutBinding, "Button");
                alignPause = CreateAction("Align or pause", InputActionType.Button, settings.alignPauseBinding, "Button");
                Debug.Log("ColorGrainExperiment data: " + RootDirectory);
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
            // The prefab includes a CharacterController; this seated scene has no locomotion or collisions.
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
            bool tracked = !LinuxDesktop && HeadTracked();
            if ((!tracked && storage == null) || (storage != null && !production))
                FitDesktopView();
            if (!panelPositioned || ((stage == Stage.SelectAxisSpace || stage == Stage.Participant) && tracked && !wasHeadTracked))
            {
                panel.Recenter(eyeCamera.transform, Distance);
                panelPositioned = true;
            }
            wasHeadTracked = tracked;

            if (production && !tracked && (stage == Stage.Trial || stage == Stage.Align))
            {
                if (stage == Stage.Trial)
                    SaveCheckpoint();
                stage = Stage.Pause;
                Present("헤드셋 추적을 기다리고 있습니다.\n추적이 돌아오면 다시 정렬하세요.");
                return;
            }

            bool debugKeys = storage == null || !production;
            bool enter = debugKeys && keyboard != null
                && (keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame);
            bool pressedConfirm = !LinuxDesktop && confirm.WasPressedThisFrame();
            bool pressedAlignPause = (!LinuxDesktop && alignPause.WasPressedThisFrame())
                || (debugKeys && keyboard != null && (keyboard.escapeKey.wasPressedThisFrame || keyboard.rKey.wasPressedThisFrame));
            float input = LinuxDesktop ? 0f : ReadStick();

            switch (stage)
            {
                case Stage.SelectAxisSpace:
                    AxisSpaceScreen(input + KeyboardAxis(false), enter || pressedConfirm, pressedAlignPause);
                    break;
                case Stage.Participant:
                    ParticipantScreen(tracked, input, enter, pressedConfirm, pressedAlignPause);
                    break;
                case Stage.Instructions:
                    if (pressedConfirm || enter)
                    {
                        trial = storage.PracticeComplete || storage.HasMainProgress
                            ? storage.GetOrBeginMain(storage.FirstUnfinished) : storage.BeginPractice();
                        BeginAlignment();
                    }
                    else
                        Present(ParticipantInstructions + "\n\n"
                            + "먼저 양쪽에서 판단 기준을 한 번씩 넘어가 보세요.\n"
                            + "그다음 안내에 따라 양쪽을 왕복하며 판단 지점을 기록하세요.\n"
                            + $"{ConfirmHint}  계속");
                    break;
                case Stage.Align:
                    AlignScreen(tracked, pressedConfirm || enter, pressedAlignPause);
                    break;
                case Stage.Trial:
                    if (pressedAlignPause)
                    {
                        SaveCheckpoint();
                        stage = Stage.Pause;
                        Present(PauseMessage);
                        return;
                    }
                    bool cannotFind = (!LinuxDesktop && gamut.WasPressedThisFrame())
                        || (debugKeys && keyboard != null && keyboard.gKey.wasPressedThisFrame);
                    RunTrial(input, pressedConfirm || enter, cannotFind);
                    break;
                case Stage.Pause:
                    if ((pressedConfirm || enter || pressedAlignPause) && (!production || tracked))
                        BeginAlignment();
                    else
                        Present(production && !tracked ? "헤드셋 추적을 기다리고 있습니다." : PauseMessage);
                    break;
                case Stage.SessionEnd:
                    if (pressedConfirm || enter)
                    {
                        trial = storage.GetOrBeginMain(storage.FirstUnfinished);
                        BeginAlignment();
                    }
                    else
                        Present($"세션 {finishedSession} / {storage.Plan.SessionCount} 저장 완료\n지금 종료하면 다음 세션부터 재개됩니다.\n{ConfirmHint}  다음 세션 시작");
                    break;
                case Stage.Complete:
                    Present("모든 세션이 저장되었습니다.\n참여해 주셔서 감사합니다.");
                    break;
            }
        }

        private string AxisSpaceLabel => axisSpace == AxisSpace.Oklch ? "OKLCH" : "RGB";

        private void AxisSpaceScreen(float input, bool accept, bool recenter)
        {
            if (recenter)
                panel.Recenter(eyeCamera.transform, Distance);
            if (input < -.5f)
                axisSpace = AxisSpace.Rgb;
            else if (input > .5f)
                axisSpace = AxisSpace.Oklch;
            if (accept)
            {
                // A held stick should not immediately scroll the participant ID menu.
                lastMenuDirection = input < -.5f ? -1 : input > .5f ? 1 : 0;
                nextMenuStep = Time.unscaledTime + .32f;
                stage = Stage.Participant;
                return;
            }
            string choices = axisSpace == AxisSpace.Rgb ? "[ RGB ]     OKLCH" : "RGB     [ OKLCH ]";
            Present($"Select color axes\n\n{choices}\n\n←/→ or thumbstick to select\nEnter / {settings.confirmLabel} to confirm");
        }

        private void ParticipantScreen(bool tracked, float input, bool enter, bool pressedConfirm, bool align)
        {
            bool searchAvailable = Search.SceneSwitch.Available(Search.SceneSwitch.SearchScene);
            if (searchAvailable && Search.SceneSwitch.Requested(keyboard))
            {
                Search.SceneSwitch.Load(Search.SceneSwitch.SearchScene);
                return;
            }
            if (align)
                panel.Recenter(eyeCamera.transform, Distance);

            if (keyboard != null && keyboard.backspaceKey.wasPressedThisFrame && participantId.Length > 0)
                participantId = participantId.Substring(0, participantId.Length - 1);
            float keyboardMenu = KeyboardAxis(false);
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
            Present($"참가자 ID  |  {AxisSpaceLabel}  |  {mode}\n{(participantId.Length == 0 ? "_" : participantId)}\n"
                + $"<  {choice}  >\n스틱 좌우  선택   {settings.confirmLabel}  추가 또는 시작\n키보드 입력 후 Enter로 시작"
                + (searchAvailable ? $"\n{Search.SceneSwitch.Hint}  시선 과제로 전환" : ""),
                status: CurrentFeedback());
        }

        private void OpenParticipant(bool headset)
        {
            StudyStorage opened = null;
            try
            {
                opened = new StudyStorage(RootDirectory, participantId, headset ? "study" : "debug", settings, axisSpace);
                opened.SaveRun(BuildRunMetadata(headset));
                storage = opened;
                production = headset;
                panel.SetSeed(storage.Plan.mosaicSeed);
                panel.SetMosaicColorRate(mosaicColorCyclesPerSecond);
                if (!production)
                    eyeCamera.GetUniversalAdditionalCameraData().allowXRRendering = false;
                stage = storage.FirstUnfinished == storage.Plan.trials.Length ? Stage.Complete : Stage.Instructions;
                feedback = "";
            }
            catch (ArgumentException exception)
            {
                opened?.Dispose();
                Debug.LogWarning(exception.Message);
                ShowFeedback("영문, 숫자, 밑줄, 하이픈으로 다른 ID를 입력하세요.");
            }
            catch
            {
                opened?.Dispose();
                throw;
            }
        }

        private RunMetadata BuildRunMetadata(bool headset)
        {
            UnityEngine.XR.InputDevice head = InputDevices.GetDeviceAtXRNode(XRNode.Head);
            return new RunMetadata
            {
                startedUtc = StudyProtocol.UtcNow(), applicationVersion = Application.version,
                unityVersion = Application.unityVersion, platform = Application.platform.ToString(),
                hmdModel = headset ? (string.IsNullOrEmpty(head.name) ? XRSettings.loadedDeviceName : head.name) : "none",
                xrDisplay = headset ? XRSettings.loadedDeviceName : "none",
                xrTrackingOrigin = headset ? TrackingOrigin() : "desktop",
                renderPipeline = GraphicsSettings.currentRenderPipeline.name, graphicsApi = SystemInfo.graphicsDeviceType.ToString(),
                urpRenderScale = ((UniversalRenderPipelineAsset)GraphicsSettings.currentRenderPipeline).renderScale,
                qualityLevel = QualitySettings.GetQualityLevel(),
                projectColorSpace = QualitySettings.activeColorSpace.ToString(),
                outputTransfer = QualitySettings.activeColorSpace == ColorSpace.Linear
                    ? "IEC sRGB decode on CPU -> unlit linear shader -> Unity/XR output transfer"
                    : "encoded sRGB values passed to unlit shader in Gamma project",
                stereoMode = headset ? XRSettings.stereoRenderingMode.ToString() : "mono",
                eyeTextureWidth = headset ? XRSettings.eyeTextureWidth : 0,
                eyeTextureHeight = headset ? XRSettings.eyeTextureHeight : 0,
                hdr = eyeCamera.allowHDR, postProcessing = eyeCamera.GetUniversalAdditionalCameraData().renderPostProcessing,
                msaaAllowed = eyeCamera.allowMSAA, dynamicResolutionAllowed = eyeCamera.allowDynamicResolution,
                mosaicColorCyclesPerSecond = mosaicColorCyclesPerSecond,
                displayColorCalibrated = headset && displayColorCalibrated, displayCalibrationNotes = displayCalibrationNotes,
                inputMode = headset ? "XR Input System" : "desktop keyboard"
            };
        }

        private void BeginAlignment()
        {
            feedback = "";
            panel.Recenter(eyeCamera.transform, Distance);
            stage = Stage.Align;
        }

        private void FitDesktopView()
        {
            float halfHeight = Mathf.Tan(settings.panelHeightDegrees * .5f * Mathf.Deg2Rad);
            float halfWidth = Mathf.Tan(settings.panelWidthDegrees * .5f * Mathf.Deg2Rad);
            float view = Mathf.Max(halfHeight, halfWidth / Mathf.Max(.01f, eyeCamera.aspect));
            eyeCamera.fieldOfView = 2f * Mathf.Atan(1.18f * view) * Mathf.Rad2Deg;
        }

        private void AlignScreen(bool tracked, bool accept, bool recenter)
        {
            if (recenter)
                panel.Recenter(eyeCamera.transform, Distance);

            AlignmentRecord measurement = panel.Measure(eyeCamera, production && tracked, Distance);
            bool aligned = Mathf.Abs(measurement.actualEyeToPanelMetres - Distance) <= StudyProtocol.DistanceToleranceMetres
                && measurement.angleFromPanelNormalDegrees <= StudyProtocol.AlignmentToleranceDegrees
                && measurement.gazeOffsetDegrees <= StudyProtocol.AlignmentToleranceDegrees;
            if (accept && !aligned)
                ShowFeedback("고개를 정면에 맞추고 다시 정렬하세요.");
            if (accept && aligned)
            {
                measurement.sessionId = trial.trial.sessionId;
                measurement.practice = Practice;
                measurement.operatorConfirmedOutlineVisible = production;
                storage.SaveAlignment(measurement);
                stage = Stage.Trial;
                SaveCheckpoint();
                RenderTrial();
                return;
            }

            string hint = production
                ? $"검은 선이 양쪽 눈에서 이어져 보일 때만 {ConfirmHint}로 확인하세요."
                : "디버그  |  Enter로 계속";
            string metrics = $"거리 {measurement.actualEyeToPanelMetres:F2} / {Distance:F2} m"
                + $"   |   예상 최소 선 두께 {measurement.estimatedMinimumOutlinePixels:F2} px";
            string status = CurrentFeedback();
            panel.Present(ExperimentPanel.DisplayMode.OutlineCheck, "", "거리 및 검은 선 확인", "",
                string.IsNullOrEmpty(status) ? $"{metrics}\n{hint}   {AlignHint}  다시 정렬" : status);
        }

        private void RunTrial(float stickValue, bool accept, bool cannotFind)
        {
            float deltaTime = Mathf.Min(Time.unscaledDeltaTime, .10f);
            trial.mosaicSeconds += deltaTime;
            float input = production ? stickValue : KeyboardAxis(true);
            trial.Move(input * settings.adjustmentPerSecond * deltaTime);
            float actualDistance = Vector3.Distance(eyeCamera.transform.position, panel.Transform.position);

            if (trial.RecordBoundary(storage.RunId, actualDistance))
                SaveCheckpoint();
            if (accept || cannotFind)
            {
                if (trial.Respond(cannotFind, storage.RunId, actualDistance, out string rejected))
                {
                    feedback = "";
                    SaveCheckpoint();
                    if (trial.Complete)
                    {
                        AdvanceTrial();
                        return;
                    }
                }
                else
                    ShowFeedback(rejected);
            }
            RenderTrial();
        }

        private void AdvanceTrial()
        {
            if (Practice)
            {
                trial = storage.GetOrBeginMain(storage.FirstUnfinished);
                BeginAlignment();
            }
            else if (storage.FirstUnfinished == storage.Plan.trials.Length)
                stage = Stage.Complete;
            else if (storage.FirstUnfinished % storage.Plan.trialsPerSession == 0)
            {
                finishedSession = trial.trial.sessionId;
                stage = Stage.SessionEnd;
            }
            else
            {
                trial = storage.GetOrBeginMain(storage.FirstUnfinished);
                SaveCheckpoint();
                RenderTrial();
            }
        }

        private void RenderTrial()
        {
            string direction = trial.Side > 0 ? "오른쪽  >" : "<  왼쪽";
            int session = trial.trial.sessionId;
            int number = (trial.trial.trialId - 1) % storage.Plan.trialsPerSession + 1;
            string counter = Practice ? "연습" : $"{session}/{storage.Plan.SessionCount} 세션   {number}/{storage.Plan.SessionLength(session)}";
            string instructions = trial.IsPreflight ? "판단 기준을 넘어가 본 뒤 확인"
                : $"판단 지점 확인  {trial.Repetition}/{trial.repeatsPerSide}";
            string status = CurrentFeedback();
            if (string.IsNullOrEmpty(status))
                status = production ? $"{instructions}  |  {ConfirmHint} 확인   {settings.gamutLabel} 색역 내 찾지 못함"
                    : $"{instructions}  |  ←/→ 조절   Enter 확인   G 색역 내 찾지 못함";
            panel.SetTrialColors(trial);
            panel.Present(ExperimentPanel.DisplayMode.Trial, "", direction, counter, status);
        }

        private void Present(string message, string status = "") =>
            panel.Present(ExperimentPanel.DisplayMode.Instructions, message, "", "", status);

        private void SaveCheckpoint() => storage.SaveTrial(trial);

        private void ShowFeedback(string message)
        {
            feedback = message;
            feedbackUntil = Time.unscaledTime + 3f;
        }

        private string CurrentFeedback() => Time.unscaledTime < feedbackUntil ? feedback : "";

        private void Fail(Exception exception)
        {
            Debug.LogException(exception, this);
            storage?.Dispose();
            storage = null;
            stage = Stage.Error;
            if (panel == null)
                return;
            panel.Recenter(eyeCamera.transform, Distance);
            Present("실험을 계속할 수 없습니다.\n연구자에게 알려 주세요.\n자세한 내용은 Unity 로그에 기록했습니다.");
        }

        private bool HeadTracked()
        {
            UnityEngine.XR.InputDevice head = InputDevices.GetDeviceAtXRNode(XRNode.Head);
            if (!head.isValid || !head.TryGetFeatureValue(UnityEngine.XR.CommonUsages.isTracked, out bool tracked) || !tracked)
                return false;
            SubsystemManager.GetSubsystems(displays);
            return displays.Exists(display => display.running);
        }

        private string TrackingOrigin()
        {
            SubsystemManager.GetSubsystems(tracking);
            foreach (XRInputSubsystem subsystem in tracking)
                if (subsystem.running)
                    return subsystem.GetTrackingOriginMode().ToString();
            return "unknown";
        }

        private float ReadStick()
        {
            float value = stick.ReadValue<float>();
            float magnitude = Mathf.Abs(value);
            return magnitude <= settings.stickDeadzone ? 0f
                : Mathf.Sign(value) * Mathf.Clamp01((magnitude - settings.stickDeadzone) / (1f - settings.stickDeadzone));
        }

        private float KeyboardAxis(bool includeLetters)
        {
            if (keyboard == null)
                return 0f;
            bool left = keyboard.leftArrowKey.isPressed || (includeLetters && keyboard.aKey.isPressed);
            bool right = keyboard.rightArrowKey.isPressed || (includeLetters && keyboard.dKey.isPressed);
            return (right ? 1f : 0f) - (left ? 1f : 0f);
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
                CheckpointForSuspension();
        }

        private void OnApplicationQuit() => CheckpointForSuspension();

        private void CheckpointForSuspension()
        {
            if (stage != Stage.Trial)
                return;
            try
            {
                SaveCheckpoint();
                stage = Stage.Pause;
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
            stick?.Dispose();
            confirm?.Dispose();
            gamut?.Dispose();
            alignPause?.Dispose();
            storage?.Dispose();
            panel?.Dispose();
            if (rigContainer != null)
                Destroy(rigContainer);
        }
    }
}
