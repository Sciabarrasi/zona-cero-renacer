using ZonaCero.Sim.Config;

namespace ZonaCero.Sim.World;

/// <summary>Holds a direction for a while and then turns gradually towards a new one.</summary>
public sealed class Wind
{
    /// <summary>Direction the wind blows to, in radians. 0 = +X, π/2 = +Y.</summary>
    public double Angle { get; set; }
    public double Speed { get; set; }
    public double TargetAngle { get; set; }
    public double TargetSpeed { get; set; }
    public double HoldSeconds { get; set; }

    public void Start(WindConfig config, Rng rng)
    {
        PickTarget(config, rng);
        Angle = TargetAngle;
        Speed = TargetSpeed;
    }

    public void Step(WindConfig config, Rng rng, double dt)
    {
        HoldSeconds -= dt;
        if (HoldSeconds <= 0) PickTarget(config, rng);

        var blend = Math.Min(1, config.TurnPerSecond * dt);
        var difference = Math.IEEERemainder(TargetAngle - Angle, 2 * Math.PI);
        Angle += difference * blend;
        Speed += (TargetSpeed - Speed) * blend;
    }

    private void PickTarget(WindConfig config, Rng rng)
    {
        TargetAngle = rng.Range(0.0, 2 * Math.PI);
        TargetSpeed = rng.Range(config.MinSpeed, config.MaxSpeed);
        HoldSeconds = rng.Range(config.MinHoldSeconds, config.MaxHoldSeconds);
    }
}
