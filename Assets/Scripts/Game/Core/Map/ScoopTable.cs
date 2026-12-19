using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

/// <summary>
/// What a Scoop gathers at a body, worked out for the region map's star card (pure, tested in EditMode): each matter of the body's mix with its share, the rate
/// of one fully exposed Scoop at a few altitudes, the altitude where scooping fades to open space's trace, and where the heat gets hard.
/// </summary>
public static class ScoopTable
{
    /// <summary>The altitudes (metres above the surface) the card lists.</summary>
    public static readonly double[] AltitudesMetres = { 1000.0, 5000.0, 10000.0, 20000.0 };

    /// <summary>One matter of the mix: its share (0 to 1) and Mass a second at each of AltitudesMetres.</summary>
    public readonly struct Row
    {
        public readonly Matter Matter;
        public readonly float Share;
        public readonly double[] PerSecond;
        public Row(Matter matter, float share, double[] perSecond) { Matter = matter; Share = share; PerSecond = perSecond; }
    }

    /// <summary>The mix, biggest share first (ties keep the mix's order), with each matter's rate at AltitudesMetres. Matters of the same kind add up.</summary>
    public static List<Row> Rows(BodyEnvelope envelope)
    {
        var merged = new List<KeyValuePair<Matter, float>>();
        foreach (KeyValuePair<Matter, float> m in envelope.Mix)
        {
            int at = merged.FindIndex(x => x.Key == m.Key);
            if (at >= 0) merged[at] = new KeyValuePair<Matter, float>(m.Key, merged[at].Value + m.Value);
            else merged.Add(m);
        }
        var order = new List<int>();
        for (int i = 0; i < merged.Count; i++) order.Add(i);
        order.Sort((a, b) => { int c = merged[b].Value.CompareTo(merged[a].Value); return c != 0 ? c : a.CompareTo(b); });
        var rows = new List<Row>(merged.Count);
        foreach (int i in order)
        {
            var rates = new double[AltitudesMetres.Length];
            for (int k = 0; k < rates.Length; k++) rates[k] = envelope.ScoopRate(AltitudesMetres[k]) * merged[i].Value;
            rows.Add(new Row(merged[i].Key, merged[i].Value, rates));
        }
        return rows;
    }

    /// <summary>The altitude (metres) above which the body's scooping is weaker than open space's trace (EnvelopeRules.TraceScoopRate), 0 when it never beats it.</summary>
    public static double FadeAltitude(BodyEnvelope envelope)
    {
        if (!(envelope.ScoopMax > EnvelopeRules.TraceScoopRate)) return 0.0;
        return envelope.ScoopFalloff * Math.Log(envelope.ScoopMax / EnvelopeRules.TraceScoopRate);
    }

    /// <summary>A rate for the card: more digits the smaller it is ("4.2", "0.31", "0.052", "0.0020").</summary>
    public static string Rate(double perSecond)
    {
        CultureInfo c = CultureInfo.InvariantCulture;
        if (perSecond >= 10.0) return perSecond.ToString("0", c);
        if (perSecond >= 1.0) return perSecond.ToString("0.0", c);
        if (perSecond >= 0.1) return perSecond.ToString("0.00", c);
        if (perSecond >= 0.01) return perSecond.ToString("0.000", c);
        return perSecond.ToString("0.0000", c);
    }

    /// <summary>A share as a percentage that never shows a real share as "0%" ("72%", "0.7%", "&lt;0.1%").</summary>
    public static string Percent(float share)
    {
        CultureInfo c = CultureInfo.InvariantCulture;
        double p = share * 100.0;
        if (p >= 10.0) return p.ToString("0", c) + "%";
        if (p >= 1.0) return p.ToString("0.#", c) + "%";
        if (p >= 0.1) return p.ToString("0.0#", c) + "%";
        return p > 0.0 ? "<0.1%" : "0%";
    }

    static string Km(double metres)
    {
        CultureInfo c = CultureInfo.InvariantCulture;
        double km = metres * 0.001;
        return km >= 100.0 ? km.ToString("#,0", c) : km >= 10.0 ? km.ToString("0.#", c) : km.ToString("0.0#", c);
    }

    /// <summary>The card's text (TextMeshPro rich text): a header, one line per matter in columns, the total, where it fades, and the heat warning.</summary>
    public static string Describe(BodyEnvelope envelope)
    {
        var sb = new StringBuilder(512);
        string dim = "<color=#8fa3b3>", end = "</color>";
        sb.Append(dim).Append("Mass a second, one Scoop fully exposed, by altitude").Append(end).Append('\n');
        sb.Append(dim).Append("<pos=34%>share<pos=50%>1 km<pos=62%>5 km<pos=74%>10 km<pos=87%>20 km").Append(end).Append('\n');
        foreach (Row r in Rows(envelope))
        {
            sb.Append(MatterInfo.DisplayName(r.Matter)).Append("<pos=34%>").Append(Percent(r.Share));
            string[] stops = { "<pos=50%>", "<pos=62%>", "<pos=74%>", "<pos=87%>" };
            for (int k = 0; k < r.PerSecond.Length; k++) sb.Append(stops[k]).Append(Rate(r.PerSecond[k]));
            sb.Append('\n');
        }
        sb.Append("<b>Total</b><pos=50%><b>");
        string[] stops2 = { "", "<pos=62%>", "<pos=74%>", "<pos=87%>" };
        for (int k = 0; k < AltitudesMetres.Length; k++) sb.Append(stops2[k]).Append(Rate(envelope.ScoopRate(AltitudesMetres[k])));
        sb.Append("</b>\n");
        double fade = FadeAltitude(envelope);
        sb.Append(dim).Append(fade > 0.0
            ? "Fades to open space's trace (" + Rate(EnvelopeRules.TraceScoopRate) + "/s of Hydrogen and Helium) about " + Km(fade) + " km up."
            : "No better than open space's trace anywhere.").Append(end).Append('\n');
        if (envelope.SurfaceC > BodyEnvelope.HardC)
            sb.Append("<color=#ffb070>Parts start to shut down hotter than ").Append(BodyEnvelope.HardC.ToString("0", CultureInfo.InvariantCulture)).Append(" °C within ")
              .Append(Km(envelope.HardAltitude)).Append(" km of the surface (")
              .Append(envelope.SurfaceC.ToString("#,0", CultureInfo.InvariantCulture)).Append(" °C at it).").Append(end);
        return sb.ToString().TrimEnd('\n');
    }
}
