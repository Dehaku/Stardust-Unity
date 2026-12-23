using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

/// <summary>
/// The tractor array's half that touches the game: it finds asteroids round the home planet as data (ArraySearch), tells the world each one it takes is
/// used up, moves them (EngineProject.StepArray) and draws them as the far asteroids are drawn. It runs wherever the player is. An asteroid that is loaded
/// as a body, that a ship is near, that a job names or that was changed (mined, moved) is left alone. What a beam holds is drawn only: ships pass through it.
/// Comets passing in reach are taken first, as they don't stay; they only exist while the player is about (CometSpawner).
/// </summary>
public sealed partial class EngineRunner
{
    /// <summary>Seconds between looks. Without threads (a web build) a sector is made on the frame it is asked for (about 10 ms), so they are spread out.</summary>
    static readonly float LookForRockSeconds = Background.HasThreads ? 0.03f : 0.25f;
    const float LookIdleSeconds = 0.25f, LookAgainSeconds = 60f;
    /// <summary>Field cells it looks in each frame while it makes its list of sectors.</summary>
    const int CellsPerFrame = 2;
    /// <summary>It leaves asteroids and comets this near a ship alone, in metres from the surface.</summary>
    const double ShipClearance = 400.0;

    ArraySearch search;
    long searchSeed;
    Matter? searchWants;
    Task<GeneratedAsteroid[]> searchTask;
    float nextRockLook, searchAgainAt = -1f;
    /// <summary>This time round something was left only because the vault has no room for it.</summary>
    bool leftForRoom;

    /// <summary>What the array is doing, in a few words, for the window.</summary>
    public string ArrayStatus { get; private set; } = "";
    (ArrayState state, Matter? wants, double reach, int percent, bool none, int again) said;

    void Say(ArrayState state, EngineProject project)
    {
        double progress = search != null ? search.Progress : 0.0;
        float again = searchAgainAt >= 0f ? Mathf.Max(0f, searchAgainAt - Time.unscaledTime) : 0f;
        var now = (state, project.ArrayWants, project.ArrayReach, (int)(progress * 100.0), search != null && search.NothingFound, Mathf.CeilToInt(again));
        if (ArrayStatus.Length > 0 && now.Equals(said)) return; // the text is only made when it changes
        said = now;
        ArrayStatus = ArrayWords.Say(state, project.ArrayWants, project.ArrayReach, progress, search != null && search.NothingFound, again);
    }

    /// <summary>The middle of the grinder's mouth and the way up out of it.</summary>
    GalacticPosition MouthOf(out Double3 up)
    {
        up = EngineRules.SiteUp(Planet);
        Vector3 local = Quaternion.FromToRotation(Vector3.up, new Vector3((float)up.X, (float)up.Y, (float)up.Z)) * EngineSite.MouthAt;
        return SiteAt + new Double3(local.x, local.y, local.z);
    }

    void TickArray(EngineProject project, float dt)
    {
        if (!project.Done(EngineSection.TractorArray)) return;
        if (project.Hauls.Count > 0)
        {
            GalacticPosition mouth = MouthOf(out Double3 up);
            int ground = project.StepArray(dt, Planet.Position, mouth, up);
            if (Site != null)
            {
                foreach (EngineHaul h in project.Hauls) if (h.Sunk > 0.45f) Site.Feed();
                if (ground > 0) Site.Feed();
            }
        }
        if (Time.unscaledTime < nextRockLook) return;
        ArrayState state = LookForRock(project);
        Say(state, project);
        nextRockLook = Time.unscaledTime + (state != ArrayState.Looking ? LookIdleSeconds : search.Ready ? LookForRockSeconds : 0f);
    }

