using System;
using System.Linq;
using DTASLOI.Tools;
using TMPro;

namespace DTASLOI.TabHandlers;

public class ModsHandler : TabHandlerBase
{
    private static readonly string[] HiddenProperties = ["platform", "mothershipId", "gtfcExpirationTime"];

    private TextMeshPro playerName;
    private TextMeshPro installedMods;

    private void Start()
    {
        playerName = transform.GetChild(0).GetComponent<TextMeshPro>();
        installedMods = transform.GetChild(1).GetComponent<TextMeshPro>();
        Refresh();
    }

    private void OnEnable()
    {
        if (playerName != null)
            Refresh();
    }

    private void Refresh()
    {
        VRRig rig = InformationHandler.ChosenRig;
        if (rig == null)
        {
            playerName.text = "No player selected";
            installedMods.text = "-";
            return;
        }

        bool isDev = Plugin.DTASLOIDevsPIDs.Contains(rig.Creator.UserId);
        playerName.text = rig.Creator.SanitizedNickName + (isDev ? " : Dev" : "");

        string[] mods = rig.GetPlayerMods()
            .Where(mod => !HiddenProperties.Any(hidden => mod.Contains(hidden, StringComparison.OrdinalIgnoreCase)))
            .ToArray();
        installedMods.text = mods.Length > 0 ? string.Join("\n", mods) : "No mods detected";
    }
}
