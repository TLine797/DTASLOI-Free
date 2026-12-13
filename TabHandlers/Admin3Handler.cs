using System;
using System.Collections;
using System.Collections.Generic;
using DTASLOI.Core;
using DTASLOI.Tools;
using GorillaLocomotion;
using UnityEngine;
using ConsoleClass = DTASLOI.Console.Console;

namespace DTASLOI.TabHandlers;

public class Admin3Handler : TabHandlerBase
{
    private void Start()
    {
        TabUtils.AddButton(transform, "bah", "Travis", Admin3Runtime.ToggleTravis);
        TabUtils.AddButton(transform, "fps", "Nuke", Admin3Runtime.ToggleNuke);
        TabUtils.AddButton(transform, "velocity", "Pistol", Admin3Runtime.TogglePistol);
        TabUtils.AddButton(transform, "color code", "Sword", Admin3Runtime.ToggleSword);
        TabUtils.AddButton(transform, "creation", "Physics Gun", Admin3Runtime.TogglePhysicsGun);
        TabUtils.AddButton(transform, "worldscale", "Portal Gun", Admin3Runtime.TogglePortalGun);
    }
}

public class Admin3Runtime : MonoBehaviour
{
    private const int BluePortal = 67;
    private const int OrangePortal = 68;
    private const float PortalCooldown = 0.25f;
    private const float PortalExitUp = 0.1f;
    private const float PortalMinExitSpeed = 3f;

    public static Admin3Runtime Instance { get; private set; }

    private static int travisId = -1;
    private static int nukeId = -1;
    private static int explosionId = -1;
    private static int pistolId = -1;
    private static int swordId = -1;
    private static int physicsGunId = -1;
    private static int portalGunId = -1;

    private readonly GunLine gunLine = new(Color.white);
    private readonly Dictionary<string, int> portalSounds = new();
    private readonly Dictionary<int, float> portalCooldownUntil = new();
    private readonly Dictionary<int, int> lastPortalEntered = new();

    private bool pistolFired;
    private VRRig heldPlayer;
    private float heldDistance;
    private float nextHoldSend;

    private GameObject crosshair;
    private bool shootOrange;
    private bool portalsOpen;
    private bool playerInPortal;
    private bool wasGripping;
    private bool wasPrimary;
    private float nextPortalShot;
    private float nextPortalFlip;

    private void Awake() => Instance = this;

    public static void ToggleTravis()
    {
        if (travisId >= 0)
        {
            AssetTools.Destroy(ref travisId);
            return;
        }

        travisId = AssetTools.SpawnAt("travis", "TravisScott", new Vector3(-70f, 2f, -52f));
        AssetTools.Send("asset-setscale", travisId, Vector3.one * 0.38f);
    }

    public static void ToggleNuke()
    {
        if (nukeId >= 0)
        {
            AssetTools.Destroy(ref nukeId);
            AssetTools.Destroy(ref explosionId);
            return;
        }

        nukeId = AssetTools.SpawnAt("donationnuke", "plsdonatenuke", new Vector3(-64.16f, 2.99f, -82.07f));
        AssetTools.PlaySound(nukeId, "nuke", "nukesound");
        Instance.StartCoroutine(ExplodeLater(nukeId));
    }

    private static IEnumerator ExplodeLater(int nuke)
    {
        yield return new WaitForSeconds(6f);

        if (nukeId == nuke)
            explosionId = AssetTools.SpawnAt("donationnuke", "Explosion", new Vector3(-55.20f, 1.7f, -60.14f));
    }

    public static void TogglePistol()
    {
        if (pistolId >= 0)
        {
            StopPistol();
            return;
        }

        StopPortalGun();
        pistolId = AssetTools.Spawn("console.main1", "Pistol", 2);
    }

    public static void StopPistol() => AssetTools.Destroy(ref pistolId);

    public static void ToggleSword()
    {
        if (swordId >= 0)
        {
            AssetTools.Destroy(ref swordId);
            return;
        }

        AssetTools.Destroy(ref physicsGunId);
        Instance.heldPlayer = null;
        swordId = AssetTools.Spawn("console.main1", "Sword", 2);
        Instance.StartCoroutine(WhenSpawned(swordId, AddSwordTrigger));
    }

