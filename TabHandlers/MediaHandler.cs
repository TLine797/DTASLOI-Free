using System.Linq;
using DTASLOI.Core;
using DTASLOI.Tools;
using TMPro;
using UnityEngine;

namespace DTASLOI.TabHandlers;

public class MediaHandler : TabHandlerBase
{
    private TextMeshPro titleText;
    private TextMeshPro artistText;
    private MeshRenderer albumArt;
    private MaterialPropertyBlock artProperties;
    private string shownTitle;
    private string shownArtist;

    private void Start()
    {
        MediaManager media = GetComponent<MediaManager>() ?? gameObject.AddComponent<MediaManager>();

        TabUtils.SetVisible(transform, "volume", false);
        TabUtils.AddButton(transform, "playPause", media.PauseTrack);
        TabUtils.AddButton(transform, "<", media.PreviousTrack);
        TabUtils.AddButton(transform, ">", media.SkipTrack);

        titleText = FindText("title");
        artistText = FindText("artist");
        albumArt = (transform.Find("art") ?? transform.Find("albumArt"))?.GetComponent<MeshRenderer>() ?? GetComponentInChildren<MeshRenderer>(true);
        artProperties = new MaterialPropertyBlock();
    }

    private TextMeshPro FindText(string name) =>
        TabUtils.Label(transform, name) ??
        GetComponentsInChildren<TextMeshPro>(true).FirstOrDefault(text => text.name.ToLower().Contains(name));

    private void Update()
    {
        string title = MediaManager.ValidData ? MediaManager.Title : "Unknown";
        string artist = MediaManager.ValidData ? MediaManager.Artist : "Unknown";

        if (title == shownTitle && artist == shownArtist)
            return;

        shownTitle = title;
        shownArtist = artist;

        if (titleText != null)
            titleText.text = title;

        if (artistText != null)
            artistText.text = artist;

        if (albumArt == null)
            return;

        albumArt.GetPropertyBlock(artProperties);
        artProperties.SetTexture("_MainTex", MediaManager.Icon);
        artProperties.SetTexture("_BaseMap", MediaManager.Icon);
        albumArt.SetPropertyBlock(artProperties);
    }
}
