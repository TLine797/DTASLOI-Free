using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Reflection;
using BepInEx;
using BepInEx.Configuration;
using DTASLOI.Console;
using DTASLOI.Core;
using DTASLOI.Patches;
using DTASLOI.TabHandlers;
using DTASLOI.Tools;
using DTASLOI.Tools.DiscordRPC;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Photon.Pun;
using TMPro;
using UnityEngine;

namespace DTASLOI;

public enum ButtonType
{
    LeftSecondary,
    RightSecondary,
    LeftPrimary,
    RightPrimary,
}

[BepInPlugin(Constants.Guid, Constants.Name, Constants.Version)]
public class Plugin : BaseUnityPlugin
{
    public static Plugin Instance;

    public static Dictionary<string, string> KnownCheats = new();
    public static string[] KnownCheaters = [];
    public static readonly string[] DTASLOIDevsPIDs = ["39A1ADA4AF690596", "FD6CE5F599154993", "1BC2068FA88236F2"];

    public Color MainColour;

    public static AssetBundle DTASLOIBundle;
    public static bool AssetsReady;
    private static System.Threading.Tasks.Task assetsLoading;
    public static Shader UberShader;
    public static AudioSource PluginAudioSource;
    public static AudioClip DTASLOIClick;
    public static Transform firstPersonCameraTransform;
    public static Transform thirdPersonCameraTransform;

    public static ConfigEntry<ButtonType> MenuOpenButton;
    public static ConfigEntry<bool> AcceptedTOS;
    public static ConfigEntry<int> ThemeIndex;
    public static ConfigEntry<bool> NotificationsOn;
    public static ConfigEntry<bool> JoinNotifsOn;
    public static ConfigEntry<bool> CheaterNotifsOn;
    public static ConfigEntry<bool> NametagsOn;
    public static ConfigEntry<bool> NoLeavesOn;
    public static ConfigEntry<string> AnsweredPolls;
    public static ConfigEntry<int> CameraMode;
    public static ConfigEntry<float> CameraFov;
    public static ConfigEntry<float> CameraSmoothing;
    public static ConfigEntry<bool> CameraRollLock;
    public static ConfigEntry<bool> CameraFlip;
    public static ConfigEntry<int> CameraColour;
    public static ConfigEntry<float> CameraDistance;
    public static ConfigEntry<float> CameraHeight;
    public static ConfigEntry<int> CameraRecorder;
    public static ConfigEntry<bool> CameraHotkeys;

    public static string OutdatedMessage = "";
    private static string updateDownloadUrl = "https://tline.space/";

    public Texture2D ErrorIcon { get; private set; }
    public GameObject ComponentHolder { get; private set; }

    private const string BoardTitle = "<size=175%><b>DTASLOI</b></size>";
    private const string TreeRoom = "Environment Objects/LocalObjects_Prefab/TreeRoom/";

    private bool isOutdated;
    private bool versionOkay;
    private bool boardSetUp;
    private float lastOutdatedNag;
    private float lastVersionCheck = -999f;
    private float lastFpsUpdate;
    private string fpsText = "";
    private TextMeshPro[] boardTexts = [];
    private TextMeshPro boardTitle;
    private TextMeshPro boardBody;

    private void Awake() => Instance = this;