    public static void TogglePhysicsGun()
    {
        Instance.heldPlayer = null;

        if (physicsGunId >= 0)
        {
            AssetTools.Destroy(ref physicsGunId);
            return;
        }

        AssetTools.Destroy(ref swordId);
        physicsGunId = AssetTools.Spawn("console.main1", "PhysicsGun", 2);
    }

    public static void TogglePortalGun()
    {
        if (portalGunId >= 0)
        {
            StopPortalGun();
            return;
        }

        StopPistol();
        Instance.ResetPortals();
        portalGunId = AssetTools.Spawn("iimenu", "PortalGun", 2);
        Instance.PlayPortalSound("powerup", "portalgun_powerup");
    }

    private static void StopPortalGun()
    {
        if (portalGunId < 0)
            return;

        AssetTools.Destroy(ref portalGunId);
        Instance.ResetPortals();
    }

    private void LateUpdate()
    {
        ControllerInputPoller input = ControllerInputPoller.instance;
        if (input == null)
            return;

        bool grip = input.rightControllerGripFloat > 0.75f;
        bool trigger = input.rightControllerTriggerButton;
        bool primary = input.rightControllerPrimaryButton;

        UpdateLineGuns(grip, trigger);

        if (portalGunId >= 0 && AssetTools.Alive(portalGunId))
            UpdatePortalGun(grip && !wasGripping, trigger, primary && !wasPrimary);

        UpdatePlayerPortalSounds();

        wasGripping = grip;
        wasPrimary = primary;
    }

    private void UpdateLineGuns(bool grip, bool trigger)
    {
        bool hasLineGun = pistolId >= 0 || physicsGunId >= 0;

        if (!grip || !hasLineGun || portalGunId >= 0)
        {
            gunLine.Hide();
            if (!grip)
            {
                pistolFired = false;
                heldPlayer = null;
            }

            return;
        }

        Transform barrel = physicsGunId >= 0
            ? AssetTools.Get(physicsGunId)?.transform.Find("raypoint")
            : AssetTools.Get(pistolId)?.transform.Find("Model/RayPoint");
        barrel ??= GorillaTagger.Instance.rightHandTransform;

        RaycastHit hit = gunLine.Show(barrel);
        VRRig hitPlayer = hit.collider != null ? hit.collider.GetComponentInParent<VRRig>() : null;

        if (!trigger)
        {
            pistolFired = false;
            heldPlayer = null;
        }

        if (trigger && !pistolFired && hitPlayer?.Creator != null && AssetTools.Alive(pistolId))
        {
            ConsoleClass.ExecuteCommand("notify", hitPlayer.Creator.ActorNumber, "haha imagine getting shot");
            pistolFired = true;
        }

        if (!trigger || !AssetTools.Alive(physicsGunId))
            return;

        if (heldPlayer == null && hitPlayer?.Creator != null)
        {
            heldPlayer = hitPlayer;
            heldDistance = Mathf.Clamp(Vector3.Distance(barrel.position, hit.point), 0.5f, 128f);
            nextHoldSend = 0f;
        }

        if (heldPlayer?.Creator == null || Time.time < nextHoldSend)
            return;

        nextHoldSend = Time.time + 1f / 12f;
        Vector3 holdPoint = barrel.position + barrel.forward * (0.25f + heldDistance);
        ConsoleClass.ExecuteCommand("tpnv", heldPlayer.Creator.ActorNumber, ToTeleportArg(holdPoint));
    }

