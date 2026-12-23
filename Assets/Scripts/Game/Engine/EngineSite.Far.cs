using UnityEngine;

/// <summary>
/// The engine site from far away (over SiteLayout.FarFrom metres from the camera): a plain deck, shaft and one block for each section, at the height it is
/// built to. A web build's depth buffer can only tell distances apart by some metres there (SiteLayout.DepthStep), so faces close behind one another
/// flicker. The far model has none: its three layers are each drawn a few depth steps nearer the camera than the one behind, and as much smaller, which
/// covers the same pixels. It is also squeezed in with the planet, whose far stand-in is drawn nearer than it is beyond half the camera's reach.
/// </summary>
public sealed partial class EngineSite
{
    /// <summary>As the streamer's big stand-ins (AsteroidStreamer.Bodies): true distance up to this share of the far plane, and never past the other.</summary>
    const double TrueDrawFraction = 0.5, MostDrawFraction = 0.8;

    Transform farShaft, farDeck, farBuildings;
    Renderer farDeckLook;
    Material[] farOpen, farShut;
    Mesh buildingsMesh;
    Vector3[] buildingsFull, buildingsNow;
    int[] buildingOf;
    /// <summary>How far under the deck the planet's middle is, and how far from there its ground is on average (its far stand-in's size).</summary>
    float planetBelow, groundRadius;
    bool isFar, farStale;

    void BuildFar(float ground, float planetRadius)
    {
        groundRadius = ground;
        planetBelow = planetRadius + (float)EngineRules.DeckHeight;
        farShaft = FarPart("Far shaft", SiteLayout.FarShaft(planetBelow - groundRadius + 5f), steel); // to the stand-in's ground
        farDeck = FarPart("Far deck", SiteLayout.FarDeck(), pale, orange, dark, dark);
        farDeckLook = farDeck.GetComponent<Renderer>();
        farOpen = new[] { pale, orange, dark, dark };
        farShut = new[] { pale, orange, dark, steel };
        SiteShape blocks = SiteLayout.FarBuildings();
        farBuildings = FarPart("Far buildings", blocks, steel, orange, pale, glass, gold);
        buildingsMesh = farBuildings.GetComponent<MeshFilter>().sharedMesh;
        buildingsMesh.MarkDynamic();
        buildingsFull = buildingsMesh.vertices;
        buildingsNow = new Vector3[buildingsFull.Length];
        buildingOf = blocks.Tags.ToArray();
        farStale = true;
        var late = gameObject.AddComponent<EngineSiteLate>();
        late.Site = this;
    }

    Transform FarPart(string name, SiteShape shape, params Material[] bands)
    {
        var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
        go.SetActive(false);
        go.transform.SetParent(transform, false);
        go.GetComponent<MeshFilter>().sharedMesh = Keep(ToMesh(shape));
        var r = go.GetComponent<MeshRenderer>();
        r.sharedMaterials = bands;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        return go.transform;
    }

    /// <summary>The blocks at the heights the sections are shown at; one not begun is shrunk to nothing.</summary>
    void RefreshFar()
    {
        farStale = false;
        for (int i = 0; i < buildingsNow.Length; i++)
        {
            float tall = shown[buildingOf[i]];
            Vector3 p = buildingsFull[i];
            buildingsNow[i] = tall > 0f ? new Vector3(p.x, p.y * tall, p.z) : Vector3.zero;
        }
        buildingsMesh.SetVertices(buildingsNow); // the bounds stay those of the finished site
        farDeckLook.sharedMaterials = shown[(int)EngineSection.GroundGrinder] > 0f ? farOpen : farShut;
    }

    void SetFar(bool far)
    {
        isFar = far;
        foreach (Renderer r in nearLook) if (r != null) r.enabled = !far; // the colliders stay: a ship may be there without the player
        farShaft.gameObject.SetActive(far);
        farDeck.gameObject.SetActive(far);
        farBuildings.gameObject.SetActive(far);
        if (!far) PlaceWheels(false);
    }

    /// <summary>Picks the near or the far model and puts the far one where it is drawn (after the camera has moved).</summary>
    internal void PlaceFar()
    {
        Camera cam = Camera.main;
        if (cam == null || farDeck == null) return;
        Vector3 eye = cam.transform.position, to = transform.position - eye;
        float distance = to.magnitude;
        bool far = distance > (isFar ? SiteLayout.FarBack : SiteLayout.FarFrom);
        if (far != isFar) SetFar(far);
        if (!far) return;
        if (farStale) RefreshFar();
        // The planet's stand-in is drawn this much nearer than it is; the site keeps its place on it.
        double planet = (to - Up * planetBelow).magnitude, clip = cam.farClipPlane;
        double squeeze = planet > 1.0 ? BigBodyLayout.StandInDistance(planet, clip * TrueDrawFraction, clip * MostDrawFraction) / planet : 1.0;
        double drawn = distance * squeeze;
        (int shaft, int deck, int buildings) = SiteLayout.Layers(Vector3.Dot(to, Up) < 0f);
        PlaceLayer(farShaft, eye, to, squeeze * SiteLayout.LayerScale(drawn, cam.nearClipPlane, shaft));
        PlaceLayer(farDeck, eye, to, squeeze * SiteLayout.LayerScale(drawn, cam.nearClipPlane, deck));
        PlaceLayer(farBuildings, eye, to, squeeze * SiteLayout.LayerScale(drawn, cam.nearClipPlane, buildings));
    }

    static void PlaceLayer(Transform layer, Vector3 eye, Vector3 to, double scale)
    {
        layer.position = eye + to * (float)scale;
        layer.localScale = Vector3.one * (float)scale;
    }
}

/// <summary>Places the site's far model after the camera's final pose of the frame (OrbitCamera moves in LateUpdate, CameraShake after it).</summary>
[DefaultExecutionOrder(9600)]
sealed class EngineSiteLate : MonoBehaviour
{
    public EngineSite Site;
    void LateUpdate() { if (Site != null) Site.PlaceFar(); }
}
