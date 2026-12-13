using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using DTASLOI.Core;
using DTASLOI.TabHandlers;
using GorillaLocomotion;
using TMPro;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace DTASLOI.Tools;

public class LookAtCamera : MonoBehaviour
{
    private void Update()
    {
        if (Camera.main == null)
            return;

        transform.LookAt(Camera.main.transform);
        transform.Rotate(0f, 180f, 0f);
    }
}

[DefaultExecutionOrder(31000)]
public sealed class CameraMod : MonoBehaviour
{
    public enum Mode
    {
        Default = 0,
        FirstPerson = 1,
        ThirdPerson = 2,
        Selfie = 3,
        Spectate = 4,
    }

    public const int ModeCount = 5;
    public const float MinFov = 30f;
    public const float MaxFov = 130f;
    public const string FolderName = "DTASLOI";

    private const float FirstPersonMaxLag = 30f;
    private const float StrayDistance = 30f;

    private static readonly string[] ColourNames = ["THEME", "ORANGE", "PURPLE", "BLUE", "PINK", "GREEN", "RED", "GOLD", "WHITE"];

    private static readonly Color[] Colours =
    [
        Color.clear,
        new(1f, 0.65f, 0f),
        new(0.45f, 0.2f, 0.85f),
        new(0f, 0.49f, 1f),
        new(1f, 0.41f, 0.71f),
        new(0.2f, 0.9f, 0.35f),
        new(0.86f, 0.16f, 0.2f),
        new(1f, 0.8f, 0.3f),
        new(0.94f, 0.94f, 0.96f),
    ];

    private static readonly ConcurrentQueue<Action> mainThread = new();
    private static readonly List<VRRig> spectateBuffer = new();
    private static Texture2D icon;

    public static CameraMod Ins;

    private readonly List<Renderer> hiddenHeadRenderers = new();
    private readonly List<Renderer> headRendererCache = new();

    private Camera desktopCamera;
    private float poseFov;
    private float poseNear;
    private float nextCameraLookup;
    private bool ownsCamera;
    private float originalFov;
    private float originalNear;
    private bool hasPose;
    private Vector3 smoothPosition;
    private Quaternion smoothRotation;
    private Vector3 followVelocity;
    private int lastPoseFrame = -1;
    private Transform cameraFollower;

    private bool gameViewFallback;
    private int lastFallbackFrame = -1;
    private Vector3 fallbackVelocity;
    private Vector3 fallbackPosition;

    private bool hookedHeadHider;
    private bool hookedBrainUpdates;
    private float nextHeadScan;

    private Camera previewCamera;
    private RenderTexture previewTexture;
    private RenderTexture captureTexture;
    private int previewUsers;
    private bool photoPending;
    private CameraRecorder recorder;

    public static Transform TabletLens { get; set; }

    public static VRRig SpectateTarget { get; private set; }

    public static Mode CurrentMode => (Mode)Mathf.Clamp(Plugin.CameraMode.Value, 0, ModeCount - 1);

    public static bool IsRecording => Ins != null && Ins.recorder != null && Ins.recorder.IsRecording;

    public static float RecordingSeconds => IsRecording ? Ins.recorder.Elapsed : 0f;

    public static Texture PreviewTexture => Ins != null ? Ins.CurrentPreviewTarget : null;

    private RenderTexture CurrentPreviewTarget => captureTexture != null ? captureTexture : previewTexture;

    public static Texture2D Icon => icon != null ? icon : icon = BuildIcon();

    public static Color AccentColour
    {
        get
        {
            int index = Mathf.Clamp(Plugin.CameraColour.Value, 0, Colours.Length - 1);

            return index == 0 ? ThemeHandler.MainColour : Colours[index];
        }
    }

    public static Color TrimColour
    {
        get
        {
            if (ColourMatchesTheme)
                return ThemeHandler.SecondaryColour;

            Color accent = AccentColour;

            return new Color(accent.r * 0.8f, accent.g * 0.8f, accent.b * 0.8f, 1f);
        }
    }

    public static bool ColourMatchesTheme => Mathf.Clamp(Plugin.CameraColour.Value, 0, Colours.Length - 1) == 0;