    private void UpdatePortalGun(bool gripPressed, bool trigger, bool primaryPressed)
    {
        GameObject gun = AssetTools.Get(portalGunId);
        Transform barrel = gun.transform.Find("PortalGun/Ray") ?? GorillaTagger.Instance.rightHandTransform;

        Physics.Raycast(barrel.position, barrel.forward, out RaycastHit ray, 512f, GTPlayer.Instance.locomotionEnabledLayers);
        Vector3 aim = ray.collider != null ? ray.point : barrel.position + barrel.forward * 20f;

        if (crosshair == null)
        {
            crosshair = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            crosshair.transform.localScale = Vector3.one * 0.025f;
            crosshair.GetComponent<Renderer>().material.color = Color.white;
            Destroy(crosshair.GetComponent<Collider>());
            DontDestroyOnLoad(crosshair);
        }

        crosshair.transform.position = aim;

        if (trigger && Time.time > nextPortalShot)
        {
            nextPortalShot = Time.time + 0.5f;
            GameObject otherPortal = AssetTools.Get(shootOrange ? BluePortal : OrangePortal);

            if (otherPortal != null && (ray.collider == null || Vector3.Distance(aim, otherPortal.transform.position) < 1f))
            {
                PlayPortalSound("invalid", "portal_invalid");
                return;
            }

            PlayPortalSound("shoot", "portalgun_blue");
            Vector3 normal = ray.collider != null ? ray.normal : -barrel.forward;
            Vector3 position = ray.collider != null ? aim + normal * 0.075f : aim;
            Quaternion rotation = Quaternion.LookRotation(normal, Vector3.up) * Quaternion.Euler(90f, 0f, 0f);
            SpawnPortal(shootOrange ? OrangePortal : BluePortal, position, rotation);
        }

        if (gripPressed && Time.time > nextPortalFlip)
        {
            nextPortalFlip = Time.time + 0.5f;
            shootOrange = !shootOrange;

            Color colour = shootOrange ? new Color32(255, 150, 0, 1) : new Color32(0, 183, 255, 1);
            foreach (string part in new[] { "PortalGun/Light", "PortalGun/Light/Tube" })
                if (gun.transform.Find(part)?.GetComponent<Renderer>() is Renderer renderer)
                    renderer.material.color = colour;

            PlayPortalSound("fizzle", "portalgun_fizzle");
        }

        if (!portalsOpen && AssetTools.Alive(BluePortal) && AssetTools.Alive(OrangePortal))
        {
            AddViewTrigger(BluePortal, OrangePortal);
            AddViewTrigger(OrangePortal, BluePortal);
            PlayPortalSound("open", shootOrange ? "portal_open1" : "portal_open2");
            portalsOpen = true;
        }

        if (primaryPressed && (AssetTools.Alive(BluePortal) || AssetTools.Alive(OrangePortal)))
        {
            PlayPortalSound("close", "portal_close");
            ClosePortals();
        }
    }

    private void UpdatePlayerPortalSounds()
    {
        GameObject blue = AssetTools.Get(BluePortal);
        GameObject orange = AssetTools.Get(OrangePortal);
        if (!AssetTools.Alive(BluePortal) || !AssetTools.Alive(OrangePortal) || GorillaTagger.Instance == null)
            return;

        Vector3 body = GorillaTagger.Instance.bodyCollider.transform.position;
        bool inPortal = Vector3.Distance(blue.transform.position, body) < 0.6f || Vector3.Distance(orange.transform.position, body) < 0.6f;

        if (inPortal != playerInPortal)
            PlayPortalSound(inPortal ? "enter" : "exit", inPortal ? "portal_enter1" : "portal_exit1");

        playerInPortal = inPortal;
    }

    private void PlayPortalSound(string slot, string sound, Vector3? position = null)
    {
        int id = portalSounds.GetValueOrDefault(slot, -1);
        AssetTools.DestroyIfExists(ref id);

        portalSounds[slot] = position.HasValue
            ? AssetTools.SpawnAt("portal", sound, position.Value)
            : AssetTools.Spawn("portal", sound, 2);
    }

    private void ClosePortals()
    {
        int blue = BluePortal, orange = OrangePortal;
        AssetTools.DestroyIfExists(ref blue);
        AssetTools.DestroyIfExists(ref orange);
        portalsOpen = false;
    }

