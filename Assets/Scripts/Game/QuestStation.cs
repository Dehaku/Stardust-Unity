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

    /// <summary>The quest station the ship is at (the nearest station, when it is a Quest station), else the hand-placed one, else any.</summary>
    public static QuestStation Active
    {
        get
        {
            Player player = Player.Active;
            if (player != null && player.Station is QuestStation near) return near;
            QuestStation any = null;
            foreach (Station s in All)
            {
                if (!(s is QuestStation q) || q == null) continue;
                if (q.GeneratedId == 0) return q;
                if (any == null) any = q;
            }
            return any;
        }
    }

    public override StationKind Kind => StationKind.Quest;
    public override bool BuysBodies => true;

    /// <summary>The station's name in saved jobs: its generated id, or its name for the hand-placed home station (stable between runs).</summary>
    public string JobKey => GeneratedId != 0 ? "g" + GeneratedId : "h:" + StationName;
    /// <summary>What this station's job offers are seeded from (see JobRules.MakeOffer).</summary>
    public long JobSeed => GeneratedId != 0 ? GeneratedId : seed;
    /// <summary>Counts a job done here (Delivery or Clearing) with the requests completed, for the HUD.</summary>
    public void NoteJobDone() => CompletedCount++;

    /// <summary>This station's blueprint shop in the player's save (null without a player).</summary>
    public StationTrade BlueprintShop(PlayerState state) => state != null ? state.Stations.BlueprintShopOf(JobKey, GeneratedId) : null;

    /// <summary>Counts Mass handed in here (a body, a delivery job's matter): it reveals the locked blueprints, which the player is told.</summary>
    public void CountHandedIn(PlayerState state, float mass)
    {
        StationTrade shop = BlueprintShop(state);
        if (shop == null) return;
        int before = shop.UnlockedSlots;
        shop.AddTraded(mass);
        for (int slot = before; slot < shop.UnlockedSlots; slot++)
        {
            StockOffer o = shop.LockedOffer(slot);
            if (o != null && Player.Active != null) Player.Active.Say($"{StationName} now sells the {PartDef.Of(o.Part).NameAt(o.Tier)} blueprint");
        }
    }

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
        random = new System.Random(seed);
        Request = null;
        posted = false;
        nextCheck = 0f;
    }

    protected override void OnDisable()
    {
        base.OnDisable();
    }

    /// <summary>A generated station asks its own questions: its requests are seeded from its id, so the same station always starts the same way.</summary>
    protected override void OnGeneratedIdSet()
    {
        random = new System.Random(unchecked((int)(GeneratedId ^ (GeneratedId >> 32))));
        Request = null;
        posted = false;
        nextCheck = 0f;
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
        CountHandedIn(state, receipt.TotalMass);
        state.Jobs.NoteBodyDone(JobKey, StationName, Request != null ? "Deliver " + Request.Describe() : null, receipt.TotalCredits, "2x body value");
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