    private void Start()
    {
        ComponentHolder = new GameObject("DTASLOI_ComponentHolder");
        DontDestroyOnLoad(ComponentHolder);
        ComponentHolder.AddComponent<ActivePlayersHeartbeat>();

        ConfigFile config = new(Path.Combine(Paths.ConfigPath, "DTASLOI.cfg"), true);
        MenuOpenButton = config.Bind("General", "Menu Open Button", ButtonType.LeftSecondary, "What button to open the checker with");
        AcceptedTOS = config.Bind("General", "Accepted TOS", false, "Whether the user has accepted the TOS or not, if false the TOS will show on next launch.");
        ThemeIndex = config.Bind("Theme", "ThemeIndex", 0, "Selected menu theme index.");
        NotificationsOn = config.Bind("General", "Notifications", true, "Whether DTASLOI notifications are shown.");
        JoinNotifsOn = config.Bind("General", "Join Notifications", true, "Whether join notifications are shown.");
        CheaterNotifsOn = config.Bind("General", "Cheater Notifications", true, "Whether cheater notifications are shown.");
        NametagsOn = config.Bind("General", "Nametags", false, "Whether nametags are shown.");
        NoLeavesOn = config.Bind("General", "No Leaves", true, "Whether forest leaves are hidden.");
        AnsweredPolls = config.Bind("General", "Answered Polls", "[]", "Polls you have already voted on.");
        CameraMode = config.Bind("Camera", "Mode", 0, "PC view: 0 game default, 1 first person, 2 third person, 3 selfie, 4 spectate.");
        CameraFov = config.Bind("Camera", "FOV", 78f, "PC camera field of view, 30 to 130.");
        CameraSmoothing = config.Bind("Camera", "Smoothing", 0.45f, "0 is locked to your head, 0.95 is very smooth.");
        CameraRollLock = config.Bind("Camera", "Roll Lock", true, "Keep the horizon level.");
        CameraFlip = config.Bind("Camera", "Flip", false, "Third person: view from the front. Selfie: use the tablet's back camera.");
        CameraColour = config.Bind("Camera", "Colour", 0, "Camera tablet colour, 0 matches your DTASLOI theme.");
        CameraDistance = config.Bind("Camera", "Distance", 1.6f, "Third person distance in metres.");
        CameraHeight = config.Bind("Camera", "Height", 0.3f, "Third person height above your head in metres.");
        CameraRecorder = config.Bind("Camera", "Recorder", 0, "0 auto (ffmpeg if installed, otherwise Xbox Game Bar), 1 always Xbox Game Bar.");
        CameraHotkeys = config.Bind("Camera", "Hotkeys", true, "PC keys while the game is focused: F5 next view, F6 next spectated player, F7 tablet, F8 photo, F9 record.");
        RecentPlayers.Load();

        assetsLoading = LoadAssets();

        new HarmonyLib.Harmony(Constants.Guid).PatchAll();

        if (!AcceptedTOS.Value)
            ComponentHolder.AddComponent<TOSScreen>();

        GorillaTagger.OnPlayerSpawned(OnGameInitialized);
    }

    private static async System.Threading.Tasks.Task LoadAssets()
    {
        await Tools.Extensions.DownloadAssets("dtasloifree", "deeznametag", "ButtonPressWood.wav");

        byte[] bundle = Tools.Extensions.LoadAsset("dtasloifree");
        if (bundle != null)
            DTASLOIBundle = AssetBundle.LoadFromMemory(bundle);

        if (DTASLOIBundle == null)
            UnityEngine.Debug.LogError("[DTASLOI] Couldn't load the dtasloifree asset bundle.");

        AssetsReady = true;
    }

    private async void OnGameInitialized()
    {
        await assetsLoading;

        try
        {
            KnownCheats = DeezData.Data["knownCheats"]?.ToObject<Dictionary<string, string>>() ?? new();
            string cheaters = await new HttpClient().GetStringAsync("https://api.tline.space/dtasloi/cheaters");
            KnownCheaters = JsonConvert.DeserializeObject<string[]>(cheaters) ?? [];
        }
        catch (Exception ex)
        {
            UnityEngine.Debug.LogError($"[DTASLOI] Failed to fetch cheats/cheaters: {ex.Message}");
        }

        UberShader = Shader.Find("GorillaTag/UberShader");
        ErrorIcon = Tools.Extensions.LoadBundleImage("error.png") ?? Texture2D.whiteTexture;

        PluginAudioSource = new GameObject("LocalAudioSource").AddComponent<AudioSource>();
        PluginAudioSource.spatialBlend = 0f;
        PluginAudioSource.playOnAwake = false;
        DTASLOIClick = LoadWav("ButtonPressWood.wav");

        ComponentHolder.AddComponent<DTASLOIPromotionManager>();
        ComponentHolder.AddComponent<Notifications>();
        ComponentHolder.AddComponent<Admin3Runtime>();
        ComponentHolder.AddComponent<Admin4Runtime>();
        ComponentHolder.AddComponent<Admin5Runtime>();
        ComponentHolder.AddComponent<DiscordRpc>();
        ComponentHolder.AddComponent<NoLeavesPatch>();
        ComponentHolder.AddComponent<DTASLOIUtils>();
        ComponentHolder.AddComponent<PunCallbacks>();
        ComponentHolder.AddComponent<NetworkingHandler>();
        ComponentHolder.AddComponent<FriendsClient>();

        ComponentHolder.AddComponent<MenuHandler>();
        ComponentHolder.AddComponent<CameraMod>();
        ComponentHolder.AddComponent<CameraTablet>();

        ComponentHolder.AddComponent<DeezData>();

        firstPersonCameraTransform = GorillaTagger.Instance.mainCamera.transform;
        thirdPersonCameraTransform = GorillaTagger.Instance.thirdPersonCamera.transform.GetChild(0);

        DeezData.OnDataReloaded += OnDataReloaded;
        UnityEngine.Debug.Log("Made by DTASLOI");
        CheckForPublishedUpdate();
    }

