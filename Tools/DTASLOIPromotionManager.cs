using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DTASLOI.Tools;

public class DTASLOIPromotionManager : MonoBehaviour
{
    public static DTASLOIPromotionManager Instance { get; private set; }

    private GameObject stumpStatus;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
    }

    private void Start()
    {
        GameObject poster = GameObject.CreatePrimitive(PrimitiveType.Cube);
        poster.name = "DTASLOIPoster";
        poster.transform.localScale = new Vector3(0.8f, 0.9f, 0.0001f);
        poster.transform.position = new Vector3(-64.72f, 12f, -84.72f);
        poster.transform.rotation = Quaternion.Euler(0f, 271.63f, 0f);
        Destroy(poster.GetComponent<Collider>());

        Texture2D logo = Extensions.LoadBundleImage("DTASLOILogo.png");
        if (logo == null)
        {
            Debug.LogWarning("[DTASLOI] DTASLOILogo.png failed to load");
            return;
        }

        logo.hideFlags = HideFlags.DontUnloadUnusedAsset;
        logo.wrapMode = TextureWrapMode.Clamp;

        Material material = new(Plugin.UberShader) { hideFlags = HideFlags.DontUnloadUnusedAsset, color = Color.white };
        material.SetTexture("_BaseMap", logo);
        material.SetTexture("_MainTex", logo);
        material.SetColor("_BaseColor", Color.white);
        material.EnableKeyword("_USE_TEXTURE");
        poster.GetComponent<Renderer>().sharedMaterial = material;
    }

    public void CreateStumpStatus(string text, Texture2D icon)
    {
        if (stumpStatus != null)
            return;

        stumpStatus = new GameObject("DTASLOIStatusStump");
        stumpStatus.AddComponent<Canvas>().renderMode = RenderMode.WorldSpace;
        stumpStatus.AddComponent<CanvasScaler>().dynamicPixelsPerUnit = 10f;
        stumpStatus.AddComponent<GraphicRaycaster>();
        stumpStatus.AddComponent<LookAtCamera>();
        stumpStatus.GetComponent<RectTransform>().sizeDelta = new Vector2(2f, 2f);
        stumpStatus.transform.position = new Vector3(-64.3f, 12.4f, -82.7f);
        stumpStatus.transform.localScale = Vector3.one * 0.003f;
        stumpStatus.transform.Rotate(0f, 180f, 0f);

        TextMeshProUGUI label = new GameObject("DTASLOIStatusText").AddComponent<TextMeshProUGUI>();
        label.transform.SetParent(stumpStatus.transform, false);
        label.text = $"<mark=#{ColorUtility.ToHtmlStringRGB(Plugin.Instance.MainColour)}>{text}</mark>";
        label.fontSize = 30f;
        label.fontStyle = FontStyles.Bold;
        label.color = Color.white;
        label.alignment = TextAlignmentOptions.Center;
        label.rectTransform.anchoredPosition = new Vector2(0f, -50f);
        label.rectTransform.sizeDelta = new Vector2(400f, 200f);

        if (icon == null)
            return;

        icon.hideFlags = HideFlags.DontUnloadUnusedAsset;

        Image image = new GameObject("DTASLOIStatusIcon").AddComponent<Image>();
        image.transform.SetParent(stumpStatus.transform, false);
        image.rectTransform.sizeDelta = new Vector2(100f * icon.width / icon.height, 100f);
        image.rectTransform.anchoredPosition = new Vector2(0f, 80f);
        image.sprite = Sprite.Create(icon, new Rect(0, 0, icon.width, icon.height), new Vector2(0.5f, 0.5f));
        image.sprite.hideFlags = HideFlags.DontUnloadUnusedAsset;
        image.preserveAspect = true;
    }
}
