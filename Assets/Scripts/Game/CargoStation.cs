using System;
using UnityEngine;

/// <summary>
/// The Mining station (called the Cargo station until 2026-12-23; the class and the saves keep that word, StationNames): buys any whole body at 0.8x its value (every kind of matter in it at its base price, natural materials included).
/// Bodies go in the intake sphere in front of the station (CargoIntakeBox, built in code at start): tow, clamp or float one in and deliver it with
/// Interact. Only a body whose centre is inside the sphere counts. After taking a body the station spends CargoIntake.ProcessSeconds (10 minutes)
/// processing it and refuses the next until then; the time is saved per station (StationBook), a countdown shows on the sign and in the
/// quote, and a quiet machine loop plays while it works.
/// </summary>
public class CargoStation : Station
{
    public override StationKind Kind => StationKind.Cargo;
    public override bool BuysBodies => true;
    public float BuyRate => Economy.CargoBuyRate;

    CargoIntakeBox box;

    /// <summary>The intake box (null until the station has started).</summary>
    public CargoIntakeBox Box => box;

    /// <summary>How long the station is still busy with the last body it took (zero when it is free, or when there is no player yet).</summary>
    public TimeSpan Remaining
    {
        get
        {
            Player player = Player.Active;
            return player != null && player.State != null ? player.State.Stations.CargoRemaining(StationKey) : TimeSpan.Zero;
        }
    }

    /// <summary>True while the station is processing a body and won't take another.</summary>
    public bool IsBusy => Remaining > TimeSpan.Zero;

    /// <summary>How far past the sphere's far side a ship still counts as docked (a towing ship sits behind its body).</summary>
    const float BoxDockMargin = 80f;

    void Start()
    {
        box = CargoIntakeBox.Build(transform);
        DockRadius = Mathf.Max(DockRadius, box.ReachFromStation + BoxDockMargin); // a ship at the box, or towing a body into it from outside, is docked
    }

    void Update()
    {
        if (box == null) return;
        TimeSpan left = Remaining;
        box.SetState(left > TimeSpan.Zero, left);
    }

    /// <summary>Only the intake sphere counts, not the whole dock radius.</summary>
    public override bool Contains(Vector3 point) => box != null && box.Contains(point);

    public override DeliveryQuote QuoteBody(AsteroidBody body, BodyContents contents)
    {
        DeliveryQuote quote = Begin(body, contents);
        if (quote.State == DeliveryState.NoBody) return quote;
        TimeSpan left = Remaining;
        if (left > TimeSpan.Zero)
        {
            quote.State = DeliveryState.Refused;
            quote.Message = CargoIntake.BusyMessage(left);
            return quote;
        }
        if (quote.State == DeliveryState.Ready) quote.Credits = Economy.CargoStationPrice(contents);
        return quote;
    }

    public override BodyReceipt PayForBody(PlayerState state, AsteroidBody body, BodyContents contents)
    {
        if (!state.Stations.CargoFree(StationKey)) return null; // still busy: the quote should have said so
        BodyReceipt receipt = BodyDelivery.Cargo(body != null ? body.name : "Body", contents);
        state.Accept(receipt);
        state.Stations.BeginCargoProcessing(StationKey);
        return receipt;
    }

    public override void OnBodyAccepted(AsteroidBody body)
    {
        if (box != null) box.Dissolve(body);
    }
}
