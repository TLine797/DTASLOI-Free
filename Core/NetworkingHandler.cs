using System;
using System.Collections.Generic;
using DTASLOI.Tools;
using ExitGames.Client.Photon;
using Photon.Pun;
using Photon.Realtime;
using UnityEngine;
using System.Linq;
using System.Security.Cryptography;
using System.Threading.Tasks;
using GorillaNetworking;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using WsSharpWebSocket = WebSocketSharp.WebSocket;

namespace DTASLOI.Core;

public class NetworkingHandler : MonoBehaviour
{
    private const byte MenuStateEvent = 135;

    public static Action<bool> OnMenuStateUpdate;

    private readonly Dictionary<VRRig, GameObject> playerMenus = new();
    private GameObject menuPrefab;

    private void Start()
    {
        menuPrefab = Plugin.DTASLOIBundle.LoadAsset<GameObject>("assets/dtasloi free/emptymenu.prefab");
        menuPrefab.transform.localScale = MenuHandler.TargetMenuScale;
        MenuHandler.PerformShaderManagement(menuPrefab);

        DTASLOIUtils.OnPlayerCosmeticsLoaded += AddMenu;
        DTASLOIUtils.OnPlayerRigCached += RemoveMenu;

        OnMenuStateUpdate += open => PhotonNetwork.RaiseEvent(MenuStateEvent, open,
            new RaiseEventOptions { Receivers = ReceiverGroup.Others }, SendOptions.SendReliable);

        PhotonNetwork.NetworkingClient.EventReceived += OnEvent;
    }

    private void AddMenu(VRRig rig)
    {
        if (playerMenus.ContainsKey(rig))
            return;

        GameObject menu = Instantiate(menuPrefab, rig.leftHandTransform);
        menu.SetActive(false);
        menu.transform.localPosition = new Vector3(-0.2487f, 0.0197f, 0f);
        menu.transform.localRotation = Quaternion.Euler(331.9757f, 348.8297f, 22.7959f);
        playerMenus[rig] = menu;
    }

    private void RemoveMenu(VRRig rig)
    {
        if (playerMenus.Remove(rig, out GameObject menu))
            Destroy(menu);
    }

    private void OnEvent(EventData data)
    {
        if (data.Code != MenuStateEvent || data.CustomData is not bool open)
            return;

        VRRig sender = VRRigCache.m_activeRigs.Find(rig => rig.Creator.ActorNumber == data.Sender);
        if (sender != null && playerMenus.TryGetValue(sender, out GameObject menu))
            menu.SetActive(open);
    }
}

public class FriendsClient : MonoBehaviour
{
    private const string Url = "wss://api.tline.space/dtasloi/friends";
    private const byte ProofEvent = 136;
    private const string KeyPref = "DTASLOI_FriendsKey";
    private const string JoinablePref = "DTASLOI_FriendsJoinable";
    private const string SharingPref = "DTASLOI_FriendsSharing";
    private const float ProofWindow = 20f;

    public static FriendsClient Instance { get; private set; }
    public static List<Friend> Friends { get; private set; } = new();
    public static bool Connected { get; private set; }
    public static string Problem { get; private set; }
    public static event Action Changed;

    public static bool Joinable => PlayerPrefs.GetInt(JoinablePref, 0) == 1;
    public static bool Sharing => PlayerPrefs.GetInt(SharingPref, 0) == 1;

    public static void SetSharing(bool enabled)
    {
        PlayerPrefs.SetInt(SharingPref, enabled ? 1 : 0);
        PlayerPrefs.Save();
        if (!enabled && Instance != null)
        {
            Instance.Close();
            Friends.Clear();
        }
        if (enabled && Instance != null) { Instance.locked = false; Instance.nextAttempt = 0; }
        Problem = enabled ? null : "Friends sharing is off";
        Changed?.Invoke();
    }

    public class Friend
    {
        public string id;
        public string name;
        public string state;
        public bool online;
        public string room;
        public bool hidden;

        public bool Mutual => state == "mutual";
    }

    private readonly Queue<(WsSharpWebSocket From, string Message)> inbox = new();
    private readonly object inboxLock = new();
    private readonly Dictionary<string, (string Nonce, float Until)> waitingFor = new();
    private readonly Dictionary<string, (string Nonce, float Until)> proofsSeen = new();

