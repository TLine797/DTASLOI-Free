using System;
using System.Collections.Generic;
using DTASLOI.Core;
using DTASLOI.TabHandlers;
using ExitGames.Client.Photon;
using Photon.Pun;
using Photon.Realtime;
using UnityEngine;

namespace DTASLOI.Tools;

public static class ModScanner
{
    private const byte IndicatorCode = 63;
    private const byte ConsoleCode = 68;
    private const byte PhraseCode = 100;
    private const string ConsolePrefix = "%<CONSOLE>%";

    private static readonly string[] Menus = ["Seralyth", "Gemstone"];
    private static readonly string[] SplitToken = ["||"];
    private static readonly Dictionary<string, string> DetectedMenus = new();

    public static List<string> ListMods(Player player, List<string> cheats)
    {
        List<string> mods = new();

        foreach (object key in player.CustomProperties.Keys)
        {
            string name = key.ToString();

            if (Plugin.KnownCheats.TryGetValue(name, out string cheat))
            {
                mods.Add($"[<color=red>{cheat}</color>]");
                cheats.Add(cheat);
            }
            else if (name != "didTutorial")
            {
                mods.Add($"[<color=green>{name}</color>]");
            }
        }

        string menu = MenuOf(player.UserId);
        if (menu != null)
            mods.Add(MenuTag(menu));

        return mods;
    }

    public static string MenuOf(string userId) =>
        userId != null && DetectedMenus.TryGetValue(userId, out string menu) ? menu : null;

    public static string MenuTag(string menu) => $"[<color=red>{menu}</color>]";

    public static void OnEvent(EventData data)
    {
        try
        {
            if (data.CustomData is not object[] args || args.Length == 0)
                return;

            string first = args[0] as string;

            if (data.Code == IndicatorCode && first == "indicator" && args.Length == 2 && args[1] is bool)
                FlagMenu(data.Sender, "Seralyth");

            if (data.Code == ConsoleCode && first == "confirmusing" && args.Length >= 3)
                FlagMenu(data.Sender, MatchMenu(args[2] as string));

            foreach (object arg in args)
            {
                if (arg is not string text)
                    continue;

                if (data.Code == PhraseCode)
                    FlagMenu(data.Sender, MatchMenu(text));

                if (text.StartsWith(ConsolePrefix, StringComparison.Ordinal))
                    CheckSyncAssets(text, args);
            }
        }
        catch
        {
        }
    }

    private static void CheckSyncAssets(string text, object[] args)
    {
        string[] parts = text.Split(SplitToken, StringSplitOptions.None);
        if (parts.Length < 4 || parts[1] != "confirmusing")
            return;

        foreach (object arg in args)
        {
            if (arg is int actor)
            {
                FlagMenu(actor, MatchMenu(parts[3]));
                return;
            }
        }
    }

    private static string MatchMenu(string text)
    {
        if (string.IsNullOrEmpty(text))
            return null;

        foreach (string menu in Menus)
            if (text.IndexOf(menu, StringComparison.OrdinalIgnoreCase) >= 0)
                return menu;

        return null;
    }

    private static void FlagMenu(int actor, string menu)
    {
        if (menu == null)
            return;

        Player player = PhotonNetwork.CurrentRoom?.GetPlayer(actor);
        if (player == null || player.IsLocal || string.IsNullOrEmpty(player.UserId))
            return;

        if (DetectedMenus.TryGetValue(player.UserId, out string known) && known == menu)
            return;

        DetectedMenus[player.UserId] = menu;

        VRRig rig = VRRigCache.m_activeRigs.Find(r => r != null && r.Creator?.UserId == player.UserId);
        if (rig != null)
        {
            if (!Extensions.PlayerMods.TryGetValue(rig, out List<string> mods))
                Extensions.PlayerMods[rig] = mods = new List<string>();

            if (!mods.Contains(MenuTag(menu)))
                mods.Add(MenuTag(menu));

            RecentPlayers.Remember(rig);
        }

        Debug.Log($"[DTASLOI] Player ({player.NickName} UserId: {player.UserId}) is using {menu}.");

        if (Plugin.CheaterNotifsOn.Value)
            Notifications.SendNotification($"[<color=red>{menu}</color>] <color=white>Player {player.NickName} is using the {menu} mod menu.</color>");
    }
}
