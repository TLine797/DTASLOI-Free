using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx;
using DTASLOI.Core;
using DTASLOI.Tools;
using Newtonsoft.Json;
using Photon.Pun;
using TMPro;
using UnityEngine;

namespace DTASLOI.TabHandlers;

public class LeaderboardHandler : TabHandlerBase
{
    public static LeaderboardHandler Instance { get; private set; }

    private readonly List<TextMeshPro> labels = new();
    private readonly List<VRRig> slots = new();

    private void Awake()
    {
        Instance = this;

        foreach (Transform row in transform)
        {
            TextMeshPro label = row.GetComponentInChildren<TextMeshPro>(true);
            if (label == null)
                continue;

            int index = labels.Count;
            labels.Add(label);
            slots.Add(null);

            Transform infoButton = row.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "InformationTabButton");
            TabUtils.AddButton(infoButton?.gameObject, () => OpenInformation(index));
        }

        DTASLOIUtils.OnPlayerCosmeticsLoaded += OnPlayersChanged;
        DTASLOIUtils.OnPlayerRigCached += OnPlayersChanged;
    }

    private void Start() => UpdateLeaderboard();

    private void OnDestroy()
    {
        if (Instance == this)
            Instance = null;

        DTASLOIUtils.OnPlayerCosmeticsLoaded -= OnPlayersChanged;
        DTASLOIUtils.OnPlayerRigCached -= OnPlayersChanged;
    }

    private void OnPlayersChanged(VRRig rig) => UpdateLeaderboard();

    public void UpdateLeaderboard()
    {
        List<VRRig> rigs = RigsInScoreboardOrder();

        for (int i = 0; i < labels.Count; i++)
        {
            slots[i] = i < rigs.Count ? rigs[i] : null;
            labels[i].text = slots[i] != null ? slots[i].Creator.SanitizedNickName : "-";
        }
    }

    private static List<VRRig> RigsInScoreboardOrder()
    {
        if (!GorillaParent.hasInstance || VRRigCache.m_activeRigs == null)
            return new List<VRRig>();

        List<VRRig> active = VRRigCache.m_activeRigs.Where(rig => rig != null).ToList();
        IEnumerable<GorillaPlayerScoreboardLine> lines = GorillaScoreboardTotalUpdater.allScoreboardLines ?? new List<GorillaPlayerScoreboardLine>();

        return lines.Select(line => active.FirstOrDefault(rig => rig.Creator == line.linePlayer))
                    .Where(rig => rig != null)
                    .Concat(active)
                    .Distinct()
                    .ToList();
    }

    private void OpenInformation(int index)
    {
        VRRig rig = slots[index];
        InformationHandler info = MenuHandler.Menu?.GetComponentInChildren<InformationHandler>(true);
        if (rig == null || info == null)
            return;

        MenuHandler.ShowTab("Information");
        info.SelectRig(rig);
    }
}

public class RecentHandler : TabHandlerBase
{
    private readonly List<TextMeshPro> rows = new();
    private RecentPlayers.Entry opened;
    private int page;

    private int PerPage => rows.Count - 1;

    private int Pages => Mathf.Max(1, Mathf.CeilToInt(RecentPlayers.Entries.Count / (float)PerPage));

    private void Awake()
    {
        foreach (Transform row in transform)
        {
            TextMeshPro label = row.GetComponentInChildren<TextMeshPro>(true);
            if (label == null)
                continue;

            int index = rows.Count;
            rows.Add(label);

            Transform button = row.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "InformationTabButton");
            TabUtils.AddButton(button?.gameObject, () => Press(index));
        }

