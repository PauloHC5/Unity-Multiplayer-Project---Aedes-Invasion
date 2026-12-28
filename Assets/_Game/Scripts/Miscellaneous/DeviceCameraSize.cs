using System;
using UnityEngine;

/// <summary>
/// Orthographic size da câmera por tipo de dispositivo. Usado como campo serializado
/// no GameManager, que chama Apply quando a cena de jogo carrega.
///
/// isMobilePlatform é true em Android/iOS e também em WebGL rodando num navegador
/// de celular. No Editor, só fica true dentro do Device Simulator.
/// </summary>
[Serializable]
public class DeviceCameraSize
{
    public float desktopSize = 20f;
    public float mobileSize = 16f;

    public void Apply(Camera cam)
    {
        if (cam == null || !cam.orthographic) return;
        // UnityEngine.Device.Application (not UnityEngine.Application): the Device Simulator
        // only overrides the values read through UnityEngine.Device. In builds they're identical.
        cam.orthographicSize = UnityEngine.Device.Application.isMobilePlatform ? mobileSize : desktopSize;
    }
}
