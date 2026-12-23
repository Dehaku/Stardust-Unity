using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

/// <summary>
/// The tractor array's half that touches the game: it finds asteroids round the home planet as data (ArraySearch), tells the world each one it takes is
/// used up, moves them (EngineProject.StepArray) and draws them as the far asteroids are drawn. It runs wherever the player is. An asteroid that is loaded
/// as a body, that a ship is near, that a job names or that was changed (mined, moved) is left alone. What a beam holds is drawn only: ships pass through it.
/// </summary>
public sealed partial class EngineRunner
{
    const float LookForRockSeconds = 0.25f, LookAgainSeconds = 60f;
    /// <summary>It leaves asteroids this near a ship alone, in metres from its surface.</summary>
    const double ShipClearance = 400.0;

    ArraySearch search;
    long searchSeed;
    Matter? searchWants;
    Task<GeneratedAsteroid[]> searchTask;
    float nextRockLook, searchAgainAt = -1f;

    /// <summary>What the array is doing, in a few words, for the window.</summary>
    public string ArrayStatus { get; private set; } = "";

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
        nextRockLook = Time.unscaledTime + LookForRockSeconds;
        LookForRock(project);
    }

    void LookForRock(EngineProject project)
    {
        if (!project.ArrayOn) { ArrayStatus = project.Hauls.Count > 0 ? "Off: bringing in what it holds" : "Off"; return; }
        double room = project.Vault.FreeRoom - project.HaulMass;
        if (room < 1000.0) { ArrayStatus = "The vault is full: hand matter over or take some out"; return; }
        if (!project.ArrayReady) { ArrayStatus = project.Hauls.Count > 0 ? "Every beam is busy" : "It needs the ground grinder and the vault"; return; }
        AsteroidStreamer streamer = AsteroidStreamer.Active;
        if (search == null || searchSeed != seed) { search = new ArraySearch(seed, SiteAt); searchSeed = seed; searchTask = null; searchAgainAt = -1f; }
        if (searchWants != project.ArrayWants) { searchWants = project.ArrayWants; search.Restart(); searchTask = null; searchAgainAt = -1f; }
        if (searchAgainAt >= 0f)
        {
            if (Time.unscaledTime < searchAgainAt) return;
            searchAgainAt = -1f;
            search.Restart();
        }
        ArrayStatus = "Looking for asteroids";
        if (searchTask != null)
        {
            if (!searchTask.IsCompleted) return;
            if (searchTask.IsFaulted) Debug.LogError("[Stardust] The tractor array's search failed: " + searchTask.Exception.GetBaseException().Message);
            search.Supply(searchTask.IsFaulted ? null : searchTask.Result);
            searchTask = null;
        }
        if (search.NextRock(project.ArrayWants, a => Take(streamer, a, room), out GeneratedAsteroid rock))
        {
            project.Haul(rock, streamer.VariantOf(rock.Id));
            return;
        }
        if (search.NextSector(out Long3 sector)) { AsteroidGenerator g = streamer.Generator; searchTask = Background.Run(() => g.Generate(sector)); }
        else if (search.Finished)
        {
            ArrayStatus = project.ArrayWants.HasValue ? $"No asteroid with {MatterInfo.DisplayName(project.ArrayWants.Value)} left within {ArraySearch.Reach / 1000.0:0} km" : $"No asteroids left within {ArraySearch.Reach / 1000.0:0} km";
            searchAgainAt = Time.unscaledTime + LookAgainSeconds;
        }
    }

    /// <summary>Takes the asteroid out of the world if it is free to take.</summary>
    static bool Take(AsteroidStreamer streamer, GeneratedAsteroid a, double room)
    {
        if (a.Mass > room || streamer.Records.Replaced(a.Id)) return false;
        Player player = Player.Active;
        if (player != null && player.State.Jobs.IsTarget(a.Id.Key)) return false;
        foreach (Ship ship in Ship.All)
            if (ship != null && GalacticPosition.Distance(WorldOrigin.ToGalactic(ship.transform.position), a.Position) - a.BoundingRadius < ShipClearance) return false;
        return streamer.TakeRock(a.Id);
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