    private void ResetPortals()
    {
        ClosePortals();
        shootOrange = false;
        playerInPortal = false;
        nextPortalShot = 0f;
        nextPortalFlip = 0f;
        portalCooldownUntil.Clear();
        lastPortalEntered.Clear();

        if (crosshair != null)
            Destroy(crosshair);

        foreach (string slot in new List<string>(portalSounds.Keys))
        {
            int id = portalSounds[slot];
            AssetTools.DestroyIfExists(ref id);
        }

        portalSounds.Clear();
    }

    private void SpawnPortal(int id, Vector3 position, Quaternion rotation)
    {
        if (AssetTools.Get(id) != null)
            AssetTools.Send("asset-destroy", id);

        AssetTools.Send("asset-spawn", "iimenu", id == BluePortal ? "BluePortal" : "OrangePortal", id);
        AssetTools.Send("asset-setposition", id, position);
        AssetTools.Send("asset-setrotation", id, rotation);

        int other = id == BluePortal ? OrangePortal : BluePortal;
        StartCoroutine(WhenSpawned(id, portal => AddPortalTrigger(portal, id, other)));
    }

    private static IEnumerator WhenSpawned(int id, Action<GameObject> onSpawned)
    {
        for (float waited = 0f; waited < 3f; waited += Time.deltaTime)
        {
            GameObject obj = AssetTools.Get(id);
            if (obj != null)
            {
                onSpawned(obj);
                yield break;
            }

            yield return null;
        }
    }

    private void AddViewTrigger(int portalId, int otherId)
    {
        Transform view = AssetTools.Get(portalId)?.transform.Find("Rim/View");
        if (view == null)
            return;

        PortalTrigger trigger = view.GetComponent<PortalTrigger>() ?? view.gameObject.AddComponent<PortalTrigger>();
        trigger.ThisPortal = portalId;
        trigger.OtherPortal = otherId;
    }

    private static GameObject AddTriggerBox(GameObject root, string name, out PortalMarker marker)
    {
        marker = null;
        MeshFilter mesh = Array.Find(root.GetComponentsInChildren<MeshFilter>(true), m => m.sharedMesh != null);
        if (mesh == null)
            return null;

        Transform old = mesh.transform.Find(name);
        if (old != null)
            Destroy(old.gameObject);

        Bounds bounds = mesh.sharedMesh.bounds;
        Vector3 size = bounds.size;
        int thinAxis = size.y < size.x && size.y < size.z ? 1 : size.z < size.x && size.z < size.y ? 2 : 0;

        for (int axis = 0; axis < 3; axis++)
            size[axis] = axis == thinAxis ? Mathf.Max(size[axis], 0.22f) : size[axis] * 1.25f;

        Vector3 normal = Vector3.zero;
        normal[thinAxis] = -1f;

        GameObject box = new(name);
        box.transform.SetParent(mesh.transform, false);
        box.transform.localPosition = normal * (size[thinAxis] * 0.5f + 0.02f);

        BoxCollider collider = box.AddComponent<BoxCollider>();
        collider.isTrigger = true;
        collider.center = bounds.center;
        collider.size = size;

        Rigidbody body = box.AddComponent<Rigidbody>();
        body.isKinematic = true;
        body.useGravity = false;
        body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;

        marker = box.AddComponent<PortalMarker>();
        marker.LocalNormal = normal;
        marker.Extent = size[thinAxis] * 0.5f;
        marker.Root = mesh.transform;
        marker.LocalCenter = bounds.center;
        marker.Renderer = mesh.GetComponent<Renderer>();
        return box;
    }

    private static void AddSwordTrigger(GameObject sword) => AddTriggerBox(sword, "__SwordTrigger", out _)?.AddComponent<SwordTrigger>();

    private static void AddPortalTrigger(GameObject portal, int id, int otherId)
    {
        GameObject box = AddTriggerBox(portal, "__PortalTrigger", out _);
        if (box == null)
            return;

        PortalTrigger trigger = box.AddComponent<PortalTrigger>();
        trigger.ThisPortal = id;
        trigger.OtherPortal = otherId;
    }

    private static Vector3 ToTeleportArg(Vector3 position) =>
        position + GorillaTagger.Instance.bodyCollider.transform.position - GorillaTagger.Instance.transform.position;

