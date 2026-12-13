using System;
using System.Collections.Generic;
using System.Linq;
using DTASLOI.Console;
using DTASLOI.Core;
using DTASLOI.TabHandlers;
using GorillaLocomotion;
using UnityEngine;

namespace DTASLOI.Tools;

public class DTASLOIUtils : MonoBehaviour
{
    private const string CosmetXTag = "[<color=red>CosmetX</color>]";

    public static Action<VRRig> OnPlayerCosmeticsLoaded;
    public static Action<VRRig> OnPlayerRigCached;

    public static Transform RealRightController;
    public static Transform RealLeftController;

    private static int? noInvisLayerMask;

    private void Start()
    {
        RealRightController = new GameObject("RealRightController").transform;
        RealLeftController = new GameObject("RealLeftController").transform;
    }

    private void LateUpdate()
    {
        GTPlayer player = GTPlayer.Instance;
        if (player == null || player.RightHand.controllerTransform == null || player.LeftHand.controllerTransform == null)
            return;

        RealRightController.position = player.RightHand.controllerTransform.TransformPoint(player.RightHand.handOffset);
        RealRightController.rotation = player.RightHand.controllerTransform.rotation * player.RightHand.handRotOffset;
        RealLeftController.position = player.LeftHand.controllerTransform.TransformPoint(player.LeftHand.handOffset);
        RealLeftController.rotation = player.LeftHand.controllerTransform.rotation * player.LeftHand.handRotOffset;

        foreach (VRRig rig in VRRigCache.rigsInUse.Values.Select(c => c.vrrig))
            CheckForCosmetX(rig);
    }

    private static void CheckForCosmetX(VRRig rig)
    {
        if (rig == null || rig.Creator == null)
            return;

        if (!Extensions.PlayerMods.TryGetValue(rig, out List<string> mods))
            Extensions.PlayerMods[rig] = mods = new List<string>();

        if (!rig.HasCosmetics() || DeezData.Admins.ContainsKey(rig.Creator.UserId ?? ""))
            return;

        bool hasCosmetX = HasUnownedCosmeticEquipped(rig);

        if (hasCosmetX && !mods.Contains(CosmetXTag))
        {
            mods.Add(CosmetXTag);
            RecentPlayers.Remember(rig);
            Notifications.SendNotification($"[<color=red>Cheater</color>] <color=white>Player {rig.Creator.NickName} has CosmetX installed.</color>");
        }
        else if (!hasCosmetX)
        {
            mods.Remove(CosmetXTag);
        }
    }

    private static bool HasUnownedCosmeticEquipped(VRRig rig)
    {
        if (rig.inTryOnRoom || rig.cosmeticSet.items == null)
            return false;

        return rig.cosmeticSet.items.Any(item => !item.isNullItem && !OwnsCosmetic(rig, item.itemName));
    }

    private static bool OwnsCosmetic(VRRig rig, string name)
    {
        if (string.IsNullOrEmpty(name))
            return true;

        try
        {
            if (rig._playerOwnedCosmetics == null || rig._playerOwnedCosmetics.Count == 0)
                return rig.IsItemAllowed(name);

            return rig._playerOwnedCosmetics.Any(owned =>
                !string.IsNullOrEmpty(owned) &&
                (owned.Contains(name, StringComparison.OrdinalIgnoreCase) || name.Contains(owned, StringComparison.OrdinalIgnoreCase)));
        }
        catch
        {
            return true;
        }
    }

    public static int NoInvisLayerMask()
    {
        noInvisLayerMask ??= ~LayerMask.GetMask("TransparentFX", "Ignore Raycast", "Zone", "Gorilla Trigger",
            "Gorilla Boundary", "GorillaCosmetics", "GorillaParticle");

        return noInvisLayerMask.Value;
    }
}