    private static Texture2D BuildIcon()
    {
        const int size = 64;
        Color32[] pixels = new Color32[size * size];
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            float px = x + 0.5f, py = y + 0.5f;
            float body = RoundedBox(px, py, 32f, 29f, 26f, 17f, 6f);
            float bump = RoundedBox(px, py, 25f, 49f, 8f, 5f, 2f);
            float lens = Mathf.Sqrt((px - 32f) * (px - 32f) + (py - 29f) * (py - 29f));
            float ring = Mathf.Max(lens - 11.5f, 7f - lens);
            float shape = Mathf.Max(Mathf.Min(body, bump), -ring);
            pixels[y * size + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(0.5f - shape) * 255f));
        }

        Texture2D texture = new(size, size, TextureFormat.RGBA32, false)
        {
            name = "DTASLOI camera icon",
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear,
            hideFlags = HideFlags.DontUnloadUnusedAsset,
        };

        texture.SetPixels32(pixels);
        texture.Apply();

        return texture;
    }

    private static float RoundedBox(float x, float y, float cx, float cy, float halfWidth, float halfHeight, float radius)
    {
        float dx = Mathf.Abs(x - cx) - (halfWidth - radius);
        float dy = Mathf.Abs(y - cy) - (halfHeight - radius);

        return Mathf.Sqrt(Mathf.Max(dx, 0f) * Mathf.Max(dx, 0f) + Mathf.Max(dy, 0f) * Mathf.Max(dy, 0f)) + Mathf.Min(Mathf.Max(dx, dy), 0f) - radius;
    }

    private void Awake() => Ins = this;

    private void OnDestroy()
    {
        recorder?.Stop();
        ReleaseCamera();

        if (hookedBrainUpdates)
            CinemachineCore.CameraUpdatedEvent.RemoveListener(OnBrainUpdated);

        if (hookedHeadHider)
        {
            RenderPipelineManager.beginCameraRendering -= HideHeadForDesktop;
            RenderPipelineManager.endCameraRendering -= ShowHeadAfterDesktop;
        }

        if (previewCamera != null)
            Destroy(previewCamera.gameObject);

        if (previewTexture != null)
            previewTexture.Release();

        if (captureTexture != null)
            captureTexture.Release();
    }

    internal static void Log(string message) => Debug.Log("[DTASLOI Camera] " + message);

    public static void Notify(string text, string colour = "white") =>
        Notifications.SendNotification($"[<color=#{ColorUtility.ToHtmlStringRGB(ThemeHandler.MainColour)}>Camera</color>] <color={colour}>{text}</color>");

    public static void RunOnMainThread(Action action) => mainThread.Enqueue(action);

    public static string ModeName(Mode mode) => mode switch
    {
        Mode.FirstPerson => "FIRST PERSON",
        Mode.ThirdPerson => "THIRD PERSON",
        Mode.Selfie => "SELFIE",
        Mode.Spectate => "SPECTATE",
        _ => "GAME DEFAULT",
    };

    public static void SelectMode(Mode mode)
    {
        Plugin.CameraMode.Value = CurrentMode == mode ? (int)Mode.Default : (int)mode;
        if (Ins != null)
            Ins.hasPose = false;
    }

    public static void CycleMode()
    {
        Plugin.CameraMode.Value = ((int)CurrentMode + 1) % ModeCount;
        if (Ins != null)
            Ins.hasPose = false;
    }

    public static void ChangeFov(float amount) => Plugin.CameraFov.Value = Mathf.Clamp(Mathf.Round(Plugin.CameraFov.Value + amount), MinFov, MaxFov);

    public static void ChangeSmoothing(float amount) => Plugin.CameraSmoothing.Value = Mathf.Clamp(Mathf.Round((Plugin.CameraSmoothing.Value + amount) * 100f) / 100f, 0f, 0.95f);

    public static void ChangeDistance(float amount) => Plugin.CameraDistance.Value = Mathf.Clamp(Mathf.Round((Plugin.CameraDistance.Value + amount) * 10f) / 10f, 0.6f, 5f);

    public static void ChangeHeight(float amount) => Plugin.CameraHeight.Value = Mathf.Clamp(Mathf.Round((Plugin.CameraHeight.Value + amount) * 10f) / 10f, -0.5f, 2f);

    public static void ToggleRollLock() => Plugin.CameraRollLock.Value = !Plugin.CameraRollLock.Value;

    public static void ToggleFlip()
    {
        Plugin.CameraFlip.Value = !Plugin.CameraFlip.Value;
        if (Ins != null)
            Ins.hasPose = false;
    }

    public static void CycleColour(int direction = 1) =>
        Plugin.CameraColour.Value = ((Plugin.CameraColour.Value + direction) % Colours.Length + Colours.Length) % Colours.Length;

    public static void ToggleRecorderKind() => Plugin.CameraRecorder.Value = Plugin.CameraRecorder.Value == 0 ? 1 : 0;

    public static string RecorderName() => Plugin.CameraRecorder.Value == 0 ? CameraRecorder.FfmpegPath() != null ? "FFMPEG" : "AUTO (GAME BAR)" : "GAME BAR";

    public static void ResetSettings()
    {
        Plugin.CameraFov.Value = (float)Plugin.CameraFov.DefaultValue;
        Plugin.CameraSmoothing.Value = (float)Plugin.CameraSmoothing.DefaultValue;
        Plugin.CameraRollLock.Value = (bool)Plugin.CameraRollLock.DefaultValue;
        Plugin.CameraFlip.Value = (bool)Plugin.CameraFlip.DefaultValue;
        Plugin.CameraDistance.Value = (float)Plugin.CameraDistance.DefaultValue;
        Plugin.CameraHeight.Value = (float)Plugin.CameraHeight.DefaultValue;
        if (Ins != null)
            Ins.hasPose = false;
    }

    public static string FovName() => Mathf.RoundToInt(Plugin.CameraFov.Value) + "°";

    public static string SmoothingName() => Mathf.RoundToInt(Plugin.CameraSmoothing.Value * 100f) + "%";

    public static string DistanceName() => Plugin.CameraDistance.Value.ToString("0.0") + "m";

    public static string HeightName() => Plugin.CameraHeight.Value.ToString("0.0") + "m";

    public static string ColourName()
    {
        int index = Mathf.Clamp(Plugin.CameraColour.Value, 0, Colours.Length - 1);

        return ColourNames[index];
    }

    public static void RequestPreview(bool wanted)
    {
        if (Ins == null)
            return;

        Ins.previewUsers = Mathf.Max(0, Ins.previewUsers + (wanted ? 1 : -1));
    }

    public static void TakePhoto()
    {
        if (Ins == null || Ins.photoPending)
            return;

        Ins.StartCoroutine(Ins.CapturePhoto());
    }

    public static void ToggleRecording()
    {
        if (Ins == null)
            return;

        if (IsRecording)
        {
            Ins.StopRecording();
            return;
        }

        Ins.StartRecording();
    }

    private void Update()
    {
        while (mainThread.TryDequeue(out Action action))
        {
            try
            {
                action();
            }
            catch (Exception e)
            {
                Log(e.Message);
            }
        }

        HandleHotkeys();
    }

    private static void HandleHotkeys()
    {
        if (!Plugin.CameraHotkeys.Value || !Application.isFocused)
            return;

        UnityEngine.InputSystem.Keyboard keyboard = UnityEngine.InputSystem.Keyboard.current;
        if (keyboard == null)
            return;

        if (keyboard.f5Key.wasPressedThisFrame)
        {
            CycleMode();
            Notify("PC view: " + (CurrentMode == Mode.Spectate ? "SPECTATE " + SpectateName() : ModeName(CurrentMode)));
        }

        if (keyboard.f6Key.wasPressedThisFrame)
        {
            NextSpectateTarget();
            if (CurrentMode == Mode.Spectate)
                Notify("Spectating " + SpectateName());
        }

        if (keyboard.f7Key.wasPressedThisFrame)
            CameraTablet.Toggle();

        if (keyboard.f8Key.wasPressedThisFrame)
            TakePhoto();

        if (keyboard.f9Key.wasPressedThisFrame)
            ToggleRecording();
    }

    private void LateUpdate()
    {
        GorillaTagger tagger = GorillaTagger.Instance;

        if (desktopCamera == null || !ownsCamera && Time.unscaledTime >= nextCameraLookup)
        {
            nextCameraLookup = Time.unscaledTime + 2f;
            Camera found = FindDesktopCamera(tagger);
            if (found != desktopCamera)
            {
                ReleaseCamera();
                desktopCamera = found;
            }
        }

        Mode mode = CurrentMode;
        if (desktopCamera != null && FollowTarget() != null && mode != Mode.Default)
        {
            TakeCamera();
            if (lastPoseFrame != Time.frameCount)
                PoseNow();

            HookHeadHider();
        }
        else
        {
            ReleaseCamera();
            if (mode == Mode.Default)
                GuardGameView();
            else
                gameViewFallback = false;
        }

        UpdatePreviewCamera();
        recorder?.Update();
    }

    private Transform FollowTarget()
    {
        if (cameraFollower != null)
            return cameraFollower;

        GameObject found = GameObject.Find("Player Objects/Player VR Controller/GorillaPlayer/TurnParent/Main Camera/Camera Follower");
        if (found != null)
            return cameraFollower = found.transform;

        GorillaTagger tagger = GorillaTagger.Instance;
        if (tagger == null || tagger.mainCamera == null)
            return null;

        Transform child = tagger.mainCamera.transform.Find("Camera Follower");

        return child != null ? cameraFollower = child : tagger.mainCamera.transform;
    }

    private void GuardGameView()
    {
        if (desktopCamera == null)
            return;

        Transform head = FollowTarget();
        if (head == null)
            return;

        CinemachineBrain brain = desktopCamera.GetComponent<CinemachineBrain>();
        bool gameDriving = brain != null && brain.isActiveAndEnabled && brain.ActiveVirtualCamera != null;
        if (gameDriving)
        {
            if (gameViewFallback)
                Log("the game is driving the PC view again");

            gameViewFallback = false;
            return;
        }

        float scale = GTPlayer.Instance != null ? Mathf.Max(0.05f, GTPlayer.Instance.scale) : 1f;
        if (!gameViewFallback)
        {
            if ((desktopCamera.transform.position - head.position).sqrMagnitude < StrayDistance * StrayDistance * scale * scale)
                return;

            gameViewFallback = true;
            fallbackVelocity = Vector3.zero;
            fallbackPosition = new Vector3(float.NaN, 0f, 0f);
            RepairGameCamera(brain);
        }

        PoseGameFallback(head, scale);
    }

    private void RepairGameCamera(CinemachineBrain brain)
    {
        int fixedCount = 0;
        foreach (CinemachineVirtualCameraBase vcam in desktopCamera.GetComponentsInChildren<CinemachineVirtualCameraBase>(true))
        {
            if (vcam == null)
                continue;

            if (!vcam.gameObject.activeSelf)
                vcam.gameObject.SetActive(true);

            if (!vcam.enabled)
            {
                vcam.enabled = true;
                fixedCount++;
            }
        }

        if (brain != null && !brain.enabled)
        {
            brain.enabled = true;
            fixedCount++;
        }

        Log($"PC view was lost on game default, re-enabled {fixedCount} camera component(s)");
    }

    private void PoseGameFallback(Transform head, float scale)
    {
        if (!gameViewFallback || desktopCamera == null || lastFallbackFrame == Time.frameCount)
            return;

        lastFallbackFrame = Time.frameCount;
        Quaternion rotation = LevelRoll(head.rotation);
        Vector3 subject = head.position;
        Vector3 desired = subject + rotation * new Vector3(0.5f * scale, 0f, -2f * scale);
        Vector3 offset = desired - subject;
        float reach = offset.magnitude;
        if (reach > 0.01f && Physics.SphereCast(subject, 0.2f * scale, offset / reach, out RaycastHit hit, reach, LocomotionMask(), QueryTriggerInteraction.Ignore))
            desired = subject + offset / reach * Mathf.Max(0.25f * scale, hit.distance - 0.05f * scale);

        if (!IsFinite(fallbackPosition) || (fallbackPosition - desired).sqrMagnitude > 4f * scale * scale)
        {
            fallbackPosition = desired;
            fallbackVelocity = Vector3.zero;
        }
        else
        {
            fallbackPosition = Vector3.SmoothDamp(fallbackPosition, desired, ref fallbackVelocity, 0.08f, Mathf.Infinity, Mathf.Max(Time.unscaledDeltaTime, 0.0001f));
        }

        desktopCamera.transform.SetPositionAndRotation(fallbackPosition, rotation);
    }

    private static Quaternion LevelRoll(Quaternion rotation)
    {
        Vector3 euler = rotation.eulerAngles;

        return Quaternion.Euler(euler.x, euler.y, 0f);
    }

    internal void PoseNow()
    {
        if (gameViewFallback && CurrentMode == Mode.Default && !ownsCamera)
        {
            Transform head = FollowTarget();
            if (head != null)
                PoseGameFallback(head, GTPlayer.Instance != null ? Mathf.Max(0.05f, GTPlayer.Instance.scale) : 1f);

            return;
        }

        if (!ownsCamera || desktopCamera == null || CurrentMode == Mode.Default)
            return;

        Transform follow = FollowTarget();
        if (follow == null)
            return;

        try
        {
            PoseCamera(follow, CurrentMode);
            lastPoseFrame = Time.frameCount;
        }
        catch (Exception e)
        {
            Log("pose failed: " + e);
        }
    }

    private void HookHeadHider()
    {
        if (hookedHeadHider)
            return;

        RenderPipelineManager.beginCameraRendering += HideHeadForDesktop;
        RenderPipelineManager.endCameraRendering += ShowHeadAfterDesktop;
        hookedHeadHider = true;
    }

    private void HideHeadForDesktop(ScriptableRenderContext context, Camera camera)
    {
        ApplyPoseBeforeRender(camera);
        if (camera != desktopCamera || !ownsCamera || CurrentMode != Mode.FirstPerson)
            return;

        if (Time.unscaledTime >= nextHeadScan)
        {
            nextHeadScan = Time.unscaledTime + 1f;
            headRendererCache.Clear();
            VRRig local = GorillaTagger.Instance != null ? GorillaTagger.Instance.offlineVRRig : null;
            Transform headBone = local != null && local.head != null ? local.head.rigTarget : null;
            if (headBone != null)
                headBone.GetComponentsInChildren(false, headRendererCache);
        }

        foreach (Renderer renderer in headRendererCache)
        {
            if (renderer == null || renderer.forceRenderingOff)
                continue;

            renderer.forceRenderingOff = true;
            hiddenHeadRenderers.Add(renderer);
        }
    }

    private void ShowHeadAfterDesktop(ScriptableRenderContext context, Camera camera)
    {
        if (camera != desktopCamera || hiddenHeadRenderers.Count == 0)
            return;

        foreach (Renderer renderer in hiddenHeadRenderers)
            if (renderer != null)
                renderer.forceRenderingOff = false;

        hiddenHeadRenderers.Clear();
    }

    private static Camera FindDesktopCamera(GorillaTagger tagger)
    {
        Transform shoulder = null;
        if (tagger != null && tagger.thirdPersonCamera != null)
            shoulder = tagger.thirdPersonCamera.transform.Find("Shoulder Camera");

        if (shoulder == null)
        {
            GameObject found = GameObject.Find("Player Objects/Third Person Camera/Shoulder Camera");
            if (found != null)
                shoulder = found.transform;
        }

        if (shoulder != null && shoulder.TryGetComponent(out Camera camera))
            return camera;

        if (tagger == null || tagger.thirdPersonCamera == null)
            return null;

        foreach (Camera candidate in tagger.thirdPersonCamera.GetComponentsInChildren<Camera>(true))
            if (candidate != null && candidate.stereoTargetEye == StereoTargetEyeMask.None)
                return candidate;

        return null;
    }

    private void TakeCamera()
    {
        if (ownsCamera)
            return;

        gameViewFallback = false;
        ownsCamera = true;
        hasPose = false;
        originalFov = desktopCamera.fieldOfView;
        originalNear = desktopCamera.nearClipPlane;
        HookBrainUpdates();
        Log($"overriding the PC view, mode {CurrentMode}");
    }

    private void HookBrainUpdates()
    {
        if (hookedBrainUpdates)
            return;

        CinemachineCore.CameraUpdatedEvent.AddListener(OnBrainUpdated);
        hookedBrainUpdates = true;
    }

    private void OnBrainUpdated(CinemachineBrain brain)
    {
        if (ownsCamera && hasPose && desktopCamera != null && brain != null && brain.gameObject == desktopCamera.gameObject)
            ApplyPose();
    }

    private void ReleaseCamera()
    {
        if (!ownsCamera)
            return;

        Log("handing the PC view back to the game");
        ownsCamera = false;
        hasPose = false;

        if (desktopCamera == null)
            return;

        desktopCamera.fieldOfView = originalFov;
        desktopCamera.nearClipPlane = originalNear;
    }

    private void ApplyPose()
    {
        if (desktopCamera == null || !hasPose)
            return;

        desktopCamera.transform.SetPositionAndRotation(smoothPosition, smoothRotation);
        desktopCamera.fieldOfView = poseFov;
        desktopCamera.nearClipPlane = poseNear;
    }

    private void ApplyPoseBeforeRender(Camera camera)
    {
        if (!ownsCamera || !hasPose || CurrentMode == Mode.Default || desktopCamera == null)
            return;

        if (camera == desktopCamera)
        {
            ApplyPose();
        }
        else if (camera == previewCamera)
        {
            previewCamera.transform.SetPositionAndRotation(smoothPosition, smoothRotation);
            previewCamera.fieldOfView = poseFov;
            previewCamera.nearClipPlane = poseNear;
        }
    }

    private void PoseCamera(Transform head, Mode mode)
    {
        float scale = GTPlayer.Instance != null ? Mathf.Max(0.05f, GTPlayer.Instance.scale) : 1f;
        float smoothing = Mathf.Clamp(Plugin.CameraSmoothing.Value, 0f, 0.95f);
        float dt = Mathf.Max(Time.unscaledDeltaTime, 0.0001f);
        poseFov = Mathf.Clamp(Plugin.CameraFov.Value, MinFov, MaxFov);

        switch (mode)
        {
            case Mode.FirstPerson:
            {
                Quaternion target = head.rotation;
                Quaternion rotation;
                if (!hasPose || smoothing <= 0.001f)
                {
                    rotation = target;
                }
                else
                {
                    float t = 1f - Mathf.Exp(-dt * Mathf.Lerp(60f, 4f, smoothing));
                    rotation = Quaternion.Slerp(smoothRotation, target, t);
                    if (Quaternion.Angle(rotation, target) > FirstPersonMaxLag)
                        rotation = Quaternion.RotateTowards(target, rotation, FirstPersonMaxLag);
                }

                smoothPosition = head.position;
                smoothRotation = RollLocked(rotation);
                poseNear = 0.01f;
                hasPose = true;
                ApplyPose();

                return;
            }

            case Mode.Selfie:
            {
                Vector3 position;
                Quaternion rotation;
                if (TabletLens != null && TabletLens.gameObject.activeInHierarchy)
                {
                    position = TabletLens.position;
                    rotation = Quaternion.LookRotation(Plugin.CameraFlip.Value ? TabletLens.forward : -TabletLens.forward, TabletLens.up);
                }
                else
                {
                    Vector3 flat = Flat(head.forward, head.up);
                    position = head.position + (Plugin.CameraFlip.Value ? -flat : flat) * (0.75f * scale) + Vector3.up * (0.08f * scale);
                    rotation = Quaternion.LookRotation(head.position - position, Vector3.up);
                }

                Glide(position, RollLocked(rotation), smoothing, dt, scale);
                poseNear = 0.02f;
                ApplyPose();

                return;
            }

            default:
            {
                Vector3 subject = head.position;
                Vector3 forward = Flat(head.forward, head.up);
                VRRig watched = mode == Mode.Spectate ? ResolveSpectateTarget() : null;
                if (watched != null)
                {
                    Transform watchedHead = watched.head != null && watched.head.rigTarget != null ? watched.head.rigTarget : watched.transform;
                    subject = watchedHead.position;
                    forward = Flat(watched.transform.forward, Vector3.forward);
                    scale = Mathf.Max(0.05f, watched.scaleFactor);
                }

                Vector3 back = Plugin.CameraFlip.Value ? forward : -forward;
                Vector3 right = Vector3.Cross(Vector3.up, forward);
                Vector3 desired = subject + back * (Plugin.CameraDistance.Value * scale) + Vector3.up * (Plugin.CameraHeight.Value * scale) + right * (Plugin.CameraFlip.Value ? 0f : 0.2f * scale);
                Vector3 offset = desired - subject;
                float reach = offset.magnitude;

                if (reach > 0.01f && Physics.SphereCast(subject, 0.12f * scale, offset / reach, out RaycastHit hit, reach, LocomotionMask(), QueryTriggerInteraction.Ignore))
                    desired = subject + offset / reach * Mathf.Max(0.25f * scale, hit.distance - 0.05f * scale);

                if (!hasPose || (smoothPosition - desired).sqrMagnitude > 64f * scale * scale || !IsFinite(smoothPosition))
                {
                    smoothPosition = desired;
                    followVelocity = Vector3.zero;
                }
                else
                {
                    smoothPosition = Vector3.SmoothDamp(smoothPosition, desired, ref followVelocity, Mathf.Lerp(0.0001f, 0.25f, smoothing), Mathf.Infinity, dt);
                }

                Vector3 look = subject - smoothPosition;
                smoothRotation = look.sqrMagnitude > 0.0001f ? RollLocked(Quaternion.LookRotation(look, Vector3.up)) : smoothRotation;
                poseNear = Mathf.Min(originalNear, 0.05f);
                hasPose = true;
                ApplyPose();

                return;
            }
        }
    }

    private void Glide(Vector3 position, Quaternion rotation, float smoothing, float dt, float scale)
    {
        if (!hasPose || smoothing <= 0.001f || (smoothPosition - position).sqrMagnitude > 25f * scale * scale || !IsFinite(smoothPosition))
        {
            smoothPosition = position;
            smoothRotation = rotation;
            hasPose = true;

            return;
        }

        float t = 1f - Mathf.Exp(-dt * Mathf.Lerp(40f, 2.2f, smoothing));
        smoothPosition = Vector3.Lerp(smoothPosition, position, t);
        smoothRotation = Quaternion.Slerp(smoothRotation, rotation, t);
    }

    private static Quaternion RollLocked(Quaternion rotation) => Plugin.CameraRollLock.Value ? LevelRoll(rotation) : rotation;

    private static Vector3 Flat(Vector3 direction, Vector3 fallback)
    {
        Vector3 flat = Vector3.ProjectOnPlane(direction, Vector3.up);
        if (flat.sqrMagnitude < 0.0001f)
            flat = Vector3.ProjectOnPlane(fallback, Vector3.up);

        if (flat.sqrMagnitude < 0.0001f)
            flat = Vector3.forward;

        return flat.normalized;
    }

    private static bool IsFinite(Vector3 v) =>
        !float.IsNaN(v.x) && !float.IsNaN(v.y) && !float.IsNaN(v.z) && !float.IsInfinity(v.x) && !float.IsInfinity(v.y) && !float.IsInfinity(v.z);

    private static List<VRRig> SpectateCandidates()
    {
        spectateBuffer.Clear();
        if (!VRRigCache.isInitialized)
            return spectateBuffer;

        foreach (RigContainer container in VRRigCache.ActiveRigContainers)
            if (container != null && container.Rig != null && !container.Rig.isLocal && container.Rig.Creator != null)
                spectateBuffer.Add(container.Rig);

        spectateBuffer.Sort((a, b) => a.Creator.ActorNumber.CompareTo(b.Creator.ActorNumber));

        return spectateBuffer;
    }

    private static VRRig ResolveSpectateTarget()
    {
        List<VRRig> candidates = SpectateCandidates();
        if (SpectateTarget != null && candidates.Contains(SpectateTarget))
            return SpectateTarget;

        SpectateTarget = candidates.Count > 0 ? candidates[0] : null;

        return SpectateTarget;
    }

    public static void NextSpectateTarget(int direction = 1)
    {
        List<VRRig> candidates = SpectateCandidates();
        if (candidates.Count == 0)
        {
            Notify("Nobody to spectate", "yellow");
            return;
        }

        int index = SpectateTarget != null ? candidates.IndexOf(SpectateTarget) : -1;
        index = ((index + direction) % candidates.Count + candidates.Count) % candidates.Count;
        SpectateTarget = candidates[index];
        Plugin.CameraMode.Value = (int)Mode.Spectate;
        if (Ins != null)
            Ins.hasPose = false;
    }

    public static void Spectate(VRRig rig)
    {
        if (rig == null || rig.isLocal)
            return;

        SpectateTarget = rig;
        Plugin.CameraMode.Value = (int)Mode.Spectate;
        if (Ins != null)
            Ins.hasPose = false;

        Notify("PC view: spectating " + SpectateName(), "green");
    }

    public static string SpectateName()
    {
        VRRig rig = ResolveSpectateTarget();

        return rig != null && rig.Creator != null ? rig.Creator.SanitizedNickName : "NOBODY";
    }

    private static int LocomotionMask()
    {
        try
        {
            if (GTPlayer.Instance != null)
                return GTPlayer.Instance.locomotionEnabledLayers.value;
        }
        catch
        {
        }

        return Physics.DefaultRaycastLayers;
    }

    private void UpdatePreviewCamera()
    {
        Camera source = desktopCamera;
        bool needed = source != null && (previewUsers > 0 || captureTexture != null);
        if (!needed)
        {
            if (previewCamera != null)
                previewCamera.enabled = false;

            return;
        }

        if (previewCamera == null)
        {
            GameObject root = new("DTASLOI camera preview");
            DontDestroyOnLoad(root);
            previewCamera = root.AddComponent<Camera>();
            previewCamera.stereoTargetEye = StereoTargetEyeMask.None;
            previewCamera.depth = source.depth - 1f;
            try
            {
                UniversalAdditionalCameraData data = previewCamera.GetUniversalAdditionalCameraData();
                data.allowXRRendering = false;
                data.renderPostProcessing = true;
                data.antialiasing = AntialiasingMode.FastApproximateAntialiasing;
            }
            catch
            {
            }
        }

        if (previewTexture == null)
        {
            previewTexture = new RenderTexture(640, 360, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { name = "DTASLOI camera preview", };
            previewTexture.Create();
        }

        previewCamera.CopyFrom(source);
        previewCamera.stereoTargetEye = StereoTargetEyeMask.None;
        previewCamera.targetTexture = CurrentPreviewTarget;
        previewCamera.depth = source.depth - 1f;
        previewCamera.enabled = true;
    }

    private RenderTexture AcquireCaptureTexture(int width, int height)
    {
        if (captureTexture != null && (captureTexture.width != width || captureTexture.height != height))
        {
            captureTexture.Release();
            captureTexture = null;
        }

        if (captureTexture == null)
        {
            captureTexture = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { name = "DTASLOI camera capture", };
            captureTexture.Create();
        }

        return captureTexture;
    }

    private void ReleaseCaptureTexture()
    {
        if (captureTexture == null)
            return;

        if (previewCamera != null && previewCamera.targetTexture == captureTexture)
            previewCamera.targetTexture = previewTexture;

        captureTexture.Release();
        captureTexture = null;
    }

    private IEnumerator CapturePhoto()
    {
        if (desktopCamera == null)
        {
            Notify("Camera not ready yet", "yellow");
            yield break;
        }

        photoPending = true;
        bool sharedWithRecording = captureTexture != null;
        RenderTexture target = sharedWithRecording ? captureTexture : AcquireCaptureTexture(1920, 1080);

        yield return null;
        yield return new WaitForEndOfFrame();

        int width = target.width, height = target.height;
        string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), FolderName);
        string path = Path.Combine(folder, FolderName + "_" + DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss") + ".png");

        AsyncGPUReadback.Request(target, 0, TextureFormat.RGBA32, request =>
        {
            if (!sharedWithRecording && captureTexture == target && !IsRecording)
                ReleaseCaptureTexture();

            photoPending = false;

            if (request.hasError)
            {
                Notify("Photo failed", "red");
                return;
            }

            byte[] pixels = request.GetData<byte>().ToArray();
            System.Threading.ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    Directory.CreateDirectory(folder);
                    byte[] png = ImageConversion.EncodeArrayToPNG(pixels, GraphicsFormat.R8G8B8A8_SRGB, (uint)width, (uint)height);
                    File.WriteAllBytes(path, png);
                    RunOnMainThread(() => Notify($"Photo saved to Pictures/{FolderName}", "green"));
                }
                catch (Exception e)
                {
                    RunOnMainThread(() => Notify("Photo failed: " + e.Message, "red"));
                }
            });
        });

        Plugin.PlaySound(Plugin.DTASLOIClick);
    }

    private void StartRecording()
    {
        if (desktopCamera == null)
        {
            Notify("Camera not ready yet", "yellow");
            return;
        }

        if (photoPending)
        {
            Notify("Saving photo, try again in a second", "yellow");
            return;
        }

        string ffmpeg = Plugin.CameraRecorder.Value == 0 ? CameraRecorder.FfmpegPath() : null;
        if (ffmpeg == null)
        {
            CameraRecorder.ToggleGameBarRecording();
            recorder = CameraRecorder.GameBar();
            Notify("Recording with Xbox Game Bar (Win+Alt+R)", "green");
            return;
        }

        RenderTexture target = AcquireCaptureTexture(1280, 720);
        recorder = CameraRecorder.Ffmpeg(ffmpeg, target, GorillaTagger.Instance != null ? GorillaTagger.Instance.mainCamera : null);
        if (recorder == null)
        {
            ReleaseCaptureTexture();
            Notify("Could not start ffmpeg", "red");
            return;
        }

        Notify("Recording started", "green");
    }

    private void StopRecording()
    {
        if (recorder == null)
            return;

        recorder.Stop();
        Notify(recorder.UsesGameBar ? "Recording saved to Videos/Captures" : $"Saving video to Videos/{FolderName}...", "green");
        recorder = null;
        ReleaseCaptureTexture();
    }
}

