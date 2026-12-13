using System.Linq;
using DTASLOI.Tools;
using GorillaLocomotion;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace DTASLOI.TabHandlers;

public class InformationHandler : TabHandlerBase
{
    public static VRRig ChosenRig;

    private TextMeshPro playerName, platform, status, fps, ping, colourCode, velocity, created, worldScale;
    private LineRenderer pointerLine;
    private GameObject highlighter;
    private Vector3 lastPosition;
    private float lastStatsUpdate;

    private static readonly Vector2 PovOffset = new(0.16f, 0.02f);
    private const float PovSize = 0.12f;
    private const float PovForward = 0.12f;

    private Camera povCamera;
    private RenderTexture povTexture;
    private GameObject povScreen;

    private void Awake()
    {
        TextMeshPro Text(int index) => transform.GetChild(index).GetComponent<TextMeshPro>();
        playerName = Text(0);
        platform = Text(1);
        status = Text(2);
        fps = Text(3);
        ping = Text(4);
        colourCode = Text(5);
        velocity = Text(6);
        created = Text(7);
        worldScale = Text(8);

        Color highlight = Plugin.Instance.MainColour;
        highlight.a = 0.7f;

        pointerLine = new GameObject("Line").AddComponent<LineRenderer>();
        pointerLine.material = MakeTransparent(pointerLine.material, highlight);
        pointerLine.startWidth = 0.0125f;
        pointerLine.endWidth = 0.0125f;
        pointerLine.positionCount = 2;

        highlighter = GameObject.CreatePrimitive(PrimitiveType.Capsule);
        Destroy(highlighter.GetComponent<Collider>());
        Renderer renderer = highlighter.GetComponent<Renderer>();
        renderer.material = MakeTransparent(renderer.material, highlight);
        highlighter.transform.localScale = Vector3.one * 0.5f;

        SetupPov();
        ShowNothing();
    }

    private void OnEnable() => SelectRig(ChosenRig);

    private void OnDisable()
    {
        pointerLine.enabled = false;
        Highlight(null);
        ShowPov(null);
        ShowNothing();
    }

    private void OnDestroy()
    {
        if (povCamera != null)
            Destroy(povCamera.gameObject);

        if (povTexture != null)
            povTexture.Release();
    }

    private void LateUpdate()
    {
        if (ChosenRig == null)
        {
            if (povScreen.activeSelf)
                ShowPov(null);

            AimForPlayer();
        }
        else
        {
            UpdateStats();
            PosePov(ChosenRig);
        }
    }

    private void SetupPov()
    {
        povTexture = new RenderTexture(384, 384, 16, RenderTextureFormat.ARGB32) { name = "DTASLOI POV" };
        povTexture.Create();

        GameObject cameraObject = new("DTASLOI POV Camera");
        DontDestroyOnLoad(cameraObject);
        povCamera = cameraObject.AddComponent<Camera>();
        povCamera.targetTexture = povTexture;
        povCamera.stereoTargetEye = StereoTargetEyeMask.None;
        povCamera.fieldOfView = 90f;
        povCamera.nearClipPlane = 0.03f;
        povCamera.farClipPlane = 500f;
        povCamera.depth = -10f;
        povCamera.enabled = false;

        try
        {
            UniversalAdditionalCameraData data = povCamera.GetUniversalAdditionalCameraData();
            data.allowXRRendering = false;
            data.renderPostProcessing = false;
        }
        catch
        {
        }

        povScreen = GameObject.CreatePrimitive(PrimitiveType.Quad);
        povScreen.name = "POV";
        Destroy(povScreen.GetComponent<Collider>());
        povScreen.layer = gameObject.layer;
        povScreen.transform.SetParent(transform, false);
        povScreen.transform.localRotation = Quaternion.identity;

        Vector3 parentScale = transform.lossyScale;
        povScreen.transform.localScale = new Vector3(PovSize / parentScale.x, PovSize / parentScale.y, 1f);
        povScreen.transform.position = transform.position + transform.right * PovOffset.x + transform.up * PovOffset.y - transform.forward * 0.002f;

        Renderer screenRenderer = povScreen.GetComponent<Renderer>();
        screenRenderer.shadowCastingMode = ShadowCastingMode.Off;
        screenRenderer.receiveShadows = false;
        screenRenderer.material = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { mainTexture = povTexture };

        povScreen.SetActive(false);
    }

    private void ShowPov(VRRig rig)
    {
        bool show = rig != null && isActiveAndEnabled;
        povCamera.enabled = show;
        povScreen.SetActive(show);

        if (show)
            PosePov(rig);
    }

    private void PosePov(VRRig rig)
    {
        Transform eyes = rig.headMesh != null ? rig.headMesh.transform : rig.head?.rigTarget;
        if (eyes == null)
            return;

        float scale = Mathf.Max(0.05f, rig.scaleFactor);
        povCamera.transform.SetPositionAndRotation(eyes.position + eyes.forward * (PovForward * scale), eyes.rotation);
        povCamera.nearClipPlane = 0.03f * scale;
    }

    private void AimForPlayer()
    {
        Transform hand = DTASLOIUtils.RealRightController;
        bool hitSomething = Raycast(hand.position, hand.forward, out RaycastHit hit, out VRRig rig);

        pointerLine.enabled = hitSomething;
        Highlight(rig);

        if (!hitSomething)
            return;

        pointerLine.SetPosition(0, hand.position);
        pointerLine.SetPosition(1, hit.point);

        if (rig != null && (ControllerInputPoller.instance.rightControllerIndexFloat > 0.5f || Mouse.current.leftButton.wasPressedThisFrame))
            SelectRig(rig);
    }