        RecentPlayers.Changed += Redraw;
    }

    private void OnDestroy() => RecentPlayers.Changed -= Redraw;

    private void OnEnable()
    {
        opened = null;
        Redraw();
    }

    private void Press(int index)
    {
        bool last = index == rows.Count - 1;

        if (opened != null)
        {
            if (last)
            {
                opened = null;
                Redraw();
            }

            return;
        }

        if (last)
        {
            page = (page + 1) % Pages;
            Redraw();
            return;
        }

        int entryIndex = page * PerPage + index;
        if (entryIndex >= RecentPlayers.Entries.Count)
            return;

        RecentPlayers.Entry entry = RecentPlayers.Entries[entryIndex];
        VRRig rig = RigFor(entry.UserId);
        InformationHandler info = MenuHandler.Menu?.GetComponentInChildren<InformationHandler>(true);

        if (rig != null && info != null)
        {
            MenuHandler.ShowTab("Information");
            info.SelectRig(rig);
            return;
        }

        opened = entry;
        Redraw();
    }

    private void Redraw()
    {
        if (rows.Count < 2)
            return;

        if (opened != null)
            DrawDetails();
        else
            DrawList();
    }

    private void DrawList()
    {
        List<RecentPlayers.Entry> entries = RecentPlayers.Entries;
        page = Mathf.Clamp(page, 0, Pages - 1);

        for (int i = 0; i < PerPage; i++)
        {
            int index = page * PerPage + i;
            rows[i].text = index < entries.Count ? ListLine(entries[index]) : "-";
        }

        rows[^1].text = entries.Count == 0 ? "No one seen yet" : Pages > 1 ? $"Page {page + 1}/{Pages} >" : "-";
    }

    private void DrawDetails()
    {
        List<string> lines =
        [
            $"<b>{opened.Name}</b>",
            opened.Platform ?? "-",
            Status(opened),
            $"Room: {opened.Room}",
            RigFor(opened.UserId) != null ? "In your room" : $"Seen {Ago(opened.LastSeen)}",
        ];

        List<string> mods = opened.Mods ?? new List<string>();
        int space = PerPage - lines.Count;

        if (mods.Count == 0)
            lines.Add("No mods");
        else if (mods.Count <= space)
            lines.AddRange(mods);
        else
        {
            lines.AddRange(mods.Take(space - 1));
            lines.Add($"+{mods.Count - space + 1} more");
        }

        for (int i = 0; i < PerPage; i++)
            rows[i].text = i < lines.Count ? lines[i] : "";

        rows[^1].text = "< Back";
    }

    private static string ListLine(RecentPlayers.Entry entry)
    {
        bool here = RigFor(entry.UserId) != null;
        string colour = entry.IsCheater ? "red" : here ? "green" : "white";
        string when = here ? "here" : Ago(entry.LastSeen);
        return $"<color={colour}>{entry.Name}</color> <color=#AAAAAA>{when}</color>";
    }

    private static string Status(RecentPlayers.Entry entry)
    {
        if (entry.KnownCheater)
            return "<color=red>Known Cheater</color>";

        string cheat = entry.Mods?.FirstOrDefault(mod => mod.Contains("<color=red>"));
        return cheat != null ? cheat : "<color=green>Clean</color>";
    }

    private static string Ago(DateTime when)
    {
        TimeSpan age = DateTime.UtcNow - when;

        if (age.TotalMinutes < 1)
            return "just now";

        if (age.TotalHours < 1)
            return $"{(int)age.TotalMinutes}m ago";

        if (age.TotalDays < 1)
            return $"{(int)age.TotalHours}h ago";

        return $"{(int)age.TotalDays}d ago";
    }

    private static VRRig RigFor(string userId) =>
        VRRigCache.m_activeRigs?.FirstOrDefault(rig => rig != null && !rig.isLocal && rig.Creator?.UserId == userId);
}

public static class RecentPlayers
{
    public const int Max = 27;

    private static readonly string FilePath = Path.Combine(Paths.ConfigPath, "DTASLOI_RecentPlayers.json");
    private static readonly HashSet<string> Present = new();

    public static List<Entry> Entries { get; private set; } = new();

    public static event Action Changed;

    public class Entry
    {
        public string UserId;
        public string Name;
        public string Platform;
        public string Room;
        public DateTime LastSeen;
        public bool KnownCheater;
        public List<string> Mods = new();

        public bool IsCheater => KnownCheater || Mods.Any(mod => mod.Contains("<color=red>"));
    }

    public static void Load()
    {
        try
        {
            if (File.Exists(FilePath))
                Entries = JsonConvert.DeserializeObject<List<Entry>>(File.ReadAllText(FilePath)) ?? new List<Entry>();
        }
        catch (Exception e)
        {
            Entries = new List<Entry>();
            Debug.LogWarning($"[DTASLOI] Couldn't read recent players: {e.Message}");
        }
    }

