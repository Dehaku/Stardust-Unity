using System.Collections.Generic;

/// <summary>What the First Hour marks in the world for a goal.</summary>
public enum GuideMark
{
    None,
    /// <summary>A small rock to grab.</summary>
    Rock,
    /// <summary>The docking arm that holds a Clamp ship to the grinder.</summary>
    ClampArm,
    /// <summary>A Clamp ship to take the controls of.</summary>
    ClampShip,
    /// <summary>The open front of Grinder 1, where a rock goes in.</summary>
    GrinderMouth,
    /// <summary>Grinder 1's grinder part.</summary>
    GrinderShip,
    TradeStation, QuestStation, HomePlanet, EngineSite,
}

/// <summary>What the guiding looks at, read a few times a second by FirstHourRunner. Ids are the roster's; 0 where there is none.</summary>
public struct GuideState
{
    public bool FlyingClamp, FlyingGrinder, HoldingRock;
    /// <summary>Grinder 1's hold has no room left, so it has stopped.</summary>
    public bool GrinderFull;
    /// <summary>Grinder 1 can be anchored now (or its panel will say why not).</summary>
    public bool CanAnchor;
    public bool AtTradeStation, AtQuestStation, AtEngineSite, Building;
    /// <summary>The flight controls used so far (the controls goal).</summary>
    public FlightControl Tried;
    public int GrinderId;
    /// <summary>The Clamp ship to use: the flown one, else the first that isn't at work.</summary>
    public int ClampId;
    /// <summary>Its name (null: Clamp 1).</summary>
    public string ClampName;
    /// <summary>The docking arm between a Clamp ship and the grinder, from both sides: the keys of their Undock buttons.</summary>
    public string ArmKeyA, ArmKeyB;
    /// <summary>The next part to buy, place or order; null when there is none left.</summary>
    public PartKind? Want;
    /// <summary>In build mode, Want is the part in hand.</summary>
    public bool WantInHand;
    /// <summary>The council's gift waits for this much room in the hold (0: it doesn't).</summary>
    public float RoomNeeded;
    /// <summary>The next material to order for the Survey camp; null once both are ordered.</summary>
    public Matter? Order;
}

/// <summary>One moment of guiding: the hint, what is marked, and which controls glow (the first that shows).</summary>
public struct GuideStep
{
    public string Hint;
    public GuideMark Mark;
    public string[] Glow;
    /// <summary>Grinder 1's own marker blinks.</summary>
    public bool BlinkGrinder;
}

/// <summary>
/// The First Hour's hand-holding (2026-12-25): for a goal and how things stand, what to say, what to mark and what to light up. Controls are named by
/// keys that their windows give them (GuideTag); the list goes from the last thing to press back to the first, so whichever is on screen now is the one
/// that glows. Pure rules: FirstHourRunner reads the state and draws the result.
/// </summary>
public static class FirstHourGuide
{
    public static string UndockKey(int ship, int part) => "panel:undock:" + ship + ":" + part;
    public static string PilotKey(int ship) => "panel:pilot:" + ship;
    public const string AnchorKey = "panel:anchor";
    public static string FleetRowKey(int ship) => "fleet:row:" + ship;
    public static string FleetPilotKey(int ship) => "fleet:pilot:" + ship;
    public static string FleetOrderKey(OrderKind order, int ship) => "fleet:order:" + order + ":" + ship;
    public static string FleetTargetKey(OrderKind order, int ship) => "fleet:target:" + order + ":" + ship;
    public const string HoldTabKey = "hold:tab", HoldSquaresKey = "hold:squares", HoldSendKey = "hold:send";
    public static string OpsTabKey(string tab) => "ops:tab:" + tab;
    public static string PartCardKey(PartKind kind) => "ops:part:" + kind;
    public static string PartBuyKey(PartKind kind) => "ops:buy:" + kind;
    public static string PartOrderKey(PartKind kind) => "ops:order:" + kind;
    public static string MatterCardKey(Matter matter) => "ops:matter:" + matter;
    public static string MatterOrderKey(Matter matter) => "ops:makeorder:" + matter;
    public static string BuildTileKey(PartKind kind) => "build:tile:" + kind;
    public const string EasyJobKey = "quest:accept:easy", JobKey = "quest:accept", BlueprintBuyKey = "quest:blueprint:buy", BlueprintsKey = "quest:blueprints";