internal sealed class CameraRecorder
{
    private const int FrameRate = 30;

    private readonly Queue<byte[]> frames = new();
    private readonly object gate = new();
    private AudioTap audioTap;
    private string audioPath;
    private string finalPath;
    private int framesWritten;
    private int height;
    private bool pendingReadback;
    private System.Diagnostics.Process process;
    private float startTime;
    private bool stopping;
    private RenderTexture source;
    private string videoPath;
    private int width;
    private System.Threading.Thread writer;

    public bool UsesGameBar { get; private set; }

    public bool IsRecording { get; private set; }

    public float Elapsed => Time.unscaledTime - startTime;

    [DllImport("user32.dll")]
    private static extern void keybd_event(byte key, byte scan, uint flags, UIntPtr extra);

    public static void ToggleGameBarRecording()
    {
        const byte win = 0x5B, alt = 0x12, r = 0x52;
        const uint up = 0x0002;
        try
        {
            keybd_event(win, 0, 0, UIntPtr.Zero);
            keybd_event(alt, 0, 0, UIntPtr.Zero);
            keybd_event(r, 0, 0, UIntPtr.Zero);
            keybd_event(r, 0, up, UIntPtr.Zero);
            keybd_event(alt, 0, up, UIntPtr.Zero);
            keybd_event(win, 0, up, UIntPtr.Zero);
        }
        catch (Exception e)
        {
            CameraMod.Log("Game Bar hotkey failed: " + e.Message);
        }
    }

    public static CameraRecorder GameBar() => new() { UsesGameBar = true, IsRecording = true, startTime = Time.unscaledTime, };

