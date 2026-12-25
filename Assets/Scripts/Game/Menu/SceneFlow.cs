using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>Moving between the main menu scene and the game scene.</summary>
public static class SceneFlow
{
    /// <summary>The main menu scene's name (Assets/Scenes/MainMenu.unity, first in the build).</summary>
    public const string MenuScene = "MainMenu";
    /// <summary>The game scene's name (Assets/Scenes/Stardust.unity).</summary>
    public const string GameScene = "Stardust";

    /// <summary>The main menu is the scene being played.</summary>
    public static bool InMenu => SceneManager.GetActiveScene().name == MenuScene;

    /// <summary>Saves the game (player, fleet, world) and loads the main menu, behind the loading screen. Does nothing on the menu itself.</summary>
    public static void LeaveToMenu()
    {
        if (!InMenu) LoadingScreen.LeaveGame(SaveAll);
    }

    static void SaveAll()
    {
        // Each on its own: one that fails must not keep the others from saving, nor the player in the game.
        Try(() => { if (Player.Active != null) Player.Active.SaveNow(); });
        LoadingStage.Say("Saving your ships");
        Try(() => { if (FleetManager.Active != null) FleetManager.Active.SaveAndStop(); }); // and the unload won't save over it
        LoadingStage.Say("Saving the asteroids");
        Try(() => { if (AsteroidStreamer.Active != null) AsteroidStreamer.Active.SaveAll(); });
        LoadingStage.Say("Finishing the autosave");
        Try(Profiles.Flush);
        Try(Autosaver.FinishNow);
        ShipControls.MenuBlock = false;
        Time.timeScale = 1f;
    }

    static void Try(System.Action step)
    {
        try { step(); }
        catch (System.Exception e) { Debug.LogException(e); }
    }

    /// <summary>
    /// Clears what a game leaves in statics (they are otherwise only cleared when the program starts), so the next game starts clean. WorldOrigin sees to itself. The main menu calls it
    /// as it wakes, once the game's scene is gone. A new static that holds something about the game being played belongs here.
    /// </summary>
    public static void ForgetLastGame()
    {
        AsteroidStreamer.LoadsHeld = false; // left on by a game left in a hyperdrive jump, no asteroid would ever load again
        SunRunner.AgeRate = 1f;
        ShipTrail.ResetStatics();
        SendAllQueue.Forget();
        TransportBays.ResetStatics();
        CannonChipLedger.ResetStatics();
    }
}
