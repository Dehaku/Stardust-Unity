using System;
using System.Collections.Generic;

/// <summary>What handing a matter over would do, or did.</summary>
public struct EngineDelivery
{
    /// <summary>The Mass the site takes. Everything offered, once the Survey camp stands; before that only what the camp needs.</summary>
    public double Taken;
    /// <summary>How much of it goes into sections, and how much of it is what a contract asked for (the two can be the same matter).</summary>
    public double Built, Contract;
    /// <summary>The credits it pays: 0 until the Survey camp stands.</summary>
    public int Credits;
    /// <summary>The sections it finished.</summary>
    public List<EngineSection> Finished;
    /// <summary>A contract was filled by it.</summary>
    public bool ContractFilled;
}

/// <summary>
/// The player's Celestial Engine (EngineRules): how much each section has been given, the vault, the council's contracts and the works' settings.
/// Matter handed over goes into the picked section first, then the stage's others; what nothing needs is still paid for. A stage opens when the one
/// before it is done. Saved with the player (StationBook.Engine.cs). Plain C#.
/// </summary>
public sealed partial class EngineProject
{
    readonly double[][] given = new double[EngineRules.Sections.Count][];
    readonly bool[] done = new bool[EngineRules.Sections.Count];
    readonly List<EngineContract> contracts = new List<EngineContract>();
    int contractCount;
    double centsCarried;

    /// <summary>The planet vault: a store with no room until its section is done.</summary>
    public EngineVault Vault { get; }

    /// <summary>The section deliveries go to first (of the open stage), or null for build order.</summary>
    public EngineSection? Focus { get; set; }

    /// <summary>A section was just finished.</summary>
    public event Action<EngineSection> SectionDone;

    public EngineProject()
    {
        Vault = new EngineVault(() => EngineRules.VaultCapacity(Done(EngineSection.Vault), ProjectsDone));
        for (int i = 0; i < given.Length; i++) given[i] = new double[EngineRules.Sections[i].Needs.Count];
        GrowContracts();
    }

    // ------------------------------------------------------------------ progress

    public bool Done(EngineSection section) => done[(int)section];

    /// <summary>Whether anything was ever given.</summary>
    public bool Started { get { foreach (double[] g in given) foreach (double v in g) if (v > 0.0) return true; return false; } }

    /// <summary>How many projects (sections) are done, of any stage: contracts, the vault's room and the tractor array grow with it.</summary>
    public int ProjectsDone { get { int n = 0; foreach (bool d in done) if (d) n++; return n; } }
    /// <summary>Every project there is so far is done.</summary>
    public bool AllDone => ProjectsDone == EngineRules.Sections.Count;

    /// <summary>How many whole stages are done, from the first.</summary>
    public int StagesDone
    {
        get
        {
            for (int s = 1; s <= EngineRules.StageCount; s++)
                foreach (EngineSectionDef d in EngineRules.Sections) if (d.Stage == s && !done[(int)d.Section]) return s - 1;
            return EngineRules.StageCount;
        }
    }

    /// <summary>The stage being built (StageCount + 1 when all of them are done).</summary>
    public int OpenStage => StagesDone + 1;

    /// <summary>A section can take matter now: its stage is open and it isn't done.</summary>
    public bool Building(EngineSection section) => !done[(int)section] && EngineRules.Of(section).Stage == OpenStage;

    /// <summary>The Mass given to one line of a section's needs.</summary>
    public double Given(EngineSection section, int need) => done[(int)section] ? EngineRules.Of(section).Needs[need].Mass : given[(int)section][need];

    /// <summary>How far a section is, 0 to 1 by Mass.</summary>
    public double Progress(EngineSection section)
    {
        if (done[(int)section]) return 1.0;
        double sum = 0.0;
        foreach (double v in given[(int)section]) sum += v;
        return Math.Min(1.0, sum / EngineRules.Of(section).Mass);
    }

    /// <summary>How much of a matter the open stage can still take.</summary>
    public double Needed(Matter matter)
    {
        double sum = 0.0;
        foreach (EngineSectionDef d in EngineRules.Sections) if (Building(d.Section)) sum += NeededBy(d, matter);
        return sum;
    }

    double NeededBy(EngineSectionDef d, Matter matter)
    {
        double sum = 0.0;
        for (int i = 0; i < d.Needs.Count; i++) if (d.Needs[i].Takes(matter)) sum += Math.Max(0.0, d.Needs[i].Mass - given[(int)d.Section][i]);
        return sum;
    }

    // ------------------------------------------------------------------ handing over

    /// <summary>What handing this much over would do now. Changes nothing.</summary>
    public EngineDelivery Quote(Matter matter, double mass) => Deliver(matter, mass, false);

