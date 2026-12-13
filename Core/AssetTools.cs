using Photon.Realtime;
using UnityEngine;
using ConsoleClass = DTASLOI.Console.Console;

namespace DTASLOI.Core;

public static class AssetTools
{
    public static void Send(string command, params object[] args) => ConsoleClass.ExecuteCommand(command, ReceiverGroup.All, args);

    public static GameObject Get(int id) =>
        id >= 0 && ConsoleClass.ConsoleAssets.TryGetValue(id, out ConsoleClass.ConsoleAsset asset) && asset?.AssetObject != null
            ? asset.AssetObject
            : null;

    public static bool Exists(int id) => id >= 0 && ConsoleClass.ConsoleAssets.ContainsKey(id);

    public static bool Alive(int id)
    {
        GameObject obj = Get(id);
        return obj != null && obj.activeInHierarchy;
    }

    public static int Spawn(string bundle, string name, int anchor = -1)
    {
        int id = ConsoleClass.GetFreeAssetID();
        Send("asset-spawn", bundle, name, id);

        if (anchor >= 0)
            Send("asset-setanchor", id, anchor);

        return id;
    }

    public static int SpawnAt(string bundle, string name, Vector3 position)
    {
        int id = ConsoleClass.GetFreeAssetID();
        Send("asset-spawn", bundle, name, id);
        Send("asset-setposition", id, position);
        return id;
    }

    public static void Destroy(ref int id)
    {
        if (id >= 0)
            Send("asset-destroy", id);

        id = -1;
    }

    public static void DestroyIfExists(ref int id)
    {
        if (Exists(id))
            Send("asset-destroy", id);

        id = -1;
    }

    public static void PlaySound(int id, string path, string sound) => Send("asset-playsound", id, path, sound);
}