    private void UpdateStats()
    {
        int rigFps = ChosenRig.fps;
        fps.text = $"<color={(rigFps < 60 ? "red" : rigFps < 72 ? "yellow" : "green")}>{rigFps}</color> FPS";
        colourCode.text = ColourCode(ChosenRig.playerColor);
        worldScale.text = WorldScale(ChosenRig);

        if (lastStatsUpdate + 0.1f < Time.time)
        {
            int rigPing = ChosenRig.GetPing();
            ping.text = $"<color={(rigPing > 250 ? "red" : rigPing > 100 ? "orange" : "green")}>{rigPing}</color> ms";

            float speed = (ChosenRig.transform.position - lastPosition).magnitude / (Time.time - lastStatsUpdate);
            velocity.text = $"<color={(speed >= 10f ? "red" : speed >= 6.5f ? "orange" : "green")}>{speed:F1}</color>";

            lastPosition = ChosenRig.transform.position;
            lastStatsUpdate = Time.time;
        }

        if (ControllerInputPoller.instance.rightControllerSecondaryButton)
            SelectRig(null);
    }

    public void SelectRig(VRRig rig)
    {
        ChosenRig = rig;
        pointerLine.enabled = false;
        Highlight(rig);
        ShowPov(rig);

        if (rig == null)
        {
            ShowNothing();
            return;
        }

        lastPosition = rig.transform.position;
        lastStatsUpdate = Time.time;

        playerName.text = rig.Creator.SanitizedNickName;
        platform.text = rig.PlatformLabel();
        created.text = Extensions.AccountCreationDates.TryGetValue(rig.Creator.UserId, out var date) ? date.ToString("dd/MM/yyyy") : "-";

        bool knownCheater = Plugin.KnownCheaters.Contains(rig.Creator.UserId);
        bool hasCheats = rig.GetPlayerMods().Any(mod => mod.Contains("<color=red>"));
        string menu = ModScanner.MenuOf(rig.Creator.UserId);
        status.text = knownCheater ? "<color=red>Known Cheater</color>"
            : menu != null ? $"<color=red>{menu}</color>"
            : hasCheats ? "<color=red>Cheater</color>"
            : "<color=green>Clean</color>";
    }

    private void ShowNothing()
    {
        playerName.text = "No player selected";
        foreach (TextMeshPro text in new[] { platform, status, fps, ping, colourCode, velocity, created, worldScale })
            text.text = "-";
    }

    private void Highlight(VRRig rig)
    {
        highlighter.SetActive(rig != null);
        highlighter.transform.SetParent(rig != null ? rig.transform : null);

        if (rig == null)
            return;

        highlighter.transform.localPosition = Vector3.zero;
        highlighter.transform.localRotation = Quaternion.identity;
    }

    private static string ColourCode(Color colour) =>
        $"<color=red>{Mathf.RoundToInt(colour.r * 9)}</color> <color=green>{Mathf.RoundToInt(colour.g * 9)}</color> <color=blue>{Mathf.RoundToInt(colour.b * 9)}</color>";

    private static string WorldScale(VRRig rig)
    {
        if (rig.leftHand == null || rig.head == null)
            return "-";

        Vector3 hand = rig.leftHand.rigTarget.position;
        Transform head = rig.head.rigTarget;
        Renderer headRenderer = (rig.headMesh != null ? rig.headMesh.GetComponent<Renderer>() : null) ?? rig.faceSkin;
        float headRadius = headRenderer != null ? headRenderer.bounds.size.y / 2f : 0.15f;
        Vector3 aboveHead = head.position + head.up * headRadius;

        bool handAboveHead = hand.y > aboveHead.y;
        bool handOverHead = Vector2.Distance(new Vector2(hand.x, hand.z), new Vector2(aboveHead.x, aboveHead.z)) <= 0.35f;
        if (!handAboveHead || !handOverHead)
            return "";

        float percent = Mathf.Clamp(Mathf.Round(0.23f / Vector3.Distance(hand, aboveHead) * 100f / 5f) * 5f, 20f, 200f);
        return percent < 100f ? $"WS:{percent:F0}%" : "";
    }

    private static Material MakeTransparent(Material material, Color colour)
    {
        material.shader = Plugin.UberShader;
        material.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
        material.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
        material.SetInt("_SrcBlendAlpha", (int)BlendMode.One);
        material.SetInt("_DstBlendAlpha", (int)BlendMode.OneMinusSrcAlpha);
        material.SetInt("_ZWrite", 0);
        material.SetInt("_AlphaToMask", 0);
        material.renderQueue = (int)RenderQueue.Transparent;
        material.color = colour;
        return material;
    }

    private static bool Raycast(Vector3 origin, Vector3 direction, out RaycastHit closest, out VRRig rig)
    {
        closest = default;
        rig = null;

        foreach (RaycastHit hit in Physics.RaycastAll(origin, direction, 1000f).OrderBy(h => h.distance))
        {
            VRRig hitRig = hit.collider.GetComponentInParent<VRRig>();
            bool isWall = (1 << hit.collider.gameObject.layer & GTPlayer.Instance.locomotionEnabledLayers) != 0;

            if (!isWall && (hitRig == null || hitRig.isLocal))
                continue;

            closest = hit;
            rig = hitRig;
            return true;
        }

        return false;
    }
}