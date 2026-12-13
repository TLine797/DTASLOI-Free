using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text;
using Newtonsoft.Json.Linq;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace DTASLOI.Tools;

public class MediaManager : MonoBehaviour
{
    private const string BridgeResource = "SpotifyBridge.ps1";
    private const float HoldSeconds = 1.5f;
    private const float PingSeconds = 5f;
    private const int MaxStartFailures = 3;

    public static MediaManager Instance { get; private set; }
    public static string Title { get; private set; } = "Unknown";
    public static string Artist { get; private set; } = "Unknown";
    public static Texture2D Icon { get; } = new(2, 2);
    public static bool Paused { get; private set; } = true;
    public static bool ValidData { get; private set; }

    private static readonly object PendingLock = new();
    private static JObject pendingState;
    private static byte[] pendingArt;

    private static Process bridge;
    private static float bridgeStartTime;
    private static float nextStartAttempt;
    private static float nextPing;
    private static int startFailures;
    private static float pausedHoldUntil;

    private static bool IsWindows => Application.platform is RuntimePlatform.WindowsPlayer or RuntimePlatform.WindowsEditor;

    private static bool BridgeRunning => bridge is { HasExited: false };

    private void Awake()
    {
        Instance = this;
        Application.quitting += StopBridge;
    }

    private void OnDestroy()
    {
        Application.quitting -= StopBridge;
        StopBridge();
    }

    private void Update()
    {
        if (!IsWindows)
            return;

        EnsureBridge();

        if (BridgeRunning && Time.time >= nextPing)
        {
            nextPing = Time.time + PingSeconds;
            Send("ping");
        }

        ApplyPendingState();
    }

    public void PreviousTrack() => Send("prev");

    public void SkipTrack() => Send("next");

    public void PauseTrack()
    {
        Paused = !Paused;
        pausedHoldUntil = Time.time + HoldSeconds;
        Send(Paused ? "pause" : "play");
    }

    private static void ApplyPendingState()
    {
        JObject state;
        byte[] art;

        lock (PendingLock)
        {
            state = pendingState;
            art = pendingArt;
            pendingState = null;
            pendingArt = null;
        }

        if (state != null)
        {
            startFailures = 0;

            if ((bool?)state["connected"] == true)
            {
                string title = (string)state["title"] ?? "";
                string artist = (string)state["artist"] ?? "";
                ValidData = title.Length > 0;
                Title = ValidData ? title : "Unknown";
                Artist = ValidData && artist.Length > 0 ? artist : "Unknown";

                if (Time.time >= pausedHoldUntil)
                    Paused = (bool?)state["playing"] != true;
            }
            else
            {
                ClearTrack();
            }
        }

        if (art != null && ValidData)
            Icon.LoadImage(art);
    }

    private static void ClearTrack()
    {
        ValidData = false;
        Paused = true;
        Title = "Unknown";
        Artist = "Unknown";
    }

    private static void EnsureBridge()
    {
        if (bridge != null && bridge.HasExited)
        {
            int exitCode = bridge.ExitCode;
            bool diedQuickly = Time.time - bridgeStartTime < 10f;
            bridge.Dispose();
            bridge = null;

            if (exitCode != 0 || diedQuickly)
            {
                startFailures++;
                Debug.LogWarning($"[DTASLOI] Media bridge exited with code {exitCode} ({startFailures}/{MaxStartFailures}).");
            }

            ClearTrack();
        }

        if (bridge != null || startFailures >= MaxStartFailures || Time.time < nextStartAttempt)
            return;

        nextStartAttempt = Time.time + 5f;
        StartBridge();
    }

    private static void StartBridge()
    {
        try
        {
            string scriptPath = Path.Combine(Path.GetTempPath(), "DTASLOI_SpotifyBridge.ps1");

            byte[] script = Extensions.LoadBundleBytes(BridgeResource);
            if (script == null)
            {
                startFailures = MaxStartFailures;
                Debug.LogError($"[DTASLOI] Bundle asset {BridgeResource} is missing.");
                return;
            }

            File.WriteAllBytes(scriptPath, script);

            string powershell = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "WindowsPowerShell", "v1.0", "powershell.exe");
            if (!File.Exists(powershell))
                powershell = "powershell.exe";

            Process process = new()
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = powershell,
                    Arguments = $"-NoProfile -NonInteractive -ExecutionPolicy Bypass -File \"{scriptPath}\" -ParentPid {Process.GetCurrentProcess().Id}",
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardInput = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    StandardOutputEncoding = Encoding.UTF8,
                    StandardErrorEncoding = Encoding.UTF8,
                },
            };

            process.OutputDataReceived += OnBridgeOutput;
            process.ErrorDataReceived += OnBridgeError;
            process.Start();
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
            process.StandardInput.AutoFlush = true;

            bridge = process;
            bridgeStartTime = Time.time;
            nextPing = Time.time + PingSeconds;
        }
        catch (Exception e)
        {
            startFailures++;
            Debug.LogWarning($"[DTASLOI] Couldn't start the media bridge: {e.Message}");
        }
    }

    private static void StopBridge()
    {
        if (bridge == null)
            return;

        try
        {
            if (!bridge.HasExited)
            {
                Send("quit");
                if (!bridge.WaitForExit(500))
                    bridge.Kill();
            }
        }
        catch
        {
        }

        bridge.Dispose();
        bridge = null;
    }

    private static void Send(string command)
    {
        if (!BridgeRunning)
            return;

        try
        {
            bridge.StandardInput.WriteLine(command);
        }
        catch (Exception e)
        {
            Debug.LogWarning($"[DTASLOI] Couldn't send '{command}' to the media bridge: {e.Message}");
        }
    }

    private static void OnBridgeOutput(object sender, DataReceivedEventArgs e)
    {
        if (string.IsNullOrEmpty(e.Data))
            return;

        try
        {
            JObject state = JObject.Parse(e.Data);
            byte[] art = state["thumb"] is JValue { Value: string thumb } && thumb.Length > 0 ? Convert.FromBase64String(thumb) : null;
            state.Remove("thumb");

            lock (PendingLock)
            {
                pendingState = state;
                if (art != null)
                    pendingArt = art;
            }
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[DTASLOI] Bad message from the media bridge: {ex.Message}");
        }
    }

    private static void OnBridgeError(object sender, DataReceivedEventArgs e)
    {
        if (!string.IsNullOrEmpty(e.Data))
            Debug.LogWarning("[DTASLOI] Media bridge: " + e.Data);
    }
}
