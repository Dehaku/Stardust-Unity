using System;
using System.Text;

/// <summary>
/// Names for stars, gas giants and planets, built as "Prefix Core Suffix Modifier" from four lists (planet_names.json, baked in here: the lists
/// never change, so a list position is a stable code). A name is four list positions packed in one uint (Code): nothing is saved, because a body's
/// code follows from the galaxy seed and the body's own id (CodeFor), so the same body always gets the same name, whatever was generated first.
/// The string is built only when shown (Name); callers that draw it every frame should keep the string they got.
/// </summary>
public static class BodyNames
{
    /// <summary>Bits each list position takes in a code (150 and 24 entries: 8, 5, 8 and 5 bits).</summary>
    const int PrefixBits = 8, CoreBits = 5, SuffixBits = 8, ModifierBits = 5;

    public static int PrefixCount => Prefixes.Length;
    public static int CoreCount => Cores.Length;
    public static int SuffixCount => Suffixes.Length;
    public static int ModifierCount => Modifiers.Length;

    /// <summary>Names a body may share its id with differently (a star, a giant and a planet cell can hold the same number): the kind goes into the hash.</summary>
    public enum Kind { Star = 1, GasGiant = 2, Planet = 3 }

    /// <summary>The code of a body: its four list positions, picked from a hash of the galaxy seed, its kind and its id.</summary>
    public static uint CodeFor(long galaxySeed, Kind kind, long bodyId) => CodeFromHash(SeedHash.Hash(galaxySeed, 0x4E414D45L, (long)kind, bodyId));

    /// <summary>The code of a planet or moon, from its BodyId (sector and index within it).</summary>
    public static uint CodeFor(long galaxySeed, BodyId id)
    {
        ulong h = SeedHash.Hash(galaxySeed, 0x4E414D45L, (long)Kind.Planet, id.Sector.X, id.Sector.Y);
        return CodeFromHash(SeedHash.Combine(SeedHash.Combine(h, id.Sector.Z), id.Index));
    }

    /// <summary>Four list positions from a hash: each is a fresh mix of it, so they are independent of one another.</summary>
    public static uint CodeFromHash(ulong hash)
    {
        uint prefix = (uint)(SeedHash.Mix(hash ^ 0x1UL) % (ulong)Prefixes.Length);
        uint core = (uint)(SeedHash.Mix(hash ^ 0x2UL) % (ulong)Cores.Length);
        uint suffix = (uint)(SeedHash.Mix(hash ^ 0x3UL) % (ulong)Suffixes.Length);
        uint modifier = (uint)(SeedHash.Mix(hash ^ 0x4UL) % (ulong)Modifiers.Length);
        return Pack(prefix, core, suffix, modifier);
    }

    public static uint Pack(uint prefix, uint core, uint suffix, uint modifier) =>
        prefix | (core << PrefixBits) | (suffix << (PrefixBits + CoreBits)) | (modifier << (PrefixBits + CoreBits + SuffixBits));

    public static int PrefixOf(uint code) => (int)(code & ((1u << PrefixBits) - 1));
    public static int CoreOf(uint code) => (int)((code >> PrefixBits) & ((1u << CoreBits) - 1));
    public static int SuffixOf(uint code) => (int)((code >> (PrefixBits + CoreBits)) & ((1u << SuffixBits) - 1));
    public static int ModifierOf(uint code) => (int)((code >> (PrefixBits + CoreBits + SuffixBits)) & ((1u << ModifierBits) - 1));

    /// <summary>The name a code stands for, "Prefix Core Suffix Modifier". A position past its list wraps, so a bad code still gives a name.</summary>
    public static string Name(uint code) =>
        Prefixes[PrefixOf(code) % Prefixes.Length] + " " + Cores[CoreOf(code) % Cores.Length] + " " +
        Suffixes[SuffixOf(code) % Suffixes.Length] + " " + Modifiers[ModifierOf(code) % Modifiers.Length];

