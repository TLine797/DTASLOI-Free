using DTASLOI.Core;
using UnityEngine;

namespace DTASLOI.TabHandlers;

public class VoiceHandler : TabHandlerBase
{
    private static readonly (string Button, string Mode)[] Modes =
    [
        ("PTT", VoiceState.PushToTalk),
        ("OM", VoiceState.OpenMic),
        ("PTM", VoiceState.PushToMute),
    ];

    private void Start()
    {
        VoiceState.Refresh();

        TabUtils.AddButton(transform, "vc", () =>
        {
            VoiceState.ToggleEnabled();
            Refresh();
        });

        foreach ((string button, string mode) in Modes)
            TabUtils.AddButton(transform, button, () =>
            {
                VoiceState.SetMode(mode);
                Refresh();
            });

        Refresh();
    }

    private void Refresh()
    {
        TabUtils.SetToggleLabel(transform, "vc", VoiceState.Enabled, "Voice Chat", "Muted");

        foreach ((string button, string mode) in Modes)
        {
            TabUtils.SetVisible(transform, button, VoiceState.Enabled);
            TabUtils.SetColour(transform, button, VoiceState.Mode == mode ? Color.green : Color.gray);
        }
    }
}
