using NUnit.Framework;
using UnityEngine;

/// <summary>The HUD layout: clamping a panel inside the screen, stepping the scale, the placements by name and the save data.</summary>
public class HudLayoutTests
{
    static readonly HudRect ScreenRect = new HudRect(0f, 0f, 1920f, 1080f);

    // ------------------------------------------------------------------ clamping

    [Test]
    public void ARectInsideTheScreenStaysWhereItIs()
    {
        HudRect r = new HudRect(100f, 200f, 400f, 300f);
        HudRect c = r.ClampInside(ScreenRect);
        Assert.AreEqual(r.XMin, c.XMin);
        Assert.AreEqual(r.YMin, c.YMin);
    }

    [Test]
    public void ARectPastAnEdgeIsPushedBackInsideWithoutResizing()
    {
        HudRect c = new HudRect(-50f, 1000f, 250f, 1100f).ClampInside(ScreenRect);
        Assert.AreEqual(0f, c.XMin, 1e-4f);
        Assert.AreEqual(300f, c.Width, 1e-4f);
        Assert.AreEqual(1080f, c.YMax, 1e-4f);
        Assert.AreEqual(100f, c.Height, 1e-4f);
    }

    [Test]
    public void ARectPastTheFarCornerIsPushedBackToTheCorner()
    {
        HudRect c = new HudRect(1800f, -40f, 2100f, 60f).ClampInside(ScreenRect);
        Assert.AreEqual(1920f, c.XMax, 1e-4f);
        Assert.AreEqual(0f, c.YMin, 1e-4f);
    }

    [Test]
    public void ARectBiggerThanTheScreenKeepsItsTopLeftCornerOnScreen()
    {
        HudRect c = new HudRect(-300f, -500f, 2300f, 1500f).ClampInside(ScreenRect);
        Assert.AreEqual(0f, c.XMin, 1e-4f);
        Assert.AreEqual(1080f, c.YMax, 1e-4f);
    }

    // ------------------------------------------------------------------ scale

    [Test]
    public void AScrollNotchChangesTheScaleByAStep()
    {
        Assert.AreEqual(1.05f, HudGeometry.StepScale(1f, 1), 1e-4f);
        Assert.AreEqual(0.95f, HudGeometry.StepScale(1f, -1), 1e-4f);
        Assert.AreEqual(1.15f, HudGeometry.StepScale(1f, 3), 1e-4f);
    }

    [Test]
    public void TheScaleStopsAtTheLimits()
    {
        Assert.AreEqual(2f, HudGeometry.StepScale(2f, 1), 1e-4f);
        Assert.AreEqual(0.5f, HudGeometry.StepScale(0.5f, -1), 1e-4f);
        Assert.AreEqual(2f, HudGeometry.StepScale(1f, 100), 1e-4f);
        Assert.AreEqual(0.5f, HudGeometry.ClampScale(0.1f), 1e-4f);
        Assert.AreEqual(1f, HudGeometry.ClampScale(float.NaN), 1e-4f);
    }

    [Test]
    public void StepsKeepTheScaleOnTheGridWithoutDrift()
    {
        float scale = 1f;
        for (int i = 0; i < 20; i++) scale = HudGeometry.StepScale(scale, 1);
        Assert.AreEqual(2f, scale, 1e-4f);
        for (int i = 0; i < 30; i++) scale = HudGeometry.StepScale(scale, -1);
        Assert.AreEqual(0.5f, scale, 1e-4f);
    }

    // ------------------------------------------------------------------ placements

    [Test]
    public void APanelWithNoEntryIsAtItsDefault()
    {
        var layout = new HudArrangement();
        Assert.IsTrue(layout.Get("Quest").IsDefault);
        Assert.IsTrue(layout.Get(null).IsDefault);
        Assert.AreEqual(0, layout.Count);
    }

    [Test]
    public void APlacementIsKeptByName_AndResetBringsTheDefaultBack()
    {
        var layout = new HudArrangement();
        layout.Set("Quest", new HudPlacement(-120f, 40f, 1.25f));
        Assert.AreEqual(-120f, layout.Get("Quest").X);
        Assert.AreEqual(1.25f, layout.Get("Quest").Scale);
        Assert.IsTrue(layout.Get("Storage").IsDefault);
        layout.Reset("Quest");
        Assert.IsTrue(layout.Get("Quest").IsDefault);
        Assert.AreEqual(0, layout.Count);
    }

    [Test]
    public void SettingTheDefaultPlacementRemovesTheEntry_AndAScaleOutOfRangeIsLimited()
    {
        var layout = new HudArrangement();
        layout.Set("Power", new HudPlacement(5f, 5f, 1f));
        layout.Set("Power", HudPlacement.Default);
        Assert.AreEqual(0, layout.Count);
        layout.Set("Power", new HudPlacement(0f, 0f, 9f));
        Assert.AreEqual(HudGeometry.MaxScale, layout.Get("Power").Scale);
    }

    // ------------------------------------------------------------------ save data

    [Test]
    public void TheLayoutSurvivesAJsonRoundTrip()
    {
        var layout = new HudArrangement();
        layout.Set("Quest", new HudPlacement(-120f, 40f, 1.25f));
        layout.Set("Build stats", new HudPlacement(0f, 0f, 0.75f));
        string json = JsonUtility.ToJson(layout.ToData(), true);

        var loaded = new HudArrangement();
        Assert.IsTrue(loaded.Apply(JsonUtility.FromJson<HudLayoutData>(json)));
        Assert.AreEqual(2, loaded.Count);
        Assert.AreEqual(-120f, loaded.Get("Quest").X, 1e-4f);
        Assert.AreEqual(40f, loaded.Get("Quest").Y, 1e-4f);
        Assert.AreEqual(1.25f, loaded.Get("Quest").Scale, 1e-4f);
        Assert.AreEqual(0.75f, loaded.Get("Build stats").Scale, 1e-4f);
        StringAssert.Contains("\"version\": " + HudArrangement.SaveVersion, json);
    }

