using System;
using System.Collections.Generic;

/// <summary>
/// One Trade station's economy as the player has left it: the credits it can still pay out, what it has in stock, and how much Mass has been
/// traded with it. Everything recovers over real time (StationBook.Now), also while the game is closed: the pool refills toward its maximum
/// over TradeRules.CreditRefillSeconds, and a stock line over TradeRules.RestockSeconds. What the station sells comes from its id (TradeRules.Generate).
/// A new station is full. A Quest station's blueprint shop is one too: its lines are BlueprintStock's, its credit pool is never used, and the Mass that
/// is only counted: the player's standing opens its locked slots (SetStanding). Plain C#; StationBook keeps one per station and saves them.
/// </summary>
public sealed class StationTrade
{
    sealed class Stock
    {
        public double Qty;
        public long Ticks;
    }

    readonly List<StockOffer> offers;
    readonly Dictionary<string, StockOffer> byKey = new Dictionary<string, StockOffer>();
    readonly Dictionary<string, Stock> stock = new Dictionary<string, Stock>();
    double credits;
    long creditTicks;
    float traded;
    int slotsOpen = -1; // a blueprint shop's, from the standing; -1: by the Mass traded
    float discount;

    /// <summary>This station's key in StationBook.</summary>
    public string Key { get; }
    public long GeneratedId { get; }
    /// <summary>The most credits the pool refills to.</summary>
    public int CreditMax { get; }

    public StationTrade(string key, long generatedId, bool blueprintShop = false)
    {
        Key = key;
        GeneratedId = generatedId;
        CreditMax = TradeRules.CreditMax(generatedId, key);
        offers = blueprintShop ? BlueprintStock.Generate(generatedId, key) : TradeRules.Generate(generatedId, key);
        foreach (StockOffer o in offers) byKey[o.Key] = o;
        credits = CreditMax;
        creditTicks = StationBook.Now().Ticks;
    }

    static long NowTicks => StationBook.Now().Ticks;
    static double SecondsSince(long ticks) => Math.Max(0.0, (NowTicks - ticks) / (double)TimeSpan.TicksPerSecond);

    // ------------------------------------------------------------------ credits

    /// <summary>Brings the pool up to date with the clock.</summary>
    void SettleCredits()
    {
        double dt = SecondsSince(creditTicks);
        creditTicks = NowTicks;
        if (credits < CreditMax) credits = Math.Min(CreditMax, credits + dt * CreditMax / TradeRules.CreditRefillSeconds);
    }

    /// <summary>The credits the station can pay out now (whole).</summary>
    public int Credits { get { SettleCredits(); return (int)Math.Floor(credits + 1e-9); } }

    /// <summary>Takes up to Wanted credits out of the pool and returns how many it gave.</summary>
    public int Pay(int wanted)
    {
        SettleCredits();
        int paid = (int)Math.Min(Math.Max(0, wanted), Math.Floor(credits + 1e-9));
        credits -= paid;
        return paid;
    }

    /// <summary>Puts credits into the pool (the player bought something). It can go over the maximum, up to TradeRules.CreditOverfill times it.</summary>
    public void Earn(int amount)
    {
        if (amount <= 0) return;
        SettleCredits();
        credits = Math.Min(credits + amount, Math.Max(credits, CreditMax * TradeRules.CreditOverfill));
    }

    /// <summary>Seconds until the pool holds Amount credits (at most its maximum): 0 when it does already.</summary>
    public double SecondsUntilCredits(int amount)
    {
        SettleCredits();
        double target = Math.Min(amount, CreditMax);
        return credits >= target ? 0.0 : (target - credits) * TradeRules.CreditRefillSeconds / CreditMax;
    }

    /// <summary>Seconds until the pool is full again (0 when it is).</summary>
    public double SecondsUntilFull => SecondsUntilCredits(CreditMax);

    // ------------------------------------------------------------------ trade progress and locked slots

    /// <summary>The Mass traded with this station so far, bought plus sold.</summary>
    public float TradedMass => traded;

    /// <summary>Counts Mass traded (it reveals locked slots).</summary>
    public void AddTraded(float mass) { if (mass > 0f) traded += mass; }