    static readonly string[] none = new string[0];

    public static GuideStep For(Goal goal, in GuideState s)
    {
        var step = new GuideStep { Hint = goal.Hint, Glow = none };
        switch (goal.Kind)
        {
            case FirstHourGoal.Undock:
                step.Mark = GuideMark.ClampArm;
                step.Glow = new[] { s.ArmKeyA, s.ArmKeyB };
                break;

            case FirstHourGoal.Controls:
                step.Hint = ControlsHint(s.Tried);
                break;

            case FirstHourGoal.Tow:
                if (!s.FlyingClamp) return TakeControls(step, "Clamp 1", s.ClampId, GuideMark.ClampShip);
                step.Mark = GuideMark.Rock;
                break;

            case FirstHourGoal.ClampAtGrinder:
                step.BlinkGrinder = true;
                if (s.HoldingRock) break;
                step.Mark = GuideMark.Rock;
                step.Hint = "The rock got away. Press {Clamp} and slide against it, clamps first, to take hold again.";
                break;

            case FirstHourGoal.Grind:
                step.BlinkGrinder = s.GrinderId != 0;
                if (s.GrinderFull)
                {
                    const string full = "Grinder 1's hold is full, so it has stopped. ";
                    if (!s.FlyingGrinder)
                    {
                        step = TakeControls(step, "Grinder 1", s.GrinderId, GuideMark.GrinderShip, "Then sell some ore to make room.");
                        step.Hint = full + step.Hint;
                        break;
                    }
                    step.Hint = full + "Make room: open the HOLD tab ({Hold}), click an ore's squares, and Send it to the trade station.";
                    step.Glow = new[] { HoldSendKey, HoldSquaresKey, HoldTabKey };
                    break;
                }
                step.Mark = GuideMark.GrinderMouth;
                break;

            case FirstHourGoal.Sell:
                if (s.GrinderId == 0) { step.Mark = GuideMark.TradeStation; break; } // the (Almost) Nothing start flies its ore there
                if (!s.FlyingGrinder) return TakeControls(step, "Grinder 1", s.GrinderId, GuideMark.GrinderShip, "The ore is in its hold, and its Transport bay can send it.");
                step.Glow = new[] { HoldSendKey, HoldSquaresKey, HoldTabKey };
                break;

            case FirstHourGoal.FetchOrder:
                if (s.ClampName != null && s.ClampName != StarterFleet.ClampName) step.Hint = goal.Hint.Replace(StarterFleet.ClampName, s.ClampName);
                step.Glow = new[]
                {
                    FleetTargetKey(OrderKind.FetchForGrinder, s.ClampId), FleetOrderKey(OrderKind.FetchForGrinder, s.ClampId), FleetRowKey(s.ClampId),
                };
                break;

            case FirstHourGoal.Anchor:
                if (!s.CanAnchor && !s.FlyingGrinder) return TakeControls(step, "Grinder 1", s.GrinderId, GuideMark.GrinderShip, "It can only be anchored while it leads its docked group.");
                step.Mark = GuideMark.GrinderShip;
                step.Glow = new[] { AnchorKey };
                break;

            case FirstHourGoal.AcceptJob:
                step.Mark = GuideMark.QuestStation;
                step.Glow = new[] { EasyJobKey, JobKey };
                break;

            case FirstHourGoal.BuyMachines:
                if (!s.AtTradeStation) { step.Mark = GuideMark.TradeStation; break; }
                if (s.Want is PartKind buy)
                {
                    step.Hint = "In the Parts tab, pick the " + PartDef.Of(buy).Name + " and press Buy. If your credits or your hold run short, sell some ore first.";
                    step.Glow = new[] { PartBuyKey(buy), PartCardKey(buy), OpsTabKey("Parts") };
                }
                break;

            case FirstHourGoal.BuildMachines:
            case FirstHourGoal.BuildGift:
                if (s.Building && s.Want is PartKind place)
                {
                    step.Hint = !s.WantInHand ? "Pick the " + PartDef.Of(place).Name + " in the catalog."
                        : place == PartKind.SensorArray ? "Point at the top of your ship and click to place the Sensor Array."
                        : place == PartKind.Drill ? "Point at the front of your ship and click to place the Drill, facing ahead."
                        : "Point at a free side of your ship and click to place the " + PartDef.Of(place).Name + ".";
                    if (!s.WantInHand) step.Glow = new[] { BuildTileKey(place) };
                }
                else if (s.Want == null) step.Hint = "Your builder drones are finishing them. Stay close until they are done.";
                break;

            case FirstHourGoal.MakePart:
                if (s.RoomNeeded > 0f) { step.Hint = "The council has materials for you. Make " + System.Math.Ceiling(s.RoomNeeded) + " Mass of room in your hold: sell or send some cargo."; break; }
                if (s.Want is PartKind order) step.Glow = new[] { PartOrderKey(order), PartCardKey(order), OpsTabKey("Parts") };
                else step.Hint = "Both are ordered. Watch them being made in Operations ({Crafting}), Make tab.";
                break;

            case FirstHourGoal.BuyBlueprint:
                step.Mark = GuideMark.QuestStation;
                step.Glow = new[] { BlueprintBuyKey, BlueprintsKey };
                break;

            case FirstHourGoal.VisitHome:
                step.Mark = GuideMark.HomePlanet;
                break;

            case FirstHourGoal.SurveyCamp:
                if (s.Order is Matter make)
                {
                    step.Hint = "Open Operations ({Crafting}), Make tab, pick " + MatterInfo.DisplayName(make) + " and order " + SurveyNeed(make).ToString("0") + ". Your machines make it from raw ore.";
                    step.Glow = new[] { MatterOrderKey(make), MatterCardKey(make), OpsTabKey("Make") };
                    break;
                }
                step.Mark = GuideMark.EngineSite;
                step.Hint = "When the Steel and Glass are made, dock at the engine site on the home planet and hand them over. It is the first piece of the Celestial Engine.";
                break;
        }
        return step;
    }

