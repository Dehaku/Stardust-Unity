using System.Collections.Generic;
using System.Reflection;
using TMPro;
using UnityEngine;

/// <summary>
/// Frees the text of closed windows. TextMesh Pro keeps about 20 KB for each text it has ever drawn, hidden or not. A window that has been closed for a while
/// lets go of that; its texts make it again by themselves when the window next opens (they rebuild then anyway). WindowFrame tells it what closes.
/// </summary>
public sealed class TextMemory : MonoBehaviour
{
    /// <summary>How long a window must be closed: one opened and closed all the time keeps its text.</summary>
    public const float AfterSeconds = 20f;
    const int TextsPerFrame = 40;

    // TMP_Text.textInfo makes one for a text that never had any, so the field is read instead.
    static readonly FieldInfo Info = typeof(TMP_Text).GetField("m_textInfo", BindingFlags.Instance | BindingFlags.NonPublic);

    static readonly List<(Transform window, float at)> closed = new List<(Transform, float)>();
    static readonly List<TMP_Text> texts = new List<TMP_Text>();
    static int next;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { closed.Clear(); texts.Clear(); next = 0; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Create()
    {
        if (Info == null || FindAnyObjectByType<TextMemory>() != null) return;
        var go = new GameObject("Text memory");
        DontDestroyOnLoad(go);
        go.AddComponent<TextMemory>();
    }

    public static void Closed(Transform window)
    {
        Opened(window);
        closed.Add((window, Time.realtimeSinceStartup));
    }

    public static void Opened(Transform window)
    {
        for (int i = closed.Count - 1; i >= 0; i--) if (closed[i].window == window) closed.RemoveAt(i);
    }

    void Update()
    {
        if (next < texts.Count)
        {
            for (int end = Mathf.Min(next + TextsPerFrame, texts.Count); next < end; next++) Free(texts[next]);
            if (next >= texts.Count) { texts.Clear(); next = 0; }
            return;
        }
        if (closed.Count == 0 || Time.realtimeSinceStartup - closed[0].at < AfterSeconds) return;
        Transform window = closed[0].window;
        closed.RemoveAt(0);
        if (window != null && !window.gameObject.activeInHierarchy) window.GetComponentsInChildren(true, texts);
    }

    /// <summary>Lets go of what a hidden text keeps. A shown one, or an input field's (its caret reads it), is left alone.</summary>
    public static bool Free(TMP_Text text)
    {
        if (text == null || text.gameObject.activeInHierarchy || Info == null) return false;
        if (!(Info.GetValue(text) is TMP_TextInfo info) || info.characterInfo == null || info.characterInfo.Length <= 1) return false;
        if (text.GetComponentInParent<TMP_InputField>(true) != null) return false;
        info.characterCount = info.spriteCount = info.spaceCount = info.wordCount = info.linkCount = info.lineCount = info.pageCount = 0;
        info.characterInfo = new TMP_CharacterInfo[1];
        for (int i = 0; info.meshInfo != null && i < info.meshInfo.Length; i++)
        {
            Mesh mesh = info.meshInfo[i].mesh;
            if (mesh != null) mesh.Clear(false);
            info.meshInfo[i] = new TMP_MeshInfo { mesh = mesh, material = info.meshInfo[i].material }; // without vertices it makes them anew
        }
        return true;
    }
}
