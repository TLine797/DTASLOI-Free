using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace DTASLOI.TabHandlers;

public class ButtonsHandler : TabHandlerBase
{
    private static readonly string[] Poses = ["hand", "all", "grip", "gripthumb", "griptrigger", "thumb", "trigger", "triggerthumb"];

    private readonly Dictionary<string, GameObject> poses = new();
    private TextMeshPro playerName;

    private void Awake()
    {
        playerName = transform.GetChild(0).GetComponent<TextMeshPro>();
        Transform container = transform.Find("buttons") ?? (transform.childCount > 1 ? transform.GetChild(1) : null);
        if (container == null)
            return;

        foreach (string pose in Poses)
        {
            poses[pose] = container.Find(pose)?.gameObject;
            poses[pose + "right"] = container.Find(pose + "right")?.gameObject;
        }
    }

    private void Update()
    {
        VRRig rig = InformationHandler.ChosenRig;
        playerName.text = rig != null ? rig.Creator.SanitizedNickName : "No player selected";

        ShowPose("", rig == null ? null : PoseFor(rig.leftThumb, rig.leftIndex, rig.leftMiddle));
        ShowPose("right", rig == null ? null : PoseFor(rig.rightThumb, rig.rightIndex, rig.rightMiddle));
    }

    private static string PoseFor(VRMapThumb thumb, VRMapIndex index, VRMapMiddle middle)
    {
        bool thumbDown = thumb != null && thumb.calcT > 0.5f;
        bool triggerDown = index != null && index.calcT > 0.5f;
        bool gripDown = middle != null && middle.calcT > 0.5f;

        return (thumbDown, triggerDown, gripDown) switch
        {
            (true, true, true) => "all",
            (true, false, true) => "gripthumb",
            (false, true, true) => "griptrigger",
            (true, true, false) => "triggerthumb",
            (false, false, true) => "grip",
            (false, true, false) => "trigger",
            (true, false, false) => "thumb",
            _ => "hand",
        };
    }

    private void ShowPose(string side, string active)
    {
        foreach (string pose in Poses)
        {
            GameObject obj = poses.GetValueOrDefault(pose + side);
            if (obj != null && obj.activeSelf != (pose == active))
                obj.SetActive(pose == active);
        }
    }
}
