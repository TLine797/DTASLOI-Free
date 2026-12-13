using DTASLOI.Core;
using TMPro;
using UnityEngine.XR.Interaction.Toolkit;

namespace DTASLOI.TabHandlers;

public class TurnHandler : TabHandlerBase
{
    private int turnSpeed;
    private TextMeshPro speedLabel;

    private void Start()
    {
        turnSpeed = GorillaSnapTurn.CachedSnapTurnRef.turnFactor;
        speedLabel = transform.GetChild(0).GetChild(2).GetComponent<TextMeshPro>();

        TabUtils.AddButton(transform.GetChild(0).GetChild(0).gameObject, () => SetTurnSpeed(turnSpeed + 1));
        TabUtils.AddButton(transform.GetChild(0).GetChild(1).gameObject, () => SetTurnSpeed(turnSpeed - 1));
        TabUtils.AddButton(transform, "ReportToxicity", () => GorillaSnapTurn.UpdateAndSaveTurnType("SMOOTH"));
        TabUtils.AddButton(transform, "ReportHateSpeech", () => GorillaSnapTurn.UpdateAndSaveTurnType("SNAP"));
        TabUtils.AddButton(transform, "MuteOrUnmute", () => GorillaSnapTurn.UpdateAndSaveTurnType("NONE"));

        speedLabel.text = turnSpeed.ToString();
    }

    private void SetTurnSpeed(int speed)
    {
        turnSpeed = (speed + 10) % 10;
        GorillaSnapTurn.UpdateAndSaveTurnFactor(turnSpeed);
        speedLabel.text = turnSpeed.ToString();
    }
}