    public static void Remember(VRRig rig)
    {
        string id = rig?.Creator?.UserId;
        if (rig == null || rig.isLocal || string.IsNullOrEmpty(id))
            return;

        Entry entry = Entries.FirstOrDefault(e => e.UserId == id) ?? new Entry { UserId = id };
        Entries.Remove(entry);
        Entries.Insert(0, entry);

        entry.Name = rig.Creator.SanitizedNickName;
        entry.Platform = rig.PlatformLabel();
        entry.Room = PhotonNetwork.CurrentRoom?.Name ?? entry.Room ?? "-";
        entry.LastSeen = DateTime.UtcNow;
        entry.KnownCheater = Plugin.KnownCheaters.Contains(id);
        entry.Mods = rig.GetPlayerMods().ToList();

        if (Entries.Count > Max)
            Entries.RemoveRange(Max, Entries.Count - Max);

        Present.Add(id);
        Save();
    }

    public static void Left(string userId)
    {
        if (userId == null || !Present.Remove(userId))
            return;

        Touch(Entries.Where(e => e.UserId == userId));
    }

    public static void LeftRoom()
    {
        Touch(Entries.Where(e => Present.Contains(e.UserId)));
        Present.Clear();
    }

    private static void Touch(IEnumerable<Entry> entries)
    {
        foreach (Entry entry in entries)
            entry.LastSeen = DateTime.UtcNow;

        Save();
    }

    private static void Save()
    {
        try
        {
            File.WriteAllText(FilePath, JsonConvert.SerializeObject(Entries, Formatting.Indented));
        }
        catch (Exception e)
        {
            Debug.LogWarning($"[DTASLOI] Couldn't save recent players: {e.Message}");
        }

        Changed?.Invoke();
    }
}

public class FriendsHandler : TabHandlerBase
{
    private const int SharingRow = 0;
    private const int JoinableRow = 1;
    private const int AddRow = 2;
    private const int FirstFriendRow = 3;

    private readonly List<TextMeshPro> rows = new();
    private string opened;
    private bool confirmRemove;
    private int page;
    private float nextRedraw;

    private int PerPage => rows.Count - FirstFriendRow - 1;

    private int Pages => Mathf.Max(1, Mathf.CeilToInt(FriendsClient.Friends.Count / (float)Mathf.Max(1, PerPage)));

    private void Awake()
    {
        foreach (Transform row in transform)
        {
            TextMeshPro label = row.GetComponentInChildren<TextMeshPro>(true);
            if (label == null)
                continue;

            int index = rows.Count;
            rows.Add(label);

            Transform button = row.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "InformationTabButton");
            TabUtils.AddButton(button?.gameObject, () => Press(index));
        }

