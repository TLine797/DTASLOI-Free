using System;
using DTASLOI.TabHandlers;
using TMPro;
using UnityEngine;

namespace DTASLOI.Core;

public static class TabUtils
{
    public static NetPlayer Target => InformationHandler.ChosenRig?.Creator;

    public static Transform Child(Transform tab, string name) => tab == null ? null : tab.Find(name);

    public static void AddButton(Transform tab, string name, Action onPress) => AddButton(Child(tab, name)?.gameObject, onPress);

    public static void AddButton(Transform tab, string name, string label, Action onPress)
    {
        AddButton(tab, name, onPress);
        Relabel(tab, name, label);
    }

    public static void AddButton(GameObject go, Action onPress)
    {
        if (go == null)
            return;

        DTASLOIButton button = go.GetComponent<DTASLOIButton>() ?? go.AddComponent<DTASLOIButton>();
        button.OnPress = onPress;
    }

    public static TextMeshPro Label(Transform tab, string name) => Child(tab, name)?.GetComponentInChildren<TextMeshPro>(true);

    public static void Relabel(Transform tab, string name, string text)
    {
        TextMeshPro label = Label(tab, name);
        if (label != null)
            label.text = text;
    }

    public static void SetColour(Transform tab, string name, Color colour)
    {
        Transform child = Child(tab, name);
        if (child == null)
            return;

        foreach (TextMeshPro label in child.GetComponentsInChildren<TextMeshPro>(true))
            label.color = colour;
    }

    public static void SetToggleLabel(Transform tab, string name, bool on, string onText, string offText)
    {
        Relabel(tab, name, on ? onText : offText);
        SetColour(tab, name, on ? Color.green : Color.red);
    }

    public static void SetVisible(Transform tab, string name, bool visible) => Child(tab, name)?.gameObject.SetActive(visible);
}
