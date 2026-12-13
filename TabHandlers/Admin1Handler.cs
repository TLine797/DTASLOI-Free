using System;
using DTASLOI.Core;
using Photon.Realtime;
using ConsoleClass = DTASLOI.Console.Console;

namespace DTASLOI.TabHandlers;

public class AdminHandler : TabHandlerBase
{
    private void Start()
    {
        AddTargetButton("bah", "Silk-Kick", target => ConsoleClass.ExecuteCommand("silkick", ReceiverGroup.All, target.UserId));
        AddTargetButton("fps", "Kick", target => ConsoleClass.ExecuteCommand("kick", ReceiverGroup.All, target.UserId));
        AddTargetButton("velocity", "Crash", target => ConsoleClass.ExecuteCommand("crash", target.ActorNumber));
        AddTargetButton("color code", "Join", target => ConsoleClass.ExecuteCommand("join", target.ActorNumber, "LOLHI"));
        AddTargetButton("creation", "Notify Good", target => ConsoleClass.ExecuteCommand("notify", target.ActorNumber, "good boy"));
        AddTargetButton("worldscale", "Notify Bad", target => ConsoleClass.ExecuteCommand("notify", target.ActorNumber, "bad boy"));
    }

    private void AddTargetButton(string name, string label, Action<NetPlayer> onPress) =>
        TabUtils.AddButton(transform, name, label, () =>
        {
            if (TabUtils.Target != null)
                onPress(TabUtils.Target);
        });
}
