using UnityEngine;

/// <summary>
/// Makes a UI element bigger on mobile by multiplying its localScale once, on Awake.
/// Put it on the specific elements (buttons, panels, texts...) that should grow on mobile.
/// Uses UnityEngine.Device.Application so the Device Simulator also triggers it.
///
/// Note: Layout Groups ignore localScale when placing children, so a scaled element
/// inside one keeps the same slot and may overlap its neighbours.
/// </summary>
[DisallowMultipleComponent]
public class MobileUIScale : MonoBehaviour
{
    [SerializeField, Min(0.1f)]
    private float mobileMultiplier = 1.25f;

    private void Awake()
    {
        if (!UnityEngine.Device.Application.isMobilePlatform) return;

        transform.localScale *= mobileMultiplier;
    }
}