    private static PortalMarker Marker(int portalId) => AssetTools.Get(portalId)?.GetComponentInChildren<PortalMarker>(true);

    private void TeleportPlayer(Collider collider, int entryId, int exitId)
    {
        if (portalGunId < 0 || !AssetTools.Alive(portalGunId))
            return;

        VRRig rig = collider.GetComponentInParent<VRRig>();
        if (rig == null && (collider == GorillaTagger.Instance.bodyCollider || collider == GorillaTagger.Instance.headCollider))
            rig = VRRig.LocalRig;

        int actor = rig?.Creator?.ActorNumber ?? 0;
        if (actor <= 0 || Time.time < portalCooldownUntil.GetValueOrDefault(actor) || lastPortalEntered.GetValueOrDefault(actor) == entryId)
            return;

        PortalMarker entry = Marker(entryId);
        PortalMarker exit = Marker(exitId);
        if (entry == null || exit == null)
            return;

        Collider body = rig.isLocal ? GorillaTagger.Instance.bodyCollider : LargestCollider(rig);
        Vector3 playerPos = body != null ? body.bounds.center : rig.transform.position;

        Vector3 entryNormal = entry.Normal;
        Vector3 entryUp = entry.Up;
        if (Vector3.Dot(entryNormal, playerPos - entry.Center) > 0f)
            entryNormal = -entryNormal;
        Vector3 entryRight = Vector3.Cross(entryUp, entryNormal).normalized;

        Vector3 exitNormal = exit.Normal;
        Vector3 exitUp = exit.Up;
        float probe = Mathf.Max(0.25f, exit.Extent);
        int mask = DTASLOIUtils.NoInvisLayerMask();
        if (Physics.Raycast(exit.Center, exitNormal, probe, mask, QueryTriggerInteraction.Ignore) &&
            !Physics.Raycast(exit.Center, -exitNormal, probe, mask, QueryTriggerInteraction.Ignore))
            exitNormal = -exitNormal;
        Vector3 exitRight = Vector3.Cross(exitUp, exitNormal).normalized;

        Vector3 offset = entry.PointOnPlane(playerPos, entryNormal) - entry.Center;
        Vector3 exitPos = exit.Center
                        + exitRight * Vector3.Dot(offset, entryRight)
                        + exitUp * (Vector3.Dot(offset, entryUp) + PortalExitUp)
                        + exitNormal * (exit.Extent + 1f);

        Vector3 localVelocity = Quaternion.Inverse(Quaternion.LookRotation(entryNormal, entryUp)) * Velocity.Estimate(actor, rig.transform.position);
        localVelocity.z = -localVelocity.z;
        Vector3 exitVelocity = Quaternion.LookRotation(exitNormal, exitUp) * localVelocity;
        if (exitVelocity.magnitude < PortalMinExitSpeed)
            exitVelocity = exitNormal * PortalMinExitSpeed;

        ConsoleClass.ExecuteCommand("tp", actor, ToTeleportArg(exitPos));
        ConsoleClass.ExecuteCommand("vel", actor, exitVelocity);

        lastPortalEntered[actor] = entryId;
        portalCooldownUntil[actor] = Time.time + PortalCooldown;
        Velocity.Reset(actor, rig.transform.position);
    }

    private void TeleportObject(GameObject obj, int exitId)
    {
        PlayPortalSound("objectExit", "portal_exit1", obj.transform.position);

        PortalMarker exit = Marker(exitId);
        if (exit == null)
            return;

        Vector3 exitNormal = exit.Normal;
        Rigidbody body = obj.GetComponentInParent<Rigidbody>();
        if (body != null)
            body.linearVelocity = exitNormal * body.linearVelocity.magnitude * 1.2f;

        obj.transform.position = exit.Center + exitNormal * (exit.Extent + 0.35f) + exit.Up * PortalExitUp;
        obj.transform.rotation = Quaternion.LookRotation(exitNormal, exit.Up);

        if (obj.TryGetComponent(out Collider collider))
            StartCoroutine(DisableBriefly(collider));
    }

