using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using BepInEx;
using Photon.Pun;
using UnityEngine;

namespace DTASLOI.Tools;

public static class Extensions
{
    public static readonly Dictionary<VRRig, List<string>> PlayerMods = new();
    public static readonly Dictionary<string, DateTime> AccountCreationDates = new();
    public static readonly HashSet<VRRig> PlayersWithCosmetics = new();
    public static readonly Dictionary<VRRig, int> PlayerPing = new();

    public static string[] GetPlayerMods(this VRRig rig) =>
        PlayerMods.TryGetValue(rig, out List<string> mods) ? mods.ToArray() : [];

    public static bool HasCosmetics(this VRRig rig) => PlayersWithCosmetics.Contains(rig);

    public static int GetPing(this VRRig rig) => PlayerPing.TryGetValue(rig, out int ping) ? ping : PhotonNetwork.GetPing();

    public static bool IsOnSteam(this VRRig rig)
    {
        string owned = rig._playerOwnedCosmetics.Concat();
        return owned.Contains("FIRST LOGIN") || rig.Creator.GetPlayerRef().CustomProperties.Count >= 2;
    }

    public static bool HasOwnedCosmetic(this VRRig rig, string cosmeticName)
    {
        if (rig._playerOwnedCosmetics == null)
            return false;

        foreach (string owned in rig._playerOwnedCosmetics)
            if (!string.IsNullOrEmpty(owned) && owned.Contains(cosmeticName, StringComparison.Ordinal))
                return true;

        return false;
    }

    public static (string Name, Color Colour) GetPlatform(this VRRig rig)
    {
        string property = rig.creator?.GetPlayerRef().CustomProperties["platform"] as string;

        if (!string.IsNullOrEmpty(property))
            return property.ToLowerInvariant() switch
            {
                "steam" => Steam,
                "oculus" or "oculuspc" or "oculus pc" => ("Oculus PC", new Color(0f, 0.57f, 0.97f)),
                "pc" => PC,
                "quest" or "standalone" => Quest,
                "pico" => ("Pico", new Color(1f, 0.65f, 0f)),
                "psvr" => ("PSVR", new Color(0.12f, 0.56f, 1f)),
                _ => (property, Color.white),
            };

        if (rig.HasOwnedCosmetic("S. FIRST LOGIN"))
            return Steam;

        if (rig.HasOwnedCosmetic("FIRST LOGIN") ||
            rig.creator != null && rig.creator.GetPlayerRef().CustomProperties.Count >= 3 ||
            rig.currentRankedSubTierPC > 0)
            return PC;

        return Quest;
    }

    private static readonly (string, Color) Steam = ("Steam", Color.magenta);
    private static readonly (string, Color) PC = ("PC", Color.yellow);
    private static readonly (string, Color) Quest = ("Quest", Color.cyan);

    public static string PlatformLabel(this VRRig rig)
    {
        (string name, Color colour) = rig.GetPlatform();
        return $"<color=#{ColorUtility.ToHtmlStringRGB(colour)}>{name}</color>";
    }

    private const string BundleFolder = "assets/dtasloi free/";

    public static Texture2D LoadBundleImage(string name) =>
        Plugin.DTASLOIBundle == null ? null : Plugin.DTASLOIBundle.LoadAsset<Texture2D>(BundleFolder + name.ToLowerInvariant());

    private const string AssetUrl = "https://api.tline.space/dtasloi/assets/";
    public static readonly string AssetFolder = Path.Combine(Paths.ConfigPath, "dtasloi_assets");
    private static readonly Dictionary<string, byte[]> Assets = new();

    public static byte[] LoadAsset(string name) => Assets.TryGetValue(name, out byte[] data) ? data : null;

    public static async Task DownloadAssets(params string[] names)
    {
        Directory.CreateDirectory(AssetFolder);
        using HttpClient client = new() { Timeout = TimeSpan.FromSeconds(60) };
        Task[] downloads = new Task[names.Length];
        for (int i = 0; i < names.Length; i++)
            downloads[i] = DownloadAsset(client, names[i]);
        await Task.WhenAll(downloads);
    }

    private static async Task DownloadAsset(HttpClient client, string name)
    {
        string path = Path.Combine(AssetFolder, name);
        string tagPath = path + ".etag";
        try
        {
            using HttpRequestMessage request = new(HttpMethod.Get, AssetUrl + name);
            if (File.Exists(path) && File.Exists(tagPath))
                request.Headers.TryAddWithoutValidation("If-None-Match", File.ReadAllText(tagPath));

            using HttpResponseMessage response = await client.SendAsync(request);
            if (response.StatusCode != HttpStatusCode.NotModified)
            {
                response.EnsureSuccessStatusCode();
                byte[] data = await response.Content.ReadAsByteArrayAsync();
                string tempPath = path + ".download";
                File.WriteAllBytes(tempPath, data);
                if (File.Exists(path))
                    File.Delete(path);
                File.Move(tempPath, path);

                if (response.Headers.ETag != null)
                    File.WriteAllText(tagPath, response.Headers.ETag.Tag);
                else if (File.Exists(tagPath))
                    File.Delete(tagPath);
            }
        }
        catch (Exception ex)
        {
            Debug.LogError($"[DTASLOI] Couldn't download {name}, using the saved copy if there is one: {ex.Message}");
        }

        if (File.Exists(path))
            Assets[name] = File.ReadAllBytes(path);
        else
            Debug.LogError($"[DTASLOI] {name} isn't downloaded and there's no saved copy in {AssetFolder}.");
    }

    public static byte[] LoadBundleBytes(string name) =>
        Plugin.DTASLOIBundle == null ? null : Plugin.DTASLOIBundle.LoadAsset<TextAsset>(BundleFolder + name.ToLowerInvariant() + ".bytes")?.bytes;

    public static string InsertNewlinesWithRichText(this string input, int interval)
    {
        if (string.IsNullOrEmpty(input) || interval <= 0)
            return input;

        StringBuilder output = new();
        int visible = 0;
        int lastSpaceInput = -1;
        int lastSpaceOutput = -1;

        for (int i = 0; i < input.Length; i++)
        {
            char c = input[i];

            if (c == '<')
            {
                int tagEnd = input.IndexOf('>', i);
                if (tagEnd != -1)
                {
                    output.Append(input, i, tagEnd - i + 1);
                    i = tagEnd;
                    continue;
                }
            }

            if (char.IsWhiteSpace(c))
            {
                lastSpaceInput = i;
                lastSpaceOutput = output.Length;
            }

            output.Append(c);
            visible++;

            if (visible < interval)
                continue;

            if (lastSpaceOutput != -1)
            {
                output[lastSpaceOutput] = '\n';
                visible = i - lastSpaceInput;
                lastSpaceInput = -1;
                lastSpaceOutput = -1;
            }
            else
            {
                output.Append('\n');
                visible = 0;
            }
        }

        return output.ToString();
    }
}
