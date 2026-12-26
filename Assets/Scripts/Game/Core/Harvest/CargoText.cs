using System;
using System.Globalization;

/// <summary>A mixed cargo in words, for the drones' notices and lists: "60 Iron, 40 Nickel +2" (the biggest first, then how many kinds more). Plain C#, tested in EditMode.</summary>
public static class CargoText
{
    /// <summary>Less than this of a matter isn't named.</summary>
    const float Crumb = 0.05f;

    /// <summary>The Named biggest matters of a cargo (Mass by Matter) and how many more kinds there are; "empty" with none.</summary>
    public static string Mix(float[] cargo, int named = 2)
    {
        int kinds = Kinds(cargo);
        if (kinds == 0) return "empty";
        string text = "";
        int last = -1;
        for (int n = 0; n < named && n < kinds; n++)
        {
            int best = -1; // the biggest one that comes after the last named (a tie goes by Matter order)
            for (int i = 0; i < cargo.Length; i++)
                if (cargo[i] > Crumb && After(cargo, i, last) && (best < 0 || cargo[i] > cargo[best])) best = i;
            if (best < 0) break;
            text += (n > 0 ? ", " : "") + Number(cargo[best]) + " " + MatterInfo.DisplayName((Matter)best);
            last = best;
        }
        return kinds > named ? text + " +" + (kinds - named) : text;
    }

    /// <summary>The whole cargo with its total: "100 Iron", or "100 Mass (60 Iron, 40 Nickel)" for a mix.</summary>
    public static string Total(float[] cargo, int named = 3)
    {
        if (Kinds(cargo) == 1) return Mix(cargo, 1);
        float mass = 0f;
        for (int i = 0; i < cargo.Length; i++) mass += cargo[i];
        return Kinds(cargo) == 0 ? Number(mass) + " Mass" : Number(mass) + " Mass (" + Mix(cargo, named) + ")";
    }

    static int Kinds(float[] cargo)
    {
        int kinds = 0;
        for (int i = 0; i < cargo.Length; i++) if (cargo[i] > Crumb) kinds++;
        return kinds;
    }

    static bool After(float[] cargo, int i, int last) => last < 0 || cargo[i] < cargo[last] || (cargo[i] == cargo[last] && i > last);

    static string Number(float mass) => mass.ToString("#,0.#", CultureInfo.InvariantCulture);
}
