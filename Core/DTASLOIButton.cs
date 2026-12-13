using System;
using UnityEngine;

namespace DTASLOI.Core;

public class DTASLOIButton : MonoBehaviour
{
    private static float lastPressTime;
    public Action OnPress;

    private void Awake()
    {
        gameObject.SetLayer(UnityLayer.GorillaInteractable);

        if (GetComponent<Collider>() == null)
            gameObject.AddComponent<BoxCollider>();

        foreach (Collider collider in GetComponentsInChildren<Collider>(true))
            collider.isTrigger = true;
    }

    private void OnTriggerEnter(Collider other)
    {
        if (Time.time - lastPressTime < 0.2f)
            return;

        GorillaTriggerColliderHandIndicator hand = other.GetComponentInParent<GorillaTriggerColliderHandIndicator>();
        if (hand == null || hand.isLeftHand)
            return;

        lastPressTime = Time.time;
        OnPress?.Invoke();
        GorillaTagger.Instance.StartVibration(false, 0.3f, 0.15f);
        Plugin.PlaySound(Plugin.DTASLOIClick);
    }
}
