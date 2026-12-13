using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using DTASLOI.Tools;
using TMPro;
using UnityEngine;
using UnityEngine.Networking;

namespace DTASLOI.TabHandlers;

public class NametagHandler : MonoBehaviour
{
    private static readonly (string Key, string Image)[] SpecialCosmetics =
    [
        // iu=t adds the icons later on in the code (intiailizes with none at first)
    ];

    private static TMP_FontAsset font;
    private static bool sharedAssetsLoaded;
    private static bool profilePicturesRequested;
    private static readonly Dictionary<string, Texture2D> Icons = new();
    private static readonly Dictionary<string, Texture2D> ProfilePictures = new();
    private static readonly Dictionary<Texture2D, Material> IconMaterials = new();

    private VRRig rig;
    private Tag firstPerson;
    private Tag thirdPerson;
    private string shownIcons = "";
    private float nextFpsUpdate;
    private float nextIconUpdate;

    private class Tag
    {
        public GameObject Root;
        public TextMeshPro Name;
        public TextMeshPro Platform;
        public TextMeshPro Fps;
        public readonly List<GameObject> Icons = new();
    }

    private void Awake()
    {
        LoadSharedAssets();
        rig = GetComponent<VRRig>();
        firstPerson = CreateTag("FirstPersonTag", "FirstPersonOnly");
        thirdPerson = CreateTag("ThirdPersonTag", "MirrorOnly");
    }

    private void Start()
    {
        enabled = Plugin.NametagsOn.Value;
        RefreshPlatform();
    }

    private void OnEnable() => SetTagsActive(true);

    private void OnDisable() => SetTagsActive(false);

    private void OnDestroy()
    {
        Destroy(firstPerson.Root);
        Destroy(thirdPerson.Root);
    }

    private void SetTagsActive(bool active)
    {
        firstPerson?.Root.SetActive(active);
        thirdPerson?.Root.SetActive(active);
    }

    private static void LoadSharedAssets()
    {
        if (sharedAssetsLoaded || !Plugin.AssetsReady)
            return;

        sharedAssetsLoaded = true;

        byte[] nametagBundle = Extensions.LoadAsset("deeznametag");
        AssetBundle bundle = nametagBundle != null ? AssetBundle.LoadFromMemory(nametagBundle) : null;
        if (bundle != null)
        {
            font = Instantiate(bundle.LoadAsset<TMP_FontAsset>("COMICBD SDF"));
            font.material.shader = Shader.Find("TextMeshPro/Mobile/Distance Field");
            bundle.Unload(false);
        }

        foreach ((string key, string image) in SpecialCosmetics.Append(("CHEATER", "error.png")).Append(("PIRATE", "pirate.png")))
            Icons[key] = Extensions.LoadBundleImage(image);
    }

    private Tag CreateTag(string name, string layer)
    {
        GameObject root = new(name, typeof(Canvas), typeof(RectTransform));
        root.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
        root.transform.SetParent(transform);
        root.transform.localPosition = new Vector3(0f, 0.6f, 0f);
        root.layer = LayerMask.NameToLayer(layer);

        return new Tag
        {
            Root = root,
            Name = AddText(root, root, 1.5f),
            Platform = AddText(new GameObject("Platform_" + name), root, 0.8f, new Vector3(0f, -0.1f, 0f)),
            Fps = AddText(new GameObject("FPS_" + name), root, 1f, new Vector3(0f, 0.125f, 0f)),
        };
    }

    private TextMeshPro AddText(GameObject obj, GameObject root, float size, Vector3 offset = default)
    {
        if (obj != root)
        {
            obj.transform.SetParent(root.transform);
            obj.transform.localPosition = offset;
            obj.transform.localRotation = Quaternion.identity;
            obj.layer = root.layer;
        }

        TextMeshPro text = obj.AddComponent<TextMeshPro>();
        text.fontSize = size;
        text.alignment = TextAlignmentOptions.Center;
        text.font = font != null ? font : rig != null && rig.playerText1 != null ? rig.playerText1.font : TMP_Settings.defaultFontAsset;
        return text;
    }

    private void Update()
    {
        FaceCamera(firstPerson.Root.transform, Plugin.firstPersonCameraTransform);
        FaceCamera(thirdPerson.Root.transform, Plugin.thirdPersonCameraTransform);

        string nickname = rig?.creator?.SanitizedNickName;
        if (nickname != null && firstPerson.Name.text != nickname)
        {
            firstPerson.Name.text = nickname;
            thirdPerson.Name.text = nickname;
        }

        if (rig == null)
            return;

        if (Time.unscaledTime >= nextFpsUpdate)
        {
            nextFpsUpdate = Time.unscaledTime + 0.2f;
            UpdateFps();
        }

        if (Time.unscaledTime >= nextIconUpdate && rig.HasCosmetics())
        {
            nextIconUpdate = Time.unscaledTime + 2f;
            UpdateIcons();
        }
    }

