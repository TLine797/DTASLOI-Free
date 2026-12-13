using Photon.Pun;
using System;
using UnityEngine;

namespace DTASLOI.Tools.DiscordRPC;

public class DiscordRpc : MonoBehaviour
{
    private static DiscordRpcClient discord;
    private static readonly DateTime? startTime = DateTime.UtcNow;
    private Action onJoinedRoomEvent;

    private Action<NetPlayer> onPlayerJoined;
    private Action<NetPlayer> onPlayerLeft;
    private Action onReturnedToSinglePlayer;

    private void Start()
    {
        discord = new DiscordRpcClient("1552504070483484743")
        {
            Logger = new DiscordLogManager(),
        };

        discord.Initialize();

        onPlayerJoined = _ => UpdatePresence();
        onPlayerLeft = _ => UpdatePresence();
        onReturnedToSinglePlayer = UpdatePresence;
        onJoinedRoomEvent = UpdatePresence;

        if (NetworkSystem.Instance != null)
        {
            NetworkSystem.Instance.OnPlayerJoined += onPlayerJoined;
            NetworkSystem.Instance.OnPlayerLeft += onPlayerLeft;
            NetworkSystem.Instance.OnReturnedToSinglePlayer += onReturnedToSinglePlayer;
            NetworkSystem.Instance.OnJoinedRoomEvent += onJoinedRoomEvent;
        }

        UpdatePresence();
    }

    private void OnDestroy()
    {
        if (NetworkSystem.Instance != null)
        {
            if (onPlayerJoined != null)
                NetworkSystem.Instance.OnPlayerJoined -= onPlayerJoined;

            if (onPlayerLeft != null)
                NetworkSystem.Instance.OnPlayerLeft -= onPlayerLeft;

            if (onReturnedToSinglePlayer != null)
                NetworkSystem.Instance.OnReturnedToSinglePlayer -= onReturnedToSinglePlayer;

            if (onJoinedRoomEvent != null)
                NetworkSystem.Instance.OnJoinedRoomEvent -= onJoinedRoomEvent;
        }

        discord?.ClearPresence();
        discord?.Dispose();
        discord = null;
    }

    private static void UpdatePresence()
    {
        if (discord == null || NetworkSystem.Instance == null)
            return;

        bool inRoom = NetworkSystem.Instance.InRoom;

        string gameType = "unknown";

        if (GorillaGameManager.instance != null)
            gameType = GorillaGameManager.instance.GameType().ToString().ToLower();

        discord.SetPresence(new RichPresence
        {
            Details = $"Using DTASLOI Free. " + (inRoom
                                                ? $"Playing {gameType}"
                                                : "Playing alone"),

            State = inRoom ? "In a room" : "Not in a room",

            Assets = new Assets
            {
                LargeImageKey = "dtasloi",
                LargeImageText = "DTASLOI Free",
                SmallImageKey = inRoom ? "online" : "offline",
                SmallImageText = inRoom ? "Online" : "Offline",
            },

            Timestamps = inRoom
                                    ? new Timestamps
                                    {
                                        Start = startTime ?? DateTime.UtcNow,
                                    }
                                    : null,

            Buttons =
                [
                        new Button
                        {
                                Label = "Discord Server",
                                Url   = "https://tline.space/",
                        },
                        new Button
                        {
                                Label = "Download",
                                Url   = "https://tline.space/",
                        }
                ],
        });
    }
}