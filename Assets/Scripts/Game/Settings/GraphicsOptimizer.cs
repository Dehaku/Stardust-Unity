using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// A web build starts with every picture effect on (PictureEffects). This watches the frame rate for the first two minutes in a game (FrameRateWatch) and, when it is
/// too slow, says "Optimizing Graphics" and switches the glow, the fine shadows and the bounced light off. It does so once: the switches are saved off, and a player
/// who puts one back on keeps it. Reset to defaults on the Graphics page lets it watch again, from the next start. Web builds only.
/// </summary>
public sealed class GraphicsOptimizer : MonoBehaviour
{
    const string DoneKey = "graphics.optimized";
    const int FramesBefore = 5;        // the message is on screen before the change, which can hold up a frame
    const float ShownSeconds = 3f, FadeSeconds = 0.4f;

    readonly FrameRateWatch watch = new FrameRateWatch();
    bool optimizing;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Make()
    {
        if (!GameSettings.Web || !GameSettings.Ready || Prefs.GetInt(DoneKey) != 0) return;
        var go = new GameObject("Graphics optimizer");
        DontDestroyOnLoad(go);
        go.AddComponent<GraphicsOptimizer>();
    }

    /// <summary>The effects are back on their defaults: watch again from the next start.</summary>
    public static void Forget() => Prefs.DeleteKey(DoneKey);

    static bool AnyOn => GameSettings.Glow.GetValue() || GameSettings.FineShadows.GetValue() || GameSettings.BouncedLight.GetValue();

    void Update()
    {
        if (optimizing) return;
        if (SceneFlow.InMenu || LoadingScreen.Showing || !Application.isFocused) { watch.Interrupt(); return; }
        bool slow = watch.Frame(Time.unscaledDeltaTime);
        if (slow && AnyOn) { optimizing = true; StartCoroutine(Optimize()); }
        else if (watch.Over) Destroy(gameObject);
    }

    IEnumerator Optimize()
    {
        CanvasGroup message = Message();
        for (int i = 0; i < FramesBefore; i++) yield return null;

        GameSettings.Glow.SetValue(false);
        GameSettings.FineShadows.SetValue(false);
        GameSettings.BouncedLight.SetValue(false);
        Prefs.SetInt(DoneKey, 1);
        GameSettings.SaveNow();
        Debug.Log("[Stardust] Under " + FrameRateWatch.SlowFps + " fps for " + FrameRateWatch.SlowSeconds + " s: glow, fine shadows and bounced light are now off.");

        yield return new WaitForSecondsRealtime(ShownSeconds);
        for (float t = 0f; t < FadeSeconds; t += Time.unscaledDeltaTime)
        {
            message.alpha = 1f - t / FadeSeconds;
            yield return null;
        }
        Destroy(gameObject);
    }

    /// <summary>The message, on a canvas of its own above every window. It takes no clicks.</summary>
    CanvasGroup Message()
    {
        var root = new GameObject("Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(CanvasGroup));
        root.transform.SetParent(transform, false);
        var canvas = root.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 90; // above the story cards and dialogs (80), under the loading screen
        var scaler = root.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        var group = root.GetComponent<CanvasGroup>();
        group.blocksRaycasts = false;
        group.interactable = false;

        RectTransform panel = Ui.Node("Message", root.transform);
        panel.anchorMin = panel.anchorMax = panel.pivot = new Vector2(0.5f, 0.5f);
        panel.anchoredPosition = new Vector2(0f, 150f); // above the ship
        panel.sizeDelta = new Vector2(460f, 84f);
        Ui.Frame(panel, new Color(0.02f, 0.035f, 0.055f, 0.94f), new Color(Ui.Accent.r, Ui.Accent.g, Ui.Accent.b, 0.55f)); // as the HUD strip's own messages
        Ui.Label(panel, "Optimizing Graphics", 30f, Ui.Text, UiWeight.Bold, TextAlignmentOptions.Midline).rectTransform.Stretch();
        return group;
    }
}