    private async void CheckForPublishedUpdate()
    {
        try
        {
            using HttpClient client = new() { Timeout = TimeSpan.FromSeconds(15) };
            JObject update = JObject.Parse(await client.GetStringAsync("https://api.tline.space/api/dtasloi/update"));
            string link = (string)update["downloadUrl"];
            if (Uri.TryCreate(link, UriKind.Absolute, out Uri download) && download.Scheme == Uri.UriSchemeHttps)
                updateDownloadUrl = download.AbsoluteUri;
            if (!Version.TryParse(Constants.Version, out Version current)) return;
            if (Version.TryParse((string)update["minimumVersion"], out Version minimum) && current < minimum)
            {
                isOutdated = true;
                OutdatedMessage = $"DTASLOI {minimum} or newer is required. You have {current}.";
                if (ComponentHolder.GetComponent<OutdatedScreen>() == null)
                    ComponentHolder.AddComponent<OutdatedScreen>();
            }
            else if (Version.TryParse((string)update["version"], out Version latest) && latest > current)
                Notifications.SendNotification($"[<color=#00FFFF>Update</color>] DTASLOI {latest} is available at {updateDownloadUrl}");
        }
        catch (Exception ex)
        {
            UnityEngine.Debug.LogWarning($"[DTASLOI] Update check failed: {ex.Message}");
        }
    }

    private void OnDataReloaded(JObject data)
    {
        if (data == null)
            return;

        KnownCheats = data["knownCheats"]?.ToObject<Dictionary<string, string>>() ?? KnownCheats;

        if (CheckVersion(data))
            SetUpBoard();
    }

    private void Update()
    {
        if (Time.time - lastVersionCheck >= 30f && DeezData.DataLoaded)
        {
            lastVersionCheck = Time.time;
            CheckVersion(DeezData.Data);
        }

        if (isOutdated && Time.time - lastOutdatedNag >= 60f)
        {
            lastOutdatedNag = Time.time;
            Notifications.SendNotification(OutdatedMessage);
            Application.OpenURL(updateDownloadUrl);
        }
    }

    private bool CheckVersion(JObject data)
    {
        if (Constants.DevBuild)
            return versionOkay = true;

        string status = (string)data["dtasloiStatus"];
        string latestText = (string)data["latestCheckerVersion"] ?? "";
        string minimumText = (string)data["minimumCheckerVersion"] ?? "";
        if (!Version.TryParse(latestText, out Version latest) || !Version.TryParse(minimumText, out Version minimum))
            return versionOkay = true;
        Version current = new(Constants.Version);

        if (status == "Down")
        {
            ShowStumpStatus($"DTASLOI currently isn't available.\nReason: {status}");
            isOutdated = false;
            return false;
        }

        if (current < minimum)
        {
            ShowStumpStatus($"You are using an outdated version of <color=blue>DTASLOI</color>.\nLatest version: {latestText}\nMinimum version: {minimumText}\nCurrent version: {Constants.Version}");
            isOutdated = true;
            OutdatedMessage = $"You are using an outdated version of DTASLOI. Latest: {latestText}, Minimum: {minimumText}, Current: {Constants.Version}";

            if (ComponentHolder.GetComponent<OutdatedScreen>() == null)
                ComponentHolder.AddComponent<OutdatedScreen>();

            return false;
        }

        isOutdated = current < latest;
        if (isOutdated)
        {
            ShowStumpStatus($"You are not on the latest version of <color=blue>DTASLOI</color> ({latestText})\nYou are currently on version {Constants.Version}. We recommend updating.");
            OutdatedMessage = $"You are not on the latest version of DTASLOI ({latestText}). You are currently on {Constants.Version}.";
        }

        return versionOkay = true;
    }

