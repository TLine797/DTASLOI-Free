using System;
using HarmonyLib;
using UnityEngine.Video;

namespace DTASLOI.Patches;

[HarmonyPatch(typeof(VODPlayer))]
public static class GTvVodPlayerPatches
{
    private const string ScreenSaverURL = "https://api.tline.space/dtasloi/assets/Dtasloi-screensaver.mp4";

    private static void PlayScreensaver(VODPlayer player) =>
        player.StartVideoPlayback(ScreenSaverURL, ScreenSaverURL, VODPlayer.VODStream.VODStreamChannel.DEFAULT, 0.0, null);

    [HarmonyPostfix]
    [HarmonyPatch(nameof(VODPlayer.OnEnable))]
    private static void OnEnable(VODPlayer __instance)
    {
        VODPlayer.state = VODPlayer.State.RUNNING;
        PlayScreensaver(__instance);
    }

    private static bool ReplaceWithScreensaver(VODPlayer player)
    {
        PlayScreensaver(player);
        return false;
    }

    [HarmonyPrefix]
    [HarmonyPatch(nameof(VODPlayer.Player_loopPointReached))]
    private static bool LoopPointReached(VODPlayer __instance) => ReplaceWithScreensaver(__instance);

    [HarmonyPrefix]
    [HarmonyPatch(nameof(VODPlayer.StartPlayback))]
    private static bool StartPlayback(VODPlayer __instance) => ReplaceWithScreensaver(__instance);

    [HarmonyPrefix]
    [HarmonyPatch(nameof(VODPlayer.StartImagePlayback))]
    private static bool StartImagePlayback(VODPlayer __instance) => ReplaceWithScreensaver(__instance);

    [HarmonyPrefix]
    [HarmonyPatch(nameof(VODPlayer.PlayPreviouStream), [])]
    private static bool PlayPreviousStream(VODPlayer __instance) => ReplaceWithScreensaver(__instance);

    [HarmonyPrefix]
    [HarmonyPatch(nameof(VODPlayer.PlayPreviouStream), typeof(VODTarget), typeof(bool))]
    private static bool PlayPreviousStreamTarget(VODPlayer __instance) => ReplaceWithScreensaver(__instance);

    [HarmonyPrefix]
    [HarmonyPatch("IGorillaSliceableSimple.SliceUpdate")]
    private static bool SliceUpdate(VODPlayer __instance)
    {
        VODPlayer.state = VODPlayer.State.RUNNING;

        if (__instance.player != null && __instance.player.isPlaying)
            __instance.PositionAudio();
        else if (!__instance.playerBusy)
            PlayScreensaver(__instance);

        return false;
    }

    [HarmonyPrefix]
    [HarmonyPatch(nameof(VODPlayer.GetNextStream), typeof(VODPlayer.VODStream.VODStreamChannel[]))]
    private static bool GetNextStream(ref VODPlayer.VODNextStreamData __result)
    {
        __result = new VODPlayer.VODNextStreamData("", DateTime.MinValue);
        return false;
    }

    [HarmonyPrefix]
    [HarmonyPatch(nameof(VODPlayer.StartVideoPlayback))]
    private static void StretchVideo(VODPlayer __instance)
    {
        if (__instance.player != null)
            __instance.player.aspectRatio = VideoAspectRatio.Stretch;
    }
}
