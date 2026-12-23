/// <summary>
/// The words players read for stations. The Mining station was called the Cargo station until 2026-12-23: the class, the StationKind and StationRole, the
/// saved keys ("h:Cargo Station") and the names in the scene and prefab keep the old word, and what is shown goes through here. Plain C#.
/// </summary>
public static class StationNames
{
    /// <summary>The home Mining station's name in scenes and saves.</summary>
    public const string SavedMining = "Cargo Station";
    /// <summary>What it is called on screen.</summary>
    public const string Mining = "Mining Station";

    /// <summary>The name to show for a name from a scene or a save.</summary>
    public static string Shown(string saved) => saved == SavedMining ? Mining : saved;

    /// <summary>The name to key saves by for a name from a scene, whichever of the two words it has.</summary>
    public static string Saved(string name) => name == Mining ? SavedMining : name;

    /// <summary>"Mining station": what a generated station's role is called.</summary>
    public static string Kind(StationRole role) => (role == StationRole.Cargo ? "Mining" : role.ToString()) + " station";
}
