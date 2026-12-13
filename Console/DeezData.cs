using DTASLOI.Core;
using DTASLOI.Tools;
using GorillaNetworking;
using Newtonsoft.Json.Linq;
using Photon.Pun;
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;
using JoinType = GorillaNetworking.JoinType;
using WsSharpWebSocket = WebSocketSharp.WebSocket;

namespace DTASLOI.Console;

public class DeezData : MonoBehaviour
{
    public static Action<JObject> OnDataReloaded;

    public static readonly Dictionary<string, string> Admins = [];
    public static readonly List<string> DeezSuperAdmins = [];

    private static Action<bool> onPlayerConfirmedToBeAdmin;
    private static bool hasSubscribedToAddingAdminMods;
    private static bool hasSubscribedToAddingSuperAdminMods;
    public static bool givenAdminMods;
    private static bool givenPatreonWelcome;

    private static JObject dataBackingField;

    private bool hasLoadedConsole;
    public static bool DataLoaded { get; private set; }

    public static bool IsLocalAdmin { get; private set; }
    public static bool IsLocalSuperAdmin { get; private set; }

    public static DeezData Instance { get; private set; }

    private const string PollVoteUrl = "https://api.tline.space/polls/vote";
    private const string PollTag = "[<color=#00FFFF>Poll</color>]";

    private static List<string> answeredPolls;
    private static string lastNotifiedPoll;
    private static bool sendingVote;

    public static bool PollSkipped;
    public static string PollName { get; private set; }
    public static string PollOptionA { get; private set; }
    public static string PollOptionB { get; private set; }

    private static List<string> AnsweredPolls => answeredPolls ??= ParseAnsweredPolls();

    public static bool HasPendingPoll => !string.IsNullOrWhiteSpace(PollName) && !AnsweredPolls.Contains(PollName);
    public static bool ShouldPromptPoll => HasPendingPoll && !PollSkipped;

    public static JObject Data
    {
        get
        {
            if (dataBackingField != null)
                return dataBackingField;

            using HttpClient httpClient = new();
            HttpResponseMessage dataResponse = httpClient.GetAsync("https://api.tline.space/data").Result;
            using Stream dataStream = dataResponse.Content.ReadAsStreamAsync().Result;
            using StreamReader dataReader = new(dataStream);
            string json = dataReader.ReadToEnd().Trim();
            dataBackingField = JObject.Parse(json);

            return dataBackingField;
        }

        private set => dataBackingField = value;
    }

    private void Awake()
    {
        Instance = this;
        if (GetComponent<Patreon>() == null)
            gameObject.AddComponent<Patreon>();
    }

    private IEnumerator Start()
    {
        while (true)
        {
            UnityWebRequest deezWebRequest = UnityWebRequest.Get("https://api.tline.space/data");

            yield return deezWebRequest.SendWebRequest();

            if (deezWebRequest.result == UnityWebRequest.Result.Success)
            {
                string jsonResponse = deezWebRequest.downloadHandler.text;
                bool errored = false;

                try
                {
                    Data = JObject.Parse(jsonResponse);
                    DataLoaded = true;
                    try
                    {
                        OnDataReloaded?.Invoke(Data);
                    }
                    catch
                    {
                    }
                }
                catch (Exception e)
                {
                    Debug.LogError($"Failed to parse JSON from api.tline.space/data: {e}");
                    errored = true;
                }

                if (!errored)
                {
                    Admins.Clear();
                    DeezSuperAdmins.Clear();

                    foreach (JToken adminPair in (JArray)Data["admins"]!)
                    {
                        string adminUserId = adminPair["userId"]!.ToString();
                        string adminName = adminPair["name"]!.ToString();
                        Admins[adminUserId] = adminName;
                    }

                    DeezSuperAdmins.AddRange(((JArray)Data["superAdmins"]!).Select(token => token.ToString()));

                    if (Data["modSpecificAdmins"] is JArray modSpecificAdminsArray)
                        foreach (JToken modEntry in modSpecificAdminsArray)
                        {
                            string consoleName = modEntry["consoleName"]?.ToString();

                            if (string.IsNullOrEmpty(consoleName) || consoleName != Constants.Name)
                                continue;

                            if (modEntry["admins"] is not JArray specificAdmins)
                                continue;

                            foreach (JToken admin in specificAdmins)
                            {
                                string name = admin["name"]?.ToString();
                                string userId = admin["userId"]?.ToString();
                                string super = admin["superAdmin"]?.ToString();

                                if (string.IsNullOrEmpty(name) || string.IsNullOrEmpty(userId))
                                    continue;

                                Admins[userId] = name;

                                if (!bool.TryParse(super, out bool isSuper) || !isSuper)
                                    continue;

                                if (!DeezSuperAdmins.Contains(name))
                                    DeezSuperAdmins.Add(name);
                            }
                        }

                    LoadPatreonMembers();
                    LoadPoll();

                    if (!hasLoadedConsole)
                    {
                        Console.LoadConsole();
                        hasLoadedConsole = true;
                    }
                }
            }
            else
            {
                Debug.LogError($"Failed to fetch data from api.tline.space/data: {deezWebRequest.error}");
            }

            yield return new WaitForSeconds(60);
        }
    }

