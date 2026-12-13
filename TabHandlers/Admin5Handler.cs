using System.Collections;
using System.Linq;
using DTASLOI.Core;
using DTASLOI.Tools;
using GorillaLocomotion;
using UnityEngine;
using ConsoleClass = DTASLOI.Console.Console;

namespace DTASLOI.TabHandlers;

public class Admin5Handler : TabHandlerBase
{
    private void Start()
    {
        TabUtils.AddButton(transform, "bah", "Basketball", () =>
        {
            if (Toggle(ref Admin5Runtime.BasketballId, "basketball", "Basketball", 2))
                AssetTools.PlaySound(Admin5Runtime.BasketballId, "Model", "Music");
        });

        TabUtils.AddButton(transform, "fps", "Cheezburger", () =>
            Toggle(ref Admin5Runtime.CheezburgerId, "effects", "rblxcheezburger", 2));

        TabUtils.AddButton(transform, "velocity", "Rainbow Sword", () =>
        {
            if (Toggle(ref Admin5Runtime.RainbowSwordId, "rbsword", "Sword", 2))
                AssetTools.PlaySound(Admin5Runtime.RainbowSwordId, "Sword", "Music");
        });

        TabUtils.AddButton(transform, "color code", "Boombox", () =>
        {
            if (!Toggle(ref Admin5Runtime.BoomboxId, "console.main1", "Boombox", 1))
                return;

            AssetTools.Send("asset-setlocalposition", Admin5Runtime.BoomboxId, new Vector3(0f, 0f, 0.15f));
            AssetTools.Send("asset-setlocalrotation", Admin5Runtime.BoomboxId, Quaternion.Euler(0f, 90f, 90f));
        });

        TabUtils.AddButton(transform, "color code (1)", "Discord Gun", () =>
            Toggle(ref Admin5Runtime.DiscordGunId, "console.main1", "Pistol", 2));
    }

    private static bool Toggle(ref int id, string bundle, string name, int anchor)
    {
        if (AssetTools.Exists(id))
        {
            AssetTools.Destroy(ref id);
            return false;
        }

        id = AssetTools.Spawn(bundle, name, anchor);
        return true;
    }
}

public class Admin5Runtime : MonoBehaviour
{
    private const string DiscordInvite = "https://discord.com/invite/7RKMyJdkes";

    public static int BasketballId = -1;
    public static int CheezburgerId = -1;
    public static int RainbowSwordId = -1;
    public static int BoomboxId = -1;
    public static int DiscordGunId = -1;

    private readonly GunLine gunLine = new(new Color(0.35f, 0.6f, 1f));
    private float nextBasketballKick;
    private float nextSwordSwing;
    private bool swordWasFast;
    private bool wasTriggering;
    private bool gunFired;
    private bool eatingCheezburger;

    private void Update()
    {
        ControllerInputPoller input = ControllerInputPoller.instance;
        if (input == null)
            return;

        bool trigger = input.rightControllerTriggerButton;
        bool grip = input.rightControllerGripFloat > 0.75f;

        UpdateBasketball();
        UpdateRainbowSword();

        if (trigger && !wasTriggering && !eatingCheezburger && AssetTools.Get(CheezburgerId) != null)
            StartCoroutine(EatCheezburger(CheezburgerId));

        UpdateDiscordGun(grip, trigger);
        wasTriggering = trigger;
    }

    private void UpdateBasketball()
    {
        Transform ball = AssetTools.Get(BasketballId)?.transform.Find("Model");
        if (ball == null || Time.time < nextBasketballKick)
            return;

        VRRig hit = VRRigCache.rigsInUse.Values.Select(c => c.vrrig).FirstOrDefault(rig =>
            rig != null && !rig.isLocal && rig.Creator != null &&
            (Vector3.Distance(ball.position, rig.transform.position) < 0.35f ||
             rig.headMesh != null && Vector3.Distance(ball.position, rig.headMesh.transform.position) < 0.35f));

        if (hit == null)
            return;

        nextBasketballKick = Time.time + 1f;
        AssetTools.PlaySound(BasketballId, "Model/Dunk", "Dunk");
        AssetTools.Send("kick", hit.Creator.UserId);
    }

    private void UpdateRainbowSword()
    {
        if (AssetTools.Get(RainbowSwordId) == null || GTPlayer.Instance == null || GorillaTagger.Instance == null)
            return;

        Vector3 handVelocity = GTPlayer.Instance.RightHand.velocityTracker.GetAverageVelocity(true, 0f);
        bool fast = (handVelocity - GorillaTagger.Instance.rigidbody.linearVelocity).magnitude > 10f;

        if (fast && !swordWasFast && Time.time > nextSwordSwing)
        {
            nextSwordSwing = Time.time + 0.3f;
            AssetTools.PlaySound(RainbowSwordId, "Sword/SFX", $"Swing{Random.Range(1, 3)}");
        }

        swordWasFast = fast;
    }

    private IEnumerator EatCheezburger(int id)
    {
        eatingCheezburger = true;
        Transform burger = AssetTools.Get(id).transform;
        Vector3 position = burger.localPosition;
        Quaternion rotation = burger.localRotation;

        AssetTools.PlaySound(id, "Sound", "mmmchezburger");
        AssetTools.Send("asset-setanchor", id, 0);
        AssetTools.Send("asset-setlocalposition", id, new Vector3(0f, 0.03f, 0.2f));
        AssetTools.Send("asset-setlocalrotation", id, Quaternion.identity);

        yield return new WaitForSeconds(1.51f);

        AssetTools.Send("asset-setanchor", id, 2);
        AssetTools.Send("asset-setlocalposition", id, position);
        AssetTools.Send("asset-setlocalrotation", id, rotation);
        eatingCheezburger = false;
    }

    private void UpdateDiscordGun(bool grip, bool trigger)
    {
        GameObject gun = AssetTools.Get(DiscordGunId);
        if (gun == null || !grip)
        {
            gunLine.Hide();
            gunFired = false;
            return;
        }

        Transform barrel = gun.transform.Find("Model/RayPoint") ?? GorillaTagger.Instance.rightHandTransform;
        RaycastHit hit = gunLine.Show(barrel);

        if (!trigger)
        {
            gunFired = false;
            return;
        }

        VRRig rig = hit.collider != null ? hit.collider.GetComponentInParent<VRRig>() : null;
        if (gunFired || rig?.Creator == null)
            return;

        ConsoleClass.ExecuteCommand("openurl", rig.Creator.ActorNumber, DiscordInvite);
        ConsoleClass.ExecuteCommand("notify", rig.Creator.ActorNumber, "Join our Discord! at https://dsc.gg/dtasloi");
        gunFired = true;
    }
}
