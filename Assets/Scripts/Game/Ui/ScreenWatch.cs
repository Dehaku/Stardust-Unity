using UnityEngine;

/// <summary>
/// A diagnostic for the web build's "menus don't show until I leave full screen" report: writes one console line whenever the screen's size,
/// full-screen state, the menus-open flag (ShipControls.MenuBlock: Settings) or the Operations window (CraftingWindow.Showing) changes, with what the game sees then (Screen and Display sizes, DPI, focus).
/// A console export taken when it happens shows whether the menu opened but wasn't drawn, or never opened. Checks twice a second; logs only changes.
/// </summary>
public sealed class ScreenWatch : MonoBehaviour
{
    const float Interval = 0.5f;
    int width = -1, height = -1, renderW = -1, renderH = -1;
    bool full, block, focused;
    float next;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Create()
    {
        if (FindFirstObjectByType<ScreenWatch>() != null) return;
        // Whether the web build's multithreading took: 0 job workers means every job (voxel meshes, colliders) runs on the main thread,
        // usually because the page isn't cross-origin isolated (the server must send the COOP and COEP headers).
        Debug.Log($"[Stardust] Threads: {Unity.Jobs.LowLevel.Unsafe.JobsUtility.JobWorkerCount} job workers, {SystemInfo.processorCount} cores");
        var go = new GameObject("Screen Watch");
        DontDestroyOnLoad(go);
        go.AddComponent<ScreenWatch>();
    }

    void Update()
    {
        if (Time.unscaledTime < next) return;
        next = Time.unscaledTime + Interval;
        Display d = Display.main;
        int rw = d != null ? d.renderingWidth : 0, rh = d != null ? d.renderingHeight : 0;
        bool menus = ShipControls.MenuBlock || CraftingWindow.Showing;
        if (Screen.width == width && Screen.height == height && Screen.fullScreen == full && rw == renderW && rh == renderH && menus == block
            && Application.isFocused == focused) return;
        string what = width < 0 ? "start" : (Screen.width != width || Screen.height != height || rw != renderW || rh != renderH) ? "size"
            : Screen.fullScreen != full ? "full screen" : menus != block ? "menus" : "focus";
        width = Screen.width; height = Screen.height; full = Screen.fullScreen; renderW = rw; renderH = rh; block = menus; focused = Application.isFocused;
        Debug.Log($"[Stardust] Screen ({what}): {width}x{height}, rendering {rw}x{rh}, full screen {full} ({Screen.fullScreenMode}), dpi {Screen.dpi:0}, menus open {menus}, focused {focused}");
    }
}
