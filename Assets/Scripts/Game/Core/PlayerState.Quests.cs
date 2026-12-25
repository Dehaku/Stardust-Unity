using System.Collections.Generic;

/// <summary>
/// What the Quest stations give the player: standing for every job done there, blueprints as pay, the pick at the end of a chain, and the offers that depend
/// on what the player owns and stands at. News for the player's messages gathers in a list the game empties (TakeQuestNews).
/// </summary>
public sealed partial class PlayerState
{
    readonly List<string> questNews = new List<string>();

    void HookQuests()
    {
        Jobs.OwnsBlueprint = Blueprints.Has;
        Jobs.Done += OnJobDone;
        Stations.Engine.PartMade = p => Jobs.NotePartMade(p);
    }

    /// <summary>The First Hour is still under way (one put away in the settings holds nothing back) and hasn't got past this goal.</summary>
    bool Before(FirstHourGoal goal) => FirstHour != null && !FirstHour.Hidden && !FirstHour.Passed(goal);
    /// <summary>No job chains yet: a new player takes a plain job first (the user, 2026-12-24).</summary>
    public bool ChainsHeldBack => Before(FirstHourGoal.AcceptJob) || CraftHeldBack;
    /// <summary>No craft orders yet, nor chains, which have one in them: a new player is shown how to make a part first.</summary>
    public bool CraftHeldBack => Before(FirstHourGoal.MakePart);

    /// <summary>What a station's offers depend on now (see QuestOffers).</summary>
    public OfferContext OffersAt(string stationKey)
    {
        QuestRecord q = Stations.QuestOf(stationKey);
        BlueprintTarget t = Stations.Target;
        return new OfferContext
        {
            Level = q.Level, Theme = q.Theme, Owned = Blueprints, Target = t != null && t.StationKey == stationKey ? t.Part : (PartType?)null,
            NoChains = ChainsHeldBack, NoCraft = CraftHeldBack,
        };
    }

    /// <summary>The job of a kind a station offers now, or null. Seed is the station's own (QuestStation.JobSeed).</summary>
    public JobOffer OfferOf(JobKind kind, string stationKey, long seed) => QuestOffers.Make(kind, seed, Jobs.Completed(stationKey, kind), OffersAt(stationKey));

    void OnJobDone(JobDone done)
    {
        if (done.Blueprint is PartType paid) Unlock(paid);
        if (done.Job != null && done.Job.Kind == JobKind.Chain)
            questNews.Add(done.Last ? "Chain complete: pick a blueprint in the station window" : "Step " + (done.Step + 1) + " of " + done.Job.Steps.Length + " done. Next: " + JobLog.TitleOf(done.Job));
        int points = StandingRules.PointsFor(done.Worth);
        // While the target blueprint is still locked at this station, every job there counts for one point more.
        if (Stations.Target is BlueprintTarget t && t.StationKey == done.StationKey && !Blueprints.Has(t.Part)
            && !Stations.BlueprintShopOf(t.StationKey, StationBook.IdOf(t.StationKey)).SellsBlueprint(t.Part.Kind, t.Part.Tier)) points++;
        int level = Stations.AddStanding(done.StationKey, points);
        if (level == 0) return;
        questNews.Add(done.StationName + ": you are " + StandingRules.NameOf(level) + " here (standing " + level + " of " + StandingRules.MaxLevel + ")");
        StationTrade shop = Stations.BlueprintShopOf(done.StationKey, StationBook.IdOf(done.StationKey));
        for (int slot = 0; slot < StandingRules.SlotLevels.Length; slot++)
            if (StandingRules.SlotLevels[slot] == level && shop.LockedOffer(slot) is StockOffer o) questNews.Add(done.StationName + " now sells the " + PartDef.Of(o.Part).NameAt(o.Tier) + " blueprint");
    }

    void Unlock(PartType part)
    {
        Blueprints.Unlock(part.Kind, part.Tier);
        questNews.Add("New blueprint: " + part.Name);
    }

    /// <summary>Takes one of a finished chain's blueprints. False when it isn't one of them or is owned already.</summary>
    public bool Choose(BlueprintChoice choice, PartType part)
    {
        if (choice == null || System.Array.IndexOf(choice.Options, part) < 0 || Blueprints.Has(part) || !Jobs.TakeChoice(choice)) return false;
        Unlock(part);
        return true;
    }

    /// <summary>What a chain's prize is worth when every blueprint in it is owned by now: half the dearest one's price. 0 while there is one to pick.</summary>
    public int ChoiceCredits(BlueprintChoice choice)
    {
        int best = 0;
        foreach (PartType p in choice.Options)
        {
            if (!Blueprints.Has(p)) return 0;
            best = System.Math.Max(best, Blueprints.Price(p.Kind, p.Tier));
        }
        return best / 2;
    }

    /// <summary>Takes ChoiceCredits instead of a blueprint. Returns the credits paid (0: there is still one to pick).</summary>
    public int ChooseCredits(BlueprintChoice choice)
    {
        int credits = ChoiceCredits(choice);
        if (credits <= 0 || !Jobs.TakeChoice(choice)) return 0;
        AddCredits(credits);
        return credits;
    }

    /// <summary>The Quest news since the last call (a level reached, a blueprint won, the next step of a chain), oldest first.</summary>
    public List<string> TakeQuestNews()
    {
        if (questNews.Count == 0) return null;
        var list = new List<string>(questNews);
        questNews.Clear();
        return list;
    }
}
