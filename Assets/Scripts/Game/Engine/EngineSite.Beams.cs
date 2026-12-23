using System.Collections.Generic;
using UnityEngine;

/// <summary>The tractor array's beams: from its three dishes to the asteroids it reels in. World lines set again every frame, so an origin shift is nothing to them.</summary>
public sealed partial class EngineSite
{
    readonly List<LineRenderer> beamLines = new List<LineRenderer>();
    readonly List<Transform> dishes = new List<Transform>();
    Material beamMaterial;
    float feedUntil;

    /// <summary>The array drops something in the mouth: the grinder works for a moment.</summary>
    public void Feed() => feedUntil = Time.time + 1f;

    /// <summary>The top of the Planet laser's tower, where its beam leaves.</summary>
    public Vector3 LaserTop => sectionRoots[(int)EngineSection.PlanetLaser].TransformPoint(new Vector3(0f, 41f, 0f));

    public void DrawBeams(IReadOnlyList<EngineHaul> hauls)
    {
        for (int i = beamLines.Count; i < hauls.Count; i++)
        {
            if (beamMaterial == null)
            {
                beamMaterial = new Material(Shader.Find("Sprites/Default")) { hideFlags = HideFlags.DontSave }; // unlit, takes the line's colours (as the clamps' guide beam)
                materials.Add(beamMaterial);
            }
            var go = new GameObject("Array beam");
            go.transform.SetParent(transform, false);
            var made = go.AddComponent<LineRenderer>();
            made.sharedMaterial = beamMaterial;
            made.useWorldSpace = true;
            made.positionCount = 2;
            made.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            made.receiveShadows = false;
            made.startColor = new Color(0.45f, 0.9f, 1f, 0.75f);
            made.endColor = new Color(0.45f, 0.9f, 1f, 0.18f);
            beamLines.Add(made);
        }
        for (int i = 0; i < beamLines.Count; i++)
        {
            bool on = i < hauls.Count && dishes.Count > 0 && hauls[i].Sunk < 0.8f;
            LineRenderer line = beamLines[i];
            if (line.enabled != on) line.enabled = on;
            if (!on) continue;
            float pulse = 0.85f + 0.15f * Mathf.Sin(Time.time * 9f + i);
            line.startWidth = 1.2f * pulse;
            line.endWidth = Mathf.Max(3f, hauls[i].Radius * 0.9f) * pulse;
            line.SetPosition(0, dishes[i % dishes.Count].position);
            line.SetPosition(1, WorldOrigin.ToUnity(hauls[i].Position));
        }
    }
}
