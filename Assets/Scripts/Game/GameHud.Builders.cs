using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The HUD's Builders panel (above the flight readout, bottom right): how many drones are out of how many, the jobs waiting, and what
/// is wrong when something is ("No Builder bay", "No power"), or a CREATIVE tag in creative mode (no drones then). Shown in build mode and whenever there is work queued. Also the removal
/// spinner at the centre of the screen: a ring that fills while X is held to remove a selection or a part and what hangs
/// off it, with what it will do under it.
/// </summary>
public partial class GameHud
{
    [Header("Builders (made by Stardust/Build Game Scene)")]
    [SerializeField] RectTransform buildersPanel;
    [SerializeField] TMP_Text buildersText;
    [Tooltip("The removal spinner: a ring in the middle of the screen, shown while X is held to remove several parts.")]
    [SerializeField] RectTransform removeSpinner;
    [Tooltip("The spinner's faint full ring, and the bright ring that fills (a radial Image; the HUD gives both a ring sprite).")]
    [SerializeField] Image removeTrack;
    [SerializeField] Image removeFill;
    [SerializeField] TMP_Text removeLabel;

    static Sprite ringSprite;

    partial void UpdateBuilders(PlayerState state)
    {
        UpdateRemoveSpinner();
        if (buildersPanel == null || buildersText == null || ship == null || ship.Assembly == null || ship.Assembly.Queue == null) return;
        BuilderQueue queue = ship.Assembly.Queue;
        bool show = (build != null && build.Active) || queue.Jobs.Count > 0;
        buildersPanel.gameObject.SetActive(show);
        if (!show) return;

        int jobs = queue.Jobs.Count;
        int waiting = queue.Waiting;
        sb.Clear();
        bool creative = player.Creative;
        sb.Append("<color=#").Append(Ui.HexAccent).Append("><cspace=0.06em><b>BUILDERS</b></cspace></color>   ");
        if (creative) sb.Append("<color=#").Append(Hex(accent)).Append("><b>CREATIVE</b></color>   <size=88%>[").Append(KeyBindings.KeyText("Hud", "Creative", "End")).Append("] to leave</size>\n");
        else sb.Append("<b>").Append(queue.DronesBusy).Append(" of ").Append(queue.DroneCount).Append("</b> drones out   <b>").Append(waiting).Append("</b> waiting\n");
        if (creative && jobs == 0)
            sb.Append("<color=#" + Ui.HexDim + ">Parts are free and build at once</color>");
        else if (!queue.HasBay)
            sb.Append("<color=#").Append(Hex(alert)).Append(">No Builder bay here or docked").Append(jobs > 0 ? ": jobs wait" : "").Append("</color>");
        else if (!ship.Assembly.BuildersPowered)
            sb.Append("<color=#").Append(Hex(alert)).Append(">No power: drones hold still</color>");
        else if (jobs > 0)
        {
            sb.Append("<color=#").Append(Hex(accent)).Append(">Building</color> ").Append(jobs).Append(jobs == 1 ? " job" : " jobs");
            int lowest = int.MaxValue, highest = 0;
            foreach (BuildJob j in queue.Jobs) if (j.HasDrone) { lowest = Mathf.Min(lowest, j.DroneTier); highest = Mathf.Max(highest, j.DroneTier); }
            if (highest > 0) sb.Append(", drones T").Append(lowest == highest ? lowest.ToString() : lowest + "-" + highest);
            }
        else
            sb.Append("<color=#" + Ui.HexDim + ">Idle</color>");
        Put(buildersText, sb);
    }

    /// <summary>The ring fills over the hold time; the label says what is being removed. Hidden unless X is being held for it.</summary>
    void UpdateRemoveSpinner()
    {
        if (removeSpinner == null) return;
        bool holding = build != null && build.Active && build.RemoveHolding;
        removeSpinner.gameObject.SetActive(holding);
        if (!holding) return;
        if (removeFill != null)
        {
            if (removeFill.sprite == null) { removeFill.sprite = RingSprite(); if (removeTrack != null) removeTrack.sprite = removeFill.sprite; }
            removeFill.fillAmount = build.RemoveProgress;
        }
        if (removeLabel != null && removeLabel.text != build.RemoveLabel) removeLabel.text = build.RemoveLabel;
    }

    /// <summary>A white ring with soft edges, made in code (a radial Image needs a sprite).</summary>
    static Sprite RingSprite()
    {
        if (ringSprite != null) return ringSprite;
        const int size = 128;
        const float outer = size * 0.5f - 1f, inner = size * 0.5f * 0.72f;
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = "Ring", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.HideAndDontSave };
        var pixels = new Color32[size * size];
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(size * 0.5f, size * 0.5f));
                float a = Mathf.Clamp01(outer - d) * Mathf.Clamp01(d - inner);
                pixels[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
            }
        texture.SetPixels32(pixels);
        texture.Apply(false, true);
        ringSprite = Sprite.Create(texture, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f);
        ringSprite.hideFlags = HideFlags.HideAndDontSave;
        return ringSprite;
    }
}
