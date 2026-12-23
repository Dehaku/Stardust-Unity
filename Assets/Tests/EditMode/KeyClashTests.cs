using NUnit.Framework;

public class KeyClashTests
{
    static KeyUse Ship(string action, string key) => new KeyUse("Ship", action, "<Keyboard>/" + key);
    static KeyUse Hud(string action, string key) => new KeyUse("Hud", action, "<Keyboard>/" + key);
    static KeyUse Build(string action, string key, string modifier = null) =>
        new KeyUse("Build", action, "<Keyboard>/" + key, modifier == null ? null : "<Keyboard>/" + modifier);

    [Test]
    public void TheSameKeyInOneModeClashes()
    {
        Assert.IsTrue(KeyClash.Clash(Ship("Brake", "x"), Ship("Boost", "X")));
        Assert.IsTrue(KeyClash.Clash(Build("Rotate", "r"), Build("Tip", "r")));
        Assert.IsFalse(KeyClash.Clash(Build("Rotate", "r"), Build("Tip", "t")));
    }

    [Test]
    public void FlightAndBuildKeysNeverMeet()
    {
        Assert.IsFalse(KeyClash.Clash(Ship("Brake", "x"), Build("Remove", "x")));
        Assert.IsFalse(KeyClash.Clash(Build("Exit", "b"), Ship("BuildMode", "b")));
        Assert.IsFalse(KeyClash.Clash(Build("Mirror", "h"), Ship("Hyperdrive", "h")));
    }

    [Test]
    public void ShipKeysThatStillWorkWhileBuildingClashWithBuildKeys()
    {
        Assert.IsTrue(KeyClash.Clash(Ship("Clamp", "r"), Build("Rotate", "r")));
        Assert.IsTrue(KeyClash.Clash(Build("Tip", "n"), Ship("Radiators", "n")));
    }

    [Test]
    public void TheWindowKeysAreLiveInBothModes()
    {
        Assert.IsTrue(KeyClash.Clash(Hud("Map", "r"), Build("Rotate", "r")));
        Assert.IsTrue(KeyClash.Clash(Hud("Map", "r"), Ship("Reel", "r")));
    }

    [Test]
    public void ChordsClashOnlyWithWhatFiresWithThem()
    {
        Assert.IsTrue(KeyClash.Clash(Build("Copy", "c", "ctrl"), Build("Paste", "c", "ctrl")));
        Assert.IsFalse(KeyClash.Clash(Build("Copy", "c", "ctrl"), Build("Paste", "c", "shift")));
        Assert.IsTrue(KeyClash.Clash(Build("Copy", "c", "ctrl"), Build("Mirror", "c")));
        Assert.IsFalse(KeyClash.Clash(Build("Redo", "y", "ctrl"), Ship("Dock", "y")));
        Assert.IsFalse(KeyClash.Clash(Build("Copy", "c", "ctrl"), Ship("Vertical", "c")));
    }

    [Test]
    public void EitherSidedModifiersMatchBothSides()
    {
        Assert.IsTrue(KeyClash.Clash(Build("SelectModifier", "ctrl"), Build("Mirror", "leftCtrl")));
        Assert.IsFalse(KeyClash.Clash(Build("SelectModifier", "ctrl"), Build("Copy", "c", "ctrl")));
    }

    [Test]
    public void EscapeAndUnboundKeysAreNobodys()
    {
        Assert.IsFalse(KeyClash.Clash(Hud("CloseWindow", "escape"), Build("Exit", "escape")));
        Assert.IsFalse(KeyClash.Clash(new KeyUse("Ship", "Brake", ""), new KeyUse("Ship", "Boost", "")));
        Assert.IsFalse(KeyClash.Clash(Ship("Brake", "anyKey"), Ship("Boost", "anyKey")));
    }
}
