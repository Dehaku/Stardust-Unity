using System;

/// <summary>The Celestial Engine's part of StationBook: the one project of the game (EngineProject), saved with the stations.</summary>
public sealed partial class StationBook
{
    /// <summary>The player's Celestial Engine: its sections, vault, contracts and works.</summary>
    public EngineProject Engine { get; } = new EngineProject();

    void SaveEngine(StationBookData data) => data.engine = Engine.ToData();
    void LoadEngine(StationBookData data) => Engine.Apply(data.engine);
}

public sealed partial class StationBookData
{
    /// <summary>The Celestial Engine (empty in a save from before it).</summary>
    public EngineSave engine;
}