    /// <summary>How many of the 3 locked slots are revealed.</summary>
    public int UnlockedSlots => slotsOpen >= 0 ? slotsOpen : SlotsByMass;

    /// <summary>A Quest station's blueprint shop: how many slots the player's standing opens, and what it takes off every price (0.06 is 6%).</summary>
    internal void SetStanding(int slots, float off) { slotsOpen = slots; discount = off; }

    /// <summary>What a blueprint costs here, with the standing's discount.</summary>
    public int BlueprintPrice(PartKind kind, int tier) => (int)Math.Round(Blueprints.Price(kind, tier) * (1.0 - discount));
    /// <summary>The share the standing takes off.</summary>
    public float Discount => discount;

    /// <summary>The slots the Mass traded alone reveals (a Trade station's rule).</summary>
    internal int SlotsByMass
    {
        get
        {
            int n = 0;
            while (n < TradeRules.LockedSlots && traded >= TradeRules.UnlockMass[n]) n++;
            return n;
        }
    }

    /// <summary>Mass still to trade to reveal a locked slot (0 when it is).</summary>
    public float MassToUnlock(int slot) => slot < 0 || slot >= TradeRules.LockedSlots ? 0f : Math.Max(0f, TradeRules.UnlockMass[slot] - traded);

    /// <summary>The line in a locked slot (what is behind it; the UI shows it only once it is revealed).</summary>
    public StockOffer LockedOffer(int slot)
    {
        foreach (StockOffer o in offers) if (o.Lock == slot) return o;
        return null;
    }

    bool Open(StockOffer o) => o != null && (o.Lock < UnlockedSlots);

    // ------------------------------------------------------------------ stock

    /// <summary>Every line the station stocks, open ones first then the locked slots. The list is the station's own: don't change it.</summary>
    public IReadOnlyList<StockOffer> Offers => offers;

    /// <summary>The line with this key, whether or not it is revealed (null if the station has none).</summary>
    public StockOffer Offer(string key) => key != null && byKey.TryGetValue(key, out StockOffer o) ? o : null;

    /// <summary>The most a line holds, and so how fast it refills.</summary>
    static double MaxOf(StockOffer o) => o != null ? o.Max : 0.0;

    /// <summary>How much of a line is in stock, counting the time since it was last touched.</summary>
    double QtyOf(string key)
    {
        byKey.TryGetValue(key, out StockOffer o);
        if (!stock.TryGetValue(key, out Stock s)) return o != null ? o.Max : 0.0;
        if (o != null && s.Qty < o.Max)
        {
            s.Qty = Math.Min(o.Max, s.Qty + SecondsSince(s.Ticks) * o.Max / TradeRules.RestockSeconds);
            s.Ticks = NowTicks;
        }
        return s.Qty;
    }

    void Set(string key, double qty)
    {
        if (!stock.TryGetValue(key, out Stock s)) stock[key] = s = new Stock();
        s.Qty = Math.Max(0.0, qty);
        s.Ticks = NowTicks;
    }

    /// <summary>Whole units in stock of a line (0 when it isn't offered, or is still locked).</summary>
    public int Available(string key)
    {
        StockOffer o = Offer(key);
        if (!Open(o)) return 0;
        return (int)Math.Floor(QtyOf(key) + 1e-6);
    }

    /// <summary>Takes Count units from a line. False, changing nothing, if fewer are in stock.</summary>
    public bool Take(string key, int count)
    {
        if (count <= 0) return true;
        if (Available(key) < count) return false;
        Set(key, QtyOf(key) - count);
        return true;
    }

    /// <summary>Seconds until a line has Count units: 0 when it does, -1 when it never will (not offered, locked, or the count is over its maximum).</summary>
    public double SecondsToStock(string key, int count)
    {
        StockOffer o = Offer(key);
        if (!Open(o) || count > o.Max) return -1.0;
        double have = QtyOf(key);
        if (have >= count - 1e-6) return 0.0;
        return (count - have) * TradeRules.RestockSeconds / o.Max;
    }

