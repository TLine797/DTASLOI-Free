using System;
using System.Collections.Generic;
using DTASLOI.Core;
using Photon.Realtime;
using ConsoleClass = DTASLOI.Console.Console;

namespace DTASLOI.TabHandlers;

public class Admin2Handler : TabHandlerBase
{
    private static readonly (string Name, Func<ControllerInputPoller, float> Read)[] StreamedInputs =
    [
        ("lGrip", input => input.leftControllerGripFloat),
        ("rGrip", input => input.rightControllerGripFloat),
        ("lIndex", input => input.leftControllerIndexFloat),
        ("rIndex", input => input.rightControllerIndexFloat),
        ("lPrimary", input => input.leftControllerPrimaryButtonTouch ? 1f : 0f),
        ("lSecondary", input => input.leftControllerSecondaryButtonTouch ? 1f : 0f),
        ("rPrimary", input => input.rightControllerPrimaryButtonTouch ? 1f : 0f),
        ("rSecondary", input => input.rightControllerSecondaryButtonTouch ? 1f : 0f),
    ];

    private readonly Dictionary<string, float> lastSent = new();
    private int controllerTarget = -1;
    private int joystickTarget = -1;

    private void Start()
    {
        TabUtils.AddButton(transform, "platform", "Strike", () =>
        {
            if (InformationHandler.ChosenRig != null)
                ConsoleClass.ExecuteCommand("strike", ReceiverGroup.All, InformationHandler.ChosenRig.transform.position);
        });

        TabUtils.AddButton(transform, "fps", "Cosmetic-Set", () =>
            ConsoleClass.ExecuteCommand("cosmetic-set", ReceiverGroup.All, new[] { "LBAAK.", "LBADE." }));

        TabUtils.AddButton(transform, "velocity", "Controller Stream", () =>
        {
            if (TabUtils.Target != null)
                controllerTarget = controllerTarget >= 0 ? -1 : TabUtils.Target.ActorNumber;
        });

        TabUtils.AddButton(transform, "color code", "Joystick Stream", () =>
        {
            if (TabUtils.Target != null)
                joystickTarget = joystickTarget >= 0 ? -1 : TabUtils.Target.ActorNumber;
        });
    }

    private void Update()
    {
        ControllerInputPoller input = ControllerInputPoller.instance;
        if (input == null)
            return;

        if (controllerTarget >= 0)
        {
            foreach ((string name, Func<ControllerInputPoller, float> read) in StreamedInputs)
            {
                float value = read(input);
                if (lastSent.GetValueOrDefault(name) == value)
                    continue;

                lastSent[name] = value;
                ConsoleClass.ExecuteCommand("controller", controllerTarget, name, value, 0.10f);
            }
        }

        if (joystickTarget >= 0)
        {
            float x = input.leftControllerPrimary2DAxis.x;
            if (Math.Abs(x) > 0.75f)
                ConsoleClass.ExecuteCommand("controller", joystickTarget, "rJoyX", Math.Sign(x) * 1f, 0.10f);
        }
    }
}