    static readonly string[] controlsHints = new string[(int)FlightControl.All + 1];

    /// <summary>
    /// The controls checklist: the keys in two short lines, the used ones marked done. A key is {Action:part} for one direction of an action, and "|done" once
    /// it was used (the tracker shows the bound key and dims a done one).
    /// </summary>
    public static string ControlsHint(FlightControl tried)
    {
        ref string hint = ref controlsHints[(int)(tried & FlightControl.All)];
        if (hint != null) return hint;
        string Key(string name, FlightControl c) => "{" + name + ((tried & c) != 0 ? "|done}" : "}");
        return hint = "Move " + Key("Move:up", FlightControl.Forward) + " " + Key("Move:left", FlightControl.Left) + " " + Key("Move:down", FlightControl.Back) + " " + Key("Move:right", FlightControl.Right)
            + "   Up, down " + Key("Vertical:positive", FlightControl.Up) + " " + Key("Vertical:negative", FlightControl.Down)
            + "   Roll " + Key("Roll:positive", FlightControl.RollLeft) + " " + Key("Roll:negative", FlightControl.RollRight)
            + "\nHold " + Key("LookAround", FlightControl.Look) + " to point the camera   Hold " + Key("LookHold", FlightControl.Steer) + " to point the ship";
    }

    static GuideStep TakeControls(GuideStep step, string name, int ship, GuideMark mark, string why = null)
    {
        step.Hint = "Take the controls of " + name + " first: right-click it and press Pilot, or pick it in the Fleet menu ({Fleet})." + (why != null ? " " + why : "");
        step.Mark = mark;
        step.Glow = new[] { PilotKey(ship), FleetPilotKey(ship), FleetRowKey(ship) };
        return step;
    }

    /// <summary>How much of a material the Survey camp takes (0: none).</summary>
    public static float SurveyNeed(Matter matter)
    {
        foreach (EngineNeed n in EngineRules.Of(EngineSection.SurveyCamp).Needs) if (n.Takes(matter)) return (float)n.Mass;
        return 0f;
    }

    /// <summary>The materials the Survey camp takes, in the order the guiding asks for them.</summary>
    public static readonly Matter[] SurveyMatter = { Matter.Steel, Matter.Glass };
}