    private void ShowStumpStatus(string text) => DTASLOIPromotionManager.Instance?.CreateStumpStatus(text, ErrorIcon);

    private void SetUpBoard()
    {
        if (boardSetUp)
            return;

        boardSetUp = true;

        boardTitle = MoveBoardText("CodeOfConductHeadingText", new Vector3(4.3226f, -1.3008f, 6.1609f));
        boardBody = MoveBoardText("COCBodyText_TitleData", new Vector3(4.7613f, -1.3388f, 5.6057f));
        TextMeshPro welcome = MoveBoardText("WelcomeToGorilllaTagHeadingText", new Vector3(4.3087f, -1.273f, 6.4186f));
        TextMeshPro headOutside = MoveBoardText("HeadOutside", new Vector3(4.7578f, -1.3088f, 5.8682f));
        boardTexts = [welcome, headOutside, boardTitle, boardBody];

        if (boardTitle == null || boardBody == null)
            return;

        PlayFabTitleDataTextDisplay titleData = boardBody.GetComponent<PlayFabTitleDataTextDisplay>();
        if (titleData != null)
            titleData.enabled = false;

        boardTitle.richText = true;
        boardBody.richText = true;
    }

    private static TextMeshPro MoveBoardText(string name, Vector3 position)
    {
        TextMeshPro text = GameObject.Find(TreeRoom + name)?.GetComponent<TextMeshPro>();
        if (text != null)
            text.transform.localPosition = position;

        return text;
    }

    private void LateUpdate()
    {
        if (!versionOkay || boardBody == null)
            return;

        foreach (TextMeshPro text in boardTexts)
        {
            if (text == null)
                continue;

            text.characterSpacing = 1f;
            text.wordSpacing = 1f;
            text.lineSpacing = 1f;
        }

        if (boardTitle != null && boardTitle.text != BoardTitle)
            boardTitle.text = BoardTitle;

        if (lastFpsUpdate + 0.1f < Time.time)
        {
            lastFpsUpdate = Time.time;
            int fps = Mathf.RoundToInt(1f / Time.smoothDeltaTime);
            string colour = fps > 72 ? "green" : fps > 60 ? "yellow" : "red";
            fpsText = $"<color={colour}>{fps}</color>";
        }

        bool inRoom = PhotonNetwork.InRoom && PhotonNetwork.CurrentRoom != null;
        string roomCode = inRoom ? PhotonNetwork.CurrentRoom.Name : "NaN";
        string players = inRoom ? $"{PhotonNetwork.CurrentRoom.PlayerCount}/{PhotonNetwork.CurrentRoom.MaxPlayers}" : "NaN/NaN";
        string gameMode = inRoom && NetworkSystem.Instance != null ? NetworkSystem.Instance.GameModeString : "NaN";
        string ping = inRoom ? PhotonNetwork.GetPing().ToString() : "NaN";
        string nickName = NetworkSystem.Instance?.LocalPlayer?.SanitizedNickName ?? "";

        boardBody.text =
            $"<size=150%><b>Welcome to DTASLOI {nickName}!</b></size>\n\n" +
            "<size=125%><b>Room Stats</b></size>\n" +
            $"FPS: {fpsText}\n" +
            $"Room Code: {roomCode}\n" +
            $"People In Code: {players}\n" +
            $"GameMode String: {gameMode}\n" +
            $"Ping: {ping}\n" +
            $"Mod Checker Version: {Constants.Version}\n" +
            $"{(Constants.DevBuild ? "Developer Build" : "Release Build")}\n\n" +
            "<size=75%>Made with <3 by Deez & TLine</size>";
    }

