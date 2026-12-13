using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using DTASLOI.Console;
using DTASLOI.Patches;
using DTASLOI.TabHandlers;
using DTASLOI.Tools;
using TMPro;
using UnityEngine;

namespace DTASLOI.Core;

public class MenuHandler : MonoBehaviour
{
    public static Vector3 TargetMenuScale = Vector3.one * 15f;
    public static GameObject Menu;

    private static readonly string[] TabsWithoutGroup = ["Media", "Room", "Time"];

    private static List<Transform> tabs = new();
    private static List<Transform> buttonGroups = new();
    private static Transform poll;

    public bool IsMenuOpen;
    private bool wasPressed;

    private IEnumerator Start()
    {
        if (Menu != null)
            yield break;

        float start = Time.time;
        while ((Plugin.DTASLOIBundle == null || DTASLOIUtils.RealLeftController == null) && Time.time - start < 2f)
            yield return null;

        GameObject prefab = Plugin.DTASLOIBundle?.LoadAsset<GameObject>("assets/dtasloi free/menu.prefab");
        if (prefab == null)
        {
            Debug.LogError("[MenuHandler] Menu prefab not found in asset bundle.");
            yield break;
        }

        Menu = DTASLOIUtils.RealLeftController != null ? Instantiate(prefab, DTASLOIUtils.RealLeftController) : Instantiate(prefab);
        Destroy(prefab);

        Menu.name = "Menu";
        Menu.transform.localPosition = new Vector3(0.25f, 0f, 0.05f);
        Menu.transform.localRotation = Quaternion.Euler(300f, 0f, 180f);
        Menu.transform.localScale = Vector3.zero;
        Menu.SetActive(false);
        Plugin.Instance.MainColour = Menu.GetComponent<Renderer>().material.color;

        PerformShaderManagement(Menu);
        ThemeHandler.SetupButton(Menu.transform.Find("SidePanelGroups/SettingsButtons"));
        AddNoLeavesButton(Menu.transform.Find("SidePanelGroups/SettingsButtons"));
        AddPollPanel(Menu.transform);
        ThemeHandler.ApplyTheme();

        if (Plugin.AcceptedTOS.Value)
        {
            ShowMainPanels();
            yield break;
        }

        SetPanelsVisible(false);
        Transform tos = Menu.transform.Find("TOS");
        tos.gameObject.SetActive(true);

        TabUtils.AddButton(tos.GetChild(0).gameObject, () =>
        {
            Plugin.AcceptedTOS.Value = true;
            Plugin.AcceptedTOS.ConfigFile.Save();
            ShowMainPanels();
        });
        TabUtils.AddButton(tos.GetChild(1).gameObject, Plugin.DeleteFile);
    }

    private static void SetPanelsVisible(bool visible)
    {
        Menu.transform.Find("BottomPanel").gameObject.SetActive(visible);
        Menu.transform.Find("SidePanelGroups").gameObject.SetActive(visible);
        Menu.transform.Find("SidePanelModel")?.gameObject.SetActive(visible);
    }

    private static void ShowMainPanels()
    {
        Menu.transform.Find("TOS").gameObject.SetActive(false);
        SetPanelsVisible(true);
        SetUpTabs();
    }

    private void Update()
    {
        ControllerInputPoller input = ControllerInputPoller.instance;
        if (input == null)
            return;

        bool pressed = Plugin.MenuOpenButton.Value switch
        {
            ButtonType.RightSecondary => input.rightControllerSecondaryButton,
            ButtonType.LeftPrimary => input.leftControllerPrimaryButton,
            ButtonType.RightPrimary => input.rightControllerPrimaryButton,
            _ => input.leftControllerSecondaryButton,
        };

        if (pressed && !wasPressed && Menu != null)
        {
            IsMenuOpen = !IsMenuOpen;
            if (IsMenuOpen)
                RefreshPoll();
            StartCoroutine(AnimateMenu(IsMenuOpen));
            InformationHandler.ChosenRig = null;
            NetworkingHandler.OnMenuStateUpdate?.Invoke(IsMenuOpen);
        }

        wasPressed = pressed;
    }

    private static IEnumerator AnimateMenu(bool open)
    {
        Vector3 from = open ? Vector3.zero : TargetMenuScale;
        Vector3 to = open ? TargetMenuScale : Vector3.zero;

        Menu.SetActive(true);
        for (float t = 0f; t < 1f; t += Time.deltaTime / 0.1f)
        {
            Menu.transform.localScale = Vector3.Lerp(from, to, t);
            yield return null;
        }

        Menu.transform.localScale = to;
        Menu.SetActive(open);
    }

    public static void ShowTab(string tabName)
    {
        foreach (Transform tab in tabs)
            tab.gameObject.SetActive(tab.name == tabName + "Tab");
    }

    private static void ShowGroup(Transform group)
    {
        ShowTab("");
        foreach (Transform other in buttonGroups)
            other.gameObject.SetActive(other == group);
    }