        FriendsClient.Changed += Redraw;
    }

    private void OnDestroy() => FriendsClient.Changed -= Redraw;

    private void OnEnable()
    {
        opened = null;
        confirmRemove = false;
        Redraw();
    }

    private void Update()
    {
        if (Time.time < nextRedraw)
            return;
        nextRedraw = Time.time + 0.5f;
        Redraw();
    }

    private void Press(int index)
    {
        bool last = index == rows.Count - 1;

        if (opened != null)
        {
            PressDetails(index, last);
            return;
        }

        if (index == SharingRow)
        {
            FriendsClient.SetSharing(!FriendsClient.Sharing);
            return;
        }

        if (index == JoinableRow)
        {
            FriendsClient.SetJoinable(!FriendsClient.Joinable);
            return;
        }

        if (index == AddRow)
        {
            VRRig rig = InformationHandler.ChosenRig;
            FriendsClient.Friend known = rig == null ? null : FriendsClient.Find(rig.Creator.UserId);
            if (rig != null && (known == null || known.state == "received"))
                FriendsClient.Add(rig);
            return;
        }

        if (last)
        {
            page = (page + 1) % Pages;
            Redraw();
            return;
        }

        int entry = page * PerPage + index - FirstFriendRow;
        if (entry < 0 || entry >= FriendsClient.Friends.Count)
            return;

        opened = FriendsClient.Friends[entry].id;
        confirmRemove = false;
        Redraw();
    }

    private void PressDetails(int index, bool last)
    {
        FriendsClient.Friend friend = FriendsClient.Find(opened);

        if (last || friend == null)
        {
            opened = null;
            confirmRemove = false;
            Redraw();
            return;
        }

        if (index == 2)
        {
            if (friend.Mutual && !string.IsNullOrEmpty(friend.room))
                FriendsClient.Join(friend);
            else if (friend.state == "received" && RigFor(friend.id) is { } rig)
                FriendsClient.Add(rig);
            return;
        }

        if (index != 3)
            return;

        if (!confirmRemove)
        {
            confirmRemove = true;
            Redraw();
            return;
        }

        FriendsClient.Remove(friend.id);
        opened = null;
        confirmRemove = false;
        Redraw();
    }

    private void Redraw()
    {
        if (rows.Count < 6)
            return;

        if (opened != null)
            DrawDetails();
        else
            DrawList();
    }

    private void DrawList()
    {
        List<FriendsClient.Friend> friends = FriendsClient.Friends;
        page = Mathf.Clamp(page, 0, Pages - 1);

        rows[SharingRow].text = FriendsClient.Sharing
            ? "Friends sharing: <color=green>On</color>"
            : "Friends sharing: <color=red>Off</color>";
        rows[JoinableRow].text = FriendsClient.Joinable
            ? "Friends can join me: <color=green>On</color>"
            : "Friends can join me: <color=red>Off</color>";
        rows[AddRow].text = AddLine();

        for (int i = 0; i < PerPage; i++)
        {
            int index = page * PerPage + i;
            rows[FirstFriendRow + i].text = index < friends.Count ? ListLine(friends[index]) : "-";
        }

        rows[^1].text = friends.Count == 0 ? "No friends yet" : Pages > 1 ? $"Page {page + 1}/{Pages} >" : "-";
    }

    private static string AddLine()
    {
        if (!FriendsClient.Sharing) return "<color=#AAAAAA>Turn on friends sharing above</color>";
        if (!FriendsClient.Connected)
            return $"<color=#AAAAAA>{FriendsClient.Problem ?? "Connecting to friends..."}</color>";

        VRRig rig = InformationHandler.ChosenRig;
        if (rig == null || rig.Creator == null)
            return "<color=#AAAAAA>Pick a player in Information to add them</color>";

        string name = rig.Creator.SanitizedNickName;
        FriendsClient.Friend known = FriendsClient.Find(rig.Creator.UserId);
        return known?.state switch
        {
            "mutual" => $"<color=#AAAAAA>{name} is your friend</color>",
            "sent" => $"<color=#AAAAAA>Waiting for {name} to add you</color>",
            "received" => $"<color=#5CFFA1>+ Add {name} back</color>",
            _ => $"<color=#5CFFA1>+ Add {name}</color>",
        };
    }

    private void DrawDetails()
    {
        FriendsClient.Friend friend = FriendsClient.Find(opened);
        if (friend == null)
        {
            opened = null;
            DrawList();
            return;
        }

        string action = friend.state switch
        {
            "mutual" when !string.IsNullOrEmpty(friend.room) => "<color=#5CFFA1>> Join their room</color>",
            "received" when RigFor(friend.id) != null => "<color=#5CFFA1>> Add them back</color>",
            "received" => "<color=#AAAAAA>Be in the same room to add them back</color>",
            "sent" => "<color=#AAAAAA>They need to add you back</color>",
            _ => "-",
        };

        string remove = confirmRemove
            ? "<color=red>> Press again to confirm</color>"
            : friend.state == "received" ? "<color=red>> Decline</color>" : "<color=red>> Remove friend</color>";

        string[] lines = [$"<b>{friend.name}</b>", Status(friend), action, remove];
        for (int i = 0; i < rows.Count - 1; i++)
            rows[i].text = i < lines.Length ? lines[i] : "";

        rows[^1].text = "< Back";
    }

    private static string ListLine(FriendsClient.Friend friend) => friend.state switch
    {
        "received" => $"<color=yellow>{friend.name}</color> <color=#AAAAAA>wants to be friends</color>",
        "sent" => $"<color=#AAAAAA>{friend.name} - waiting</color>",
        _ when !friend.online => $"<color=#AAAAAA>{friend.name} offline</color>",
        _ => $"<color=green>{friend.name}</color> <color=#AAAAAA>{Where(friend)}</color>",
    };

    private static string Status(FriendsClient.Friend friend) => friend.state switch
    {
        "received" => "Added you",
        "sent" => "Request sent",
        _ when !friend.online => "<color=#AAAAAA>Offline</color>",
        _ => $"<color=green>Online</color> {Where(friend)}",
    };

    private static string Where(FriendsClient.Friend friend)
    {
        if (friend.hidden)
            return "room hidden";
        if (string.IsNullOrEmpty(friend.room))
            return "not in a room";
        return PhotonNetwork.InRoom && PhotonNetwork.CurrentRoom.Name == friend.room ? "in your room" : $"in {friend.room}";
    }

    private static VRRig RigFor(string userId) =>
        VRRigCache.m_activeRigs?.FirstOrDefault(rig => rig != null && !rig.isLocal && rig.Creator?.UserId == userId);
}