    /// <summary>The first part.</summary>
    public static readonly string[] Prefixes =
    {
        "Ana", "Marija", "Lucija", "Ema", "Mia", "Lana", "Sara", "Nika", "Petra", "Lea", "Eva", "Marta", "Tea", "Klara", "Ivana", "Ena", "Iva",
        "Laura", "Matea", "Dora", "Mara", "Anja", "Martina", "Helena", "Lara", "Katarina", "Nina", "Maja", "Sofia", "Ivona", "Amina", "Fatuma",
        "Zainabu", "Halima", "Asha", "Mariamu", "Rehema", "Neema", "Upendo", "Zawadi", "Aisha", "Khadija", "Mwajuma", "Subira", "Tatu", "Saida",
        "Rukia", "Zuhura", "Maimuna", "Farida", "Hawa", "Esther", "Grace", "Joyce", "Pendo", "Tumaini", "Imani", "Furaha", "Faraja", "Zuwena",
        "Agatha", "Alice", "Ingrid", "Valentina", "Isabella", "Olivia", "Lorena", "Manuela", "Luana", "Beatriz", "Clara", "Mariana", "Gabriela",
        "Larissa", "Giovanna", "Rafaela", "Lorraine", "Carolina", "Nicole", "Yasmin", "Bianca", "Melissa", "Isadora", "Amanda", "Fernanda", "Camila",
        "Stella", "Raissa", "Pietra", "Mirella", "Shanice", "Shelly-Ann", "Tanisha", "Kerry-Ann", "Stacey", "Simone", "Danielle", "Sherine",
        "Marsha", "Shauna", "Latoya", "Tamara", "Keisha", "Andrea", "Sasha", "Kimberly", "Michelle", "Tracy-Ann", "Natalie", "Shereen", "Sheldene",
        "Chantal", "Paulette", "Dahlia", "Jodi", "Sharon", "Vanessa", "Monique", "Kadian", "Angella", "Kalliopi", "Eleni", "Georgia", "Katerina",
        "Penelope", "Ioanna", "Anastasia", "Dimitra", "Christina", "Vasiliki", "Aikaterini", "Konstantina", "Panagiota", "Argyro", "Despina",
        "Theodora", "Angeliki", "Chrysa", "Eirini", "Kyriaki", "Zoe", "Stavroula", "Afroditi", "Efthymia", "Ourania", "Paraskevi", "Olga",
        "Eftychia", "Myrto", "Fotini",
    };

    /// <summary>The second part (Greek letters).</summary>
    public static readonly string[] Cores =
    {
        "Alpha", "Beta", "Gamma", "Delta", "Epsilon", "Zeta", "Eta", "Theta", "Iota", "Kappa", "Lambda", "Mu", "Nu", "Xi", "Omicron", "Pi", "Rho",
        "Sigma", "Tau", "Upsilon", "Phi", "Chi", "Psi", "Omega",
    };

    /// <summary>The third part.</summary>
    public static readonly string[] Suffixes =
    {
        "Luka", "Ivan", "Marko", "David", "Matej", "Filip", "Josip", "Leon", "Mateo", "Karlo", "Petar", "Ante", "Fran", "Tin", "Jakov", "Lovro",
        "Roko", "Nikola", "Dominik", "Antonio", "Tomislav", "Stjepan", "Mihael", "Gabriel", "Jan", "Adam", "Vito", "Bruno", "Noa", "Dario", "Juma",
        "Hamisi", "Ali", "Said", "Omari", "Hassan", "Bakari", "Salim", "Rashidi", "Yusuf", "Mohamed", "Abdallah", "Hamadi", "Jabiri", "Kassim",
        "Ramadhani", "Hamza", "Idi", "Athumani", "Baraka", "Mwinyi", "Abdul", "Musa", "Ibrahimu", "Shabani", "Makame", "Haji", "Khamis", "Ahmad",
        "Nassoro", "Miguel", "Arthur", "Heitor", "Davi", "Gael", "Bernardo", "Thiago", "Samuel", "Lorenzo", "Enzo", "Pedro", "Benjamin", "Joaquim",
        "Nicolas", "Matheus", "Lucas", "Rafael", "Guilherme", "Henrique", "Gustavo", "Ian", "Noah", "Felipe", "Murilo", "Caio", "Vicente",
        "Leonardo", "Daniel", "Eduardo", "Bryan", "Andre", "Marlon", "Dwayne", "Shawn", "Jermaine", "Kemar", "Ricardo", "Garth", "Oshane", "Rohan",
        "Damion", "Leroy", "Kadeem", "Ainsley", "Jevaughn", "Dane", "Javon", "Romario", "Kemoy", "Tajay", "Akeem", "Delano", "Demar", "Wayne",
        "Adrian", "Christopher", "Jason", "Orlando", "Dillon", "Nigel", "Georgios", "Ioannis", "Nikolaos", "Dimitrios", "Konstantinos", "Panagiotis",
        "Christos", "Alexandros", "Vasileios", "Athanasios", "Michail", "Spyridon", "Emmanouil", "Stylianos", "Andreas", "Theodoros", "Anastasios",
        "Charalambos", "Sotirios", "Evangelos", "Petros", "Stavros", "Apostolos", "Lambros", "Dionysios", "Kyriakos", "Aristotelis", "Efstathios",
        "Savvas", "Ilias",
    };

    /// <summary>The last part (runes).</summary>
    public static readonly string[] Modifiers =
    {
        "Fehu", "Uruz", "Thurisaz", "Ansuz", "Raidho", "Kenaz", "Gebo", "Wunjo", "Hagalaz", "Naudhiz", "Isa", "Jera", "Eihwaz", "Perthro", "Algiz",
        "Sowilo", "Tiwaz", "Berkano", "Ehwaz", "Mannaz", "Laguz", "Ingwaz", "Dagaz", "Othala",
    };
}