    private static void SetUpTabs()
    {
        AddUserTab(Menu.transform, "Recent", "RecentIcon.png");
        AddUserTab(Menu.transform, "Friends", "FriendsIcon.png");
        AddMenuButtonPicker(Menu.transform);
        ThemeHandler.ApplyTheme();

        Transform tabsRoot = Menu.transform.Find("Tabs");
        Transform bottomPanel = Menu.transform.Find("BottomPanel");
        List<Transform> sidePanels = new[] { "SidePanelGroups", "SidePanelOther" }
            .Select(name => Menu.transform.Find(name)).Where(panel => panel != null).ToList();

        tabs = tabsRoot.Cast<Transform>().Where(t => t.name.EndsWith("Tab")).ToList();
        buttonGroups = sidePanels.SelectMany(panel => panel.Cast<Transform>())
            .Where(t => t.name.EndsWith("Buttons")).ToList();

        Transform[] bottomButtons = TabButtons(bottomPanel);
        Transform[] sideButtons = sidePanels.SelectMany(TabButtons).ToArray();

        foreach (Transform button in bottomButtons)
        {
            string name = button.name.Replace("TabButton", "");
            string special = TabsWithoutGroup.FirstOrDefault(name.StartsWith);

            if (special != null)
            {
                TabUtils.AddButton(button.gameObject, () => ShowTab(special));
                continue;
            }

            Transform group = buttonGroups.FirstOrDefault(g => g.name == name + "Buttons");
            if (group != null)
                TabUtils.AddButton(button.gameObject, () => ShowGroup(group));
        }

        foreach (Type handler in Assembly.GetExecutingAssembly().GetTypes().Where(t => t.IsSubclassOf(typeof(TabHandlerBase))))
        {
            string name = handler.Name.Replace("Handler", "");
            Transform tab = tabs.FirstOrDefault(t => t.name == name + "Tab");
            Transform button = sideButtons.FirstOrDefault(t => t.name == name + "TabButton")
                            ?? bottomButtons.FirstOrDefault(t => t.name == name + "TabButton");

            if (tab == null || button == null)
            {
                Debug.LogWarning($"[MenuHandler] Missing tab or button for {name}");
                continue;
            }

            TabUtils.AddButton(button.gameObject, () => ShowTab(name));
            tab.gameObject.AddComponent(handler);
            tab.gameObject.SetActive(false);
        }

        foreach (Transform group in buttonGroups)
            group.gameObject.SetActive(false);
    }

    private static void AddUserTab(Transform menu, string name, string iconName)
    {
        Transform leaderboard = menu.Find("Tabs/LeaderboardTab");
        Transform group = menu.Find("SidePanelGroups/UserButtons");
        Transform source = group?.Find("LeaderboardTabButton");
        if (leaderboard == null || source == null || menu.Find("Tabs/RecentTab") != null)
            return;

        Instantiate(leaderboard, leaderboard.parent, false).name = "RecentTab";

        float lowest = group.Cast<Transform>().Min(button => button.localPosition.z);
        Transform button = Instantiate(source, group, false);
        button.name = $"{name}TabButton";
        button.localPosition = new Vector3(source.localPosition.x, source.localPosition.y, lowest - 0.003f);

        Texture2D icon = Extensions.LoadBundleImage(iconName);
        Renderer image = button.Find("Image")?.GetComponent<Renderer>();
        if (icon == null || image == null)
            return;

        image.material.mainTexture = icon;
        if (image.material.HasProperty("_BaseMap"))
            image.material.SetTexture("_BaseMap", icon);
    }

    private static void AddNoLeavesButton(Transform settings)
    {
        AddSettingsButton(settings, "NoLeavesButton", NoLeavesPatch.Toggle, Extensions.LoadBundleImage("NoLeaves.png"));
        AddSettingsButton(settings, "CameraButton", CameraTablet.Toggle, CameraMod.Icon);
        CenterInPanel(settings);
    }

    private static void CenterInPanel(Transform group)
    {
        Transform background = group?.parent?.Find("BackgroundModel");
        Mesh mesh = background?.GetComponent<MeshFilter>()?.sharedMesh;
        if (mesh == null || group.childCount == 0)
            return;

        float middle = background.localPosition.z + mesh.bounds.center.z * background.localScale.z;
        float top = group.Cast<Transform>().Max(button => button.localPosition.z);
        float bottom = group.Cast<Transform>().Min(button => button.localPosition.z);
        Vector3 position = group.localPosition;
        position.z = middle - (top + bottom) / 2f * group.localScale.z;
        group.localPosition = position;
    }