    /// <summary>The station sells this part at this tier now (offered and revealed), in stock or not.</summary>
    public bool SellsPart(PartKind kind, int tier) => Open(Offer(TradeRules.PartKey(kind, tier)));
    public int PartsInStock(PartKind kind, int tier) => Available(TradeRules.PartKey(kind, tier));
    public bool TakePart(PartKind kind, int tier) => Take(TradeRules.PartKey(kind, tier), 1);
    public double SecondsToPart(PartKind kind, int tier) => SecondsToStock(TradeRules.PartKey(kind, tier), 1);

    /// <summary>The station sells the blueprint of this part at this tier now (never a Trade station).</summary>
    public bool SellsBlueprint(PartKind kind, int tier) => Open(Offer(TradeRules.BlueprintKey(kind, tier)));

    /// <summary>The station sells this matter now: a line it stocks (revealed), or matter the player sold it that it still holds.</summary>
    public bool SellsMatter(Matter matter)
    {
        string key = TradeRules.MatterKey(matter);
        StockOffer o = Offer(key);
        if (o != null) return Open(o);
        return TradeRules.Stockable(matter) && stock.TryGetValue(key, out Stock s) && s.Qty >= 1.0;
    }

    /// <summary>Whole Mass of the matter in stock.</summary>
    public int MatterInStock(Matter matter)
    {
        string key = TradeRules.MatterKey(matter);
        if (!SellsMatter(matter)) return 0;
        return (int)Math.Floor(QtyOf(key) + 1e-6);
    }

    /// <summary>Takes Mass (whole) of the matter from stock; false, changing nothing, if there isn't that much.</summary>
    public bool TakeMatter(Matter matter, int mass)
    {
        if (mass <= 0) return true;
        if (MatterInStock(matter) < mass) return false;
        Set(TradeRules.MatterKey(matter), QtyOf(TradeRules.MatterKey(matter)) - mass);
        return true;
    }

    /// <summary>
    /// Adds matter the player sold to the station's stock, up to a cap (TradeRules.SoldMatterCap, or the line's own maximum if larger), so it can be
    /// bought back. Returns how much it kept; matter it can't stock, or a line still locked, keeps none.
    /// </summary>
    public float GiveMatter(Matter matter, float mass)
    {
        if (!(mass > 0f) || !TradeRules.Stockable(matter)) return 0f;
        string key = TradeRules.MatterKey(matter);
        StockOffer o = Offer(key);
        if (o != null && !Open(o)) return 0f;
        double cap = Math.Max(MaxOf(o), TradeRules.SoldMatterCap);
        double have = QtyOf(key);
        double room = Math.Max(0.0, cap - have);
        double kept = Math.Min(mass, room);
        if (kept <= 0.0) return 0f;
        Set(key, have + kept);
        return (float)kept;
    }

    // ------------------------------------------------------------------ save

    /// <summary>The state to save.</summary>
    public TradeStationData ToData()
    {
        SettleCredits();
        var list = new List<TradeStockData>();
        foreach (KeyValuePair<string, Stock> kv in stock)
        {
            QtyOf(kv.Key);
            list.Add(new TradeStockData { key = kv.Key, qty = (float)kv.Value.Qty, ticks = kv.Value.Ticks });
        }
        return new TradeStationData { key = Key, id = GeneratedId, credits = credits, creditTicks = creditTicks, traded = traded, stock = list.ToArray() };
    }

    /// <summary>Restores saved state (what happened since the save counts, via the saved times).</summary>
    public void Apply(TradeStationData data)
    {
        if (data == null) return;
        credits = Math.Max(0.0, data.credits);
        creditTicks = data.creditTicks;
        traded = Math.Max(0f, data.traded);
        stock.Clear();
        if (data.stock == null) return;
        foreach (TradeStockData s in data.stock)
        {
            if (string.IsNullOrEmpty(s.key) || (s.key[0] == 'b' && !byKey.ContainsKey(s.key))) continue; // a blueprint from when Trade stations sold them
            stock[s.key] = new Stock { Qty = Math.Max(0.0, s.qty), Ticks = s.ticks };
        }
    }
}
