using System;

/// <summary>
/// The map's eye: it looks at a centre (a GalacticPosition, so it is exact anywhere) from Distance metres away, and turns, flies and zooms
/// about it. The orientation is two perpendicular unit vectors (Forward and Up) with no fixed "up", so the view can be turned any way, roll
/// included. Pure maths, no Unity types: the renderer reads Centre, Forward, Up and Distance each frame.
/// </summary>
public sealed class MapCamera
{
    public const double MinDistance = 2000.0, MaxDistance = 2_000_000.0, DefaultDistance = 450_000.0;
    /// <summary>Fly speed, as a share of Distance per second; fast flying is this many times quicker, and never slower than FastMinSpeed.</summary>
    public const double FlySpeedPerDistance = 0.9, FastFactor = 4.0, FastMinSpeed = 130_000.0;
    /// <summary>How quickly a glide closes in (per second, exponential): about 0.6 s to arrive.</summary>
    public const double GlideRate = 8.0;
    /// <summary>A glide snaps onto its goal once it is within this share of Distance.</summary>
    const double GlideSnap = 0.01;

    double distance = DefaultDistance;
    Double3 forward = new Double3(0, 0, 1), up = new Double3(0, 1, 0);
    GalacticPosition goal;
    bool gliding;

    public MapCamera() { }

    /// <summary>The point the eye looks at and turns about.</summary>
    public GalacticPosition Centre { get; set; }

    /// <summary>Eye to centre, in metres, kept within MinDistance and MaxDistance.</summary>
    public double Distance
    {
        get => distance;
        set => distance = Math.Min(MaxDistance, Math.Max(MinDistance, value));
    }

    /// <summary>The way the eye looks (unit).</summary>
    public Double3 Forward => forward;
    /// <summary>The top of the view (unit, perpendicular to Forward).</summary>
    public Double3 Up => up;
    /// <summary>The right of the view: Cross(Up, Forward), the same handedness as Unity.</summary>
    public Double3 Right => Cross(up, forward);

    /// <summary>Where the eye is: the centre, backed off along the view.</summary>
    public GalacticPosition Eye => Centre - forward * distance;

    public bool Gliding => gliding;

    /// <summary>
    /// Turns the view about the centre, in degrees: yaw about Up, pitch about Right, roll about Forward. No limits (any way up is fine), and
    /// the axes are rebuilt orthonormal afterwards so many turns never drift.
    /// </summary>
    public void Orbit(double yawDegrees, double pitchDegrees, double rollDegrees = 0)
    {
        if (yawDegrees != 0) forward = Rotate(forward, up, yawDegrees);
        if (pitchDegrees != 0)
        {
            Double3 right = Right;
            forward = Rotate(forward, right, pitchDegrees);
            up = Rotate(up, right, pitchDegrees);
        }
        if (rollDegrees != 0) up = Rotate(up, forward, rollDegrees);
        Orthonormalise();
    }

    /// <summary>
    /// Moves the centre along the view: x right, y up, z forward (each -1 to 1). Speed is Distance x 0.9 per second, four times that when
    /// fast and never under 130 km/s. Any real movement cancels a glide (a zero input leaves it alone, so a caller can call this every frame).
    /// </summary>
    public void Fly(Double3 axes, double dt, bool fast)
    {
        if (axes.X == 0 && axes.Y == 0 && axes.Z == 0) return;
        gliding = false;
        double speed = distance * FlySpeedPerDistance;
        if (fast) speed = Math.Max(speed * FastFactor, FastMinSpeed);
        Double3 move = (Right * axes.X + up * axes.Y + forward * axes.Z) * (speed * dt);
        Centre = Centre + move;
    }

    /// <summary>Zooms by a number of steps: each one scales Distance by 0.85 (steps above 0 zoom in).</summary>
    public void Zoom(double steps) => Distance = distance * Math.Pow(0.85, steps);

    /// <summary>Sets a goal for the centre; Step moves it there smoothly.</summary>
    public void GlideTo(GalacticPosition target)
    {
        goal = target;
        gliding = true;
    }

    /// <summary>Advances a glide (does nothing without one).</summary>
    public void Step(double dt)
    {
        if (!gliding) return;
        Double3 left = goal - Centre;
        if (left.Length <= distance * GlideSnap)
        {
            Centre = goal;
            gliding = false;
            return;
        }
        double k = 1.0 - Math.Exp(-GlideRate * Math.Max(0.0, dt));
        Centre = Centre + left * k;
    }

    /// <summary>Sets the orientation outright: forward is normalised, and up is made perpendicular to it (any perpendicular if they were parallel).</summary>
    public void Look(Double3 newForward, Double3 newUp)
    {
        Double3 f = newForward.Normalized;
        if (f.SqrLength < 0.5) f = new Double3(0, 0, 1);
        forward = f;
        up = newUp;
        Orthonormalise();
    }

    void Orthonormalise()
    {
        forward = forward.Normalized;
        Double3 u = up - forward * up.Dot(forward);
        if (u.SqrLength < 1e-12)
        {
            // Up lay along Forward: use the world axis that is least aligned with it.
            Double3 axis = Math.Abs(forward.Y) < 0.9 ? new Double3(0, 1, 0) : new Double3(1, 0, 0);
            u = axis - forward * axis.Dot(forward);
        }
        up = u.Normalized;
    }

    static Double3 Cross(Double3 a, Double3 b) => new Double3(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);

    /// <summary>A vector turned about a unit axis (Rodrigues), the same way Unity turns it for a positive angle.</summary>
    static Double3 Rotate(Double3 v, Double3 axis, double degrees)
    {
        double a = degrees * Math.PI / 180.0, c = Math.Cos(a), s = Math.Sin(a);
        return v * c + Cross(axis, v) * s + axis * (axis.Dot(v) * (1 - c));
    }
}