    /// <summary>
    /// Hands matter over for good: it fills what the open stage needs, counts toward a contract that asks for it, and is paid for (0.5 of its price,
    /// 0.7 where a contract asks) once the Survey camp stands. The caller takes Taken out of the store and pays Credits.
    /// </summary>
    public EngineDelivery HandOver(Matter matter, double mass) => Deliver(matter, mass, true);

    EngineDelivery Deliver(Matter matter, double mass, bool commit)
    {
        var d = new EngineDelivery { Finished = new List<EngineSection>() };
        if (!(mass > 0.0) || !MatterInfo.Tradeable(matter)) return d;
        bool paid = Done(EngineSection.SurveyCamp);
        if (!paid) mass = Math.Min(mass, NeededBy(EngineRules.Of(EngineSection.SurveyCamp), matter)); // no camp yet: nobody to pay, so only what it needs is taken
        if (!(mass > 0.0)) return d;
        d.Taken = mass;

        // Into the sections: the picked one first, then the open stage's others in order.
        double left = mass;
        int stage = OpenStage;
        if (Focus.HasValue && paid && Building(Focus.Value)) left = Fill(EngineRules.Of(Focus.Value), matter, left, commit, d.Finished);
        foreach (EngineSectionDef s in EngineRules.Sections)
        {
            if (!(left > 0.0)) break;
            if (s.Stage != stage || done[(int)s.Section] || (Focus == s.Section && paid) || (!paid && s.Section != EngineSection.SurveyCamp)) continue;
            left = Fill(s, matter, left, commit, d.Finished);
        }
        d.Built = mass - left;
        if (!paid) { if (commit) Announce(d.Finished); return d; }

        // The contracts pay more for what they ask for, whether or not a section needs it.
        double extra = mass;
        foreach (EngineContract c in contracts)
        {
            if (!c.Open || c.Matter != matter || !(extra > 0.0)) continue;
            double part = Math.Min(extra, c.Left);
            extra -= part;
            d.Contract += part;
            bool filled = part >= c.Left - 1e-6;
            if (filled) d.ContractFilled = true;
            if (!commit) continue;
            c.Given += part;
            if (filled) Close(c);
        }
        double price = Economy.BasePrice(matter);
        double pay = d.Contract * price * ContractRate + (mass - d.Contract) * price * EngineRules.PayRate + centsCarried;
        d.Credits = (int)Math.Min(int.MaxValue / 2, Math.Floor(pay + 1e-6));
        if (commit) { centsCarried = Math.Max(0.0, Math.Min(1.0, pay - d.Credits)); Announce(d.Finished); }
        return d;
    }

    double Fill(EngineSectionDef s, Matter matter, double left, bool commit, List<EngineSection> finished)
    {
        double[] have = given[(int)s.Section];
        bool full = true;
        for (int i = 0; i < s.Needs.Count; i++)
        {
            double room = Math.Max(0.0, s.Needs[i].Mass - have[i]);
            double part = s.Needs[i].Takes(matter) ? Math.Min(room, left) : 0.0;
            left -= part;
            if (commit) have[i] += part;
            if (room - part > 0.01) full = false; // a hundredth of a Mass short is done
        }
        if (full) { finished.Add(s.Section); if (commit) done[(int)s.Section] = true; }
        return left;
    }

    void Announce(List<EngineSection> finished) { if (!trying) foreach (EngineSection s in finished) SectionDone?.Invoke(s); }

    /// <summary>Finishes a section at once (Creative mode, and tests). Only one of the open stage.</summary>
    public bool Finish(EngineSection section)
    {
        if (!Building(section)) return false;
        done[(int)section] = true;
        SectionDone?.Invoke(section);
        return true;
    }

    // ------------------------------------------------------------------ the council's contracts

    public IReadOnlyList<EngineContract> Contracts => contracts;

    /// <summary>The sun's stage now (SunRunner keeps it; not saved here): the council pays more as it dies.</summary>
    public int SunStage { get; set; }
    /// <summary>What a contract pays now, as a share of the matter's price.</summary>
    public float ContractRate => EngineRules.ContractRateAt(SunStage);

    /// <summary>Adds the slots that finished projects have opened. A slot is never taken away.</summary>
    void GrowContracts() { while (contracts.Count < EngineRules.ContractSlots(ProjectsDone)) contracts.Add(new EngineContract()); }

