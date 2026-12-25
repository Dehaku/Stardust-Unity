using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The ground grinder at work: a whole body whose middle is in the mouth is swallowed when Interact is pressed, or by itself once nothing holds it.
/// Everything in it goes to the vault. While there is no vault only Interact feeds it, as what no project or contract needs of the body is lost. The body is removed at once; what sinks between the teeth is a copy of its look.
/// </summary>
public sealed partial class EngineSite
{
    /// <summary>How far from the middle of the mouth a body's centre may be.</summary>
    const float MouthReach = MouthRadius + 6f;
    const float SwallowSeconds = 7f, SinkMetres = 44f, LookEvery = 0.5f;

    sealed class Meal { public Transform Look; public Vector3 From, Scale; public Quaternion Turn; public float Age; }
    readonly List<Meal> meals = new List<Meal>();
    readonly BodyContents mouthful = new BodyContents();
    AudioSource chew;
    ParticleSystem crumbs;
    float smokeOwed;
    float nextMouthLook;

    /// <summary>The middle of the opening, a little above the lip.</summary>
    Vector3 Mouth => transform.TransformPoint(MouthAt + new Vector3(0f, 10f, 0f));

    public override bool BuysBodies => EngineRunner.Has(EngineSection.GroundGrinder);
    public override bool Contains(Vector3 point) => (point - Mouth).sqrMagnitude <= MouthReach * MouthReach;

    public override DeliveryQuote QuoteBody(AsteroidBody body, BodyContents contents)
    {
        DeliveryQuote quote = Begin(body, contents);
        if (quote.State != DeliveryState.Ready) return quote;
        EngineProject p = EngineRunner.Project;
        if (p != null && p.GrindsToWaste) { quote.Message = WasteOf(p, body, contents).Warning; return quote; }
        string why = p == null ? "No game is loaded" : p.WhyNotGrind(contents.TotalMass);
        if (why != null) { quote.State = DeliveryState.Refused; quote.Message = why; }
        return quote;
    }

    EngineWaste waste;
    AsteroidBody wasteBody;
    float wasteUntil;

    /// <summary>What feeding this body to the grinder with no vault would use and lose. Worked out a few times a second: the prompt asks every frame.</summary>
    EngineWaste WasteOf(EngineProject p, AsteroidBody body, BodyContents contents)
    {
        if (wasteBody != body || Time.unscaledTime >= wasteUntil || waste.Mass != contents.TotalMass)
        {
            waste = p.QuoteWaste(contents);
            wasteBody = body;
            wasteUntil = Time.unscaledTime + 0.25f;
        }
        return waste;
    }

    public override BodyReceipt PayForBody(PlayerState state, AsteroidBody body, BodyContents contents)
    {
        EngineProject p = EngineRunner.Project;
        if (p != null && p.GrindsToWaste)
        {
            EngineWaste done = p.GrindToWaste(contents);
            if (done.Credits > 0) state.AddCredits(done.Credits);
            wasteBody = null;
            BodyReceipt receipt = BodyDelivery.Ground(body != null ? body.name : "Body", contents);
            receipt.TotalCredits = done.Credits;
            receipt.Note = done.Report + (done.ContractFilled ? ". A council contract is filled" : "");
            return receipt;
        }
        if (p == null || !(p.Grind(contents) > 0.0)) return null;
        return BodyDelivery.Ground(body != null ? body.name : "Body", contents);
    }

    public override void OnBodyAccepted(AsteroidBody body)
    {
        Transform look = BodyCopy.Make(body, transform);
        if (look != null) meals.Add(new Meal { Look = look, From = look.localPosition, Scale = look.localScale, Turn = look.localRotation });
        chewing = 1f;
    }

    /// <summary>Whether a ship holds the body (a tractor or clamps): then it waits for Interact, so nothing is torn out of anyone's grip.</summary>
    static bool Held(AsteroidBody body)
    {
        if (BodyWeld.IsHeld(body) || TractorGrip.Holds(body)) return true;
        foreach (Ship s in Ship.All) if (s != null && s.Tether != null && s.Tether.LatchedBody == body) return true;
        return false;
    }

