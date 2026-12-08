using UnityEngine;
#if UNITY_WEBGL && !UNITY_EDITOR
using System.Runtime.InteropServices;
#endif

/// <summary>
/// What a web build needs from the browser (Assets/Plugins/WebGL/StardustWeb.jslib): the pointer locked while the right or middle mouse
/// button steers, so turning doesn't stop at the window's edge, and browser shortcuts kept from the browser while the game has focus (in
/// fullscreen all of them, Ctrl+W included; in a window the ones a page may stop, which Ctrl+W, Ctrl+T and Ctrl+N are not). Does nothing
/// anywhere else. It makes itself when the game starts.
/// </summary>
public sealed class WebShell : MonoBehaviour
{
#if UNITY_WEBGL && !UNITY_EDITOR
    [DllImport("__Internal")] static extern void StardustWeb_Init();
    [DllImport("__Internal")] static extern void StardustWeb_SetSteer(bool allowed);

    bool steer = true;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Create()
    {
        var go = new GameObject("Web shell");
        DontDestroyOnLoad(go);
        go.AddComponent<WebShell>();
    }

    void Start() => StardustWeb_Init();

    void Update()
    {
        // Not while the HUD is being arranged: the right button drags panels there.
        bool allowed = !HudArranger.Arranging;
        if (allowed == steer) return;
        steer = allowed;
        StardustWeb_SetSteer(allowed);
    }
#endif
}
