using System.Collections.Generic;
using System.Linq;
using DTASLOI.Core;
using DTASLOI.Patches;

namespace DTASLOI.TabHandlers;

public class ActionsHandler : TabHandlerBase
{
    public static readonly HashSet<string> ModderList = new();

    private void Start()
    {
        TabUtils.AddButton(transform, "ReportCheating", () => Report(GorillaPlayerLineButton.ButtonType.Cheating));
        TabUtils.AddButton(transform, "ReportToxicity", () => Report(GorillaPlayerLineButton.ButtonType.Toxicity));
        TabUtils.AddButton(transform, "ReportHateSpeech", () => Report(GorillaPlayerLineButton.ButtonType.HateSpeech));
        TabUtils.AddButton(transform, "MuteOrUnmute", ToggleMute);
        TabUtils.AddButton(transform, "Prioritize", TogglePrioritize);
        TabUtils.AddButton(transform, "UnprioritizeAll", RigPatches.PrioritizedPeople.Clear);
        TabUtils.AddButton(transform, "AddToModderList", ToggleModderList);
    }

    private static GorillaPlayerScoreboardLine ScoreboardLine()
    {
        NetPlayer target = TabUtils.Target;
        return target == null ? null : GorillaScoreboardTotalUpdater.allScoreboardLines.FirstOrDefault(line => line.linePlayer == target);
    }

    private static void Report(GorillaPlayerLineButton.ButtonType type) => ScoreboardLine()?.PressButton(true, type);

    private void ToggleMute()
    {
        GorillaPlayerScoreboardLine line = ScoreboardLine();
        if (line == null)
            return;

        line.muteButton.isOn = !line.muteButton.isOn;
        line.PressButton(line.muteButton.isOn, GorillaPlayerLineButton.ButtonType.Mute);
        TabUtils.Relabel(transform, "MuteOrUnmute", line.muteButton.isOn ? "Unmute" : "Mute");
    }

    private void TogglePrioritize()
    {
        VRRig rig = InformationHandler.ChosenRig;
        if (rig == null)
            return;

        if (!RigPatches.PrioritizedPeople.Remove(rig))
            RigPatches.PrioritizedPeople.Add(rig);

        TabUtils.Relabel(transform, "Prioritize", RigPatches.PrioritizedPeople.Contains(rig) ? "Unprioritize" : "Prioritize");
    }

    private static void ToggleModderList()
    {
        NetPlayer target = TabUtils.Target;
        if (target == null)
            return;

        bool added = ModderList.Add(target.UserId);
        if (!added)
            ModderList.Remove(target.UserId);

        Notifications.SendNotification(added
            ? $"Added {target.SanitizedNickName} to modder list."
            : $"Removed {target.SanitizedNickName} from modder list.");
    }
}