    private static void FaceCamera(Transform tag, Transform camera)
    {
        tag.LookAt(camera);
        tag.Rotate(0f, 180f, 0f);
    }

    public void UpdateColour(Color colour)
    {
        firstPerson.Name.color = colour;
        thirdPerson.Name.color = colour;
    }

    public void RefreshPlatform()
    {
        if (rig?.creator == null)
            return;

        (string name, Color colour) = rig.GetPlatform();
        SetBoth(tag => tag.Platform, name, colour);
    }

    private void UpdateFps()
    {
        int fps = rig.fps;
        Color colour = fps switch
        {
            < 49 => Color.red,
            < 59 => new Color(1f, 0.5f, 0f),
            < 89 => Color.yellow,
            >= 120 and <= 255 => Color.blue,
            _ => Color.green,
        };

        SetBoth(tag => tag.Fps, fps.ToString(), colour);
    }

    private void SetBoth(Func<Tag, TextMeshPro> line, string text, Color colour)
    {
        foreach (Tag tag in new[] { firstPerson, thirdPerson })
        {
            line(tag).text = text;
            line(tag).color = colour;
        }
    }

    private void UpdateIcons()
    {
        if (!profilePicturesRequested)
        {
            profilePicturesRequested = true;
            Plugin.Instance.StartCoroutine(LoadProfilePictures());
        }

        List<Texture2D> icons = new();

        if (ProfilePictures.TryGetValue(rig.creator.UserId, out Texture2D profilePicture))
            icons.Add(profilePicture);

        if (HasKnownCheat())
            icons.Add(Icons["CHEATER"]);

        if (rig.GetPlayerMods().Any(mod => mod.Contains("CosmetX")))
            icons.Add(Icons["PIRATE"]);

        icons.RemoveAll(icon => icon == null);

        string iconKey = string.Join(",", icons.Select(icon => icon.GetInstanceID()));
        if (iconKey == shownIcons)
            return;

        shownIcons = iconKey;
        ShowIcons(firstPerson, icons);
        ShowIcons(thirdPerson, icons);
    }

    private bool HasKnownCheat()
    {
        foreach (DictionaryEntry property in rig.creator.GetPlayerRef().CustomProperties)
            if (Plugin.KnownCheats.ContainsKey(property.Key?.ToString() ?? "") ||
                Plugin.KnownCheats.ContainsKey(property.Value?.ToString() ?? ""))
                return true;

        return false;
    }

    private static void ShowIcons(Tag tag, List<Texture2D> icons)
    {
        foreach (GameObject icon in tag.Icons)
            Destroy(icon);

        tag.Icons.Clear();

        const float Spacing = 0.25f;
        float start = -(icons.Count - 1) * Spacing / 2f;

        for (int i = 0; i < icons.Count; i++)
        {
            GameObject icon = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Destroy(icon.GetComponent<Collider>());
            icon.transform.SetParent(tag.Root.transform);
            icon.transform.localPosition = new Vector3(start + i * Spacing, 0.31f, 0f);
            icon.transform.localRotation = Quaternion.identity;
            icon.transform.localScale = Vector3.one * 0.25f;
            icon.layer = tag.Root.layer;
            icon.GetComponent<Renderer>().sharedMaterial = IconMaterial(icons[i]);
            tag.Icons.Add(icon);
        }
    }

    private static Material IconMaterial(Texture2D texture)
    {
        if (!IconMaterials.TryGetValue(texture, out Material material))
            IconMaterials[texture] = material = new Material(Shader.Find("UI/Default")) { mainTexture = texture };

        return material;
    }

    private static IEnumerator LoadProfilePictures()
    {
        using UnityWebRequest list = UnityWebRequest.Get("https://api.tline.space/dtasloi/profilepictures.txt");
        yield return list.SendWebRequest();

        if (list.result != UnityWebRequest.Result.Success)
            yield break;

        foreach (string line in list.downloadHandler.text.Split('\n'))
        {
            string[] parts = line.Trim().Split(';');
            if (parts.Length != 3 || parts[1] == "" || parts[2] == "" || ProfilePictures.ContainsKey(parts[1]))
                continue;

            using UnityWebRequest image = UnityWebRequestTexture.GetTexture(parts[2]);
            yield return image.SendWebRequest();

            if (image.result == UnityWebRequest.Result.Success)
                ProfilePictures[parts[1]] = DownloadHandlerTexture.GetContent(image);
        }
    }
}