    [Test]
    public void ApplyingReplacesTheLayout()
    {
        var layout = new HudArrangement();
        layout.Set("Old", new HudPlacement(1f, 1f, 1f));
        layout.Apply(new HudLayoutData { version = HudArrangement.SaveVersion, panels = new[] { new HudPanelData { name = "New", x = 2f, y = 3f, scale = 1f } } });
        Assert.IsTrue(layout.Get("Old").IsDefault);
        Assert.AreEqual(2f, layout.Get("New").X);
    }

    [Test]
    public void BadSaveDataChangesNothingOrIsSkipped()
    {
        var layout = new HudArrangement();
        layout.Set("Quest", new HudPlacement(7f, 7f, 1f));
        Assert.IsFalse(layout.Apply(null));
        Assert.IsFalse(layout.Apply(new HudLayoutData { version = 0 }));
        Assert.IsFalse(layout.Apply(new HudLayoutData { version = HudArrangement.SaveVersion + 1 }));
        Assert.AreEqual(7f, layout.Get("Quest").X);

        Assert.IsTrue(layout.Apply(new HudLayoutData
        {
            version = HudArrangement.SaveVersion,
            panels = new[]
            {
                null,
                new HudPanelData { name = "" , x = 1f, scale = 1f },
                new HudPanelData { name = "Nan", x = float.NaN, scale = 1f },
                new HudPanelData { name = "Huge", x = 1f, scale = 50f },
            }
        }));
        Assert.AreEqual(1, layout.Count);
        Assert.AreEqual(HudGeometry.MaxScale, layout.Get("Huge").Scale);
    }

    [Test]
    public void TheSavedPanelsAreInNameOrder_AndEmptyDataIsAnEmptyLayout()
    {
        var layout = new HudArrangement();
        layout.Set("b", new HudPlacement(1f, 0f, 1f));
        layout.Set("a", new HudPlacement(2f, 0f, 1f));
        HudLayoutData data = layout.ToData();
        Assert.AreEqual("a", data.panels[0].name);
        Assert.AreEqual("b", data.panels[1].name);

        Assert.IsTrue(layout.Apply(new HudLayoutData { version = HudArrangement.SaveVersion }));
        Assert.AreEqual(0, layout.Count);
    }

    [Test]
    public void TheDefaultLayoutAppliesAndPutsEachPanelInItsDefaultPlace()
    {
        var layout = new HudArrangement();
        Assert.IsTrue(layout.Apply(HudDefaults.Layout()));
        Assert.AreEqual(8, layout.Count);
        Assert.AreEqual(0.6f, layout.Get("Credits and rank").Scale, 1e-4f);
        Assert.AreEqual(-816.83f, HudDefaults.For("Power").X, 1e-3f);
        Assert.IsTrue(HudDefaults.For("No such panel").IsDefault);
    }

    [Test]
    public void AWindowBiggerThanTheScreenIsDrawnSmallerToFitAndAFittingOneIsNot()
    {
        Assert.AreEqual(1f, HudGeometry.FitScale(800f, 600f, 1920f, 1080f));
        Assert.AreEqual(1f, HudGeometry.FitScale(1920f, 1080f, 1920f, 1080f));
        Assert.AreEqual(0.5f, HudGeometry.FitScale(800f, 1200f, 1280f, 600f), 1e-5f);
        Assert.AreEqual(0.8f, HudGeometry.FitScale(1000f, 300f, 800f, 600f), 1e-5f);
        Assert.AreEqual(1f, HudGeometry.FitScale(0f, 300f, 800f, 600f));
    }

    [Test]
    public void ResizingFromOneSideLeavesTheOtherSideWhereItWas()
    {
        foreach (float scale in new[] { 1f, 0.7f })
            foreach (float pivot in new[] { 0f, 0.5f, 1f })
                foreach (float side in new[] { -1f, 1f })
                {
                    const float width = 400f, grow = 60f;
                    float at = 1000f + HudGeometry.ResizeShift(side, grow, pivot, scale);
                    float leftWas = 1000f - pivot * width * scale, rightWas = leftWas + width * scale;
                    float left = at - pivot * (width + grow) * scale, right = left + (width + grow) * scale;
                    if (side > 0f) Assert.AreEqual(leftWas, left, 1e-2f); else Assert.AreEqual(rightWas, right, 1e-2f);
                }
        Assert.AreEqual(0f, HudGeometry.ResizeShift(0f, 60f, 0.5f, 1f));
    }

    /// <summary>Every window is made with Ui.MakeWindow, so it can be moved: only full-screen pages and notices that take no clicks draw a window's back by themselves.</summary>
    [Test]
    public void EveryWindowIsMadeSoItCanBeMoved()
    {
        string root = System.IO.Path.Combine("Assets", "Scripts", "Game");
        if (!System.IO.Directory.Exists(root)) Assert.Ignore("Not run from the project folder.");
        foreach (string file in System.IO.Directory.GetFiles(root, "*.cs", System.IO.SearchOption.AllDirectories))
        {
            string name = System.IO.Path.GetFileName(file);
            if (name == "Ui.cs" || name == "MainMenu.cs" || name == "CenterWarning.cs") continue;
            StringAssert.DoesNotContain("Ui.WindowBack(", System.IO.File.ReadAllText(file), name + ": make the window with Ui.MakeWindow");
        }
    }
}
