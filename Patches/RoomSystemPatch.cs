using DTASLOI.TabHandlers;
using HarmonyLib;

namespace DTASLOI.Patches;

[HarmonyPatch(typeof(RoomSystem))]
public static class RoomSystemPatch
{
    [HarmonyPostfix]
    [HarmonyPatch(nameof(RoomSystem.OnJoinedRoom))]
    private static void OnJoinedRoom() => RefreshTabs();

    [HarmonyPostfix]
    [HarmonyPatch(nameof(RoomSystem.OnLeftRoom))]
    private static void OnLeftRoom() => RefreshTabs();

    private static void RefreshTabs()
    {
        RoomHandler.Instance?.UpdateRoomInfo();
        LeaderboardHandler.Instance?.UpdateLeaderboard();
    }
}
