using DTASLOI.Core;
using UnityEngine;

namespace DTASLOI.TabHandlers;

public static class ThemeHandler
{
    private static readonly (Color32 Main, Color32 Secondary)[] Themes =
    [
        (new Color32(255, 165, 0, 255), new Color32(231, 152, 62, 255)),
        (new Color32(52, 0, 137, 255), new Color32(25, 13, 77, 255)),
        (new Color32(0, 124, 255, 255), new Color32(0, 61, 127, 255)),
        (new Color32(255, 105, 180, 255), new Color32(207, 117, 205, 255)),
        (new Color32(0, 255, 0, 255), new Color32(119, 207, 116, 255)),
        (new Color32(204, 20, 40, 255), new Color32(18, 122, 58, 255)),
    ];

    private static (Color32 Main, Color32 Secondary) Current => Themes[Mathf.Clamp(Plugin.ThemeIndex.Value, 0, Themes.Length - 1)];

    public static Color MainColour => Current.Main;

    public static Color SecondaryColour => Current.Secondary;

    public static void SetupButton(Transform settingsButtons) =>
        TabUtils.AddButton(settingsButtons, "ThemeButton", () =>
        {
            Plugin.ThemeIndex.Value = (Plugin.ThemeIndex.Value + 1) % Themes.Length;
            Plugin.ThemeIndex.ConfigFile.Save();
            ApplyTheme();
        });

    public static void ApplyTheme()
    {
        if (MenuHandler.Menu == null)
            return;

        (Color32 main, Color32 secondary) = Current;

        foreach (Renderer renderer in MenuHandler.Menu.GetComponentsInChildren<Renderer>(true))
        {
            ThemeSlot slot = renderer.GetComponent<ThemeSlot>() ?? renderer.gameObject.AddComponent<ThemeSlot>();
            slot.IsSecondary ??= renderer.sharedMaterial != null && renderer.sharedMaterial.name.Contains("Secondary");

            foreach (Material material in renderer.materials)
                if (material.HasProperty("_BaseColor"))
                    material.SetColor("_BaseColor", slot.IsSecondary.Value ? secondary : main);
        }
    }

    private class ThemeSlot : MonoBehaviour
    {
        public bool? IsSecondary;
    }
}