    private static void AddSettingsButton(Transform settings, string name, Action onPress, Texture2D icon)
    {
        Transform source = settings?.Find("ThemeButton");
        if (source == null || settings.Find(name) != null)
            return;

        float lowest = settings.Cast<Transform>().Min(button => button.localPosition.z);
        Transform button = Instantiate(source, settings, false);
        button.name = name;
        button.localPosition = new Vector3(source.localPosition.x, source.localPosition.y, lowest - 0.0029f);
        TabUtils.AddButton(button.gameObject, onPress);

        Renderer image = button.Find("Image")?.GetComponent<Renderer>();
        if (icon == null || image == null)
            return;

        image.material.mainTexture = icon;
        if (image.material.HasProperty("_BaseMap"))
            image.material.SetTexture("_BaseMap", icon);
    }

    private static void AddPollPanel(Transform menu)
    {
        Transform tos = menu.Find("TOS");
        if (tos == null || menu.Find("Poll") != null)
            return;

        poll = Instantiate(tos, menu, false);
        poll.name = "Poll";
        poll.gameObject.SetActive(false);

        Transform optionA = poll.Find("Accept");
        Transform optionB = poll.Find("Deny");
        Transform question = poll.Find("TOSMessage");
        optionA.name = "OptionA";
        optionB.name = "OptionB";
        question.name = "Question";

        Vector3 top = optionA.localPosition;
        Vector3 bottom = optionB.localPosition;
        Transform skip = Instantiate(optionB, poll, false);
        skip.name = "Skip";
        optionA.localPosition = top + (top - bottom);
        optionB.localPosition = top;
        skip.localPosition = bottom;

        if (question is RectTransform rect)
            rect.sizeDelta = new Vector2(rect.sizeDelta.x, 14f);

        if (question.childCount > 0 && question.GetChild(0).GetComponent<TextMeshPro>() is { } title)
            title.text = "[ POLL ]";

        TabUtils.Relabel(poll, "Skip", "Skip");
        TabUtils.SetColour(poll, "OptionA", Color.green);
        TabUtils.SetColour(poll, "OptionB", Color.red);
        TabUtils.SetColour(poll, "Skip", Color.gray);

        TabUtils.AddButton(poll, "OptionA", () => Vote(true));
        TabUtils.AddButton(poll, "OptionB", () => Vote(false));
        TabUtils.AddButton(poll, "Skip", () =>
        {
            DeezData.PollSkipped = true;
            SetPollVisible(false);
        });
    }

    private static void RefreshPoll()
    {
        if (poll == null || tabs.Count == 0)
            return;

        bool show = DeezData.ShouldPromptPoll;
        if (!show && !poll.gameObject.activeSelf)
            return;

        if (show)
        {
            poll.Find("Question").GetComponent<TextMeshPro>().text = DeezData.PollName;
            TabUtils.Relabel(poll, "OptionA", DeezData.PollOptionA);
            TabUtils.Relabel(poll, "OptionB", DeezData.PollOptionB);
        }

        SetPollVisible(show);
    }

    private static void SetPollVisible(bool visible)
    {
        poll.gameObject.SetActive(visible);
        Menu.transform.Find("Tabs").gameObject.SetActive(!visible);
        Menu.transform.Find("Disclaimer")?.gameObject.SetActive(!visible);
        SetPanelsVisible(!visible);
    }

    private static void Vote(bool optionA)
    {
        if (!DeezData.HasPendingPoll)
        {
            SetPollVisible(false);
            return;
        }

        DeezData.SubmitVote(optionA, success =>
        {
            if (success && poll.gameObject.activeSelf)
                SetPollVisible(false);
        });
    }

    private static void AddMenuButtonPicker(Transform menu)
    {
        Transform general = menu.Find("Tabs/GeneralTab");
        Transform top = general?.Find("notificationsToggle");
        Transform below = general?.Find("cheaterNotifToggle");
        if (top == null || below == null || general.Find("menuButtonPicker") != null)
            return;

        Transform picker = Instantiate(top, general, false);
        picker.name = "menuButtonPicker";
        picker.localPosition = top.localPosition + (top.localPosition - below.localPosition);
    }

    private static Transform[] TabButtons(Transform root) =>
        root.GetComponentsInChildren<Transform>(true).Where(t => t.name.EndsWith("TabButton")).ToArray();

    public static void PerformShaderManagement(GameObject obj)
    {
        foreach (Renderer renderer in obj.GetComponentsInChildren<Renderer>(true))
        {
            foreach (Material material in renderer.sharedMaterials)
            {
                if (material == null || material.shader == null || !material.shader.name.Contains("Universal Render Pipeline/Lit"))
                    continue;

                Shader uber = Plugin.UberShader ?? Shader.Find("GorillaTag/UberShader");
                if (uber == null)
                    continue;

                material.shader = uber;
                if (material.mainTexture != null)
                    material.EnableKeyword("_USE_TEXTURE");
            }
        }

        Shader textShader = Shader.Find("TextMeshPro/Mobile/Distance Field");
        foreach (TMP_Text text in obj.GetComponentsInChildren<TMP_Text>(true))
            text.fontMaterial = new Material(text.fontMaterial) { shader = textShader };
    }
}