    public static string FfmpegPath()
    {
        try
        {
            List<string> candidates =
            [
                Path.Combine(BepInEx.Paths.PluginPath, CameraMod.FolderName, "ffmpeg.exe"),
                Path.Combine(BepInEx.Paths.PluginPath, "ffmpeg.exe"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "WinGet", "Links", "ffmpeg.exe"),
                @"C:\ffmpeg\bin\ffmpeg.exe",
                @"C:\Program Files\ffmpeg\bin\ffmpeg.exe",
            ];

            foreach (string dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator))
                if (!string.IsNullOrWhiteSpace(dir))
                    candidates.Add(Path.Combine(dir.Trim().Trim('"'), "ffmpeg.exe"));

            foreach (string candidate in candidates)
                if (File.Exists(candidate))
                    return candidate;
        }
        catch
        {
        }

        return null;
    }

    public static CameraRecorder Ffmpeg(string ffmpeg, RenderTexture source, GameObject listenerHost)
    {
        CameraRecorder recorder = new()
        {
            source = source,
            width = source.width,
            height = source.height,
            startTime = Time.unscaledTime,
        };

        string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), CameraMod.FolderName);
        string stamp = DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss");
        Directory.CreateDirectory(folder);
        recorder.finalPath = Path.Combine(folder, CameraMod.FolderName + "_" + stamp + ".mp4");
        recorder.videoPath = Path.Combine(Path.GetTempPath(), "dtasloi_video_" + stamp + ".mp4");
        recorder.audioPath = Path.Combine(Path.GetTempPath(), "dtasloi_audio_" + stamp + ".wav");

        try
        {
            recorder.process = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = ffmpeg,
                Arguments = $"-hide_banner -loglevel error -y -f rawvideo -pix_fmt rgba -s {recorder.width}x{recorder.height} -r {FrameRate} -i - " +
                            $"-vf vflip -c:v libx264 -preset veryfast -crf 20 -pix_fmt yuv420p \"{recorder.videoPath}\"",
                UseShellExecute = false,
                RedirectStandardInput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
            });
        }
        catch (Exception e)
        {
            CameraMod.Log("ffmpeg failed to start: " + e.Message);
            return null;
        }

        if (recorder.process == null)
            return null;

        recorder.process.ErrorDataReceived += (_, args) =>
        {
            if (!string.IsNullOrEmpty(args.Data))
                CameraMod.Log("[ffmpeg] " + args.Data);
        };
        recorder.process.BeginErrorReadLine();

        AudioListener listener = listenerHost != null ? listenerHost.GetComponentInChildren<AudioListener>() : null;
        if (listener == null)
            listener = UnityEngine.Object.FindFirstObjectByType<AudioListener>();

        if (listener != null)
        {
            recorder.audioTap = listener.gameObject.AddComponent<AudioTap>();
            recorder.audioTap.Begin(recorder.audioPath, AudioSettings.outputSampleRate);
        }

        recorder.IsRecording = true;
        recorder.writer = new System.Threading.Thread(recorder.WriteLoop) { IsBackground = true, Name = "DTASLOI video writer", };
        recorder.writer.Start();

        return recorder;
    }

    public void Update()
    {
        if (!IsRecording || UsesGameBar || stopping || pendingReadback || source == null)
            return;

        int due = Mathf.FloorToInt(Elapsed * FrameRate) + 1 - framesWritten;
        if (due <= 0)
            return;

        pendingReadback = true;
        AsyncGPUReadback.Request(source, 0, TextureFormat.RGBA32, request =>
        {
            pendingReadback = false;
            if (request.hasError || stopping)
                return;

            byte[] frame = request.GetData<byte>().ToArray();
            int copies = Mathf.Clamp(Mathf.FloorToInt(Elapsed * FrameRate) + 1 - framesWritten, 1, FrameRate);
            lock (gate)
            {
                for (int i = 0; i < copies && frames.Count < FrameRate * 2; i++)
                    frames.Enqueue(frame);

                System.Threading.Monitor.Pulse(gate);
            }

            framesWritten += copies;
        });
    }

    public void Stop()
    {
        if (!IsRecording)
            return;

        IsRecording = false;
        if (UsesGameBar)
        {
            ToggleGameBarRecording();
            return;
        }

        stopping = true;
        bool hasAudio = false;
        if (audioTap != null)
        {
            hasAudio = audioTap.End();
            UnityEngine.Object.Destroy(audioTap);
        }

        lock (gate)
            System.Threading.Monitor.Pulse(gate);

        string video = videoPath, audio = audioPath, final = finalPath, ffmpeg = process?.StartInfo.FileName;
        System.Threading.Thread finisher = new(() =>
        {
            try
            {
                writer?.Join(10000);
                process.WaitForExit(30000);
                if (hasAudio && File.Exists(audio) && ffmpeg != null)
                {
                    using System.Diagnostics.Process mux = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                    {
                        FileName = ffmpeg,
                        Arguments = $"-hide_banner -loglevel error -y -i \"{video}\" -i \"{audio}\" -c:v copy -c:a aac -b:a 192k -shortest \"{final}\"",
                        UseShellExecute = false,
                        CreateNoWindow = true,
                    });

                    mux?.WaitForExit(120000);
                }

                if (!File.Exists(final) && File.Exists(video))
                    File.Move(video, final);

                TryDelete(video);
                TryDelete(audio);
                bool saved = File.Exists(final);
                CameraMod.RunOnMainThread(() => CameraMod.Notify(saved ? $"Video saved to Videos/{CameraMod.FolderName}" : "Video failed to save", saved ? "green" : "red"));
            }
            catch (Exception e)
            {
                CameraMod.Log("Finishing recording failed: " + e);
            }
        }) { IsBackground = true, Name = "DTASLOI video finish", };
        finisher.Start();
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
                File.Delete(path);
        }
        catch
        {
        }
    }

    private void WriteLoop()
    {
        Stream stdin = process.StandardInput.BaseStream;
        try
        {
            while (true)
            {
                byte[] frame;
                lock (gate)
                {
                    while (frames.Count == 0 && !stopping)
                        System.Threading.Monitor.Wait(gate, 500);

                    if (frames.Count == 0 && stopping)
                        break;

                    frame = frames.Dequeue();
                }

                stdin.Write(frame, 0, frame.Length);
            }
        }
        catch (Exception e)
        {
            CameraMod.Log("Video writer stopped: " + e.Message);
        }
        finally
        {
            try
            {
                stdin.Flush();
                stdin.Close();
            }
            catch
            {
            }
        }
    }
}

internal sealed class AudioTap : MonoBehaviour
{
    private readonly object gate = new();
    private int channels;
    private long dataBytes;
    private FileStream file;
    private int sampleRate;

    public void Begin(string path, int rate)
    {
        sampleRate = rate;
        try
        {
            file = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.Read, 1 << 16);
            file.Write(new byte[44], 0, 44);
        }
        catch (Exception e)
        {
            CameraMod.Log("Audio capture failed: " + e.Message);
            file = null;
        }
    }

    public bool End()
    {
        lock (gate)
        {
            if (file == null)
                return false;

            try
            {
                int ch = Mathf.Max(1, channels);
                file.Seek(0, SeekOrigin.Begin);
                using BinaryWriter header = new(file, System.Text.Encoding.ASCII, true);
                header.Write(new[] { 'R', 'I', 'F', 'F', });
                header.Write((int)(36 + dataBytes));
                header.Write(new[] { 'W', 'A', 'V', 'E', 'f', 'm', 't', ' ', });
                header.Write(16);
                header.Write((short)1);
                header.Write((short)ch);
                header.Write(sampleRate);
                header.Write(sampleRate * ch * 2);
                header.Write((short)(ch * 2));
                header.Write((short)16);
                header.Write(new[] { 'd', 'a', 't', 'a', });
                header.Write((int)dataBytes);
                header.Flush();
                file.Dispose();
                file = null;

                return dataBytes > 0;
            }
            catch (Exception e)
            {
                CameraMod.Log("Audio capture failed: " + e.Message);
                file = null;

                return false;
            }
        }
    }

    private void OnAudioFilterRead(float[] data, int channelCount)
    {
        lock (gate)
        {
            if (file == null)
                return;

            channels = channelCount;
            byte[] pcm = new byte[data.Length * 2];
            for (int i = 0; i < data.Length; i++)
            {
                short sample = (short)(Mathf.Clamp(data[i], -1f, 1f) * short.MaxValue);
                pcm[i * 2] = (byte)sample;
                pcm[i * 2 + 1] = (byte)(sample >> 8);
            }

            file.Write(pcm, 0, pcm.Length);
            dataBytes += pcm.Length;
        }
    }
}

[HarmonyLib.HarmonyPatch(typeof(GTPlayer), "LateUpdate")]
internal static class CameraModPlayerPatch
{
    private static void Postfix()
    {
        if (CameraMod.Ins != null)
            CameraMod.Ins.PoseNow();
    }
}

public sealed class CameraTablet : MonoBehaviour
{
    private const float WorldScale = 0.5f;
    private const float HandleDepth = 0.018f;

    private static Texture2D logo;

    public static CameraTablet Ins;

    private readonly List<Button> buttons = new();
    private readonly FingerPoke poke = new();
    private readonly Transform[] cursors = new Transform[2];

    private Transform face;
    private int grabHand = -1;
    private Quaternion grabRotation;
    private Vector3 grabOffset;
    private int hoveredButton = -1;
    private Transform lens;
    private float nextSignatureCheck;
    private int page;
    private Renderer preview;
    private TextMeshPro previewStatus;
    private TextMeshPro recordLabel;
    private Renderer recordDot;
    private GameObject root;
    private string signature = "";
    private Color buttonFill;
    private Color panelFill;

    public static bool IsOpen => Ins != null && Ins.root != null;

    private void Awake() => Ins = this;

    private void OnDestroy() => Close();

    public static void Toggle()
    {
        if (Ins == null)
            return;

        if (IsOpen)
            Ins.Close();
        else
            Ins.Open();
    }

    public void Open()
    {
        GorillaTagger tagger = GorillaTagger.Instance;
        if (tagger == null || tagger.mainCamera == null)
            return;

        root = new GameObject("DTASLOI camera tablet");
        DontDestroyOnLoad(root);
        face = new GameObject("face").transform;
        face.SetParent(root.transform, false);
        lens = new GameObject("lens").transform;
        lens.SetParent(face, false);
        lens.localPosition = new Vector3(0f, 0.29f, 0f);
        CameraMod.TabletLens = lens;
        CameraMod.RequestPreview(true);
        Recenter();
        Rebuild();
        Plugin.PlaySound(Plugin.DTASLOIClick);
        Vibrate(true, 0.3f, 0.05f);
    }

    public void Close()
    {
        if (root == null)
            return;

        CameraMod.RequestPreview(false);
        if (CameraMod.TabletLens == lens)
            CameraMod.TabletLens = null;

        CameraUi.DestroyUi(root);
        root = null;
        cursors[0] = null;
        cursors[1] = null;
        poke.CancelAll();
        face = null;
        lens = null;
        grabHand = -1;
        hoveredButton = -1;
        buttons.Clear();
        Plugin.PlaySound(Plugin.DTASLOIClick);
    }

    private static void Vibrate(bool left, float amplitude, float duration)
    {
        if (GorillaTagger.Instance != null)
            GorillaTagger.Instance.StartVibration(left, amplitude, duration);
    }

    private void Recenter()
    {
        Transform head = GorillaTagger.Instance.mainCamera.transform;
        Vector3 forward = Vector3.ProjectOnPlane(head.forward, Vector3.up);
        if (forward.sqrMagnitude < 0.001f)
            forward = head.up;

        forward.Normalize();
        float scale = GTPlayer.Instance != null ? GTPlayer.Instance.scale : 1f;
        Vector3 position = head.position + forward * (0.5f * scale) - Vector3.up * (0.12f * scale);
        root.transform.position = position;
        root.transform.rotation = Quaternion.LookRotation(position - head.position, Vector3.up);
        root.transform.localScale = Vector3.one * (WorldScale * scale);
    }