    void UpdateGrinder(float dt)
    {
        if (!BuysBodies) return;
        if (Time.time >= nextMouthLook && EngineRunner.Has(EngineSection.Vault)) // with no vault a body would be wasted: only Interact feeds it
        {
            nextMouthLook = Time.time + LookEvery;
            foreach (AsteroidBody body in AsteroidBody.All)
            {
                if (body == null || !body.isActiveAndEnabled || !body.TryGetComponent(out Rigidbody rb) || rb.isKinematic || !Contains(rb.worldCenterOfMass) || Held(body)) continue;
                if (QuoteBody(body, mouthful).State != DeliveryState.Ready) continue;
                if (!(EngineRunner.Project.Grind(mouthful) > 0.0)) continue;
                Player player = Player.Active;
                if (player != null) player.Say($"The ground grinder swallows {body.name}: {Ui.Num(mouthful.TotalMass)} Mass into the vault");
                OnBodyAccepted(body);
                body.Remove("swallowed by the ground grinder");
                break; // the list changes
            }
        }
        Vector3 throat = MouthAt + new Vector3(0f, -SinkMetres, 0f);
        for (int i = meals.Count - 1; i >= 0; i--)
        {
            Meal m = meals[i];
            m.Age += dt;
            float t = m.Age / SwallowSeconds;
            if (t >= 1f || m.Look == null) { BodyCopy.Destroy(m.Look); meals.RemoveAt(i); continue; }
            chewing = 1f;
            // Drawn to the middle first, then down, shaking and wearing away.
            Vector3 at = Vector3.Lerp(m.From, MouthAt, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t * 3f)));
            at = Vector3.Lerp(at, throat, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t - 0.2f) / 0.8f)));
            at += new Vector3(Mathf.Sin(m.Age * 31f), 0f, Mathf.Cos(m.Age * 27f)) * (0.5f * (1f - t));
            m.Look.localPosition = at;
            m.Look.localRotation = Quaternion.AngleAxis(m.Age * 35f, Vector3.up) * m.Turn;
            m.Look.localScale = m.Scale * Mathf.Lerp(1f, 0.12f, t * t);
        }
        bool fed = Time.time < feedUntil;
        if (fed) chewing = 1f;
        Chew(fed || meals.Count > 0);
    }

    /// <summary>The noise and the crumbs while it eats.</summary>
    void Chew(bool eating)
    {
        if (crumbs == null)
        {
            if (!eating) return;
            var go = new GameObject("Crumbs");
            go.SetActive(false);
            go.transform.SetParent(transform, false);
            go.transform.localPosition = MouthAt + new Vector3(0f, -6f, 0f);
            go.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);
            crumbs = go.AddComponent<ParticleSystem>();
            ParticleSystem.MainModule main = crumbs.main;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.Local; // an origin shift moves the site and its crumbs together
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.2f, 2.6f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(6f, 20f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.4f, 1.8f);
            main.maxParticles = 300;
            ParticleSystem.EmissionModule emission = crumbs.emission;
            emission.rateOverTime = 70f;
            ParticleSystem.ShapeModule shape = crumbs.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 28f;
            shape.radius = MouthRadius * 0.6f;
            ParticleSystem.SizeOverLifetimeModule size = crumbs.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0f));
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Mesh;
            r.mesh = Lathe(new[] { new Vector2(0.5f, 0f), new Vector2(0.01f, 0.8f), new Vector2(0.01f, 0f), new Vector2(0.5f, 0f) }, 5);
            r.sharedMaterial = tooth;
            chew = go.AddComponent<AudioSource>();
            chew.clip = SoundBank.Grinder;
            chew.loop = true; chew.playOnAwake = false; chew.spatialBlend = 1f; chew.dopplerLevel = 0f;
            chew.minDistance = 60f; chew.maxDistance = 700f; chew.pitch = 0.55f; // the ship's grinder, much bigger
            go.SetActive(true);
        }
        if (eating)
            DigSmoke.Puff(DigSmoke.Due(ref smokeOwed, 10f, Time.deltaTime), transform.TransformPoint(MouthAt), transform.up, MouthRadius * 0.7f, 9f, MouthRadius * 0.35f, DigSmoke.Of(Matter.Regolith), 0.6f, Vector3.zero);
        if (eating != crumbs.isEmitting) { if (eating) crumbs.Play(); else crumbs.Stop(true, ParticleSystemStopBehavior.StopEmitting); }
        chew.volume = chewing * (chew.clip != null ? SoundLevels.Of(chew.clip) : 0f);
        if (chew.volume > 0.01f && chew.clip != null) { if (!chew.isPlaying) chew.Play(); }
        else if (chew.isPlaying) chew.Stop();
    }

    /// <summary>The prompt while a body is about, or false when it says nothing of one.</summary>
    bool GrinderPrompt(DeliveryQuote quote, ref string main, ref string sub)
    {
        switch (quote.State)
        {
            case DeliveryState.Ready:
                main = $"[T]  FEED {quote.BodyName.ToUpperInvariant()} TO THE GRINDER";
                if (!EngineRunner.Has(EngineSection.Vault)) { sub = $"<color=#{Ui.HexAmber}>{quote.Message}</color>"; return true; }
                sub = $"{Ui.Num(quote.Mass)} Mass, worth {quote.Value.ToString("N0", Ui.Culture)} credits, into the vault. Let go of it and it is swallowed";
                return true;
            case DeliveryState.Scanning: sub = $"{quote.BodyName} is in the grinder's mouth: counting what it's made of"; return true;
            case DeliveryState.Refused: sub = quote.Message; return true;
            case DeliveryState.BodyFar: sub = $"Bring {quote.BodyName} into the grinder's mouth, or open the site's window"; return true;
        }
        return false;
    }
}

