using System.Linq;
using DTASLOI.Console;
using DTASLOI.Core;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace DTASLOI.Patches;

public class NoLeavesPatch : MonoBehaviour
{
    private static string[] objectNames = [];

    public static void Toggle()
    {
        Plugin.NoLeavesOn.Value = !Plugin.NoLeavesOn.Value;
        Plugin.NoLeavesOn.ConfigFile.Save();

        ChangeObjectVisibility(Plugin.NoLeavesOn.Value);

        Notifications.SendNotification(Plugin.NoLeavesOn.Value
            ? "[<color=green>No Leaves</color>] Leaves hidden."
            : "[<color=red>No Leaves</color>] Leaves shown.");
    }

    private void Start()
    {
        DeezData.OnDataReloaded += UpdateObjects;

        if (DeezData.DataLoaded)
            UpdateObjects(DeezData.Data);
    }

    private void OnDestroy() => DeezData.OnDataReloaded -= UpdateObjects;

    private static void UpdateObjects(JObject newData)
    {
        objectNames = ((JArray)newData["cleanUpForestObjectNames"]).Select(token => token.ToString()).ToArray();
        ChangeObjectVisibility(Plugin.NoLeavesOn.Value);
    }

    private static void ChangeObjectVisibility(bool hidden)
    {
        GameObject forest = GameObject.Find("Environment Objects/LocalObjects_Prefab/Forest");

        if (forest == null)
            return;

        foreach (Transform child in forest.transform)
            if (objectNames.Contains(child.gameObject.name))
                child.gameObject.SetActive(!hidden);
    }
}