    private void Update()
    {
        if (root == null)
            return;

        GorillaTagger tagger = GorillaTagger.Instance;
        if (tagger == null || tagger.mainCamera == null)
        {
            Close();
            return;
        }

        if (Time.unscaledTime >= nextSignatureCheck)
        {
            nextSignatureCheck = Time.unscaledTime + 0.1f;
            if (BuildSignature() != signature)
                Rebuild();
        }

        lens.localPosition = new Vector3(0f, 0.29f, Plugin.CameraFlip.Value ? 0.05f : -0.05f);

        if (preview != null)
        {
            Texture texture = CameraMod.PreviewTexture;
            preview.sharedMaterial.mainTexture = texture != null ? texture : Texture2D.blackTexture;
            if (previewStatus != null)
                previewStatus.text = texture == null ? "NO SIGNAL" : "";
        }

        if (recordLabel != null)
        {
            bool recording = CameraMod.IsRecording;
            int seconds = Mathf.FloorToInt(CameraMod.RecordingSeconds);
            recordLabel.text = recording ? $"REC {seconds / 60:00}:{seconds % 60:00}" : "";
            if (recordDot != null)
                recordDot.enabled = recording && Mathf.Repeat(Time.unscaledTime, 1f) < 0.6f;
        }

        HandleGrab(tagger);
        HandleInput();
    }

    private string BuildSignature() =>
        string.Join("|", Plugin.CameraMode.Value, Plugin.CameraFov.Value, Plugin.CameraSmoothing.Value, Plugin.CameraRollLock.Value, Plugin.CameraFlip.Value,
            Plugin.CameraColour.Value, Plugin.ThemeIndex.Value, CameraMod.IsRecording, Plugin.CameraRecorder.Value, Plugin.CameraDistance.Value,
            Plugin.CameraHeight.Value, page);

    private void HandleGrab(GorillaTagger tagger)
    {
        ControllerInputPoller input = ControllerInputPoller.instance;
        if (input == null)
            return;

        for (int hand = 0; hand < 2; hand++)
        {
            Transform handTransform = hand == 0 ? tagger.leftHandTransform : tagger.rightHandTransform;
            bool gripping = (hand == 0 ? input.leftControllerGripFloat : input.rightControllerGripFloat) > 0.7f;
            if (handTransform == null)
                continue;

            if (grabHand == hand)
            {
                if (!gripping)
                {
                    grabHand = -1;
                    Vibrate(hand == 0, 0.2f, 0.03f);
                    continue;
                }

                root.transform.SetPositionAndRotation(handTransform.TransformPoint(grabOffset), handTransform.rotation * grabRotation);
                continue;
            }

            if (grabHand >= 0 || !gripping)
                continue;

            Vector3 local = face.InverseTransformPoint(handTransform.position);
            if (Mathf.Abs(local.x) < 0.68f && Mathf.Abs(local.y) < 0.4f && Mathf.Abs(local.z) < 0.2f)
            {
                grabHand = hand;
                grabOffset = handTransform.InverseTransformPoint(root.transform.position);
                grabRotation = Quaternion.Inverse(handTransform.rotation) * root.transform.rotation;
                Vibrate(hand == 0, 0.45f, 0.05f);
            }
        }
    }

    private void HandleInput()
    {
        int hit = -1;
        for (int hand = 0; hand < 2; hand++)
        {
            bool left = hand == 0;
            FingerPoke.Result result = poke.Update(hand, face, FingerPoke.Tip(left), hand != grabHand, ScreenOver, HitTest);
            if (result.Hover >= 0)
                hit = result.Hover;

            if (result.Pressed && result.Hover >= 0)
                Activate(result.Hover, left);

            UpdateCursor(hand, result);
        }

        SetHovered(hit);
    }

    private static bool ScreenOver(Vector2 point, float margin) => Mathf.Abs(point.x) < 0.52f + margin && Mathf.Abs(point.y) < 0.33f + margin;

    private void UpdateCursor(int hand, FingerPoke.Result result)
    {
        if (cursors[hand] == null)
        {
            if (!result.Near)
                return;

            cursors[hand] = CameraUi.Ring(root.transform, "cursor" + hand, 0.009f, 0.014f, CameraUi.Soft, 3011).transform;
        }

        cursors[hand].gameObject.SetActive(result.Near);
        if (!result.Near)
            return;

        cursors[hand].position = face.TransformPoint(new Vector3(result.Point.x, result.Point.y, -0.014f));
        cursors[hand].rotation = face.rotation;
        cursors[hand].localScale = Vector3.one * Mathf.Lerp(1.4f, 0.7f, result.Proximity);
    }

    private int HitTest(Vector2 local)
    {
        for (int i = 0; i < buttons.Count; i++)
        {
            Button button = buttons[i];
            if (Mathf.Abs(local.x - button.Center.x) <= button.Size.x * 0.5f && Mathf.Abs(local.y - button.Center.y) <= button.Size.y * 0.5f)
                return i;
        }

        return -1;
    }

    private void SetHovered(int index)
    {
        if (index == hoveredButton)
            return;

        if (hoveredButton >= 0 && hoveredButton < buttons.Count)
            buttons[hoveredButton].SetHover(false);

        hoveredButton = index;
        if (hoveredButton < 0)
            return;

        buttons[hoveredButton].SetHover(true);
        Vibrate(grabHand != 0, 0.08f, 0.02f);
    }

    private void Activate(int index, bool left)
    {
        if (index < 0 || index >= buttons.Count)
            return;

        Plugin.PlaySound(Plugin.DTASLOIClick);
        Vibrate(left, 0.5f, 0.04f);
        buttons[index].Action?.Invoke();
    }

    private void Rebuild()
    {
        signature = BuildSignature();
        hoveredButton = -1;
        buttons.Clear();
        for (int i = face.childCount - 1; i >= 0; i--)
        {
            Transform child = face.GetChild(i);
            if (child != lens)
                CameraUi.DestroyUi(child.gameObject);
        }

        Color accent = CameraMod.AccentColour;
        Color trim = CameraMod.TrimColour;
        Color dark = new(trim.r * 0.35f, trim.g * 0.35f, trim.b * 0.35f, 1f);
        Color fill = new(trim.r * 0.1f + 0.015f, trim.g * 0.1f + 0.015f, trim.b * 0.1f + 0.015f, 0.97f);
        panelFill = new Color(trim.r * 0.07f + 0.012f, trim.g * 0.07f + 0.012f, trim.b * 0.07f + 0.012f, 1f);
        buttonFill = new Color(trim.r * 0.13f + 0.02f, trim.g * 0.13f + 0.02f, trim.b * 0.13f + 0.02f, 0.98f);

        BuildBody(accent, trim, dark, fill);
        BuildHeader(accent);
        BuildSidebar(accent);
        if (page == 0)
            BuildPreview(accent);
        else
            BuildSettingsPage(accent);

        BuildRightColumn(accent);
        BuildBottomRow(accent);
    }

    private void BuildBody(Color accent, Color trim, Color dark, Color fill)
    {
        for (int i = 4; i >= 1; i--)
            Card("depth" + i, Vector2.zero, new Vector2(1.03f, 0.65f), dark, new Color(dark.r * 0.6f, dark.g * 0.6f, dark.b * 0.6f, 1f), 2990 + (4 - i), i * 0.008f);

        GameObject mask = CameraUi.DepthMask(face, "depthmask", 1.03f, 0.65f, 2985);
        if (mask != null)
            mask.transform.localPosition = new Vector3(0f, 0f, 0.0015f);

        Card("bezel", Vector2.zero, new Vector2(1.03f, 0.65f), accent, new Color(trim.r, trim.g, trim.b, 1f), 2995, 0.001f);
        Card("screen", Vector2.zero, new Vector2(0.97f, 0.59f), new Color(accent.r, accent.g, accent.b, 0.55f), fill, 2996, 0f);

        for (int side = -1; side <= 1; side += 2)
        {
            TubeMesh("handle" + side, HandlePath(side), 0.019f, accent, 0.55f);
            TubeMesh("grip" + side, [new Vector3(side * 0.625f, 0.115f, HandleDepth), new Vector3(side * 0.625f, -0.115f, HandleDepth)], 0.025f,
                new Color(trim.r * 0.25f, trim.g * 0.25f, trim.b * 0.25f, 1f), 0.25f, true);
        }

        Bracket("tl", new Vector2(-0.465f, 0.275f), 1, -1, accent);
        Bracket("tr", new Vector2(0.465f, 0.275f), -1, -1, accent);
        Bracket("bl", new Vector2(-0.465f, -0.275f), 1, 1, accent);
        Bracket("br", new Vector2(0.465f, -0.275f), -1, 1, accent);
    }

    private static Vector3[] HandlePath(int side)
    {
        const float armY = 0.19f, outerX = 0.625f, corner = 0.06f, startX = 0.5f;
        List<Vector3> points = [new Vector3(startX, armY, HandleDepth)];
        for (int i = 0; i <= 10; i++)
        {
            float angle = Mathf.Lerp(90f, 0f, i / 10f) * Mathf.Deg2Rad;
            points.Add(new Vector3(outerX - corner + Mathf.Cos(angle) * corner, armY - corner + Mathf.Sin(angle) * corner, HandleDepth));
        }

        for (int i = 0; i <= 10; i++)
        {
            float angle = Mathf.Lerp(0f, -90f, i / 10f) * Mathf.Deg2Rad;
            points.Add(new Vector3(outerX - corner + Mathf.Cos(angle) * corner, -armY + corner + Mathf.Sin(angle) * corner, HandleDepth));
        }

        points.Add(new Vector3(startX, -armY, HandleDepth));
        for (int i = 0; i < points.Count; i++)
            points[i] = new Vector3(points[i].x * side, points[i].y, points[i].z);

        return points.ToArray();
    }

