using System.Threading.Tasks;
using DTASLOI.Core;
using GorillaNetworking;
using GorillaTagScripts;
using Photon.Pun;
using UnityEngine;

namespace DTASLOI.TabHandlers;

public class RoomHandler : TabHandlerBase
{
    public static RoomHandler Instance { get; private set; }

    private float nextUpdate;
    private bool showCode;

    private void Awake() => Instance = this;

    private void OnDestroy()
    {
        if (Instance == this)
            Instance = null;
    }

    private void Start()
    {
        TabUtils.AddButton(transform, "Disconnect", LeaveRoom);
        TabUtils.AddButton(transform, "JRR", JoinRandomRoom);
        TabUtils.AddButton(transform, "SRC", () =>
        {
            showCode = !showCode;
            UpdateRoomInfo();
        });

        UpdateRoomInfo();
    }

    private void Update()
    {
        if (Time.time < nextUpdate)
            return;

        nextUpdate = Time.time + 0.5f;
        UpdateRoomInfo();
    }

    public void UpdateRoomInfo()
    {
        bool inRoom = PhotonNetwork.InRoom;
        string code = !inRoom ? "-" : showCode ? PhotonNetwork.CurrentRoom.Name : "Hidden";

        TabUtils.Relabel(transform, "Code", $"Code: {code}");
        TabUtils.Relabel(transform, "Players", $"Players: {(inRoom ? PhotonNetwork.CurrentRoom.PlayerCount.ToString() : "-")}");
        TabUtils.Relabel(transform, "Gamemode", $"Gamemode: {(inRoom ? GorillaGameModes.GameMode.CurrentGameModeType.ToString() : "-")}");
        TabUtils.Relabel(transform, "Queue", $"Queue: {(GorillaComputer.instance != null ? GorillaComputer.instance.currentQueue : "-")}");
    }

    private static void LeaveRoom()
    {
        if (NetworkSystem.Instance.InRoom)
            NetworkSystem.Instance.ReturnToSinglePlayer();
        else
            Notifications.SendNotification("[<color=red>Error</color>] You are not in a Room.");
    }

    private static async void JoinRandomRoom()
    {
        if (PhotonNetwork.InRoom)
        {
            await NetworkSystem.Instance.ReturnToSinglePlayer();
            await Task.Delay(200);
        }

        GorillaNetworkJoinTrigger trigger = PhotonNetworkController.Instance.currentJoinTrigger
                                            ?? GorillaComputer.instance.GetJoinTriggerForZone("forest");
        JoinType joinType = FriendshipGroupDetection.Instance.IsInParty ? (JoinType)2 : 0;
        PhotonNetworkController.Instance.AttemptToJoinPublicRoom(trigger, joinType, null);
    }
}