    /// <summary>Posts new contracts where one is due. Nothing before the Survey camp stands. Call now and then while the player is about.</summary>
    public void TickContracts(long gameSeed, DateTime now)
    {
        if (!Done(EngineSection.SurveyCamp)) return;
        GrowContracts(); // a new slot has never waited: it gets its contract below, at once
        foreach (EngineContract c in contracts)
        {
            if (c.Open || (c.NextTicks > 0 && now.Ticks < c.NextTicks && c.NextTicks - now.Ticks <= TimeSpan.FromSeconds(EngineRules.ContractSeconds).Ticks)) continue;
            EngineContract made = null;
            for (int tries = 0; tries < 24; tries++)
            {
                made = EngineRules.MakeContract(gameSeed, contractCount++, OpenStage);
                bool twice = false;
                foreach (EngineContract other in contracts) if (other != c && other.Open && other.Matter == made.Matter) twice = true;
                if (!twice) break;
            }
            c.Matter = made.Matter; c.Mass = made.Mass; c.Given = 0.0; c.NextTicks = 0;
        }
    }

    /// <summary>Turns a contract down: another comes in its place after the wait.</summary>
    public void Decline(int slot) { if (slot >= 0 && slot < contracts.Count && contracts[slot].Open) Close(contracts[slot]); }

    static void Close(EngineContract c)
    {
        c.Mass = c.Given = 0.0;
        c.NextTicks = StationBook.Now().AddSeconds(EngineRules.ContractSeconds).Ticks;
    }

    // ------------------------------------------------------------------ saving

    /// <summary>More contracts than this in a save are junk.</summary>
    const int MaxSavedContracts = 64;

    public EngineSave ToData()
    {
        var data = new EngineSave { contractCount = contractCount, cents = centsCarried, focus = Focus.HasValue ? Focus.Value.ToString() : "" };
        var sections = new List<EngineSectionSave>();
        for (int i = 0; i < given.Length; i++)
        {
            bool any = done[i];
            foreach (double v in given[i]) any |= v > 0.0;
            if (any) sections.Add(new EngineSectionSave { section = ((EngineSection)i).ToString(), done = done[i], given = (double[])given[i].Clone() });
        }
        data.sections = sections.ToArray();
        data.contracts = new EngineContractSave[contracts.Count];
        for (int i = 0; i < contracts.Count; i++)
            data.contracts[i] = new EngineContractSave { matter = contracts[i].Matter.ToString(), mass = contracts[i].Mass, given = contracts[i].Given, nextTicks = contracts[i].NextTicks };
        Vault.Save(data);
        SaveWorks(data);
        return data;
    }

    /// <summary>Restores saved data; null starts from nothing.</summary>
    public void Apply(EngineSave data)
    {
        Clear();
        if (data == null) return;
        if (data.sections != null)
            foreach (EngineSectionSave s in data.sections)
            {
                if (s == null || !Enum.TryParse(s.section, out EngineSection section) || !Enum.IsDefined(typeof(EngineSection), section)) continue;
                done[(int)section] = s.done;
                double[] into = given[(int)section];
                for (int i = 0; s.given != null && i < s.given.Length && i < into.Length; i++) into[i] = Math.Max(0.0, s.given[i]);
            }
        contractCount = Math.Max(0, data.contractCount);
        centsCarried = Math.Max(0.0, Math.Min(1.0, data.cents));
        Focus = Enum.TryParse(data.focus, out EngineSection f) && Enum.IsDefined(typeof(EngineSection), f) ? f : (EngineSection?)null;
        GrowContracts();
        for (int i = 0; data.contracts != null && i < data.contracts.Length && i < MaxSavedContracts; i++) // an older save holds fewer; what it holds is kept
        {
            EngineContractSave c = data.contracts[i];
            if (i == contracts.Count) contracts.Add(new EngineContract());
            if (c == null || !Enum.TryParse(c.matter, out Matter m)) continue;
            contracts[i].Matter = m; contracts[i].Mass = Math.Max(0.0, c.mass); contracts[i].Given = Math.Max(0.0, c.given); contracts[i].NextTicks = Math.Max(0, c.nextTicks);
        }
        Vault.Load(data);
        LoadWorks(data);
    }

    /// <summary>Forgets everything (a new game).</summary>
    public void Clear()
    {
        foreach (double[] g in given) Array.Clear(g, 0, g.Length);
        Array.Clear(done, 0, done.Length);
        contracts.Clear();
        GrowContracts();
        contractCount = 0;
        centsCarried = 0.0;
        Focus = null;
        Vault.Clear();
        ClearWorks();
    }

    partial void SaveWorks(EngineSave data);
    partial void LoadWorks(EngineSave data);
    partial void ClearWorks();
}

/// <summary>The saved form of EngineProject (inside player.json).</summary>
[Serializable]
public sealed partial class EngineSave
{
    public EngineSectionSave[] sections;
    public EngineContractSave[] contracts;
    public int contractCount;
    public double cents;
    public string focus;
}

[Serializable]
public sealed class EngineSectionSave { public string section; public bool done; public double[] given; }

[Serializable]
public sealed class EngineContractSave { public string matter; public double mass, given; public long nextTicks; }
