using System;

/// <summary>Where a Mass cannon is in its shot.</summary>
public enum CannonPhase
{
    /// <summary>Nothing under way.</summary>
    Idle,
    /// <summary>Charging up to a shot (or, with Unwinding, winding back down after fire was let go too soon).</summary>
    Charging,
    /// <summary>The shot has gone; the barrel eases back forward.</summary>
    Recovering,
}

/// <summary>
/// One Mass cannon's shot cycle: hold fire, the cannon charges up for ChargeSeconds and fires, then recovers for RecoverSeconds, and goes
/// straight on to the next charge while fire is still held. Let go before Commit of the charge and the shot is called off and the charge winds
/// back down (a tap does nothing); past Commit the shot goes off anyway. Plain C# so the timing can be tested.
/// </summary>
public sealed class CannonCycle
{
    /// <summary>Seconds of charging up before a shot.</summary>
    public float ChargeSeconds;
    /// <summary>Seconds after a shot before the next charge can start.</summary>
    public float RecoverSeconds;
    /// <summary>How far through the charge (0 to 1) a shot is past calling off.</summary>
    public float Commit;
    /// <summary>How many times faster than it charges a called-off charge winds down.</summary>
    public float UnwindSpeed = 3f;

    public CannonCycle(float shotSeconds = CannonRules.ShotSeconds, float chargeShare = CannonRules.ChargeShare, float commit = 0.5f)
    {
        shotSeconds = Math.Max(0.05f, shotSeconds);
        chargeShare = Math.Min(0.95f, Math.Max(0.05f, chargeShare));
        ChargeSeconds = shotSeconds * chargeShare;
        RecoverSeconds = shotSeconds * (1f - chargeShare);
        Commit = Math.Min(1f, Math.Max(0f, commit));
    }

    public CannonPhase Phase { get; private set; }
    /// <summary>How charged the shot is, 0 to 1 (1 the moment it fires).</summary>
    public float Charge { get; private set; }
    /// <summary>How far through the recovery, 0 (just fired) to 1 (done).</summary>
    public float Recovery { get; private set; }
    /// <summary>True while a called-off charge is winding back down.</summary>
    public bool Unwinding { get; private set; }
    /// <summary>The cannon is doing something (it is making heat).</summary>
    public bool Busy => Phase != CannonPhase.Idle;

    /// <summary>
    /// Advances the cycle by Dt seconds. WantFire is the fire button, CanFire whether a shot could go off (ammo, not too hot). Returns true on
    /// the step the shot fires; the caller then fires it (and may find it cannot, then it is a dry shot: the cycle goes on regardless).
    /// </summary>
    public bool Step(float dt, bool wantFire, bool canFire)
    {
        if (dt <= 0f) return false;
        switch (Phase)
        {
            case CannonPhase.Idle:
                if (wantFire && canFire) Begin();
                return false;

            case CannonPhase.Recovering:
                Recovery = Math.Min(1f, Recovery + dt / Math.Max(0.01f, RecoverSeconds));
                if (Recovery < 1f) return false;
                Phase = CannonPhase.Idle;
                Charge = 0f;
                if (wantFire && canFire) Begin();
                return false;

            default: // Charging
                if (Unwinding)
                {
                    Charge = Math.Max(0f, Charge - UnwindSpeed * dt / Math.Max(0.01f, ChargeSeconds));
                    if (wantFire && canFire) Unwinding = false; // picked it up again
                    else if (Charge <= 0f) { Phase = CannonPhase.Idle; Unwinding = false; }
                    return false;
                }
                if (Charge < Commit && (!wantFire || !canFire)) { Unwinding = true; return false; }
                Charge = Math.Min(1f, Charge + dt / Math.Max(0.01f, ChargeSeconds));
                if (Charge < 1f) return false;
                Phase = CannonPhase.Recovering;
                Recovery = 0f;
                return true;
        }
    }

    /// <summary>Stops whatever is under way and puts the cannon back to idle.</summary>
    public void Reset()
    {
        Phase = CannonPhase.Idle;
        Charge = Recovery = 0f;
        Unwinding = false;
    }

    void Begin()
    {
        Phase = CannonPhase.Charging;
        Charge = 0f;
        Unwinding = false;
    }
}
