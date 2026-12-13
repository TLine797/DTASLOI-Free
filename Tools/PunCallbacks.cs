using System.Collections.Generic;
using System.Linq;
using DTASLOI.Core;
using DTASLOI.TabHandlers;
using ExitGames.Client.Photon;
using Photon.Pun;
using Photon.Realtime;

namespace DTASLOI.Tools;

public class PunCallbacks : MonoBehaviourPunCallbacks
{
    private static readonly HashSet<string> CheckedPlayers = new();
    private static readonly HashSet<string> CheaterAlerts = new();
    private static string currentRoom;

    public override void OnEnable()
    {
        base.OnEnable();
        PhotonNetwork.NetworkingClient.EventReceived += ModScanner.OnEvent;
    }

    public override void OnDisable()
    {
        base.OnDisable();
        PhotonNetwork.NetworkingClient.EventReceived -= ModScanner.OnEvent;
    }

    public override void OnJoinedRoom()
    {
        ResetTracking();

        foreach (Player player in PhotonNetwork.PlayerListOthers)
            AlertKnownCheater(player, false);
    }

    public override void OnLeftRoom()
    {
        ResetTracking();
        RecentPlayers.LeftRoom();
    }

    public override void OnPlayerEnteredRoom(Player player) => AlertKnownCheater(player, true);

    public override void OnPlayerLeftRoom(Player player) => RecentPlayers.Left(player?.UserId);

    public override void OnPlayerPropertiesUpdate(Player player, Hashtable changedProps)
    {
        if (PhotonNetwork.CurrentRoom?.Name != currentRoom)
            ResetTracking();

        if (string.IsNullOrEmpty(player.UserId) || CheckedPlayers.Contains(player.UserId))
            return;

        VRRig rig = VRRigCache.m_activeRigs.Find(r => r.Creator.GetPlayerRef().Equals(player));
        if (rig == null || !rig.HasCosmetics())
            return;

        Extensions.PlayerMods[rig] = ModScanner.ListMods(player, new List<string>());
        CheckedPlayers.Add(player.UserId);
    }

    private static void AlertKnownCheater(Player player, bool justJoined)
    {
        if (player == null || player.IsLocal || string.IsNullOrEmpty(player.UserId))
            return;

        if (!Plugin.KnownCheaters.Contains(player.UserId) || !CheaterAlerts.Add(player.UserId) || !Plugin.CheaterNotifsOn.Value)
            return;

        string what = justJoined ? "just joined your room" : "is in this room";
        Notifications.SendNotification($"[<color=red>Known Cheater</color>] <color=white>{player.NickName} {what}.</color>");
    }

    private static void ResetTracking()
    {
        CheckedPlayers.Clear();
        CheaterAlerts.Clear();
        currentRoom = PhotonNetwork.CurrentRoom?.Name;
    }
}
