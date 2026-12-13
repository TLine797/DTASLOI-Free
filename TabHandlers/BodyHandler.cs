using DTASLOI.Core;
using GorillaNetworking;
using UnityEngine;

namespace DTASLOI.TabHandlers;

public class BodyHandler : TabHandlerBase
{
    private const int Max = 9;

    private static bool columnsSwapped;
    private readonly int[] rgb = [Max, Max, Max];

    private void Start()
    {
        LoadCurrentColour();

        string[] channels = ["r", "g", "b"];
        for (int i = 0; i < 3; i++)
        {
            int channel = i;
            TabUtils.AddButton(transform, channels[i] + "+", () => ChangeChannel(channel, 1));
            TabUtils.AddButton(transform, channels[i] + "-", () => ChangeChannel(channel, -1));
            TabUtils.Relabel(transform, "RGB Label/" + channels[i].ToUpper(), channels[i].ToUpper());
        }

        TabUtils.AddButton(transform, "+", () => ScrollOutfit(true));
        TabUtils.AddButton(transform, "-", () => ScrollOutfit(false));

        if (!columnsSwapped)
        {
            columnsSwapped = true;
            SwapColumns("r+", "b+");
            SwapColumns("r-", "b-");
            SwapColumns("rValue", "bValue");
            SwapColumns("RGB Label/R", "RGB Label/B");
        }

        RefreshLabels();
    }

    private void LoadCurrentColour()
    {
        if (VRRig.LocalRig != null)
        {
            Color colour = VRRig.LocalRig.playerColor;
            rgb[0] = ToDigit(colour.r);
            rgb[1] = ToDigit(colour.g);
            rgb[2] = ToDigit(colour.b);
            return;
        }

        string[] keys = ["redValue", "greenValue", "blueValue"];
        for (int i = 0; i < 3; i++)
        {
            float stored = PlayerPrefs.GetFloat(keys[i], 1f);
            rgb[i] = stored > 1f ? Mathf.RoundToInt(Mathf.Min(stored, Max)) : ToDigit(stored);
        }
    }

    private static int ToDigit(float channel) => Mathf.RoundToInt(Mathf.Clamp01(channel) * Max);

    private void ChangeChannel(int channel, int step)
    {
        rgb[channel] = Mathf.Clamp(rgb[channel] + step, 0, Max);
        RefreshLabels();
        CosmeticsController.instance?.UpdateMonkeColor(new Vector3(rgb[0], rgb[1], rgb[2]) / Max, true);
    }

    private void ScrollOutfit(bool next)
    {
        if (CosmeticsController.instance == null)
            return;

        CosmeticsController.instance.PressWardrobeScrollOutfit(next);
        RefreshLabels();
    }

    private void RefreshLabels()
    {
        TabUtils.Relabel(transform, "rValue", rgb[0].ToString());
        TabUtils.Relabel(transform, "gValue", rgb[1].ToString());
        TabUtils.Relabel(transform, "bValue", rgb[2].ToString());
        TabUtils.Relabel(transform, "Text", (CosmeticsController.SelectedOutfit + 1).ToString());
    }

    private void SwapColumns(string first, string second)
    {
        Transform a = transform.Find(first);
        Transform b = transform.Find(second);
        if (a == null || b == null)
            return;

        if (a is RectTransform ra && b is RectTransform rb)
        {
            float x = ra.anchoredPosition.x;
            ra.anchoredPosition = new Vector2(rb.anchoredPosition.x, ra.anchoredPosition.y);
            rb.anchoredPosition = new Vector2(x, rb.anchoredPosition.y);
            return;
        }

        float localX = a.localPosition.x;
        a.localPosition = new Vector3(b.localPosition.x, a.localPosition.y, a.localPosition.z);
        b.localPosition = new Vector3(localX, b.localPosition.y, b.localPosition.z);
    }
}