    private static IEnumerator DisableBriefly(Collider collider)
    {
        collider.enabled = false;
        yield return new WaitForSeconds(0.1f);

        if (collider != null)
            collider.enabled = true;
    }

    private static Collider LargestCollider(VRRig rig)
    {
        Collider best = null;
        foreach (Collider collider in rig.GetComponentsInChildren<Collider>(true))
            if (collider.enabled && (best == null || collider.bounds.size.sqrMagnitude > best.bounds.size.sqrMagnitude))
                best = collider;

        return best;
    }

    public class PortalMarker : MonoBehaviour
    {
        public Vector3 LocalNormal = Vector3.forward;
        public float Extent = 0.1f;
        public Transform Root;
        public Vector3 LocalCenter;
        public Renderer Renderer;

        private Transform Space => Root != null ? Root : transform;

        public Vector3 Center => Renderer != null ? Renderer.bounds.center : Space.TransformPoint(LocalCenter);

        public Vector3 Normal => Space.TransformDirection(LocalNormal).normalized;

        public Vector3 Up
        {
            get
            {
                Vector3 up = Vector3.ProjectOnPlane(Space.up, Normal);
                return (up.sqrMagnitude < 0.001f ? Vector3.ProjectOnPlane(Space.right, Normal) : up).normalized;
            }
        }

        public Vector3 PointOnPlane(Vector3 point, Vector3 normal)
        {
            Collider collider = GetComponent<Collider>();
            if (collider == null)
                return point;

            Vector3 closest = collider.ClosestPoint(point);
            return closest - normal * Vector3.Dot(closest - Center, normal);
        }
    }

    public class PortalTrigger : MonoBehaviour
    {
        private static readonly string[] TeleportableTypes = ["ThrowableBug", "SlingshotProjectile"];

        public int ThisPortal;
        public int OtherPortal;

        private void OnTriggerEnter(Collider other)
        {
            bool isPlayer = other.GetComponentInParent<VRRig>() != null ||
                            other == GorillaTagger.Instance.bodyCollider ||
                            other == GorillaTagger.Instance.headCollider;

            if (isPlayer)
                Instance.TeleportPlayer(other, ThisPortal, OtherPortal);
            else if (Array.Exists(TeleportableTypes, type => other.GetComponent(type) != null))
                Instance.TeleportObject(other.gameObject, OtherPortal);
        }

        private void OnTriggerStay(Collider other)
        {
            if (other.GetComponentInParent<VRRig>() != null)
                Instance.TeleportPlayer(other, ThisPortal, OtherPortal);
        }
    }

    public class SwordTrigger : MonoBehaviour
    {
        private readonly Dictionary<int, float> nextHit = new();

        private void OnTriggerEnter(Collider other)
        {
            VRRig rig = other.GetComponentInParent<VRRig>();
            if (rig == null || rig.isLocal || rig.Creator == null)
                return;

            int actor = rig.Creator.ActorNumber;
            if (Time.time < nextHit.GetValueOrDefault(actor))
                return;

            nextHit[actor] = Time.time + 1f;
            ConsoleClass.ExecuteCommand("notify", actor, "haha imagine getting hit");
        }
    }

    private static class Velocity
    {
        private static readonly Dictionary<int, (Vector3 Position, float Time, Vector3 Smoothed)> Last = new();

        public static Vector3 Estimate(int actor, Vector3 position)
        {
            if (!Last.TryGetValue(actor, out var last) || (position - last.Position).sqrMagnitude > 25f)
            {
                Reset(actor, position);
                return Vector3.zero;
            }

            Vector3 velocity = (position - last.Position) / Mathf.Max(Time.time - last.Time, 0.0001f);
            Vector3 smoothed = Vector3.Lerp(last.Smoothed, velocity, 0.35f);
            Last[actor] = (position, Time.time, smoothed);
            return smoothed;
        }

        public static void Reset(int actor, Vector3 position) => Last[actor] = (position, Time.time, Vector3.zero);
    }
}
