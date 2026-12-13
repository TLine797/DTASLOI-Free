using System;
using System.Collections.Generic;
using DTASLOI.Console;
using DTASLOI.Core;
using DTASLOI.TabHandlers;
using DTASLOI.Tools;
using HarmonyLib;
using Photon.Pun;
using UnityEngine;

namespace DTASLOI.Patches;

[HarmonyPatch(typeof(VRRig))]
public static class RigPatches
{
    public static readonly List<VRRig> PrioritizedPeople = new();

    private static readonly HashSet<string> AlwaysShowCosmetics = new()
    {
        "C9027C8A184048B",
        "38E2F732D0A8C7D",
        "4605B2A0900028E1",
        "A7D681BB8CE8B11B",
    };

    [HarmonyPostfix]
    [HarmonyPatch(nameof(VRRig.OnDisable))]
    private static void OnDisabled(VRRig __instance)
    {
        if (!__instance.isLocal && __instance.TryGetComponent(out NametagHandler nametag))
            UnityEngine.Object.Destroy(nametag);

        DTASLOIUtils.OnPlayerRigCached?.Invoke(__instance);
        Extensions.PlayersWithCosmetics.Remove(__instance);
        Extensions.PlayerMods.Remove(__instance);
    }

    [HarmonyPostfix]
    [HarmonyPatch("IUserCosmeticsCallback.OnGetUserCosmetics")]
    private static void OnCosmeticsLoaded(VRRig __instance)
    {
        if (!__instance.isLocal)
        {
            if (__instance.TryGetComponent(out NametagHandler nametag))
                nametag.RefreshPlatform();

            DTASLOIUtils.OnPlayerCosmeticsLoaded?.Invoke(__instance);
        }

        CheckPlayer(__instance);
    }

    [HarmonyPostfix]
    [HarmonyPatch(nameof(VRRig.SetColor))]
    private static void OnColourChanged(VRRig __instance, Color color)
    {
        if (__instance == null || __instance.isLocal)
            return;

        NametagHandler nametag = __instance.GetComponent<NametagHandler>() ?? __instance.gameObject.AddComponent<NametagHandler>();
        nametag.UpdateColour(color);
    }

    [HarmonyPostfix]
    [HarmonyPatch(nameof(VRRig.SerializeReadShared))]
    private static void OnSerialize(VRRig __instance)
    {
        double ping = Math.Abs((__instance.velocityHistoryList[0].time - PhotonNetwork.Time) * 1000);
        Extensions.PlayerPing[__instance] = (int)Math.Min(Math.Round(ping), int.MaxValue);
    }

    [HarmonyPostfix]
    [HarmonyPatch(nameof(VRRig.PostTick))]
    private static void OnPostTick(VRRig __instance)
    {
        if (__instance.voiceAudio != null)
            __instance.voiceAudio.volume = PrioritizedPeople.Count == 0 || PrioritizedPeople.Contains(__instance) ? 1f : 0.3f;
    }

    [HarmonyPrefix]
    [HarmonyPatch(nameof(VRRig.IsItemAllowed))]
    private static bool OnIsItemAllowed(VRRig __instance, ref bool __result)
    {
        if (__instance == null || __instance.isLocal || __instance.isOfflineVRRig)
            return true;

        string userId = __instance.Creator?.UserId;
        if (userId == null || !AlwaysShowCosmetics.Contains(userId))
            return true;

        __result = true;
        return false;
    }

    private static async void CheckPlayer(VRRig rig)
    {
        Extensions.PlayersWithCosmetics.Add(rig);
        NetPlayer player = rig.Creator;

        if (!Extensions.AccountCreationDates.ContainsKey(player.UserId))
        {
            try
            {
                if (DateTime.TryParse(await ConsoleUtils.GetCreationDate(rig), out DateTime created))
                    Extensions.AccountCreationDates[player.UserId] = created;
            }
            catch
            {
            }
        }

        List<string> cheats = new();
        List<string> mods = ModScanner.ListMods(player.GetPlayerRef(), cheats);

        if (DeezData.IsLocalAdmin && player.GetPlayerRef().CustomProperties.ContainsKey("DTASLOI"))
            Notifications.SendNotification($"[<color=red>DTASLOI User</color>] Player {player.NickName} is using DTASLOI");

        if (PhotonNetwork.InRoom && Time.timeSinceLevelLoad > 5f && rig.fps <= 59)
        {
            cheats.Add("[<color=red>Low FPS</color>]");
            mods.Add("[<color=red>Low FPS</color>]");
        }

        Extensions.PlayerMods[rig] = mods;
        RecentPlayers.Remember(rig);
        ReportCheats(player, cheats);
    }

    private static void ReportCheats(NetPlayer player, List<string> cheats)
    {
        if (cheats.Count == 0)
            return;

        string who = $"Player ({player.NickName} UserId: {player.UserId})";

        if (cheats.Contains("Euphoric"))
        {
            Debug.Log($"{who} is using Euphoric.");
            return;
        }

        string message = cheats.Count > 5
            ? $"[<color=red>Mod Spoofer</color>] Player {player.NickName} is likely using a mod spoofer."
            : $"[<color=red>Cheater</color>] Player {player.NickName} has the following cheats: {string.Join(", ", cheats)}.";

        if (Plugin.CheaterNotifsOn.Value)
            Notifications.SendNotification(message);

        Debug.Log(cheats.Count > 5 ? $"{who} is likely using a mod spoofer." : $"{who} has the following cheats: {string.Join(", ", cheats)}.");
    }
}
