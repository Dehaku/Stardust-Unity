using System.Collections.Generic;

/// <summary>
/// The streamer's half of a scan pulse (ScanRules): which known bodies that are not live (stand-ins, moons and planets drawn far) hold a
/// matter, from how each was made (its generated makeup) or its saved palette. Live bodies answer for themselves (SensorArray reads them).
/// </summary>
public sealed partial class AsteroidStreamer
{
    /// <summary>A body a scan found: its centre, its radius and how far its centre is from where the scan began.</summary>
    public struct ScanHit
    {
        public GalacticPosition At;
        public float Radius;
        public double Distance;
    }

    /// <summary>Adds to Into every known body that is not live, within ScanRules.Range of From (to its surface), holding Matter.</summary>
    public void ScanStandIns(GalacticPosition from, Matter matter, List<ScanHit> into)
    {
        foreach (Rock rock in rocks.Values)
        {
            if (rock.IsLive && rock.Body != null) continue;
            float radius = rock.Big ? rock.MeanRadius : rock.Radius;
            double distance = GalacticPosition.Distance(from, rock.Position);
            if (!ScanRules.InRange(distance, radius) || !Holds(rock, matter)) continue;
            into.Add(new ScanHit { At = rock.Position, Radius = radius, Distance = distance });
        }
    }

    static bool Holds(Rock rock, Matter matter)
    {
        if (rock.Record != null && rock.Record.Spec != null && rock.Record.Spec.palette != null) return ScanRules.Holds(rock.Record.Spec.palette, matter);
        if (!rock.HasSource) return false;
        if (rock.ScanMakeup == null) rock.ScanMakeup = rock.Source.Makeup();
        return ScanRules.Holds(rock.ScanMakeup, matter);
    }

    /// <summary>
    /// Works out up to Budget bodies' makeups ahead of a scan (a charging Sensor Array calls it every physics step), so the scan itself only
    /// reads them: working out thousands at once was a long frame. Returns how many it worked out.
    /// </summary>
    public int WarmScan(int budget)
    {
        int done = 0;
        foreach (Rock rock in rocks.Values)
        {
            if (done >= budget) break;
            if (!rock.HasSource || rock.ScanMakeup != null || (rock.Record != null && rock.Record.Spec != null && rock.Record.Spec.palette != null)) continue;
            rock.ScanMakeup = rock.Source.Makeup();
            done++;
        }
        return done;
    }
}