/// <summary>A copy of how a body looks now, with no body in it: for showing what becomes of one that was just handed in.</summary>
public static class BodyCopy
{
    /// <summary>A copy of the body's meshes under a parent, where the body is; null when it has none (or far too many) to copy. Its meshes are its own: end it with Destroy.</summary>
    public static Transform Make(AsteroidBody body, Transform parent)
    {
        if (body == null) return null;
        try
        {
            MeshFilter[] filters = body.GetComponentsInChildren<MeshFilter>();
            int vertices = 0;
            foreach (MeshFilter f in filters) if (f.sharedMesh != null) vertices += f.sharedMesh.vertexCount;
            if (filters.Length == 0 || vertices == 0 || vertices > 400000) return null;
            Transform source = body.transform;
            Transform root = new GameObject("Body look").transform;
            root.SetParent(parent, true);
            root.SetPositionAndRotation(source.position, source.rotation);
            Vector3 scale = source.lossyScale;
            foreach (MeshFilter f in filters)
            {
                MeshRenderer r = f.GetComponent<MeshRenderer>();
                if (f.sharedMesh == null || r == null || !r.enabled) continue;
                Transform part = new GameObject(f.name).transform;
                part.SetParent(root, false);
                part.SetPositionAndRotation(f.transform.position, f.transform.rotation);
                Vector3 s = f.transform.lossyScale;
                part.localScale = new Vector3(Share(s.x, scale.x), Share(s.y, scale.y), Share(s.z, scale.z));
                part.gameObject.AddComponent<MeshFilter>().sharedMesh = Object.Instantiate(f.sharedMesh); // the body's own mesh dies with it
                part.gameObject.AddComponent<MeshRenderer>().sharedMaterials = r.sharedMaterials;
            }
            if (root.childCount > 0) return root;
            Object.Destroy(root.gameObject);
        }
        catch (System.Exception e) { Debug.LogWarning("[Stardust] Could not copy how a body looks: " + e.Message); }
        return null;
    }

    static float Share(float value, float of) => Mathf.Abs(of) > 1e-4f ? value / of : 1f;

    public static void Destroy(Transform root)
    {
        if (root == null) return;
        foreach (MeshFilter f in root.GetComponentsInChildren<MeshFilter>()) if (f.sharedMesh != null) Object.Destroy(f.sharedMesh);
        Object.Destroy(root.gameObject);
    }
}
