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

    /// <summary>Saves the game (player, fleet, world) and loads the main menu. Does nothing on the menu itself.</summary>
    public static void LeaveToMenu()
    {
        if (InMenu) return;
        if (Player.Active != null) Player.Active.Save();
        if (FleetManager.Active != null) FleetManager.Active.SaveAndStop(); // and the unload won't save over it
        if (AsteroidStreamer.Active != null) AsteroidStreamer.Active.SaveAll();
        Profiles.Flush();
        ShipControls.MenuBlock = false;
        Time.timeScale = 1f;
        SceneManager.LoadScene(MenuScene);
    }
}