    private WsSharpWebSocket socket;
    private float nextAttempt;
    private float nextPing;
    private float retryDelay = 5f;
    private bool locked;
    private string sentRoom = "\0";
    private bool sentJoinable;

    private void Awake() => Instance = this;

    private void Start() => PhotonNetwork.NetworkingClient.EventReceived += OnEvent;

    private void OnDestroy()
    {
        PhotonNetwork.NetworkingClient.EventReceived -= OnEvent;
        Close();
        if (Instance == this)
            Instance = null;
    }

    private void Update()
    {
        if (!Sharing) return;
        string me = PhotonNetwork.LocalPlayer?.UserId;
        if (socket == null && !locked && !string.IsNullOrEmpty(me) && Time.time >= nextAttempt)
            Connect();

        while (true)
        {
            (WsSharpWebSocket From, string Message) item;
            lock (inboxLock)
            {
                if (inbox.Count == 0)
                    break;
                item = inbox.Dequeue();
            }
            if (item.From == socket)
                Handle(item.Message);
        }

        if (socket == null)
            return;

        if (Time.time >= nextPing)
        {
            nextPing = Time.time + 25f;
            Send("ping");
        }

        if (Connected)
            ReportRoom(false);

        Expire(waitingFor);
        Expire(proofsSeen);
    }

    public static void Add(VRRig rig)
    {
        if (Instance == null || !Connected || rig == null || rig.isLocal)
        {
            Say("<color=red>Friends aren't connected yet.</color>");
            return;
        }
        Instance.Send(new JObject { ["t"] = "add", ["id"] = rig.Creator.UserId, ["name"] = rig.Creator.SanitizedNickName });
    }

    public static void Remove(string id)
    {
        if (Instance != null && Connected)
            Instance.Send(new JObject { ["t"] = "remove", ["id"] = id });
    }

    public static void SetJoinable(bool joinable)
    {
        PlayerPrefs.SetInt(JoinablePref, joinable ? 1 : 0);
        PlayerPrefs.Save();
        Instance?.ReportRoom(true);
        Changed?.Invoke();
    }

    public static Friend Find(string id) => Friends.FirstOrDefault(friend => friend.id == id);

    public static async void Join(Friend friend)
    {
        if (friend == null || string.IsNullOrEmpty(friend.room))
        {
            Say("<color=red>They aren't in a room you can join.</color>");
            return;
        }

        if (PhotonNetwork.InRoom && PhotonNetwork.CurrentRoom.Name == friend.room)
        {
            Say($"You're already in {friend.name}'s room.");
            return;
        }

        Say($"Joining {friend.name}...");
        if (PhotonNetwork.InRoom)
        {
            await NetworkSystem.Instance.ReturnToSinglePlayer();
            await Task.Delay(200);
        }
        PhotonNetworkController.Instance.AttemptToJoinSpecificRoom(friend.room, JoinType.Solo);
    }

    private void Connect()
    {
        Close();
        nextAttempt = Time.time + retryDelay;
        retryDelay = Mathf.Min(retryDelay * 2f, 120f);

        WsSharpWebSocket ws = new(Url);
        ws.OnOpen += (_, _) => Enqueue(ws, "\u0001open");
        ws.OnClose += (_, _) => Enqueue(ws, "\u0001close");
        ws.OnError += (_, e) => Debug.LogWarning($"[DTASLOI Friends] {e.Message}");
        ws.OnMessage += (_, e) =>
        {
            if (e.IsText && e.Data != "pong")
                Enqueue(ws, e.Data);
        };
        socket = ws;

        try
        {
            ws.ConnectAsync();
        }
        catch (Exception e)
        {
            Debug.LogWarning($"[DTASLOI Friends] Couldn't connect: {e.Message}");
            Close();
        }
    }

    private void Close()
    {
        WsSharpWebSocket old = socket;
        socket = null;
        bool wasConnected = Connected;
        Connected = false;
        sentRoom = "\0";
        if (wasConnected)
            Changed?.Invoke();

        if (old == null)
            return;
        try
        {
            old.CloseAsync();
        }
        catch (Exception)
        {
        }
    }

    private void Enqueue(WsSharpWebSocket from, string message)
    {
        lock (inboxLock)
            inbox.Enqueue((from, message));
    }