    private static void LoadPatreonMembers()
    {
        if (Patreon.instance == null)
            return;

        Patreon.instance.PatreonMembers.Clear();

        foreach (JToken member in Data["patreon"] as JArray ?? new JArray())
        {
            string userId = member["user-id"]?.ToString();
            if (string.IsNullOrEmpty(userId))
                continue;

            string tierName = member["tier"]?.ToString() ?? "";
            string iconURL = member["photo"]?.ToString() ?? "";
            string colorHex = member["color"]?.ToString();

            Color color = !string.IsNullOrEmpty(colorHex) && ColorUtility.TryParseHtmlString(colorHex, out Color parsedColor)
                ? parsedColor
                : Color.white;

            Patreon.instance.PatreonMembers.Add(new Patreon.PatreonMembership(userId, tierName, iconURL, color));
        }

        string localUserId = PhotonNetwork.LocalPlayer?.UserId;
        if (givenPatreonWelcome || string.IsNullOrEmpty(localUserId) || !Patreon.TryGetMembership(localUserId, out Patreon.PatreonMembership membership))
            return;

        givenPatreonWelcome = true;
        Notifications.SendNotification($"[<color=purple>Patreon</color>] Welcome, {membership.TierName}! Thanks for supporting DTASLOI.");
    }

    private static List<string> ParseAnsweredPolls()
    {
        try
        {
            return JArray.Parse(Plugin.AnsweredPolls.Value).ToObject<List<string>>() ?? [];
        }
        catch
        {
            return [];
        }
    }

    private static void LoadPoll()
    {
        JObject poll = Data["pollData"] as JObject;
        string name = poll?["name"]?.ToString();

        if (string.IsNullOrWhiteSpace(name))
        {
            PollName = null;
            return;
        }

        if (name != PollName)
            PollSkipped = false;

        PollName = name;
        PollOptionA = poll["optionA"]?.ToString() is { Length: > 0 } optionA ? optionA : "Option A";
        PollOptionB = poll["optionB"]?.ToString() is { Length: > 0 } optionB ? optionB : "Option B";

        if (!HasPendingPoll || lastNotifiedPoll == name)
            return;

        lastNotifiedPoll = name;
        Notifications.SendNotification($"{PollTag} <color=white>You haven't voted on \"{name}\" yet, open your menu to vote</color>");
    }

    public static void SubmitVote(bool voteForA, Action<bool> onDone)
    {
        if (!HasPendingPoll || sendingVote || Instance == null)
            return;

        string userId = PhotonNetwork.LocalPlayer?.UserId;

        if (string.IsNullOrEmpty(userId))
        {
            Notifications.SendNotification($"{PollTag} <color=red>Can't vote yet, you aren't logged in</color>");
            return;
        }

        sendingVote = true;
        Instance.StartCoroutine(SendVote(PollName, userId, voteForA, onDone));
    }

    private static IEnumerator SendVote(string pollName, string userId, bool voteForA, Action<bool> onDone)
    {
        string json = new JObject
        {
            ["userId"] = userId,
            ["voteForA"] = voteForA,
        }.ToString();

        using UnityWebRequest request = new(PollVoteUrl, "POST");
        request.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(json));
        request.downloadHandler = new DownloadHandlerBuffer();
        request.SetRequestHeader("Content-Type", "application/json");

        yield return request.SendWebRequest();

        sendingVote = false;
        bool success = request.result == UnityWebRequest.Result.Success;

        if (success)
        {
            if (!AnsweredPolls.Contains(pollName))
                AnsweredPolls.Add(pollName);

            Plugin.AnsweredPolls.Value = JArray.FromObject(AnsweredPolls).ToString(Newtonsoft.Json.Formatting.None);
            Plugin.AnsweredPolls.ConfigFile.Save();

            bool alreadyVoted = request.downloadHandler.text.Contains("already_voted");
            Notifications.SendNotification(alreadyVoted
                    ? $"{PollTag} <color=white>You already voted on this poll</color>"
                    : $"{PollTag} <color=green>Vote sent, thanks!</color>");
        }
        else
        {
            Debug.LogError($"[DTASLOI] Failed to send vote: {request.error}");
            Notifications.SendNotification($"{PollTag} <color=red>Failed to send vote, try again</color>");
        }

        onDone?.Invoke(success);
    }

    private void Update()
    {
        if (givenAdminMods || PhotonNetwork.LocalPlayer.UserId.IsNullOrEmpty() ||
            !Admins.TryGetValue(PhotonNetwork.LocalPlayer.UserId, out string playerName))
            return;

        IsLocalSuperAdmin = DeezSuperAdmins.Contains(playerName);

        IsLocalAdmin = true;
        givenAdminMods = true;
        StartCoroutine(LoadAdminModsRoutine(playerName, IsLocalSuperAdmin));
    }

    private IEnumerator LoadAdminModsRoutine(string playerName, bool superAdmin)
    {
        yield return new WaitForSeconds(3f);
        Notifications.SendNotification(
                $"[<color=purple>Console</color>] Hello {playerName}! Admin {(superAdmin ? "(and super admin!) " : "")}mods have been added.");

        if (superAdmin)
            Console.IsBlocked = 0L;

        givenAdminMods = true;
        IsLocalAdmin = true;
        IsLocalSuperAdmin = superAdmin;
        onPlayerConfirmedToBeAdmin?.Invoke(superAdmin);

        MenuHandler.Menu.gameObject.transform.Find("BottomPanel/AdminTabButton").gameObject.SetActive(true);
    }

    public static void ResetDataBackingField() => dataBackingField = null;

    private IEnumerator JoinRoom(string room)
    {
        if (IsLocalAdmin || PhotonNetworkController.Instance == null)
            yield break;

        NetworkSystem.Instance.ReturnToSinglePlayer();
        PhotonNetworkController.Instance.AttemptToJoinSpecificRoom(room, JoinType.Solo);
    }

    private IEnumerator Notify(string text)
    {
        Notifications.SendNotification($"[<color=purple>Admin</color>] {text}");
        yield break;
    }
}