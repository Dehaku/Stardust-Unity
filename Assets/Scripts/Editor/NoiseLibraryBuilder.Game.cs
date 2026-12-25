using System.Collections.Generic;

/// <summary>
/// The libraries for the sounds the game doesn't have yet (the user, 2026-12-25), and two it only borrows or synthesizes. Each candidate carries its measured
/// A-weighted level (loops: all of it; one-shots: their loudest 0.4 s), evened down to the quieter ones of its library.
/// </summary>
public static partial class NoiseLibraryBuilder
{
    static IEnumerable<ShelfDef> GameShelves()
    {
        yield return new ShelfDef
        {
            Kind = NoiseShelfKind.OozeBeam, Stage = NoiseStage.Work, Group = "TOOLS", Name = "Ooze beam",
            Hint = "The Ooze beam melting an ore vein out of a rock.",
            Note = "The game plays nothing today.",
            Volume = 1f,
            Entries = new[]
            {
                Even(-27.0f, -25.4f, Pack("Bubbling boiler", "Industrial Sound FX", "Boiler_Bubble_Loop_v1.wav")),
                Even(-27.0f, -23.2f, Pack("Bubbling boiler 2", "Industrial Sound FX", "Boiler_Bubble_Loop_v2.wav")),
                Even(-27.0f, -24.1f, Pack("Hissing steam", "Industrial Sound FX", "Steam_Leak_Hiss_Loop_v1.wav")),
                Even(-27.0f, -27.0f, Pack("Blowtorch", "Industrial Sound FX", "Blowtorch_Flame_Loop_v1.wav")),
                Even(-27.0f, -27.6f, Pack("Liquid in a pipe", "Industrial Sound FX", "Water_Pipe_Flow_Loop.wav")),
                Even(-27.0f, -31.9f, Pack("Welding arc", "Industrial Sound FX", "Welding_Arc_Loop_v1.wav")),
                Even(-27.0f, -26.1f, Pack("Hissing steam 2", "Industrial Sound FX", "Steam_Leak_Hiss_Loop_v2.wav")),
                Even(-27.0f, -20.0f, Pack("Laser loop", "Space Combat Kit", "Laser_Loop.wav")),
                Even(-27.0f, -18.1f, Pack("Burning", "Space Combat Kit", "Burn.wav")),
            },
        };
        yield return new ShelfDef
        {
            Kind = NoiseShelfKind.TractorBeam, Stage = NoiseStage.Work, Group = "TOOLS", Name = "Tractor beam",
            Hint = "The tractor beam holding or pushing something. It borrows the towing tether's hum today; it gets louder and higher the harder it works.",
            Note = "The game borrows the tether's hum today (the reference).",
            Volume = 1f,
            Entries = new[]
            {
                Today("The tether's hum (today)", "ShipAudio.tractorHum"),
                Even(-28.7f, -24.0f, Pack("Force field", "Sci-Fi Game Sound Effects", "scifi_robotic_force_filed.wav")),
                Even(-28.7f, -29.1f, Pack("Power barrier", "Sci-Fi Game Sound Effects", "scifi_mechanism_power_barrier_01.wav")),
                Even(-28.7f, -30.1f, Pack("Power barrier 2", "Sci-Fi Game Sound Effects", "scifi_mechanism_power_barrier_02.wav")),
                Even(-28.7f, -24.5f, Pack("Power barrier 3", "Sci-Fi Game Sound Effects", "scifi_mechanism_power_barrier_03.wav")),
                Even(-28.7f, -23.9f, Pack("Power barrier 4", "Sci-Fi Game Sound Effects", "scifi_mechanism_power_barrier_04.wav")),
                Even(-28.7f, -19.1f, Pack("Power barrier 5", "Sci-Fi Game Sound Effects", "scifi_mechanism_power_barrier_05.wav")),
                Even(-28.7f, -28.3f, Pack("Light beam", "RPG Magic Sound Effects Pack 3", "RPG3_LightMagic4_P2_Beam_Loop.wav")),
                Even(-28.7f, -22.0f, Pack("Laser hum", "Sci-Fi Arsenal", "loop_laser2.wav")),
                Even(-28.7f, -28.7f, Pack("Deep energy", "Sci-Fi Arsenal", "loop_energy.wav")),
                Even(-28.7f, -20.2f, Pack("Interference", "Sci-Fi Game Sound Effects", "scifi_interface_interference_loop_01.wav")),
            },
        };
        yield return new ShelfDef
        {
            Kind = NoiseShelfKind.Scoop, Stage = NoiseStage.Work, Group = "TOOLS", Name = "Gas scoop",
            Hint = "Scoops pulling in gas from a giant, a star or a comet's tail.",
            Note = "The game plays nothing today.",
            Volume = 1f,
            Entries = new[]
            {
                Even(-30.0f, -28.0f, Pack("Air duct", "Industrial Sound FX", "Ventilation_Airflow_Loop_v1.wav")),
                Even(-30.0f, -24.9f, Pack("Air duct 2", "Industrial Sound FX", "Ventilation_Airflow_Loop_v2.wav")),
                Even(-30.0f, -26.1f, Pack("Hiss", "Industrial Sound FX", "Steam_Leak_Hiss_Loop_v2.wav")),
                Even(-30.0f, -28.6f, Pack("Turbine", "Sci-Fi Game Sound Effects", "scifi_propeller_design_stereo_loop_01.wav")),
                Even(-30.0f, -28.0f, Pack("Turbine 2", "Sci-Fi Game Sound Effects", "scifi_propeller_design_stereo_loop_03.wav")),
                Even(-30.0f, -30.0f, Pack("Filling tank", "Sci-Fi Game Sound Effects", "scifi_mechanism_tank_03.wav")),
                Even(-30.0f, -29.3f, Pack("Filling tank 2", "Sci-Fi Game Sound Effects", "scifi_mechanism_tank_05.wav")),
                Even(-30.0f, -33.4f, Pack("Transporter", "Sci-Fi Game Sound Effects", "scifi_vehicle_transporter_loop_01.wav")),
                Even(-30.0f, -35.4f, Pack("Vacuum hose, sucking up bits", "Freesound (kyles, CC0)", "vacuum suction central debris through tube4.mp3")),
            },
        };
        yield return new ShelfDef
        {
            Kind = NoiseShelfKind.GrinderJam, Stage = NoiseStage.Place, Group = "TOOLS", Name = "Grinder jams",
            Hint = "The grinder jams on a body that moves too fast.",
            Note = "The game only shows the warning today.",
            Volume = 1f, Every = 2.5f, Distance = 20f,
            Entries = new[]
            {
                Even(-23.3f, -23.3f, Pack("Heavy gears", "Industrial Sound FX", "Gear_Click_Heavy_v1.wav")),
                Even(-23.3f, -23.3f, Pack("Heavy gears 2", "Industrial Sound FX", "Gear_Click_Heavy_v2.wav")),
                Even(-23.3f, -19.9f, Pack("Metal on metal", "Industrial Sound FX", "Angle_Grinder_Cut_Metal_v1.wav")),
                Even(-23.3f, -17.7f, Pack("Motor stalling", "Industrial Sound FX", "Electric_Motor_Stop_v1.wav")),
                Even(-23.3f, -24.6f, Pack("Chain rattle", "Industrial Sound FX", "Chain_Drop_Rattle_v1.wav")),
                Even(-23.3f, -21.6f, Pack("Prying", "Industrial Sound FX", "Crowbar_Pry_Open.wav")),
                Even(-23.3f, -19.9f, Pack("Broken mechanism", "Sci-Fi Game Sound Effects", "scifi_mechanism_broken_02.wav")),
                Even(-23.3f, -17.4f, Pack("Broken mechanism 2", "Sci-Fi Game Sound Effects", "scifi_mechanism_broken_05.wav")),
                Even(-23.3f, -23.0f, Pack("Broken mechanism 3", "Sci-Fi Game Sound Effects", "scifi_mechanism_broken_07.wav")),
            },
        };
        yield return new ShelfDef
        {
            Kind = NoiseShelfKind.Anchor, Stage = NoiseStage.Place, Group = "TOOLS", Name = "Grinder anchor",
            Hint = "The grinder's anchor is dropped or raised.",
            Note = "The game plays nothing today.",
            Volume = 1f, Every = 2.5f, Distance = 20f,
            Entries = new[]
            {
                Even(-23.4f, -24.8f, Pack("Heavy lever", "Industrial Sound FX", "Lever_Pull_Heavy_v1.wav")),
                Even(-23.4f, -20.1f, Pack("Heavy lever 2", "Industrial Sound FX", "Lever_Pull_Heavy_v2.wav")),
                Even(-23.4f, -23.4f, Pack("Winch ratchet", "Industrial Sound FX", "Winch_Ratchet_Click_v1.wav")),
                Even(-23.4f, -22.5f, Pack("Winch ratchet 2", "Industrial Sound FX", "Winch_Ratchet_Click_v2.wav")),
                Even(-23.4f, -19.1f, Pack("Press stamp", "Industrial Sound FX", "Industrial_Press_Stamp_v2.wav")),
                Even(-23.4f, -19.8f, Pack("Beam dropped", "Industrial Sound FX", "Steel_Beam_Heavy_Drop_v2.wav")),
                Even(-23.4f, -20.7f, Pack("Heavy hit", "Industrial Sound FX", "Sledgehammer_Heavy_Hit_v2.wav")),
                Even(-23.4f, -25.2f, Pack("Chain dropped", "Industrial Sound FX", "Chain_Drop_Rattle_v2.wav")),
                Even(-23.4f, -21.6f, Pack("Valve wheel", "Industrial Sound FX", "Valve_Wheel_Turn_v1.wav")),
            },
        };
        yield return new ShelfDef
        {
            Kind = NoiseShelfKind.MachineLoop, Stage = NoiseStage.Work, Group = "MACHINES AND BUILDING", Name = "Machines at work",
            Hint = "A Factory, Refinery, Fabricator or Electrolysis unit making something.",
            Note = "The game plays nothing today.",
            Volume = 0.955f,
            Entries = new[]
            {
                Even(-26.6f, -23.2f, Pack("Electric motor", "Industrial Sound FX", "Electric_Motor_Run_Loop_v1.wav")),
                Even(-26.6f, -29.1f, Pack("Spinning gears", "Industrial Sound FX", "Gear_Spin_Loop_v1.wav")),
                Even(-26.6f, -30.4f, Pack("Spinning gears 2", "Industrial Sound FX", "Gear_Spin_Loop_v2.wav")),
                Even(-26.6f, -24.8f, Pack("Conveyor belt", "Industrial Sound FX", "Conveyor_Belt_Run_Loop_v1.wav")),
                Even(-26.6f, -25.2f, Pack("Pistons", "Industrial Sound FX", "Piston_Push_Cycle_v1.wav")),
                Even(-26.6f, -23.2f, Pack("Pistons 2", "Industrial Sound FX", "Piston_Push_Cycle_v2.wav")),
                Even(-26.6f, -23.0f, Pack("Machine room", "Industrial Sound FX", "Mechanical_Room_Loop_v1.wav")),
                Even(-26.6f, -24.7f, Pack("Workbench", "Industrial Sound FX", "Crafting_Table_Loop_v1.wav")),
                Even(-26.6f, -20.6f, Pack("Sci-fi motor", "Sci-Fi Game Sound Effects", "scifi_motor_design_stereo_loop_01.wav")),
                Even(-26.6f, -22.1f, Pack("Sci-fi motor 2", "Sci-Fi Game Sound Effects", "scifi_motor_design_stereo_loop_03.wav")),
                Even(-26.6f, -26.6f, Pack("Pressure tank", "Sci-Fi Game Sound Effects", "scifi_mechanism_tank_01.wav")),
            },
        };
        yield return new ShelfDef
        {
            Kind = NoiseShelfKind.CraftDone, Stage = NoiseStage.Place, Group = "MACHINES AND BUILDING", Name = "Something is made",
            Hint = "A machine finishes a part or an order.",
            Note = "The game plays nothing today.",
            Volume = 1f, Every = 2.5f, Distance = 20f,
            Entries = new[]
            {
                Even(-24.6f, -22.1f, Pack("Bell", "Industrial Sound FX", "Bell_Ring_v1.wav")),
                Even(-24.6f, -24.2f, Pack("Bell 2", "Industrial Sound FX", "Bell_Ring_v2.wav")),
                Even(-24.6f, -21.4f, Pack("Press stamp", "Industrial Sound FX", "Industrial_Press_Stamp_v1.wav")),
                Even(-24.6f, -24.6f, Pack("Belt stopping", "Industrial Sound FX", "Conveyor_Belt_Stop_v1.wav")),
                Even(-24.6f, -20.2f, Pack("Sci-fi confirm", "Sci-Fi Game Sound Effects", "scifi_game_ui_confirm_upgrade_02.wav")),
                Even(-24.6f, -12.8f, Pack("Robot flourish", "Sci-Fi Game Sound Effects", "scifi_robotic_sfx_design_01.wav")),
                Even(-24.6f, -25.3f, Pack("Robot device", "Sci-Fi Game Sound Effects", "scifi_robotic_device_clean_01.wav")),
                Even(-24.6f, -21.5f, Pack("Crafting success", "The Complete UI Sound Effects Library", "crafting_success_01.wav")),
                Even(-24.6f, -23.3f, Pack("Crafting success 2", "The Complete UI Sound Effects Library", "crafting_success_04.wav")),
                Even(-24.6f, -29.9f, Pack("Crafting an item", "The Complete UI Sound Effects Library", "crafting_item_03.wav")),
            },
        };
        yield return new ShelfDef
        {
            Kind = NoiseShelfKind.PartBuilt, Stage = NoiseStage.Place, Group = "MACHINES AND BUILDING", Name = "Part built",
            Hint = "A Builder drone finishes a part and it locks into place.",
            Note = "The drones hum and beep; the part itself is silent today.",
            Volume = 1f, Every = 2.5f, Distance = 20f,
            Entries = new[]
            {
                Even(-27.7f, -34.4f, Pack("Nut tightened", "Industrial Sound FX", "Nut_Tightening_v1.wav")),
                Even(-27.7f, -27.7f, Pack("Ratchet wrench", "Industrial Sound FX", "Ratchet_Wrench_Turn_v1.wav")),
                Even(-27.7f, -21.8f, Pack("Power driver", "Industrial Sound FX", "Power_Drill_Action_v1.wav")),
                Even(-27.7f, -23.7f, Pack("Hammer on metal", "Industrial Sound FX", "Hammer_Hit_Metal_v1.wav")),
                Even(-27.7f, -24.9f, Pack("Welding burst", "Industrial Sound FX", "Welding_Spark_Burst_v1.wav")),
                Even(-27.7f, -24.5f, Pack("Metal hatch", "Industrial Sound FX", "Metal_Hatch_v1.wav")),
                Even(-27.7f, -21.8f, Pack("Piston lock", "Sci-Fi Game Sound Effects", "scifi_mechanism_piston_single_01.wav")),
                Even(-27.7f, -18.3f, Pack("Piston lock 2", "Sci-Fi Game Sound Effects", "scifi_mechanism_piston_single_04.wav")),
                Even(-27.7f, -17.1f, Pack("Robot, metal", "Sci-Fi Game Sound Effects", "scifi_robotic_motion_metal_01.wav")),
                Even(-27.7f, -35.9f, Pack("Equip", "Space Combat Kit", "Equip.wav")),
            },
        };
        yield return new ShelfDef
        {
            Kind = NoiseShelfKind.Dock, Stage = NoiseStage.Place, Group = "SHIPS", Name = "Docking",
            Hint = "Two ships' docking arms lock together.",
            Note = "The game plays a synthesized thunk today (the reference).",
            Volume = 1f, Every = 2.5f, Distance = 20f,
            Entries = new[]
            {
                TodayMade("Synthesized thunk (today)", "DockThunk"),
                Even(-24.5f, -16.9f, Pack("Airlock", "Sci-Fi Game Sound Effects", "scifi_mechanism_airlock_01.wav")),
                Even(-24.5f, -16.9f, Pack("Airlock 2", "Sci-Fi Game Sound Effects", "scifi_mechanism_airlock_02.wav")),
                Even(-24.5f, -18.3f, Pack("Airlock 3", "Sci-Fi Game Sound Effects", "scifi_mechanism_airlock_03.wav")),
                Even(-24.5f, -25.3f, Pack("Steel door closing", "Industrial Sound FX", "Heavy_Steel_Door_Close_v1.wav")),
                Even(-24.5f, -27.0f, Pack("Landing on metal", "Space Combat Kit", "Landing_Metal.wav")),
                Even(-24.5f, -20.1f, Pack("Heavy hit", "Industrial Sound FX", "Sledgehammer_Heavy_Hit_v1.wav")),
                Even(-24.5f, -24.5f, With(Pack("Hatch and hydraulics", "Industrial Sound FX", "Metal_Hatch_v1.wav"), "Hydraulic_Hiss_v1.wav")),
                Even(-24.5f, -9.4f, Pack("Mech joint", "Sci-Fi Game Sound Effects", "scifi_robotic_mecha_01.wav")),
                Even(-24.5f, -11.0f, Pack("Mech joint 2", "Sci-Fi Game Sound Effects", "scifi_robotic_mecha_02.wav")),
                Even(-24.5f, -16.9f, Pack("Metal plate", "Industrial Sound FX", "Metal_Plate_Drop_v1.wav")),
            },
        };
        yield return new ShelfDef
        {
            Kind = NoiseShelfKind.Undock, Stage = NoiseStage.Place, Group = "SHIPS", Name = "Undocking",
            Hint = "Two docked ships let go of each other.",
            Note = "The game plays nothing today.",
            Volume = 1f, Every = 2.5f, Distance = 20f,
            Entries = new[]
            {
                Even(-26.7f, -20.8f, Pack("Steam burst", "Industrial Sound FX", "Steam_Burst_Release_v2.wav")),
                Even(-26.7f, -25.1f, Pack("Hydraulic hiss", "Industrial Sound FX", "Hydraulic_Hiss_v1.wav")),
                Even(-26.7f, -23.7f, Pack("Hydraulic hiss, short", "Industrial Sound FX", "Hydraulic_Hiss_v2.wav")),
                Even(-26.7f, -26.7f, Pack("Spring release", "Industrial Sound FX", "Spring_Release_Snap_v1.wav")),
                Even(-26.7f, -27.3f, Pack("Chain unlocked", "Industrial Sound FX", "Padlock_Chain_Unlock_v1.wav")),
                Even(-26.7f, -24.8f, With(Pack("Lever and steam", "Industrial Sound FX", "Lever_Pull_Heavy_v1.wav"), "Steam_Burst_Release_v1.wav")),
                Even(-26.7f, -18.1f, Pack("Airlock", "Sci-Fi Game Sound Effects", "scifi_mechanism_airlock_04.wav")),
                Even(-26.7f, -23.0f, Pack("Piston", "Sci-Fi Game Sound Effects", "scifi_mechanism_piston_single_03.wav")),
                Even(-26.7f, -27.3f, Pack("Hatch", "Industrial Sound FX", "Metal_Hatch_v2.wav")),
                Even(-26.7f, -25.8f, Pack("Clunk", "Space Combat Kit", "BoostEnd_Clunk.wav")),
            },
        };
        yield return new ShelfDef
        {
            Kind = NoiseShelfKind.PartLost, Stage = NoiseStage.Place, Group = "SHIPS", Name = "Part destroyed",
            Hint = "A part of a ship breaks off in a crash.",
            Note = "Only the crash itself is heard today.",
            Volume = 1f, Every = 2.5f, Distance = 25f,
            Entries = new[]
            {
                Even(-21.3f, -17.7f, Pack("Small blast on metal", "SFX Explosions, Bullet hits, Gunshots, Rockets", "Small_metal_hit_explosion_1.wav")),
                Even(-21.3f, -21.5f, Pack("Small blast on metal 2", "SFX Explosions, Bullet hits, Gunshots, Rockets", "Small_metal_hit_explosion_3.wav")),
                Even(-21.3f, -14.0f, Pack("Blast on metal", "SFX Explosions, Bullet hits, Gunshots, Rockets", "Explosion_hit_metal_1.wav")),
                Even(-21.3f, -12.8f, Pack("Blast on metal 2", "SFX Explosions, Bullet hits, Gunshots, Rockets", "Explosion_hit_metal_3.wav")),
                Even(-21.3f, -20.4f, Pack("Shield breaking", "Space Combat Kit", "ShieldDestroyed.wav")),
                Even(-21.3f, -17.9f, Pack("Electrical blast", "Space Combat Kit", "Explosion_Electrical.wav")),
                Even(-21.3f, -25.1f, Pack("Short circuit", "Industrial Sound FX", "Electrical_Short_Circuit_v1.wav")),
                Even(-21.3f, -21.3f, Pack("Falling beam", "Industrial Sound FX", "Steel_Beam_Heavy_Drop_v1.wav")),
                Even(-21.3f, -20.9f, Pack("Broken mechanism", "Sci-Fi Game Sound Effects", "scifi_mechanism_broken_01.wav")),
                Even(-21.3f, -19.9f, Pack("Broken mechanism 2", "Sci-Fi Game Sound Effects", "scifi_mechanism_broken_04.wav")),
            },
        };
        yield return new ShelfDef
        {
            Kind = NoiseShelfKind.DroneArrive, Stage = NoiseStage.Place, Group = "SHIPS", Name = "Transport drone arrives",
            Hint = "A Transport drone reaches another ship's bay and unloads.",
            Note = "The game plays nothing today (the launch has its own library).",
            Volume = 1f, Every = 2.5f, Distance = 25f,
            Entries = new[]
            {
                Even(-26.6f, -18.6f, Pack("Motor stopping", "Industrial Sound FX", "Electric_Motor_Stop_v2.wav")),
                Even(-26.6f, -26.6f, Pack("Crate set down", "Industrial Sound FX", "Metal_Crate_Drop_v2.wav")),
                Even(-26.6f, -15.8f, Pack("Robot motor", "Sci-Fi Game Sound Effects", "scifi_robotic_motor_short.wav")),
                Even(-26.6f, -17.6f, Pack("Feeder", "Sci-Fi Game Sound Effects", "scifi_robotic_feeder_long_01.wav")),
                Even(-26.6f, -17.2f, Pack("Feeder 2", "Sci-Fi Game Sound Effects", "scifi_robotic_feeder_long_02.wav")),
                Even(-26.6f, -14.8f, Pack("Servo", "Sci-Fi Game Sound Effects", "scifi_mechanism_servo_02.wav")),
                Even(-26.6f, -13.5f, Pack("Servo 2", "Sci-Fi Game Sound Effects", "scifi_mechanism_servo_06.wav")),
                Even(-26.6f, -27.0f, Pack("Landing on metal", "Space Combat Kit", "Landing_Metal.wav")),
                Even(-26.6f, -30.1f, Pack("Engine stopping", "Survival Game Sounds Pack - Lite Edition", "Engine 2 - Stop.wav")),
            },
        };
        yield return new ShelfDef
        {
            Kind = NoiseShelfKind.LowPower, Stage = NoiseStage.Alarm, Group = "WARNINGS", Name = "Low power",
            Hint = "The LOW POWER pulse on the HUD (it flashes for five seconds, and again under 5%).",
            Note = "The game plays nothing today.",
            Volume = 0.569f, Every = 2.5f, Hold = 5f,
            Entries = new[]
            {
                Even(-21.1f, -22.0f, Pack("Power shutting down", "Industrial Sound FX", "Emergency_Power_Shutdown.wav")),
                Even(-21.1f, -12.3f, Pack("Robot failure", "Sci-Fi Game Sound Effects", "scifi_robotic_failure_clean.wav")),
                Even(-21.1f, -12.4f, Pack("Robot failure, long", "Sci-Fi Game Sound Effects", "scifi_robotic_failure_tail.wav")),
                Even(-21.1f, -12.4f, Pack("Dying battery", "Sci-Fi Game Sound Effects", "scifi_energy_battery_broken_01.wav")),
                Even(-21.1f, -13.6f, Pack("Dying battery 2", "Sci-Fi Game Sound Effects", "scifi_energy_battery_broken_03.wav")),
                Even(-21.1f, -25.6f, Pack("Soft alert", "RPG Magic Sound Effects Pack 3", "RPG3_UI_NegativeAlert01.wav")),
                Even(-21.1f, -19.7f, Pack("Alert", "Sci-Fi Game Sound Effects", "scifi_interface_alert_loop_01.wav")),
                Even(-21.1f, -21.1f, Pack("Alert 2", "Sci-Fi Game Sound Effects", "scifi_interface_alert_loop_04.wav")),
                Even(-21.1f, -20.0f, Pack("Alert 3", "Sci-Fi Game Sound Effects", "scifi_interface_alert_loop_07.wav")),
                Even(-21.1f, -18.3f, Pack("Short alarm", "Space Combat Kit", "Alarm.wav")),
            },
        };
        yield return new ShelfDef
        {
            Kind = NoiseShelfKind.Overheat, Stage = NoiseStage.Alarm, Group = "WARNINGS", Name = "Overheating",
            Hint = "A part of your ship gets too hot and shuts down.",
            Note = "The game only shows a message today.",
            Volume = 0.631f, Every = 2.5f, Hold = 3f,
            Entries = new[]
            {
                Even(-22.0f, -20.0f, Pack("Alert", "Sci-Fi Game Sound Effects", "scifi_interface_alert_loop_02.wav")),
                Even(-22.0f, -21.0f, Pack("Alert 2", "Sci-Fi Game Sound Effects", "scifi_interface_alert_loop_05.wav")),
                Even(-22.0f, -19.2f, Pack("Alert 3", "Sci-Fi Game Sound Effects", "scifi_interface_alert_loop_08.wav")),
                Even(-22.0f, -20.9f, Pack("Hot metal cooling", "Industrial Sound FX", "Metal_Cooling_Hiss_v1.wav")),
                Even(-22.0f, -28.9f, Pack("Hot metal cooling 2", "Industrial Sound FX", "Metal_Cooling_Hiss_v2.wav")),
                Even(-22.0f, -18.3f, Pack("Radar alarm", "Space Combat Kit", "Radar_Alarm.wav")),
                Even(-22.0f, -32.2f, Pack("Denied", "Industrial Sound FX", "UI_Access_Denied_v1.wav")),
                Even(-22.0f, -18.8f, Pack("Sparks dying", "Sci-Fi Game Sound Effects", "scifi_energy_sparks_deactivation_01.wav")),
                Even(-22.0f, -20.3f, Pack("Negative", "Sci-Fi Game Sound Effects", "scifi_game_ui_cancel_negative_03.wav")),
                Even(-22.0f, -22.0f, Pack("Shutting down", "Industrial Sound FX", "Emergency_Power_Shutdown.wav")),
            },
        };
        yield return new ShelfDef
        {
            Kind = NoiseShelfKind.FlareWarning, Stage = NoiseStage.Alarm, Group = "WARNINGS", Name = "Solar flare warning",
            Hint = "The sun is about to throw a flare at you: the warning before it arrives.",
            Note = "The game only shows the warning today.",
            Volume = 0.507f, Every = 2.5f, Hold = 7f,
            Entries = new[]
            {
                Even(-20.1f, -24.3f, Pack("Siren", "Industrial Sound FX", "Alarm_Siren_Loop_v1.wav")),
                Even(-20.1f, -25.6f, Pack("Siren 2", "Industrial Sound FX", "Alarm_Siren_Loop_v2.wav")),
                Even(-20.1f, -20.0f, Pack("Sci-fi alarm", "Sci-Fi Game Sound Effects", "scifi_interface_alarm_loop_01.wav")),
                Even(-20.1f, -20.1f, Pack("Sci-fi alarm 2", "Sci-Fi Game Sound Effects", "scifi_interface_alarm_loop_02.wav")),
                Even(-20.1f, -19.2f, Pack("Alert", "Sci-Fi Game Sound Effects", "scifi_interface_alert_loop_03.wav")),
                Even(-20.1f, -20.0f, Pack("Alert 2", "Sci-Fi Game Sound Effects", "scifi_interface_alert_loop_06.wav")),
                Even(-20.1f, -15.8f, Pack("Factory whistle", "Industrial Sound FX", "Distant_Factory_Whistle.wav")),
                Even(-20.1f, -20.0f, Pack("Reversing beep", "Industrial Sound FX", "Forklift_Reverse_Beep_Loop_v1.wav")),
            },
        };
        yield return new ShelfDef
        {
            Kind = NoiseShelfKind.GoalDone, Stage = NoiseStage.Interface, Group = "REWARDS AND WINDOWS", Name = "Goal complete",
            Hint = "A First Hour goal is done and pays out.",
            Note = "The game only shows a message today.",
            Volume = 0.861f, Every = 2.5f,
            Entries = new[]
            {
                Even(-22.7f, -18.0f, Pack("Success, small", "Space Combat Kit", "SuccessSmall.wav")),
                Even(-22.7f, -18.6f, Pack("Success, big", "Space Combat Kit", "SuccessBig.wav")),
                Even(-22.7f, -22.7f, Pack("Mission complete", "Space Combat Kit", "MissionComplete.wav")),
                Even(-22.7f, -23.5f, Pack("Interface success", "Industrial Sound FX", "UI_Success_v1.wav")),
                Even(-22.7f, -21.6f, Pack("Interface success 2", "Industrial Sound FX", "UI_Success_v2.wav")),
                Even(-22.7f, -14.1f, Pack("Sci-fi upgrade", "Sci-Fi Game Sound Effects", "scifi_game_ui_confirm_upgrade_05.wav")),
                Even(-22.7f, -18.5f, Pack("Mission success", "The Complete UI Sound Effects Library", "mission_success_01.wav")),
                Even(-22.7f, -20.3f, Pack("Mission success 2", "The Complete UI Sound Effects Library", "mission_success_05.wav")),
                Even(-22.7f, -23.3f, Pack("Quest complete", "The Complete UI Sound Effects Library", "quest_completed_02.wav")),
                Even(-22.7f, -21.7f, Pack("Quest complete 2", "The Complete UI Sound Effects Library", "quest_completed_06.wav")),
                Even(-22.7f, -20.0f, Pack("Achievement", "The Complete UI Sound Effects Library", "achievement_unlocked_03.wav")),
            },
        };
        yield return new ShelfDef
        {
            Kind = NoiseShelfKind.Bought, Stage = NoiseStage.Interface, Group = "REWARDS AND WINDOWS", Name = "Buying a blueprint or part",
            Hint = "Paying a station for a blueprint or a part.",
            Note = "Selling has a chime; buying is silent today.",
            Volume = 1f, Every = 2f,
            Entries = new[]
            {
                Even(-30.4f, -20.2f, Pack("Sci-fi confirm", "Sci-Fi Game Sound Effects", "scifi_game_ui_confirm_upgrade_01.wav")),
                Even(-30.4f, -19.7f, Pack("Sci-fi confirm 2", "Sci-Fi Game Sound Effects", "scifi_game_ui_confirm_upgrade_03.wav")),
                Even(-30.4f, -14.9f, Pack("Sci-fi confirm 3", "Sci-Fi Game Sound Effects", "scifi_game_ui_confirm_upgrade_08.wav")),
                Even(-30.4f, -36.6f, Pack("Blueprint unrolled", "Industrial Sound FX", "UI_Blueprint_Open_v1.wav")),
                Even(-30.4f, -30.4f, Pack("Blueprint unrolled 2", "Industrial Sound FX", "UI_Blueprint_Open_v3.wav")),
                Even(-30.4f, -23.3f, Pack("Purchase", "The Complete UI Sound Effects Library", "purchase_success_01.wav")),
                Even(-30.4f, -23.4f, Pack("Purchase 2", "The Complete UI Sound Effects Library", "purchase_success_03.wav")),
                Even(-30.4f, -21.5f, Pack("Purchase 3", "The Complete UI Sound Effects Library", "purchase_success_06.wav")),
                Even(-30.4f, -20.5f, Pack("Item acquired", "The Complete UI Sound Effects Library", "item_acquired_long_02.wav")),
                Even(-30.4f, -37.0f, Pack("Confirm", "Industrial Sound FX", "UI_Confirm_v2.wav")),
            },
        };
        yield return new ShelfDef
        {
            Kind = NoiseShelfKind.WindowOpen, Stage = NoiseStage.Interface, Group = "REWARDS AND WINDOWS", Name = "Opening a window",
            Hint = "Operations, the region map, a station or a part panel opens.",
            Note = "Only the button click is heard today.",
            Volume = 0.832f, Every = 1.6f,
            Entries = new[]
            {
                Even(-29.4f, -37.3f, Pack("Industrial open", "Industrial Sound FX", "UI_Open.wav")),
                Even(-29.4f, -26.5f, Pack("Blueprint", "Industrial Sound FX", "UI_Blueprint_Open_v2.wav")),
                Even(-29.4f, -27.5f, Pack("Sci-fi panel", "Sci-Fi Game Sound Effects", "scifi_interface_panel_01.wav")),
                Even(-29.4f, -24.4f, Pack("Sci-fi panel 2", "Sci-Fi Game Sound Effects", "scifi_interface_panel_04.wav")),
                Even(-29.4f, -11.6f, Pack("Dashboard", "Sci-Fi Game Sound Effects", "scifi_interface_dashboard_short_02.wav")),
                Even(-29.4f, -16.6f, Pack("Dashboard 2", "Sci-Fi Game Sound Effects", "scifi_interface_dashboard_short_07.wav")),
                Even(-29.4f, -26.1f, Pack("Menu, fast", "The Complete UI Sound Effects Library", "menu_open_fast_02.wav")),
                Even(-29.4f, -29.4f, Pack("Menu, slow", "The Complete UI Sound Effects Library", "menu_open_slow_01.wav")),
                Even(-29.4f, -34.7f, Pack("Inventory", "The Complete UI Sound Effects Library", "inventory_open_03.wav")),
                Even(-29.4f, -24.8f, Pack("Mechanical", "The Complete UI Sound Effects Library", "dropdown_menu_mechanical_03.wav")),
            },
        };
        yield return new ShelfDef
        {
            Kind = NoiseShelfKind.EngineSection, Stage = NoiseStage.Interface, Group = "REWARDS AND WINDOWS", Name = "Celestial Engine section finished",
            Hint = "A section of the Celestial Engine is finished and powers up.",
            Note = "The game only shows a message today.",
            Volume = 0.912f, Every = 2.5f,
            Entries = new[]
            {
                Even(-19.2f, -18.4f, Pack("Great motor starting", "Industrial Sound FX", "Electric_Motor_Start_v1.wav")),
                Even(-19.2f, -34.4f, Pack("Energy rising", "Space Combat Kit", "EnergyPowerUp.wav")),
                Even(-19.2f, -17.1f, Pack("Portal", "Sci-Fi Game Sound Effects", "scifi_mechanism_portal_01.wav")),
                Even(-19.2f, -15.3f, Pack("Portal 2", "Sci-Fi Game Sound Effects", "scifi_mechanism_portal_04.wav")),
                Even(-19.2f, -18.7f, Pack("Portal 3", "Sci-Fi Game Sound Effects", "scifi_mechanism_portal_07.wav")),
                Even(-19.2f, -19.2f, Pack("Pistons", "Sci-Fi Game Sound Effects", "scifi_mechanism_piston_burst_01.wav")),
                Even(-19.2f, -21.0f, Pack("Launch", "Sci-Fi Game Sound Effects", "scifi_robotic_launch_desing.wav")),
                Even(-19.2f, -15.8f, Pack("Factory whistle", "Industrial Sound FX", "Distant_Factory_Whistle.wav")),
                Even(-19.2f, -16.9f, Pack("Charging", "Sci-Fi Game Sound Effects", "scifi_robotic_charge_02.wav")),
            },
        };
        yield return new ShelfDef
        {
            Kind = NoiseShelfKind.StationNear, Stage = NoiseStage.Near, Group = "SPACE", Name = "Near a station",
            Hint = "The hum and work of a station as you come close.",
            Note = "Only the Mining station's intake is heard today. The minute-long ones fade at their ends; the game would crossfade them, like its ambient beds.",
            Volume = 1f, Distance = 60f,
            Entries = new[]
            {
                Even(-30.3f, -24.2f, Pack("Factory floor", "Industrial Sound FX", "Factory_Floor_Loop_v1.wav")),
                Even(-30.3f, -23.6f, Pack("Factory floor 2", "Industrial Sound FX", "Factory_Floor_Loop_v2.wav")),
                Even(-30.3f, -27.4f, Pack("Warehouse", "Industrial Sound FX", "Warehouse_Echo_Loop_v1.wav")),
                Even(-30.3f, -23.6f, Pack("Machine room", "Industrial Sound FX", "Mechanical_Room_Loop_v2.wav")),
                Even(-30.3f, -25.2f, Pack("Construction site", "Industrial Sound FX", "Construction_Site_Loop_v1.wav")),
                Even(-30.3f, -30.8f, Pack("Workshop", "Industrial Sound FX", "Workshop_Interior_Loop_v1.wav")),
                Even(-30.3f, -29.0f, Pack("Sci-fi factory", "Sci-Fi Game Sound Effects", "scifi_amb_factory.wav")),
                Even(-30.3f, -30.3f, Pack("Starship room", "Sci-Fi Game Sound Effects", "scifi_amb_starship.wav")),
                Even(-30.3f, -31.9f, Pack("Hangar", "Space Combat Kit", "Ambience_Hangar.wav")),
                Even(-30.3f, -19.9f, Pack("Low drone", "Sci-Fi Game Sound Effects", "scifi_drone_05.wav")),
            },
        };
        yield return new ShelfDef
        {
            Kind = NoiseShelfKind.CometPass, Stage = NoiseStage.Near, Group = "SPACE", Name = "Comet passing",
            Hint = "A comet going by with its tail.",
            Note = "The game plays nothing today. The half-minute to minute-long ones fade at their ends; the game would crossfade them, like its ambient beds.",
            Volume = 1f, Distance = 150f,
            Entries = new[]
            {
                Even(-30.0f, -23.6f, Pack("Ice drone, big", "RPG Magic Sound Effects Pack 3", "RPG3_IceMagic_DroneEpic01_Loop.wav")),
                Even(-30.0f, -33.1f, Pack("Ice drone, subtle", "RPG Magic Sound Effects Pack 3", "RPG3_IceMagic_DroneSubtle02_Loop.wav")),
                Even(-30.0f, -34.1f, Pack("Frost", "Magic Spell Sound Effects Pack Vol 1", "Frost Loop 1.wav")),
                Even(-30.0f, -30.0f, Pack("Roaring wind", "RPG Magic Sound Effects Pack 3", "RPG3_FireMagic_Drone01_FireTornado_Loop.wav")),
                Even(-30.0f, -25.4f, Pack("Mystic", "Sci-Fi Game Sound Effects", "scifi_amb_mystic.wav")),
                Even(-30.0f, -20.1f, Pack("Drone", "Sci-Fi Game Sound Effects", "scifi_drone_02.wav")),
                Even(-30.0f, -20.9f, Pack("Drone 2", "Sci-Fi Game Sound Effects", "scifi_drone_08.wav")),
                Even(-30.0f, -24.3f, Pack("Drone 3", "Sci-Fi Game Sound Effects", "scifi_drone_13.wav")),
            },
        };
        yield return new ShelfDef
        {
            Kind = NoiseShelfKind.FlareStrike, Stage = NoiseStage.Interface, Group = "SPACE", Name = "Solar flare strikes",
            Hint = "The flare washes over the ship.",
            Note = "The game plays nothing today.",
            Volume = 1f, Every = 2.5f,
            Entries = new[]
            {
                Even(-22.4f, -16.9f, Pack("Nuclear blast", "SFX Explosions, Bullet hits, Gunshots, Rockets", "Nuclear_explosion_1.wav")),
                Even(-22.4f, -16.4f, Pack("Nuclear blast 2", "SFX Explosions, Bullet hits, Gunshots, Rockets", "Nuclear_explosion_3.wav")),
                Even(-22.4f, -18.2f, Pack("Huge blast far off", "SFX Explosions, Bullet hits, Gunshots, Rockets", "Huge_explosion_in_distance_1.wav")),
                Even(-22.4f, -16.7f, Pack("Huge blast", "SFX Explosions, Bullet hits, Gunshots, Rockets", "Huge_explosion_1.wav")),
                Even(-22.4f, -19.6f, Pack("Wall of flame", "Sci-Fi Game Sound Effects", "scifi_weapon_flamethrower_mono_01.wav")),
                Even(-22.4f, -19.4f, Pack("Wall of flame 2", "Sci-Fi Game Sound Effects", "scifi_weapon_flamethrower_mono_05.wav")),
                Even(-22.4f, -22.1f, Pack("Black hole sun", "Magic Effects Pack 5", "BlackHoleSun.wav")),
                Even(-22.4f, -24.5f, Pack("Fireball", "Space Combat Kit", "Explosion_Fireball.wav")),
                Even(-22.4f, -34.9f, Pack("Low crackling blast", "Combat Magic Spells - Bundle", "SFX_Fire_Explosion_LowPitch_Crackles.wav")),
                Even(-22.4f, -22.4f, Pack("Rush of fire", "Sci-Fi Game Sound Effects", "scifi_magic_spell_fire_01.wav")),
            },
        };
        yield return new ShelfDef
        {
            Kind = NoiseShelfKind.SunStage, Stage = NoiseStage.Interface, Group = "SPACE", Name = "The sun changes",
            Hint = "The dying sun moves on a stage, or collapses.",
            Note = "The game only shows a message today.",
            Volume = 0.851f, Every = 2.5f,
            Entries = new[]
            {
                Even(-17.6f, -14.0f, Pack("Collapse", "Sci-Fi Game Sound Effects", "scifi_energy_collapse.wav")),
                Even(-17.6f, -17.6f, Pack("Huge blast far off", "SFX Explosions, Bullet hits, Gunshots, Rockets", "Huge_explosion_in_distance_2.wav")),
                Even(-17.6f, -13.9f, Pack("Heard from a bunker", "SFX Explosions, Bullet hits, Gunshots, Rockets", "Huge_explosion_from_bunker_1.wav")),
                Even(-17.6f, -15.9f, Pack("Great blast", "SFX Explosions, Bullet hits, Gunshots, Rockets", "Big_nuclear_explosion_1.wav")),
                Even(-17.6f, -13.6f, Pack("Rift", "Sci-Fi Arsenal", "explosion_rift.wav")),
                Even(-17.6f, -20.3f, Pack("Dark", "Sci-Fi Game Sound Effects", "scifi_magic_spell_dark_02.wav")),
                Even(-17.6f, -19.5f, Pack("Dark 2", "Sci-Fi Game Sound Effects", "scifi_magic_spell_dark_05.wav")),
                Even(-17.6f, -17.6f, Pack("Impulse", "Sci-Fi Game Sound Effects", "scifi_magic_spell_impulse_03.wav")),
                Even(-17.6f, -17.0f, Pack("Impulse 2", "Sci-Fi Game Sound Effects", "scifi_magic_spell_impulse_07.wav")),
            },
        };
    }
}