    ArrayState LookForRock(EngineProject project)
    {
        if (!project.ArrayOn) return project.Hauls.Count > 0 ? ArrayState.Finishing : ArrayState.Off;
        double room = project.Vault.FreeRoom - project.HaulMass;
        if (room < 1000.0) return ArrayState.VaultFull;
        if (!project.ArrayReady) return project.Hauls.Count > 0 ? ArrayState.Busy : ArrayState.NothingToFeed;
        AsteroidStreamer streamer = AsteroidStreamer.Active;
        if (search == null || searchSeed != seed || search.Reach != project.ArrayReach || search.SmallestFirst != project.ArraySmallestFirst)
        {
            search = new ArraySearch(seed, SiteAt, project.ArrayReach, project.ArraySmallestFirst, streamer.Generator.SatellitesOfCell);
            searchSeed = seed;
            StartSearch(true);
        }
        if (searchWants != project.ArrayWants) { searchWants = project.ArrayWants; StartSearch(true); }
        if (!search.Ready) { search.Build(CellsPerFrame); return ArrayState.Looking; }
        if (TakeComet(project, room)) { search.Note(false); return ArrayState.Looking; }
        if (searchAgainAt >= 0f)
        {
            if (Time.unscaledTime < searchAgainAt) return leftForRoom ? ArrayState.TooBig : ArrayState.NoneLeft;
            StartSearch(false);
        }
        if (searchTask != null)
        {
            if (!searchTask.IsCompleted) return ArrayState.Looking;
            if (searchTask.IsFaulted) Debug.LogError("[Stardust] The tractor array's search failed: " + searchTask.Exception.GetBaseException().Message);
            search.Supply(searchTask.IsFaulted ? null : searchTask.Result);
            searchTask = null;
        }
        if (search.NextRock(project.ArrayWants, a => Take(streamer, a, room), out GeneratedAsteroid rock))
        {
            project.Haul(rock, streamer.VariantOf(rock.Id));
            return ArrayState.Looking;
        }
        if (search.NextSector(out Long3 sector)) { AsteroidGenerator g = streamer.Generator; searchTask = Background.Run(() => g.Generate(sector)); }
        else if (search.Finished)
        {
            search.Note(!leftForRoom);
            searchAgainAt = Time.unscaledTime + LookAgainSeconds;
            return leftForRoom ? ArrayState.TooBig : ArrayState.NoneLeft;
        }
        return ArrayState.Looking;
    }

    void StartSearch(bool anew) { search.Restart(anew); searchTask = null; searchAgainAt = -1f; leftForRoom = false; }

    /// <summary>Takes the asteroid out of the world if it is free to take.</summary>
    bool Take(AsteroidStreamer streamer, GeneratedAsteroid a, double room)
    {
        if (streamer.Records.Replaced(a.Id)) return false;
        Player player = Player.Active;
        if (player != null && player.State.Jobs.IsTarget(a.Id.Key)) return false;
        if (a.Mass > room) { leftForRoom = true; return false; }
        return !NearShip(a.Position, a.BoundingRadius) && streamer.TakeRock(a.Id);
    }

    static bool NearShip(GalacticPosition at, double radius)
    {
        foreach (Ship ship in Ship.All)
            if (ship != null && GalacticPosition.Distance(WorldOrigin.ToGalactic(ship.transform.position), at) - radius < ShipClearance) return true;
        return false;
    }

    /// <summary>A beam takes a comet that is in reach now, from where it is now: one that nobody has touched, with what is wanted in it.</summary>
    bool TakeComet(EngineProject project, double room)
    {
        IReadOnlyList<CometSpawner.Comet> comets = CometSpawner.All;
        for (int i = 0; i < comets.Count; i++)
        {
            CometSpawner.Comet c = comets[i];
            if (c.Touched || c.Plan.Mass > room || GalacticPosition.Distance(c.Position, SiteAt) > project.ArrayReach || NearShip(c.Position, c.Radius)) continue;
            if (project.ArrayWants.HasValue && Array.IndexOf(c.Plan.Spec.palette, (int)project.ArrayWants.Value) < 0) continue;
            EngineHaul haul = EngineHaul.OfComet(c.Plan, c.Position);
            if (!CometSpawner.Take(c)) continue;
            project.Haul(haul);
            return true;
        }
        return false;
    }

    // ------------------------------------------------------------------ drawing

    void LateUpdate()
    {
        EngineProject project = Project;
        AsteroidStreamer streamer = AsteroidStreamer.Active;
        if (project == null || streamer == null || !streamer.Initialised || !PlanetKnown) return;
        for (int i = 0; i < project.Hauls.Count; i++)
        {
            EngineHaul h = project.Hauls[i];
            streamer.DrawRock(h.Position, Quaternion.Euler(Time.time * 7f + i * 40f, Time.time * 11f, i * 90f), h.Radius * Mathf.Lerp(1f, 0.15f, Mathf.InverseLerp(0.45f, 1f, h.Sunk)), h.Variant, h.Makeup);
        }
        if (Site != null) Site.DrawBeams(project.Hauls);
    }
}