    private void Handle(string message)
    {
        if (message == "\u0001open")
        {
            Send(new JObject
            {
                ["t"] = "hello",
                ["id"] = PhotonNetwork.LocalPlayer?.UserId,
                ["name"] = NetworkSystem.Instance?.LocalPlayer?.SanitizedNickName ?? PhotonNetwork.LocalPlayer?.NickName,
                ["key"] = Key(),
                ["joinable"] = Joinable,
                ["v"] = Constants.Version,
            });
            return;
        }

        if (message == "\u0001close")
        {
            Close();
            return;
        }

        JObject data;
        try
        {
            data = JObject.Parse(message);
        }
        catch (Exception)
        {
            return;
        }

        switch ((string)data["t"])
        {
            case "ready":
                Connected = true;
                Problem = null;
                retryDelay = 5f;
                ReportRoom(true);
                Changed?.Invoke();
                break;

            case "friends":
                Friends = data["list"]?.ToObject<List<Friend>>() ?? new List<Friend>();
                Changed?.Invoke();
                break;

            case "notice":
                Say($"<color=white>{(string)data["text"]}</color>");
                break;

            case "error":
                if ((string)data["code"] == "taken")
                {
                    locked = true;
                    Problem = "Account linked to another install";
                    Changed?.Invoke();
                }
                Say($"<color=red>{(string)data["text"]}</color>");
                break;

            case "show":
                ShowProof((string)data["to"], (string)data["nonce"]);
                break;

            case "check":
                waitingFor[(string)data["id"] ?? ""] = ((string)data["nonce"], Time.time + ProofWindow);
                TryConfirm((string)data["id"]);
                break;
        }
    }

    private static void ShowProof(string to, string nonce)
    {
        Player adder = PhotonNetwork.CurrentRoom?.Players.Values.FirstOrDefault(player => player.UserId == to);
        if (adder == null || string.IsNullOrEmpty(nonce))
            return;

        PhotonNetwork.RaiseEvent(ProofEvent, nonce,
            new RaiseEventOptions { TargetActors = [adder.ActorNumber] }, SendOptions.SendReliable);
    }

    private void OnEvent(EventData data)
    {
        if (data.Code != ProofEvent || data.CustomData is not string nonce)
            return;

        Player sender = PhotonNetwork.CurrentRoom?.GetPlayer(data.Sender);
        if (sender == null || string.IsNullOrEmpty(sender.UserId))
            return;

        proofsSeen[sender.UserId] = (nonce, Time.time + ProofWindow);
        TryConfirm(sender.UserId);
    }

    private void TryConfirm(string id)
    {
        if (id == null || !waitingFor.TryGetValue(id, out var wanted) || !proofsSeen.TryGetValue(id, out var seen) || wanted.Nonce != seen.Nonce)
            return;

        waitingFor.Remove(id);
        proofsSeen.Remove(id);
        Send(new JObject { ["t"] = "proof", ["id"] = id, ["nonce"] = seen.Nonce });
    }

    private void ReportRoom(bool force)
    {
        string room = Joinable && PhotonNetwork.InRoom ? PhotonNetwork.CurrentRoom?.Name : null;
        if (!force && room == sentRoom && Joinable == sentJoinable)
            return;

        sentRoom = room;
        sentJoinable = Joinable;
        Send(new JObject { ["t"] = "room", ["code"] = room, ["joinable"] = Joinable });
    }

    private void Send(object data)
    {
        if (socket == null)
            return;
        try
        {
            socket.SendAsync(data is string text ? text : ((JObject)data).ToString(Formatting.None), null);
        }
        catch (Exception e)
        {
            Debug.LogWarning($"[DTASLOI Friends] Send failed: {e.Message}");
        }
    }

    private static void Expire(Dictionary<string, (string Nonce, float Until)> pending)
    {
        foreach (string id in pending.Where(entry => entry.Value.Until < Time.time).Select(entry => entry.Key).ToList())
            pending.Remove(id);
    }

    private static string Key()
    {
        string key = PlayerPrefs.GetString(KeyPref, "");
        if (key.Length >= 32)
            return key;

        byte[] bytes = new byte[32];
        using (RandomNumberGenerator random = RandomNumberGenerator.Create())
            random.GetBytes(bytes);
        key = Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        PlayerPrefs.SetString(KeyPref, key);
        PlayerPrefs.Save();
        return key;
    }

    private static void Say(string text) => Notifications.SendNotification($"[<color=#5CFFA1>Friends</color>] {text}");
}