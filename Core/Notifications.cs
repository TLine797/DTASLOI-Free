using System.Collections;
using System.Collections.Generic;
using DTASLOI.Tools;
using GorillaLocomotion;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR;

namespace DTASLOI.Core;

public class Notifications : MonoBehaviour
{
    private static Notifications Instance;
    private readonly List<string> messages = new();
    private Text text;

    private void Awake() => Instance = this;

    private void Start()
    {
        GameObject prefab = Plugin.DTASLOIBundle.LoadAsset<GameObject>("assets/dtasloi free/notifications.prefab");
        GameObject canvas = Instantiate(prefab, GTPlayer.Instance.headCollider.transform);
        Destroy(prefab);

        canvas.name = "Notifications";
        canvas.transform.localPosition = new Vector3(0.1f, 0.2f, 0.6f);
        canvas.transform.localRotation = Quaternion.Euler(345f, 0f, 0f);
        canvas.SetLayer(XRSettings.isDeviceActive ? UnityLayer.FirstPersonOnly : UnityLayer.Default);

        text = canvas.GetComponentInChildren<Text>();
        text.supportRichText = true;
        Redraw();

        NetworkSystem.Instance.OnPlayerJoined += OnPlayerJoin;
        NetworkSystem.Instance.OnPlayerLeft += OnPlayerLeave;
    }

    private void OnDestroy()
    {
        if (NetworkSystem.Instance == null)
            return;

        NetworkSystem.Instance.OnPlayerJoined -= OnPlayerJoin;
        NetworkSystem.Instance.OnPlayerLeft -= OnPlayerLeave;
    }

    public static void SendNotification(string message)
    {
        if (Instance == null || !Plugin.NotificationsOn.Value)
            return;

        Instance.StartCoroutine(Instance.Show(message.InsertNewlinesWithRichText(40)));
    }

    private IEnumerator Show(string message)
    {
        messages.Add(message);
        Redraw();
        yield return new WaitForSeconds(5f);
        messages.Remove(message);
        Redraw();
    }

    private void Redraw()
    {
        string result = "";
        for (int age = 0; age < messages.Count; age++)
        {
            int size = Mathf.Max(16, 32 - 4 * age);
            result += $"<size={size}>{messages[messages.Count - 1 - age]}</size>\n\n";
        }

        text.text = result.Trim();
    }

    private static void OnPlayerJoin(NetPlayer player)
    {
        if (!player.IsLocal && Plugin.JoinNotifsOn.Value)
            SendNotification($"[<color=#C482E0>Room</color>] <color=#90eea3>{player.NickName}</color> <color=white>has joined the room</color>");
    }

    private static void OnPlayerLeave(NetPlayer player)
    {
        if (!player.IsLocal && Plugin.JoinNotifsOn.Value)
            SendNotification($"[<color=#C482E0>Room</color>] <color=#bd4444>{player.NickName}</color> <color=white>has left the room</color>");
    }
}