    private void TubeMesh(string name, Vector3[] path, float radius, Color colour, float smoothness, bool caps = false)
    {
        const int sides = 20;
        List<Vector3> vertices = new();
        List<Vector3> normals = new();
        List<int> indices = new();

        for (int i = 0; i < path.Length; i++)
        {
            Vector3 tangent = (path[Mathf.Min(i + 1, path.Length - 1)] - path[Mathf.Max(i - 1, 0)]).normalized;
            Vector3 normal = new(-tangent.y, tangent.x, 0f);
            for (int j = 0; j < sides; j++)
            {
                float angle = j * Mathf.PI * 2f / sides;
                Vector3 dir = normal * Mathf.Cos(angle) + Vector3.forward * Mathf.Sin(angle);
                vertices.Add(path[i] + dir * radius);
                normals.Add(dir);
            }

            if (i == 0)
                continue;

            int a = (i - 1) * sides, b = i * sides;
            for (int j = 0; j < sides; j++)
            {
                int k = (j + 1) % sides;
                indices.AddRange([a + j, b + j, b + k, a + j, b + k, a + k]);
            }
        }

        if (caps)
        {
            for (int end = 0; end < 2; end++)
            {
                int ring = end == 0 ? 0 : (path.Length - 1) * sides;
                Vector3 outward = (end == 0 ? path[0] - path[1] : path[path.Length - 1] - path[path.Length - 2]).normalized;
                int centre = vertices.Count;
                vertices.Add(end == 0 ? path[0] : path[path.Length - 1]);
                normals.Add(outward);
                for (int j = 0; j < sides; j++)
                {
                    vertices.Add(vertices[ring + j]);
                    normals.Add(outward);
                }

                for (int j = 0; j < sides; j++)
                    indices.AddRange([centre, centre + 1 + j, centre + 1 + (j + 1) % sides]);
            }
        }

        Vector3 light = new Vector3(-0.35f, 0.6f, -0.7f).normalized;
        Vector3 half = (light + Vector3.back).normalized;
        Color[] tints = new Color[vertices.Count];
        for (int i = 0; i < tints.Length; i++)
        {
            float shade = 0.45f + 0.55f * Mathf.Max(0f, Vector3.Dot(normals[i], light));
            float spec = Mathf.Pow(Mathf.Max(0f, Vector3.Dot(normals[i], half)), 24f) * 0.45f * smoothness * 2f;
            tints[i] = new Color(colour.r * shade + spec, colour.g * shade + spec, colour.b * shade + spec, 1f);
        }

        Mesh mesh = new() { name = "DTASLOI tablet " + name, };
        mesh.SetVertices(vertices);
        mesh.SetNormals(normals);
        mesh.colors = tints;
        mesh.SetTriangles(indices, 0);
        mesh.RecalculateBounds();

        GameObject go = new(name);
        go.transform.SetParent(face, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        MeshRenderer renderer = go.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = TubeMaterial(colour, smoothness);
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        go.AddComponent<MeshCleanup>().Mesh = mesh;
    }

    private static Material TubeMaterial(Color colour, float smoothness)
    {
        Shader lit = Shader.Find("Universal Render Pipeline/Lit");
        if (lit != null && lit.isSupported)
        {
            Material material = new(lit) { name = "DTASLOI tablet handle", };
            material.SetColor("_BaseColor", colour);
            material.SetFloat("_Smoothness", smoothness);
            material.SetFloat("_Metallic", 0.1f);
            material.SetFloat("_Cull", 0f);
            material.EnableKeyword("_EMISSION");
            material.SetColor("_EmissionColor", colour * 0.35f);

            return material;
        }

        return CameraUi.Holo(Color.white, 2989);
    }

    internal sealed class MeshCleanup : MonoBehaviour
    {
        public Mesh Mesh;

        private void OnDestroy()
        {
            if (Mesh != null)
                Destroy(Mesh);

            Renderer renderer = GetComponent<Renderer>();
            if (renderer != null && renderer.sharedMaterial != null)
                Destroy(renderer.sharedMaterial);
        }
    }

    private void BuildHeader(Color accent)
    {
        if (logo == null)
            logo = Extensions.LoadBundleImage("DTASLOILogo.png");

        if (logo != null)
        {
            GameObject quad = CameraUi.Quad(face, "logo", 0.046f, 0.046f, CameraUi.Holo(Color.white, 3003, logo));
            quad.transform.localPosition = new Vector3(-0.43f, 0.252f, -0.004f);
        }
        else
        {
            CameraUi.Ring(face, "logo", 0.011f, 0.018f, accent, 3003).transform.localPosition = new Vector3(-0.43f, 0.252f, -0.004f);
        }

        string hex = ColorUtility.ToHtmlStringRGB(accent);
        Text("title", $"<color=#{hex}>DTASLOI</color>  /  {(page == 0 ? "CAMERA" : "SETTINGS")}", new Vector2(-0.395f, 0.252f), 0.024f, CameraUi.White, true);

        AddButton("close", new Vector2(0.43f, 0.252f), new Vector2(0.042f, 0.042f), "", null, Close, accent);
        Text("x", "X", new Vector2(0.43f, 0.252f), 0.02f, CameraUi.White);

        Quad("headerline", new Vector2(0.02f, 0.222f), new Vector2(0.9f, 0.0025f), new Color(accent.r, accent.g, accent.b, 0.6f), 3001, -0.003f);
    }

    private void BuildSidebar(Color accent)
    {
        AddButton("camera", new Vector2(-0.405f, 0.15f), new Vector2(0.115f, 0.095f), "CAMERA", "camera", () => page = 0, accent, page == 0);
        AddButton("settings", new Vector2(-0.405f, 0.045f), new Vector2(0.115f, 0.095f), "SETTINGS", "settings", () => page = 1, accent, page == 1);
        AddButton("recenter", new Vector2(-0.405f, -0.06f), new Vector2(0.115f, 0.095f), "RECENTER", "recenter", Recenter, accent);
        Quad("sidebarline", new Vector2(-0.335f, -0.04f), new Vector2(0.0025f, 0.5f), new Color(accent.r, accent.g, accent.b, 0.45f), 3001, -0.003f);
    }

    private void BuildPreview(Color accent)
    {
        Vector2 center = new(-0.04f, 0.04f);
        Vector2 size = new(0.5f, 0.28125f);
        Card("previewframe", center, size + new Vector2(0.012f, 0.012f), accent, Color.black, 3000, -0.002f);
        GameObject quad = CameraUi.Quad(face, "preview", size.x, size.y, CameraUi.Holo(Color.white, 3002, Texture2D.blackTexture));
        quad.transform.localPosition = new Vector3(center.x, center.y, -0.004f);
        preview = quad.GetComponent<Renderer>();

        previewStatus = Text("nosignal", "", center, 0.022f, CameraUi.DimText);
        Text("previewmode", CameraMod.ModeName(CameraMod.CurrentMode) + "  -  " + CameraMod.FovName(), center + new Vector2(0.235f, -0.125f), 0.011f,
            new Color(1f, 1f, 1f, 0.8f), false, TextAlignmentOptions.Right);

        recordDot = CameraUi.Ring(face, "recdot", 0f, 0.008f, CameraUi.Bad, 3006).GetComponent<Renderer>();
        Vector2 dot = center + new Vector2(-0.225f, 0.12f);
        recordDot.transform.localPosition = new Vector3(dot.x, dot.y, -0.008f);
        recordLabel = Text("rec", "", center + new Vector2(-0.212f, 0.12f), 0.013f, CameraUi.Bad, true);
    }

    private void BuildSettingsPage(Color accent)
    {
        Card("settingsframe", new Vector2(-0.04f, 0.04f), new Vector2(0.512f, 0.293f), new Color(accent.r, accent.g, accent.b, 0.4f), panelFill, 3000, -0.002f);

        Stepper("THIRD PERSON DISTANCE", new Vector2(-0.165f, 0.13f), CameraMod.DistanceName(), () => CameraMod.ChangeDistance(-0.2f), () => CameraMod.ChangeDistance(0.2f), accent);
        Stepper("THIRD PERSON HEIGHT", new Vector2(0.085f, 0.13f), CameraMod.HeightName(), () => CameraMod.ChangeHeight(-0.1f), () => CameraMod.ChangeHeight(0.1f), accent);

        Text("reclabel", "RECORDER", new Vector2(-0.265f, 0.035f), 0.012f, CameraUi.DimText, true);
        AddButton("recorder", new Vector2(-0.165f, 0.0f), new Vector2(0.2f, 0.05f), CameraMod.RecorderName(), null, CameraMod.ToggleRecorderKind, accent);
        Text("rechint", CameraRecorder.FfmpegPath() != null ? "FFMPEG FOUND - RECORDS 720P WITH AUDIO" : "INSTALL FFMPEG FOR DIRECT RECORDING", new Vector2(-0.265f, -0.04f), 0.009f,
            CameraUi.DimText, true);

        Text("filelabel", "FILES", new Vector2(-0.015f, 0.035f), 0.012f, CameraUi.DimText, true);
        AddButton("photos", new Vector2(0.035f, 0.0f), new Vector2(0.1f, 0.05f), "PHOTOS", null, () => OpenFolder(Environment.SpecialFolder.MyPictures), accent);
        AddButton("videos", new Vector2(0.145f, 0.0f), new Vector2(0.1f, 0.05f), "VIDEOS", null, () => OpenFolder(Environment.SpecialFolder.MyVideos), accent);
        Text("deskhint", "PC KEYS: F5 VIEW  F6 SPECTATE  F7 TABLET  F8 PHOTO  F9 RECORD", new Vector2(-0.04f, -0.08f), 0.009f, CameraUi.DimText);
    }

    private static void OpenFolder(Environment.SpecialFolder folder)
    {
        try
        {
            string path = Path.Combine(Environment.GetFolderPath(folder), CameraMod.FolderName);
            Directory.CreateDirectory(path);
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo { FileName = path, UseShellExecute = true, });
            CameraMod.Notify("Opened on your PC", "green");
        }
        catch (Exception e)
        {
            CameraMod.Notify("Could not open folder: " + e.Message, "red");
        }
    }

    private void BuildRightColumn(Color accent)
    {
        Card("rightpanel", new Vector2(0.345f, 0.04f), new Vector2(0.205f, 0.295f), new Color(accent.r, accent.g, accent.b, 0.4f), panelFill, 3000, -0.002f);

        Text("fovlabel", "FIELD OF VIEW", new Vector2(0.255f, 0.165f), 0.011f, CameraUi.DimText, true);
        AddButton("fovdown", new Vector2(0.272f, 0.13f), new Vector2(0.042f, 0.045f), "-", null, () => CameraMod.ChangeFov(-5f), accent);
        AddButton("fovval", new Vector2(0.345f, 0.13f), new Vector2(0.09f, 0.045f), CameraMod.FovName(), null, null, accent);
        AddButton("fovup", new Vector2(0.418f, 0.13f), new Vector2(0.042f, 0.045f), "+", null, () => CameraMod.ChangeFov(5f), accent);

        Text("smoothlabel", "SMOOTHING", new Vector2(0.255f, 0.085f), 0.011f, CameraUi.DimText, true);
        AddButton("smoothdown", new Vector2(0.272f, 0.05f), new Vector2(0.042f, 0.045f), "-", null, () => CameraMod.ChangeSmoothing(-0.05f), accent);
        AddButton("smoothval", new Vector2(0.345f, 0.05f), new Vector2(0.09f, 0.045f), CameraMod.SmoothingName(), null, null, accent);
        AddButton("smoothup", new Vector2(0.418f, 0.05f), new Vector2(0.042f, 0.045f), "+", null, () => CameraMod.ChangeSmoothing(0.05f), accent);

        Quad("coldiv", new Vector2(0.345f, 0.012f), new Vector2(0.18f, 0.002f), new Color(accent.r, accent.g, accent.b, 0.45f), 3003, -0.004f);

        Text("colourlabel", "COLOUR", new Vector2(0.255f, -0.01f), 0.011f, CameraUi.DimText, true);
        AddButton("colour", new Vector2(0.345f, -0.047f), new Vector2(0.18f, 0.045f), "", null, () => CameraMod.CycleColour(), accent);
        CameraUi.Ring(face, "swatch", 0f, 0.011f, accent, 3006).transform.localPosition = new Vector3(0.275f, -0.047f, -0.008f);
        Text("colourname", CameraMod.ColourName(), new Vector2(0.295f, -0.047f), 0.016f, CameraUi.White, true);
        Text("colourhint", CameraMod.ColourMatchesTheme ? "MATCHES YOUR DTASLOI THEME" : "TAP TO CHANGE", new Vector2(0.255f, -0.083f), 0.0075f, CameraUi.DimText, true);
    }

    private void BuildBottomRow(Color accent)
    {
        CameraMod.Mode mode = CameraMod.CurrentMode;
        bool recording = CameraMod.IsRecording;

        (string Label, string Icon, float Width, Action Action, bool Active, Color? Border)[] row =
        [
            ("FIRST PERSON", "first", 0.115f, () => CameraMod.SelectMode(CameraMod.Mode.FirstPerson), mode == CameraMod.Mode.FirstPerson, null),
            ("THIRD PERSON", "third", 0.115f, () => CameraMod.SelectMode(CameraMod.Mode.ThirdPerson), mode == CameraMod.Mode.ThirdPerson, null),
            ("SELFIE", "selfie", 0.085f, () => CameraMod.SelectMode(CameraMod.Mode.Selfie), mode == CameraMod.Mode.Selfie, null),
            ("ROLL LOCK", "roll", 0.095f, CameraMod.ToggleRollLock, Plugin.CameraRollLock.Value, null),
            ("FLIP", "flip", 0.075f, CameraMod.ToggleFlip, Plugin.CameraFlip.Value, null),
            ("RESET", "reset", 0.075f, CameraMod.ResetSettings, false, null),
            ("PHOTO", "photo", 0.09f, CameraMod.TakePhoto, false, null),
            (recording ? "STOP" : "RECORD", "record", 0.09f, CameraMod.ToggleRecording, recording, CameraUi.Bad),
        ];

        float x = -0.335f;
        foreach ((string label, string icon, float width, Action action, bool active, Color? border) in row)
        {
            AddButton("row" + label, new Vector2(x + width * 0.5f, -0.205f), new Vector2(width, 0.1f), label, icon, action, border ?? accent, active, border);
            x += width + 0.006f;
        }
    }

    private void Stepper(string label, Vector2 center, string value, Action down, Action up, Color accent)
    {
        Text(label, label, center + new Vector2(-0.1f, 0.04f), 0.011f, CameraUi.DimText, true);
        AddButton(label + "-", center + new Vector2(-0.075f, 0f), new Vector2(0.042f, 0.045f), "-", null, down, accent);
        AddButton(label + "v", center, new Vector2(0.09f, 0.045f), value, null, null, accent);
        AddButton(label + "+", center + new Vector2(0.075f, 0f), new Vector2(0.042f, 0.045f), "+", null, up, accent);
    }

