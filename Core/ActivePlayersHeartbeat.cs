using System.Collections;
using UnityEngine;
using WebSocketSharp;

namespace DTASLOI.Core;

public sealed class ActivePlayersHeartbeat : MonoBehaviour
{
    private WebSocket socket;

    private IEnumerator Start()
    {
        while (true)
        {
            if (socket == null || !socket.IsAlive)
            {
                if (socket != null) socket.CloseAsync();
                socket = new WebSocket("wss://api.tline.space/presence/heartbeat");
                socket.ConnectAsync();
                yield return new WaitForSecondsRealtime(1f);
                continue;
            }

            try { socket.SendAsync("heartbeat", null); }
            catch (System.Exception) { socket.CloseAsync(); socket = null; }
            yield return new WaitForSecondsRealtime(1f);
        }
    }

    private void OnDestroy()
    {
        if (socket != null) socket.CloseAsync();
    }
}