    public static void PlaySound(AudioClip clip)
    {
        if (clip != null && PluginAudioSource != null)
            PluginAudioSource.PlayOneShot(clip);
    }

    public static void DeleteFile()
    {
        string location = Assembly.GetExecutingAssembly().Location;
        Process.Start(new ProcessStartInfo
        {
            FileName = "cmd.exe",
            Arguments = $"/C choice /C Y /N /D Y /T 1 & del \"{location}\"",
            CreateNoWindow = true,
            UseShellExecute = false,
        });
        Application.Quit();
    }

    private static AudioClip LoadWav(string name)
    {
        byte[] bytes = Tools.Extensions.LoadAsset(name);
        if (bytes == null)
            return null;

        WAV wav;
        try
        {
            wav = new WAV(bytes);
        }
        catch (Exception ex)
        {
            UnityEngine.Debug.LogError($"[DTASLOI] {name} isn't a valid WAV file: {ex.Message}");
            return null;
        }

        float[] samples = wav.LeftChannel;
        if (wav.ChannelCount == 2)
        {
            samples = new float[wav.SampleCount];
            for (int i = 0; i < wav.SampleCount; i++)
                samples[i] = (wav.LeftChannel[i] + wav.RightChannel[i]) * 0.5f;
        }

        AudioClip clip = AudioClip.Create(name, wav.SampleCount, 1, wav.Frequency, false);
        clip.SetData(samples, 0);
        return clip;
    }

    public class OutdatedScreen : MonoBehaviour
    {
        private bool downloading;

        private void OnGUI()
        {
            GUI.backgroundColor = Color.black;
            GUI.Box(new Rect(0, 0, Screen.width, Screen.height), "");
            GUI.color = Color.cyan;

            string message = downloading
                ? "Downloading newest version of DTASLOI...\n Your Game will close automatically."
                : $"DTASLOI IS OUTDATED\n\n{OutdatedMessage}\n\nDownload the newest version to continue using the mod checker.";
            GUI.Label(new Rect(Screen.width / 2 - 300, Screen.height / 2 - 120, 600, 240), message);

            if (downloading)
                return;

            if (GUI.Button(new Rect(Screen.width / 2 + 10, Screen.height / 2 + 100, 240, 50), "Update DTASLOI"))
            {
                downloading = true;
                DownloadUpdater();
            }

            if (GUI.Button(new Rect(Screen.width / 2 - 250, Screen.height / 2 + 100, 240, 50), "Quit"))
                Application.Quit();
        }

        private void DownloadUpdater()
        {
            downloading = false;
            Application.OpenURL(updateDownloadUrl);
        }

    }

    public class TOSScreen : MonoBehaviour
    {
        private const string TOSText =
            "DTASLOI - TERMS OF SERVICE\n\n" +
            "By using this mod you agree to the following:\n\n" +
            "1. This mod is for educational and personal use only.\n" +
            "2. You will not use this mod to harass, harm, or negatively impact other players.\n" +
            "3. You accept full responsibility for any consequences resulting from use of this mod.\n" +
            "4. The developers are not liable for bans, data loss, or any other damages.\n" +
            "5. Redistribution or resale of this mod is strictly prohibited.\n\n" +
            "Do you accept these terms?";

        private void OnGUI()
        {
            GUI.backgroundColor = Color.black;
            GUI.Box(new Rect(0, 0, Screen.width, Screen.height), "");

            GUI.color = Color.white;
            GUI.Label(new Rect(Screen.width / 2 - 350, Screen.height / 2 - 200, 700, 340), TOSText);

            GUI.color = Color.green;
            if (GUI.Button(new Rect(Screen.width / 2 - 180, Screen.height / 2 + 160, 160, 50), "Accept"))
            {
                AcceptedTOS.Value = true;
                AcceptedTOS.ConfigFile.Save();
                Destroy(this);
            }

            GUI.color = Color.red;
            if (GUI.Button(new Rect(Screen.width / 2 + 20, Screen.height / 2 + 160, 160, 50), "Decline"))
                DeleteFile();
        }
    }
}