    private void AddButton(string name, Vector2 center, Vector2 size, string label, string icon, Action action, Color accent, bool active = false, Color? border = null)
    {
        Color borderColour = border ?? new Color(accent.r, accent.g, accent.b, active ? 1f : 0.55f);
        Color fill = active ? new Color(accent.r * 0.55f, accent.g * 0.55f, accent.b * 0.55f, 0.95f) : buttonFill;

        Card(name + "_depth", center + new Vector2(0.003f, -0.004f), size, new Color(accent.r * 0.3f, accent.g * 0.3f, accent.b * 0.3f, 1f), new Color(0.01f, 0.01f, 0.01f, 1f), 3001, 0.004f);
        CameraUi.Panel panel = Card(name, center, size, borderColour, fill, 3002, -0.004f);

        bool hasIcon = !string.IsNullOrEmpty(icon);
        if (hasIcon)
        {
            Transform holder = new GameObject(name + "_icon").transform;
            holder.SetParent(face, false);
            holder.localPosition = new Vector3(center.x, center.y + (string.IsNullOrEmpty(label) ? 0f : size.y * 0.16f), -0.008f);
            DrawIcon(holder, icon, icon == "record" ? CameraUi.Bad : CameraUi.White);
        }

        if (!string.IsNullOrEmpty(label))
        {
            float textSize = label.Length <= 2 ? 0.024f : hasIcon ? 0.0105f : 0.014f;
            Text(name + "_label", label, new Vector2(center.x, center.y - (hasIcon ? size.y * 0.24f : 0f)), textSize, CameraUi.White);
        }

        if (action == null)
            return;

        buttons.Add(new Button
        {
            Center = center,
            Size = size,
            Action = action,
            Panel = panel,
            Fill = fill,
            HoverFill = new Color(accent.r * 0.4f, accent.g * 0.4f, accent.b * 0.4f, 0.98f),
        });
    }

    private CameraUi.Panel Card(string name, Vector2 center, Vector2 size, Color border, Color fill, int queue, float z)
    {
        CameraUi.Panel panel = CameraUi.Card(face, name, size.x, size.y, border, fill, queue);
        panel.Go.transform.localPosition = new Vector3(center.x, center.y, z);

        return panel;
    }

    private GameObject Quad(string name, Vector2 center, Vector2 size, Color colour, int queue, float z, Transform parent = null)
    {
        GameObject quad = CameraUi.Quad(parent != null ? parent : face, name, size.x, size.y, CameraUi.Holo(colour, queue));
        quad.transform.localPosition = new Vector3(center.x, center.y, z);

        return quad;
    }

    private TextMeshPro Text(string name, string value, Vector2 position, float size, Color colour, bool left = false, TextAlignmentOptions? alignment = null)
    {
        TextMeshPro text = CameraUi.Text(face, name, value, size, colour, left);
        if (alignment.HasValue)
            text.alignment = alignment.Value;

        text.transform.localPosition = new Vector3(position.x, position.y, -0.012f);

        return text;
    }

    private void Bracket(string name, Vector2 corner, int dx, int dy, Color colour)
    {
        Quad(name + "h", corner + new Vector2(dx * 0.02f, 0f), new Vector2(0.04f, 0.004f), colour, 3004, -0.004f);
        Quad(name + "v", corner + new Vector2(0f, dy * 0.02f), new Vector2(0.004f, 0.04f), colour, 3004, -0.004f);
    }

    private void DrawIcon(Transform holder, string icon, Color colour)
    {
        const int q = 3008;
        switch (icon)
        {
            case "camera":
                Outline(holder, new Vector2(-0.006f, 0f), new Vector2(0.03f, 0.022f), colour);
                Quad("lensl", new Vector2(0.015f, 0f), new Vector2(0.008f, 0.014f), colour, q, 0f, holder);
                break;

            case "settings":
                CameraUi.Ring(holder, "gear", 0.005f, 0.011f, colour, q);
                for (int i = 0; i < 8; i++)
                {
                    GameObject tooth = Quad("tooth" + i, Vector2.zero, new Vector2(0.005f, 0.006f), colour, q, 0f, holder);
                    tooth.transform.localRotation = Quaternion.Euler(0f, 0f, i * 45f);
                    tooth.transform.localPosition = tooth.transform.localRotation * new Vector3(0f, 0.012f, 0f);
                }

                break;

            case "recenter":
                CameraUi.Ring(holder, "ring", 0.009f, 0.012f, colour, q);
                for (int i = 0; i < 4; i++)
                {
                    GameObject tick = Quad("tick" + i, Vector2.zero, new Vector2(0.003f, 0.01f), colour, q, 0f, holder);
                    tick.transform.localRotation = Quaternion.Euler(0f, 0f, i * 90f);
                    tick.transform.localPosition = tick.transform.localRotation * new Vector3(0f, 0.019f, 0f);
                }

                break;

            case "first":
                Bracket2(holder, new Vector2(-0.013f, 0.01f), 1, -1, colour);
                Bracket2(holder, new Vector2(0.013f, 0.01f), -1, -1, colour);
                Bracket2(holder, new Vector2(-0.013f, -0.01f), 1, 1, colour);
                Bracket2(holder, new Vector2(0.013f, -0.01f), -1, 1, colour);
                break;

            case "third":
                CameraUi.Ring(holder, "head", 0.003f, 0.0065f, colour, q).transform.localPosition = new Vector3(0f, 0.01f, 0f);
                CameraUi.Ring(holder, "body", 0.009f, 0.0125f, colour, q, 270f, 180f).transform.localPosition = new Vector3(0f, -0.012f, 0f);
                break;

            case "selfie":
                Outline(holder, Vector2.zero, new Vector2(0.022f, 0.03f), colour);
                CameraUi.Ring(holder, "head", 0f, 0.004f, colour, q).transform.localPosition = new Vector3(0f, 0.003f, 0f);
                CameraUi.Ring(holder, "body", 0.004f, 0.0065f, colour, q, 270f, 180f).transform.localPosition = new Vector3(0f, -0.008f, 0f);
                break;

            case "roll":
                CameraUi.Ring(holder, "ring", 0.01f, 0.013f, colour, q);
                Quad("horizon", Vector2.zero, new Vector2(0.03f, 0.003f), colour, q, 0f, holder);
                break;

            case "flip":
                CameraUi.Ring(holder, "a", 0.01f, 0.013f, colour, q, 20f, 140f);
                CameraUi.Ring(holder, "b", 0.01f, 0.013f, colour, q, 200f, 140f);
                break;

            case "reset":
                CameraUi.Ring(holder, "arc", 0.01f, 0.013f, colour, q, 40f, 300f);
                Quad("tip", new Vector2(0.006f, 0.012f), new Vector2(0.008f, 0.003f), colour, q, 0f, holder);
                break;

            case "photo":
                Outline(holder, Vector2.zero, new Vector2(0.03f, 0.022f), colour);
                CameraUi.Ring(holder, "lens", 0.004f, 0.0065f, colour, q);
                break;

            case "record":
                CameraUi.Ring(holder, "outer", 0.011f, 0.013f, colour, q);
                CameraUi.Ring(holder, "dot", 0f, 0.008f, colour, q);
                break;
        }
    }

    private void Outline(Transform holder, Vector2 center, Vector2 size, Color colour)
    {
        const float t = 0.003f;
        Quad("top", center + new Vector2(0f, size.y * 0.5f), new Vector2(size.x, t), colour, 3008, 0f, holder);
        Quad("bottom", center - new Vector2(0f, size.y * 0.5f), new Vector2(size.x, t), colour, 3008, 0f, holder);
        Quad("left", center - new Vector2(size.x * 0.5f, 0f), new Vector2(t, size.y), colour, 3008, 0f, holder);
        Quad("right", center + new Vector2(size.x * 0.5f, 0f), new Vector2(t, size.y), colour, 3008, 0f, holder);
    }

    private void Bracket2(Transform holder, Vector2 corner, int dx, int dy, Color colour)
    {
        Quad("h", corner + new Vector2(dx * 0.004f, 0f), new Vector2(0.008f, 0.003f), colour, 3008, 0f, holder);
        Quad("v", corner + new Vector2(0f, dy * 0.004f), new Vector2(0.003f, 0.008f), colour, 3008, 0f, holder);
    }

    private sealed class Button
    {
        public Action Action;
        public Vector2 Center;
        public Color Fill;
        public Color HoverFill;
        public CameraUi.Panel Panel;
        public Vector2 Size;

        public void SetHover(bool on)
        {
            if (Panel?.FillR != null)
                Panel.FillR.sharedMaterial.color = on ? HoverFill : Fill;
        }
    }
}

internal static class CameraUi
{
    public const int ZTest = 4;

    public static readonly Color White = new(0.97f, 0.96f, 0.94f);
    public static readonly Color DimText = new(0.76f, 0.71f, 0.64f);
    public static readonly Color Soft = new(1f, 1f, 1f, 0.55f);
    public static readonly Color Bad = new(0.95f, 0.27f, 0.25f);

    private const string DepthMaskName = "DTASLOI depth mask";

    private static readonly Dictionary<(float, float), Mesh> quadMeshes = new();
    private static readonly Dictionary<(float, float, float), Mesh> fillMeshes = new();
    private static readonly Dictionary<(float, float, float), Mesh> borderMeshes = new();
    private static readonly Dictionary<(float, float, float, float), Mesh> ringMeshes = new();
    private static readonly List<Renderer> disposeRenderers = new();
    private static readonly List<Material> disposeMaterials = new();

    private static Shader holoShader;
    private static Material depthMaskBase;
    private static Material textMaterial;
    private static TMP_FontAsset font;

    public sealed class Panel
    {
        public Renderer BorderR;
        public Renderer FillR;
        public GameObject Go;
    }

    public static Material Holo(Color colour, int queue, Texture texture = null)
    {
        if (holoShader == null)
            holoShader = Shader.Find("UI/Default");

        Material material = new(holoShader)
        {
            mainTexture = texture != null ? texture : Texture2D.whiteTexture,
            color = colour,
        };

        material.SetInt("unity_GUIZTestMode", ZTest);
        material.renderQueue = queue;

        return material;
    }

    public static void DestroyUi(GameObject root)
    {
        if (root == null)
            return;

        root.GetComponentsInChildren(true, disposeRenderers);
        foreach (Renderer renderer in disposeRenderers)
        {
            if (renderer == null || renderer.GetComponent<TMP_Text>() != null || renderer.GetComponent<CameraTablet.MeshCleanup>() != null)
                continue;

            renderer.GetSharedMaterials(disposeMaterials);
            foreach (Material material in disposeMaterials)
                if (material != null && material != depthMaskBase && (material.shader == holoShader || material.name == DepthMaskName))
                    UnityEngine.Object.Destroy(material);
        }

        disposeRenderers.Clear();
        disposeMaterials.Clear();
        UnityEngine.Object.Destroy(root);
    }

    public static GameObject Quad(Transform parent, string name, float w, float h, Material material)
    {
        if (!quadMeshes.TryGetValue((w, h), out Mesh mesh))
        {
            float x = w / 2f, y = h / 2f;
            mesh = new Mesh
            {
                vertices = [new Vector3(-x, -y), new Vector3(x, -y), new Vector3(-x, y), new Vector3(x, y)],
                uv = [new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f)],
                triangles = [0, 2, 1, 2, 3, 1],
            };
            mesh.RecalculateNormals();
            quadMeshes[(w, h)] = mesh;
        }

