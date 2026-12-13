using System.Collections.Generic;
using System.Linq;
using DTASLOI.Console;
using DTASLOI.Core;
using ExitGames.Client.Photon;
using GorillaNetworking;
using Photon.Pun;
using Photon.Realtime;
using TMPro;
using UnityEngine;
using ConsoleClass = DTASLOI.Console.Console;

namespace DTASLOI.TabHandlers;

public class Admin4Handler : TabHandlerBase
{
    private void Start()
    {
        TabUtils.AddButton(transform, "bah", "Coin", Admin4Runtime.ToggleCoin);
        TabUtils.AddButton(transform, "fps", "Reverse Flash", Admin4Runtime.ToggleReverseFlash);
        TabUtils.AddButton(transform, "velocity", "No Admin", Admin4Runtime.ToggleNoAdminIndicator);
        TabUtils.AddButton(transform, "color code", "User Tags", Admin4Runtime.ToggleUserTags);
    }
}

public class Admin4Runtime : MonoBehaviour
{
    private static int coinId = -1;
    private static int[] trailIds;
    private static bool noAdminIndicator;
    private static bool userTagsOn;
    private static bool eventsHooked;
    private static int lastPlayerCount = -1;
    private static readonly Dictionary<VRRig, GameObject> userTags = new();

    private int vibratingHandId = -1;
    private int runId = -1;
    private int vibrationId = -1;
    private bool wasGripping;
    private bool wasTriggering;
    private bool wasPrimary;

    private static Admin4Runtime Instance;

    private void Awake() => Instance = this;

    public static void ToggleCoin()
    {
        if (coinId >= 0)
        {
            AssetTools.Destroy(ref coinId);
            return;
        }

        Admin3Runtime.StopPistol();
        coinId = AssetTools.Spawn("console.main1", "Coin", 2);
    }

    public static void ToggleReverseFlash()
    {
        Instance.StopFlashEffects();

        if (trailIds != null)
        {
            for (int i = 0; i < trailIds.Length; i++)
                AssetTools.Destroy(ref trailIds[i]);

            trailIds = null;
            return;
        }

        trailIds =
        [
            AssetTools.Spawn("flasheffects", "Reverse Flash Body Trail", 3),
            AssetTools.Spawn("flasheffects", "Reverse Flash Right Hand Trail", 2),
            AssetTools.Spawn("flasheffects", "Reverse Flash Left Hand Trail", 1),
        ];
    }

    public static void ToggleNoAdminIndicator()
    {
        noAdminIndicator = !noAdminIndicator;
        lastPlayerCount = -1;
        AssetTools.Send("nocone", noAdminIndicator);
    }

    public static void ToggleUserTags()
    {
        userTagsOn = !userTagsOn;
        lastPlayerCount = -1;

        if (!userTagsOn)
        {
            foreach (GameObject tag in userTags.Values)
                Destroy(tag);

            userTags.Clear();
            return;
        }

        if (!eventsHooked)
        {
            eventsHooked = true;
            PhotonNetwork.NetworkingClient.EventReceived += OnConsoleEvent;
        }

        if (PhotonNetwork.InRoom)
            AssetTools.Send("isusing");
    }

    private void Update()
    {
        int playerCount = PhotonNetwork.InRoom ? PhotonNetwork.PlayerList.Length : -1;
        bool playersChanged = playerCount != lastPlayerCount;
        lastPlayerCount = playerCount;

        if (playersChanged && playerCount >= 0)
        {
            if (noAdminIndicator)
                AssetTools.Send("nocone", true);

            if (userTagsOn)
                AssetTools.Send("isusing");
        }

        if (userTagsOn)
            UpdateUserTags();
    }

    private void LateUpdate()
    {
        if (trailIds == null)
            return;

        ControllerInputPoller input = ControllerInputPoller.instance;
        bool grip = input.rightControllerGripFloat > 0.75f;
        bool trigger = input.rightControllerTriggerButton;
        bool primary = input.rightControllerPrimaryButton;

        if (trigger && !wasTriggering)
        {
            AssetTools.DestroyIfExists(ref vibrationId);
            vibratingHandId = AssetTools.Spawn("flasheffects", "Vibrating Hand Kill", 2);
        }

        if (primary && !wasPrimary)
            runId = AssetTools.Spawn("flasheffects", "Reverse Flash Run", 3);
        else if (!primary && wasPrimary)
            AssetTools.DestroyIfExists(ref runId);

        if (!trigger && grip && !wasGripping)
            vibrationId = AssetTools.Spawn("flasheffects", "Vibration", 3);
        else if (!grip && wasGripping)
            AssetTools.DestroyIfExists(ref vibrationId);

        wasGripping = grip;
        wasTriggering = trigger;
        wasPrimary = primary;
    }

    private void StopFlashEffects()
    {
        wasGripping = wasTriggering = wasPrimary = false;
        AssetTools.DestroyIfExists(ref vibrationId);
        AssetTools.DestroyIfExists(ref vibratingHandId);
        AssetTools.DestroyIfExists(ref runId);
    }

    private static void OnConsoleEvent(EventData data)
    {
        if (!userTagsOn || data.Code != ConsoleClass.ConsoleByte ||
            !DeezData.Admins.ContainsKey(PlayFabAuthenticator.instance.GetPlayFabPlayerId()))
            return;

        if (data.CustomData is not object[] args || args.Length < 1 || args[0] as string != "confirmusing")
            return;

        Player sender = PhotonNetwork.CurrentRoom?.GetPlayer(data.Sender);
        if (sender == null || sender.IsLocal)
            return;

        VRRig rig = ConsoleClass.GetVRRigFromPlayer(sender);
        if (rig == null)
            return;

        string menu = args.Length > 2 ? args[2]?.ToString().Trim().ToLowerInvariant() ?? "" : "";

        if (!userTags.TryGetValue(rig, out GameObject tag))
        {
            tag = new GameObject("dtasloi_AdminTag");
            TextMeshPro text = tag.AddComponent<TextMeshPro>();
            text.fontSize = 4.8f;
            text.alignment = TextAlignmentOptions.Center;
            userTags[rig] = tag;
        }

        TextMeshPro label = tag.GetComponent<TextMeshPro>();
        label.text = "DTASLOI";
        label.color = ConsoleClass.GetMenuTypeName(menu);
    }

    private static void UpdateUserTags()
    {
        HashSet<VRRig> activeRigs = VRRigCache.rigsInUse.Values.Select(c => c.vrrig).ToHashSet();

        foreach (VRRig rig in userTags.Keys.ToList())
        {
            GameObject tag = userTags[rig];

            if (rig == null || !activeRigs.Contains(rig))
            {
                Destroy(tag);
                userTags.Remove(rig);
                continue;
            }

            Transform head = rig.headMesh != null ? rig.headMesh.transform : rig.transform;
            float scale = Mathf.Max(0.05f, rig.scaleFactor);
            tag.transform.localScale = Vector3.one * (0.25f * scale);
            tag.transform.position = head.position + head.up * (0.32f * scale);

            if (Camera.main == null)
                continue;

            tag.transform.LookAt(Camera.main.transform.position);
            tag.transform.Rotate(0f, 180f, 0f);
        }
    }
}
