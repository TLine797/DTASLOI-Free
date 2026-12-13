using System.Diagnostics;
using System.IO;
using System.Linq;
using BepInEx;
using BepInEx.Configuration;
using DTASLOI.Core;
using UnityEngine;

namespace DTASLOI.TabHandlers;

public class GeneralHandler : TabHandlerBase
{
    private const string RestartScript = """
                                         @echo off
                                         title Restart Gorilla Tag
                                         color 0D

                                         echo Your game is restarting, please wait...
                                         echo.

                                         :WAIT_LOOP
                                         tasklist /FI "IMAGENAME eq Gorilla Tag.exe" | find /I "Gorilla Tag.exe" >nul
                                         if %ERRORLEVEL%==0 (
                                             timeout /t 1 >nul
                                             goto WAIT_LOOP
                                         )

                                         start steam://run/1533390
                                         exit
                                         """;

    private void Start()
    {
        AddToggle("notificationsToggle", Plugin.NotificationsOn, "Notifications");
        AddToggle("joinNotifToggle", Plugin.JoinNotifsOn, "Join Alerts");
        AddToggle("cheaterNotifToggle", Plugin.CheaterNotifsOn, "Cheater Alerts");
        AddToggle("nametagToggle", Plugin.NametagsOn, "Nametags", UpdateNametags);
        TabUtils.AddButton(transform, "restartgameButton", RestartGame);
        TabUtils.AddButton(transform, "menuButtonPicker", NextMenuButton);
        ShowMenuButton();
    }

    private void NextMenuButton()
    {
        ButtonType[] buttons = (ButtonType[])System.Enum.GetValues(typeof(ButtonType));
        int next = (System.Array.IndexOf(buttons, Plugin.MenuOpenButton.Value) + 1) % buttons.Length;
        Plugin.MenuOpenButton.Value = buttons[next];
        Plugin.MenuOpenButton.ConfigFile.Save();
        ShowMenuButton();
    }

    private void ShowMenuButton()
    {
        string name = Plugin.MenuOpenButton.Value switch
        {
            ButtonType.RightSecondary => "Right B",
            ButtonType.LeftPrimary => "Left X",
            ButtonType.RightPrimary => "Right A",
            _ => "Left Y",
        };

        TabUtils.Relabel(transform, "menuButtonPicker", $"Menu Button: {name}");
        TabUtils.SetColour(transform, "menuButtonPicker", Color.white);
    }

    private void AddToggle(string button, ConfigEntry<bool> setting, string onText, System.Action onChanged = null)
    {
        TabUtils.SetToggleLabel(transform, button, setting.Value, onText, "Disabled");
        TabUtils.AddButton(transform, button, () =>
        {
            setting.Value = !setting.Value;
            setting.ConfigFile.Save();
            TabUtils.SetToggleLabel(transform, button, setting.Value, onText, "Disabled");
            onChanged?.Invoke();
        });
    }

    private static void UpdateNametags()
    {
        foreach (VRRig rig in VRRigCache.rigsInUse.Values.Select(c => c.vrrig))
        {
            if (rig == null)
                continue;

            NametagHandler nametag = rig.GetComponent<NametagHandler>();
            if (nametag != null)
                nametag.enabled = Plugin.NametagsOn.Value;
            else if (Plugin.NametagsOn.Value)
                rig.gameObject.AddComponent<NametagHandler>();
        }
    }

    private static void RestartGame()
    {
        string path = Path.Combine(Paths.BepInExRootPath, "RestartScript.bat");
        File.WriteAllText(path, RestartScript);
        Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        Application.Quit();
    }
}
