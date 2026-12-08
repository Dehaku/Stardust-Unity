using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The Quest station: posts a Body delivery request ("a body of at least N Mass containing X") and pays 2x the whole
/// body's value for a body that meets it. Requests come from a seeded generator and are made from an asteroid that is loaded
/// when they are posted (never a moon or planet: at most QuestGenerator.MaxBodyMass), so one could satisfy it then. A request
/// stays until it is delivered: flying away (the bodies unload) or grinding the body down doesn't replace it, as there are
/// always more asteroids out there. Nothing is posted until at least one asteroid has been counted. The first request of a
/// session is the design's starter quest (about 200 Mass, a common matter) when a body allows it.
/// </summary>
public class QuestStation : Station
{
    [Tooltip("Seed for the requests. The same seed and the same bodies give the same first request.")]
    [SerializeField] int seed = 20261205;
    [Tooltip("Seconds between checks that the current request can still be satisfied.")]
    [SerializeField, Range(0.2f, 10f)] float checkInterval = 1f;

    public static QuestStation Active { get; private set; }

    public override StationKind Kind => StationKind.Quest;
    public override bool BuysBodies => true;

    /// <summary>The current request, or null while no body has been counted yet.</summary>
    public BodyRequest Request { get; private set; }
    /// <summary>Requests completed this session.</summary>
    public int CompletedCount { get; private set; }
    /// <summary>The request changed (a delivery, or the old one became impossible). The argument is the new one (may be null).</summary>
    public event Action<BodyRequest> RequestChanged;

    System.Random random;
    readonly List<BodyContents> pool = new List<BodyContents>();
    readonly List<BodyContents> bodies = new List<BodyContents>();
    AsteroidBody ignored; // a body just delivered: still around until the end of the frame, but no longer a candidate
    float nextCheck;
    bool posted; // a request has been posted this session; the first one is the starter quest, later ones are random

    protected override void OnEnable()
    {
        base.OnEnable();
        Active = this;
        random = new System.Random(seed);
        Request = null;
        posted = false;
        nextCheck = 0f;
    }

    protected override void OnDisable()
    {
        base.OnDisable();
        if (Active == this) Active = null;
    }

    static readonly Unity.Profiling.ProfilerMarker ProfileUpdate = new Unity.Profiling.ProfilerMarker("Stardust.QuestStation.Update");
    void Update()
    {
        using var profileUpdate = ProfileUpdate.Auto();
        if (Time.time < nextCheck) return;
        nextCheck = Time.time + checkInterval;
        Refresh();
    }

    /// <summary>Posts a request when there is none yet (a posted one stays until it is delivered).</summary>
    public void Refresh()
    {
        if (Request != null) return;
        GatherBodies();
        BodyRequest next = null;
        if (!posted) next = QuestGenerator.GenerateStarter(bodies); // the design's first quest: a ~200 Mass body with a common matter
        if (next == null) next = QuestGenerator.Generate(bodies, random, Request);
        Post(next);
    }

    /// <summary>Drops the current request and posts another (a test hook; a delivery does this itself).</summary>
    public void Reroll()
    {
        GatherBodies();
        Post(QuestGenerator.Generate(bodies, random, Request));
    }

    void Post(BodyRequest next)
    {
        if (next != null) posted = true;
        bool changed = !(next == null && Request == null) && (next == null || !next.SameAs(Request));
        Request = next;
        if (changed) RequestChanged?.Invoke(next);
    }

    /// <summary>The counted bodies' contents, in Bodies (bodies not counted yet can't be asked for).</summary>
    void GatherBodies()
    {
        bodies.Clear();
        int used = 0;
        foreach (AsteroidBody b in AsteroidBody.All)
        {
            if (b == null || b == ignored || !b.isActiveAndEnabled || !b.HasComposition) continue;
            if (used == pool.Count) pool.Add(new BodyContents());
            BodyContents contents = pool[used];
            BodyLedger.Read(b, contents);
            bodies.Add(contents);
            used++;
        }
    }

    public override DeliveryQuote QuoteBody(AsteroidBody body, BodyContents contents)
    {
        DeliveryQuote quote = Begin(body, contents);
        if (quote.State != DeliveryState.Ready) return quote;
        if (Request == null)
        {
            quote.State = DeliveryState.Refused;
            quote.Message = "No request posted right now";
            return quote;
        }
        string why = Request.WhyNot(contents);
        if (why != null)
        {
            quote.State = DeliveryState.Refused;
            quote.Message = why;
            return quote;
        }
        quote.Credits = Economy.QuestPayout(contents);
        return quote;
    }

    public override BodyReceipt PayForBody(PlayerState state, AsteroidBody body, BodyContents contents)
    {
        BodyReceipt receipt = BodyDelivery.Quest(body != null ? body.name : "Body", contents, Request);
        if (receipt == null) return null;
        state.Accept(receipt);
        CompletedCount++;
        ignored = body;
        BodyRequest done = Request;
        Request = null;
        GatherBodies();
        Post(QuestGenerator.Generate(bodies, random, done));
        nextCheck = Time.time + checkInterval;
        return receipt;
    }
}