        return MeshObject(parent, name, mesh, material);
    }

    public static Panel Card(Transform parent, string name, float w, float h, Color border, Color fill, int queue)
    {
        float radius = Mathf.Min(0.018f, h * 0.3f);
        Panel panel = new() { Go = new GameObject(name) };
        panel.Go.transform.SetParent(parent, false);

        if (!fillMeshes.TryGetValue((w, h, radius), out Mesh fillMesh))
        {
            fillMesh = FilledArcMesh(ArcPoints(w, h, radius));
            fillMeshes[(w, h, radius)] = fillMesh;
        }

        if (!borderMeshes.TryGetValue((w, h, radius), out Mesh borderMesh))
        {
            borderMesh = RingMesh(ArcPoints(w, h, radius), ArcPoints(w + 0.0044f, h + 0.0044f, radius + 0.0022f));
            borderMeshes[(w, h, radius)] = borderMesh;
        }

        panel.FillR = MeshObject(panel.Go.transform, "fill", fillMesh, Holo(fill, queue)).GetComponent<Renderer>();
        panel.BorderR = MeshObject(panel.Go.transform, "border", borderMesh, Holo(border, queue + 1)).GetComponent<Renderer>();

        return panel;
    }

    public static GameObject Ring(Transform parent, string name, float inner, float outer, Color colour, int queue, float startDeg = 0f, float lenDeg = 360f)
    {
        if (!ringMeshes.TryGetValue((inner, outer, startDeg, lenDeg), out Mesh mesh))
        {
            Vector3[] vertices = new Vector3[130];
            int[] triangles = new int[384];
            for (int i = 0; i <= 64; i++)
            {
                float angle = (90f - startDeg - lenDeg * i / 64f) * Mathf.Deg2Rad;
                float cos = Mathf.Cos(angle);
                float sin = Mathf.Sin(angle);
                vertices[i * 2] = new Vector3(cos * inner, sin * inner, 0f);
                vertices[i * 2 + 1] = new Vector3(cos * outer, sin * outer, 0f);
            }

            for (int j = 0; j < 64; j++)
            {
                int v = j * 2;
                int t = j * 6;
                triangles[t] = v;
                triangles[t + 1] = v + 2;
                triangles[t + 2] = v + 1;
                triangles[t + 3] = v + 2;
                triangles[t + 4] = v + 3;
                triangles[t + 5] = v + 1;
            }

            mesh = new Mesh { vertices = vertices, triangles = triangles };
            mesh.RecalculateNormals();
            ringMeshes[(inner, outer, startDeg, lenDeg)] = mesh;
        }

        return MeshObject(parent, name, mesh, Holo(colour, queue));
    }

    public static GameObject DepthMask(Transform parent, string name, float w, float h, int queue)
    {
        if (depthMaskBase == null)
        {
            Shader unlit = Shader.Find("Universal Render Pipeline/Unlit");
            if (unlit == null || !unlit.isSupported)
                return null;

            depthMaskBase = new Material(unlit) { name = DepthMaskName, hideFlags = HideFlags.DontUnloadUnusedAsset, };
            depthMaskBase.SetFloat("_Surface", 1f);
            depthMaskBase.SetFloat("_Blend", 0f);
            depthMaskBase.SetFloat("_SrcBlend", (float)BlendMode.Zero);
            depthMaskBase.SetFloat("_DstBlend", (float)BlendMode.One);
            depthMaskBase.SetFloat("_SrcBlendAlpha", (float)BlendMode.Zero);
            depthMaskBase.SetFloat("_DstBlendAlpha", (float)BlendMode.One);
            depthMaskBase.SetFloat("_ZWrite", 1f);
            depthMaskBase.SetFloat("_Cull", 0f);
            depthMaskBase.SetColor("_BaseColor", new Color(0f, 0f, 0f, 0f));
            depthMaskBase.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            depthMaskBase.SetOverrideTag("RenderType", "Transparent");
        }

        float radius = Mathf.Min(0.018f, h * 0.3f);
        if (!fillMeshes.TryGetValue((w, h, radius), out Mesh mesh))
        {
            mesh = FilledArcMesh(ArcPoints(w, h, radius));
            fillMeshes[(w, h, radius)] = mesh;
        }

        return MeshObject(parent, name, mesh, new Material(depthMaskBase) { name = DepthMaskName, renderQueue = queue, });
    }

    public static TextMeshPro Text(Transform parent, string name, string value, float size, Color colour, bool left)
    {
        GameObject go = new(name);
        go.transform.SetParent(parent, false);
        TextMeshPro text = go.AddComponent<TextMeshPro>();
        TMP_FontAsset fontAsset = Font();
        if (fontAsset != null)
        {
            text.font = fontAsset;
            text.fontSharedMaterial = TextMaterial(fontAsset);
        }

        text.rectTransform.sizeDelta = Vector2.zero;
        text.text = value;
        text.fontSize = size * 10f;
        text.color = colour;
        text.alignment = left ? TextAlignmentOptions.MidlineLeft : TextAlignmentOptions.Midline;
        text.textWrappingMode = TextWrappingModes.NoWrap;

        return text;
    }

    private static TMP_FontAsset Font()
    {
        if (font != null)
            return font;

        TextMeshPro menuText = MenuHandler.Menu != null ? MenuHandler.Menu.GetComponentInChildren<TextMeshPro>(true) : null;
        font = menuText != null && menuText.font != null ? menuText.font : TMP_Settings.defaultFontAsset;
        if (font != null)
            return font;

        TMP_FontAsset[] all = Resources.FindObjectsOfTypeAll<TMP_FontAsset>();
        if (all.Length > 0)
            font = all[0];

        return font;
    }

    private static Material TextMaterial(TMP_FontAsset fontAsset)
    {
        if (textMaterial != null)
            return textMaterial;

        textMaterial = new Material(fontAsset.material);
        Shader mobile = Shader.Find("TextMeshPro/Mobile/Distance Field");
        if (mobile != null)
            textMaterial.shader = mobile;

        textMaterial.renderQueue = 3010;
        textMaterial.SetInt("unity_GUIZTestMode", ZTest);

        return textMaterial;
    }

    private static GameObject MeshObject(Transform parent, string name, Mesh mesh, Material material)
    {
        GameObject go = new(name);
        go.transform.SetParent(parent, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        MeshRenderer renderer = go.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = ShadowCastingMode.Off;

        return go;
    }

    private static List<Vector2> ArcPoints(float w, float h, float radius)
    {
        List<Vector2> points = new();
        float x = w / 2f - radius;
        float y = h / 2f - radius;
        Vector2[] corners = [new(x, y), new(-x, y), new(-x, -y), new(x, -y)];

        for (int i = 0; i < 4; i++)
        for (int j = 0; j <= 5; j++)
        {
            float angle = (90f * i + 18f * j) * Mathf.Deg2Rad;
            points.Add(corners[i] + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius);
        }

        return points;
    }

    private static Mesh FilledArcMesh(List<Vector2> points)
    {
        Vector3[] vertices = new Vector3[points.Count + 1];
        for (int i = 0; i < points.Count; i++)
            vertices[i + 1] = points[i];

        int[] triangles = new int[points.Count * 3];
        for (int j = 0; j < points.Count; j++)
        {
            triangles[j * 3 + 1] = 1 + (j + 1) % points.Count;
            triangles[j * 3 + 2] = 1 + j;
        }

        Mesh mesh = new() { vertices = vertices, triangles = triangles };
        mesh.RecalculateNormals();

        return mesh;
    }

    private static Mesh RingMesh(List<Vector2> inner, List<Vector2> outer)
    {
        int count = inner.Count;
        Vector3[] vertices = new Vector3[count * 2];
        for (int i = 0; i < count; i++)
        {
            vertices[i * 2] = inner[i];
            vertices[i * 2 + 1] = outer[i];
        }

        int[] triangles = new int[count * 6];
        for (int j = 0; j < count; j++)
        {
            int a = j * 2;
            int b = (j + 1) % count * 2;
            int t = j * 6;
            triangles[t] = a;
            triangles[t + 1] = b;
            triangles[t + 2] = a + 1;
            triangles[t + 3] = b;
            triangles[t + 4] = b + 1;
            triangles[t + 5] = a + 1;
        }

        Mesh mesh = new() { vertices = vertices, triangles = triangles };
        mesh.RecalculateNormals();

        return mesh;
    }
}

internal sealed class FingerPoke
{
    private const float HoverDepth = 0.065f;
    private const float PressDepth = 0.009f;
    private const float ReleaseDepth = 0.02f;
    private const float ThroughDepth = 0.06f;
    private const float Cooldown = 0.12f;

    private static readonly Result None = new() { Hover = -1, };

    private readonly bool[] armed = new bool[2];
    private readonly bool[] down = new bool[2];
    private readonly bool[] hadLast = new bool[2];
    private readonly float[] lastDepth = new float[2];
    private readonly Vector2[] lastLocal = new Vector2[2];
    private readonly float[] lastPress = [-10f, -10f];

    public struct Result
    {
        public bool Near;
        public int Hover;
        public bool Down;
        public bool Pressed;
        public Vector2 Point;
        public float Proximity;
    }

    public Result Update(int finger, Transform face, Transform tip, bool allowed, Func<Vector2, float, bool> over, Func<Vector2, int> hitTest)
    {
        int i = finger;
        if (tip == null || !allowed || face == null)
        {
            hadLast[i] = false;
            down[i] = false;

            return None;
        }

        float metresPerUnit = Mathf.Max(1e-6f, face.lossyScale.z);
        Vector3 local3 = face.InverseTransformPoint(tip.position);
        Vector2 local = local3;
        float depth = local3.z * metresPerUnit;
        bool isOver = over(local, 0.012f / metresPerUnit);

        float prevDepth = hadLast[i] ? lastDepth[i] : depth;
        Vector2 prevLocal = hadLast[i] ? lastLocal[i] : local;
        lastDepth[i] = depth;
        lastLocal[i] = local;
        hadLast[i] = true;

        if (down[i])
        {
            if (!isOver || depth > ThroughDepth || depth < -ReleaseDepth)
            {
                down[i] = false;
                if (depth > ThroughDepth)
                    armed[i] = false;

                if (depth < -ReleaseDepth || !isOver)
                    armed[i] = true;

                if (!isOver || depth < -HoverDepth || depth > ThroughDepth)
                    return None;

                return Hover(local, depth, hitTest, false, false);
            }

            return Hover(local, depth, hitTest, true, false);
        }

        if (!isOver || depth > ThroughDepth || depth < -HoverDepth)
        {
            if (isOver && depth > ThroughDepth && armed[i] && prevDepth < -PressDepth && TryPress(i, prevLocal, prevDepth, local, depth, out Vector2 at))
            {
                armed[i] = false;
                down[i] = false;

                return Hover(at, depth, hitTest, false, true);
            }

            if (!isOver || depth < -ReleaseDepth)
                armed[i] = true;

            if (depth > ThroughDepth)
                armed[i] = false;

            return None;
        }

        if (depth < -ReleaseDepth)
            armed[i] = true;

        if (armed[i] && depth > -PressDepth && TryPress(i, prevLocal, prevDepth, local, depth, out Vector2 pressAt))
        {
            down[i] = true;

            return Hover(pressAt, depth, hitTest, true, true);
        }

        return Hover(local, depth, hitTest, false, false);
    }

    private bool TryPress(int i, Vector2 prevLocal, float prevDepth, Vector2 local, float depth, out Vector2 at)
    {
        at = local;
        if (Time.unscaledTime - lastPress[i] < Cooldown)
            return false;

        if (prevDepth < -PressDepth && depth > prevDepth)
        {
            float t = Mathf.Clamp01((-PressDepth - prevDepth) / (depth - prevDepth));
            at = Vector2.Lerp(prevLocal, local, t);
        }

        lastPress[i] = Time.unscaledTime;
        armed[i] = false;

        return true;
    }

    private static Result Hover(Vector2 local, float depth, Func<Vector2, int> hitTest, bool pressing, bool pressed) =>
        new()
        {
            Near = true,
            Hover = hitTest(local),
            Down = pressing,
            Pressed = pressed,
            Point = local,
            Proximity = Mathf.Clamp01(1f - -depth / HoverDepth),
        };

    public void CancelAll()
    {
        for (int i = 0; i < 2; i++)
        {
            down[i] = false;
            hadLast[i] = false;
            armed[i] = false;
        }
    }

    public static Transform Tip(bool left)
    {
        GorillaTagger tagger = GorillaTagger.Instance;
        if (tagger == null)
            return null;

        GameObject collider = left ? tagger.leftHandTriggerCollider : tagger.rightHandTriggerCollider;
        if (collider != null)
            return collider.transform;

        return left ? tagger.leftHandTransform : tagger.rightHandTransform;
    }
}
