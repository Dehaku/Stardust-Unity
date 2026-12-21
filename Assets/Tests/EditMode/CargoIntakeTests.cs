using System;
using NUnit.Framework;

public class CargoIntakeTests
{
    DateTime clock = new DateTime(2026, 12, 19, 12, 0, 0, DateTimeKind.Utc);
    Func<DateTime> saved;

    [SetUp] public void SetUp() { saved = StationBook.Now; StationBook.Now = () => clock; }
    [TearDown] public void TearDown() => StationBook.Now = saved;

    [Test]
    public void FreshStationIsFree()
    {
        var book = new StationBook();
        Assert.IsTrue(book.CargoFree("g5"));
        Assert.AreEqual(TimeSpan.Zero, book.CargoRemaining("g5"));
    }

    [Test]
    public void TakingABodyBusiesTheStationForTenMinutes()
    {
        var book = new StationBook();
        book.BeginCargoProcessing("g5");
        Assert.AreEqual(600.0, book.CargoRemaining("g5").TotalSeconds, 0.001);
        Assert.IsFalse(book.CargoFree("g5"));
        Assert.IsTrue(book.CargoFree("g6"), "another station is unaffected");
        clock = clock.AddSeconds(599);
        Assert.IsFalse(book.CargoFree("g5"));
        clock = clock.AddSeconds(2);
        Assert.IsTrue(book.CargoFree("g5"));
    }

    [Test]
    public void BusyTimeSurvivesASaveAndFinishedOnesAreDropped()
    {
        var book = new StationBook();
        book.BeginCargoProcessing("h:Home");
        clock = clock.AddSeconds(300);
        book.BeginCargoProcessing("g9");
        clock = clock.AddSeconds(400); // Home finished, g9 has 200 s left
        StationBookData data = book.ToData();
        Assert.AreEqual(1, data.cargoIntake.Length);

        var loaded = new StationBook();
        loaded.Apply(JsonRoundTrip(data));
        Assert.IsTrue(loaded.CargoFree("h:Home"));
        Assert.AreEqual(200.0, loaded.CargoRemaining("g9").TotalSeconds, 0.001);
    }

    [Test]
    public void ClearForgetsEverything()
    {
        var book = new StationBook();
        book.BeginCargoProcessing("g1");
        book.Clear();
        Assert.IsTrue(book.CargoFree("g1"));
    }

    [Test]
    public void ClockSetBackCannotExtendTheWait()
    {
        long until = clock.AddDays(3).Ticks;
        Assert.AreEqual(600.0, CargoIntake.Remaining(until, clock).TotalSeconds, 0.001);
        Assert.AreEqual(TimeSpan.Zero, CargoIntake.Remaining(0, clock));
    }

    [Test]
    public void CountdownAndTextRead()
    {
        Assert.AreEqual("7:12", CargoIntake.Countdown(TimeSpan.FromSeconds(432)));
        Assert.AreEqual("0:01", CargoIntake.Countdown(TimeSpan.FromSeconds(0.2)));
        Assert.AreEqual("10:00", CargoIntake.Countdown(TimeSpan.FromSeconds(600)));
        Assert.AreEqual("Processing a body: 7:12 left", CargoIntake.BusyMessage(TimeSpan.FromSeconds(432)));
        StringAssert.Contains("PROCESSING 7:12", CargoIntake.SignText(TimeSpan.FromSeconds(432)));
        StringAssert.Contains("Deliver whole bodies", CargoIntake.SignText(TimeSpan.Zero));
    }

    [Test]
    public void InsideSphereTestsDistanceFromCentre()
    {
        Assert.IsTrue(CargoIntake.InsideSphere(0, 0, 0, 50));
        Assert.IsTrue(CargoIntake.InsideSphere(50, 0, 0, 50));
        Assert.IsTrue(CargoIntake.InsideSphere(0, -30, 40, 50));
        Assert.IsFalse(CargoIntake.InsideSphere(51, 0, 0, 50));
        Assert.IsFalse(CargoIntake.InsideSphere(40, 40, 0, 50), "a corner of the old box is outside the sphere");
    }

    [Test]
    public void DissolveAndSoundMoveGradually()
    {
        Assert.AreEqual(0f, CargoIntake.DissolveProgress(0f), 1e-5f);
        Assert.AreEqual(1f, CargoIntake.DissolveProgress(100f), 1e-5f);
        Assert.Less(CargoIntake.DissolveProgress(0.1f), 0.1f);
        float v = 0f;
        v = CargoIntake.SoundLevel(v, true, 1f);
        Assert.That(v, Is.GreaterThan(0f).And.LessThan(1f));
        v = CargoIntake.SoundLevel(v, true, 10f);
        Assert.AreEqual(1f, v);
        Assert.AreEqual(0f, CargoIntake.SoundLevel(v, false, 10f));
    }

    [Test]
    public void ABodyWiderThanTheSphereCountsByItsCentre()
    {
        // The largest asteroid is far wider than the sphere; it is taken once its centre is inside.
        Assert.Less(CargoIntake.SphereDiameter, 2f * (float)GalaxyRules.MaxBoundingRadius);
        Assert.IsTrue(CargoIntake.InsideSphere(CargoIntake.SphereRadius * 0.9f, 0f, 0f, CargoIntake.SphereRadius));
        Assert.IsFalse(CargoIntake.InsideSphere(CargoIntake.SphereRadius * 1.1f, 0f, 0f, CargoIntake.SphereRadius));
    }

    static StationBookData JsonRoundTrip(StationBookData data) => UnityEngine.JsonUtility.FromJson<StationBookData>(UnityEngine.JsonUtility.ToJson(data));
}
