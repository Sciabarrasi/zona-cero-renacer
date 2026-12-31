using Godot;
using ZonaCero.Sim;
using ZonaCero.Sim.Colony;
using ZonaCero.Sim.World;

namespace ZonaCero.Game.World;

/// <summary>Particles that come out of a tool.</summary>
public enum Effect { None, Spray, Foam, Sparks, Dust, Water, Pulse }

/// <summary>What someone looks like at one moment of what they are doing.</summary>
public struct Motion
{
    public Posture Posture;
    public Prop Right, Left, Chest, Back;
    public Effect Effect;
    /// <summary>Metres from the hand to the end of the tool, where the particles come out.</summary>
    public float Reach;
    /// <summary>Steps that they take around their place, in metres, and where they look from there.</summary>
    public Vector3 Offset;
    public float? Yaw;
}

/// <summary>
/// The movements of every trade. They are all functions of a clock, without any state: the same second always looks the
/// same, and pausing the game freezes them.
/// </summary>
public static class Motions
{
    private const float Pi = Mathf.Pi;

    /// <summary>What they do once they are in their place.</summary>
    /// <param name="t">Seconds of their own clock.</param>
    /// <param name="station">Machine or crop in front of them, if any.</param>
    public static Motion Work(GameState state, Colonist c, float t, string? station) => c.Job switch
    {
        JobType.Measure => Measure(t),
        JobType.Clean => state.Grid.Debris[Math.Clamp(c.Target, 0, state.Grid.Count - 1)] ? Dig(t, Prop.Tank) : Clean(t),
        JobType.Unearth => Dig(t, Prop.Container),
        JobType.Build => c.Role == Role.Technician ? (int)(t / 7 + c.Id) % 2 == 0 ? Hammer(t) : Weld(t) : Dig(t),
        JobType.Repair => Repair(t),
        JobType.Operate => c.Role switch
        {
            Role.Botanist => station == "meat_vat" ? Laboratory(t) : Garden(t),
            Role.Medic => Laboratory(t),
            Role.Guard => Guard(t, state.Raid.Active, station is not null),
            _ => Machine(t, station),
        },
        JobType.Treat => Nurse(t),
        _ => Idle(t),
    };

    /// <summary>What they carry on their way to a job, so that everyone can tell where they are going.</summary>
    public static Motion Walk(Colonist c, float step, bool running)
    {
        var swing = Mathf.Sin(step);
        var reach = running ? 0.95f : 0.6f;
        var m = new Motion
        {
            Posture = new Posture
            {
                Shift = new Vector3(0, Mathf.Abs(Mathf.Cos(step)) * 0.05f - 0.03f, 0), Lean = running ? 0.28f : 0.06f, Turn = swing * 0.1f,
                RightLeg = swing * reach, LeftLeg = -swing * reach, RightArm = -swing * reach * 0.8f, LeftArm = swing * reach * 0.8f,
            },
        };
        switch (c.Job)
        {
            case JobType.Measure: (m.Right, m.Left) = (Prop.Probe, Prop.Meter); break;
            case JobType.Clean: (m.Right, m.Back) = (Prop.Lance, Prop.Tank); break;
            case JobType.Unearth: (m.Right, m.Back) = (Prop.Shovel, Prop.Container); break;
            case JobType.Build: m.Right = c.Role == Role.Technician ? Prop.Hammer : Prop.Shovel; break;
            case JobType.Repair: m.Right = Prop.Wrench; break;
            case JobType.Treat: m.Left = Prop.Kit; break;
            case JobType.Haul when c.HasDrum || MiningSystem.Carried(c) > 0:
                m.Chest = c.HasDrum ? Prop.FullContainer : Prop.Crate;
                (m.Posture.RightArm, m.Posture.LeftArm, m.Posture.Lean, m.Posture.Turn) = (1.15f, 1.15f, -0.1f, 0);
                (m.Posture.RightLeg, m.Posture.LeftLeg) = (swing * 0.45f, -swing * 0.45f);
                break;
        }
        if (OnDuty(c)) m.Back = Prop.SlungRifle;
        // A tool in the hand does not swing like an empty arm.
        if (m.Right != Prop.None) m.Posture.RightArm = 0.45f + swing * 0.08f;
        if (m.Left == Prop.Meter) (m.Posture.LeftArm, m.Posture.LeftIn) = (1.0f, 0.3f);
        else if (m.Left == Prop.Kit) m.Posture.LeftArm = swing * 0.12f;
        if (c.Illness != Illness.None && !running)
        {
            m.Posture.Lean += 0.24f;
            m.Posture.Nod = 0.3f;
        }
        return m;
    }

    /// <summary>Hand over hand down the ladder of the helicopter.</summary>
    public static Posture Climb(float step)
    {
        var swing = Mathf.Sin(step);
        return new Posture { RightArm = 2.55f + swing * 0.35f, LeftArm = 2.55f - swing * 0.35f, RightIn = 0.2f, LeftIn = 0.2f, RightLeg = 0.4f + swing * 0.35f, LeftLeg = 0.4f - swing * 0.35f, Tilt = swing * 0.06f };
    }

    public static Motion Idle(float t)
    {
        // Now and then they look around or shift their weight.
        var look = Mathf.Sin(t * 0.37f) * Mathf.SmoothStep(0.2f, 0.7f, Mathf.Abs(Mathf.Sin(t * 0.19f)));
        var breath = Mathf.Sin(t * 1.6f);
        return new Motion
        {
            Posture = new Posture { Look = look * 0.8f, Turn = look * 0.15f, Tilt = Mathf.Sin(t * 0.23f) * 0.03f, Lean = 0.02f + breath * 0.012f, RightArm = 0.06f + breath * 0.03f, LeftArm = 0.08f + breath * 0.03f },
        };
    }

    /// <summary>Filling the tank of the suit: a hand on the filter, breathing deeply.</summary>
    public static Motion Refill(float t)
    {
        var breath = Mathf.Sin(t * 2.1f);
        return new Motion { Posture = new Posture { Lean = 0.08f + breath * 0.05f, RightArm = 2.15f, RightIn = 0.85f, LeftArm = 0.1f, Nod = 0.1f - breath * 0.06f } };
    }

    /// <summary>On a chair or, in the camp, on the ground with the bowl in the hand.</summary>
    public static Motion Eat(float t, bool onGround)
    {
        var bite = Mathf.Pow(Mathf.Max(0, Mathf.Sin(t * 2.4f)), 2);
        return new Motion
        {
            Posture = new Posture
            {
                Shift = new Vector3(0, onGround ? -0.43f : -0.13f, 0), RightLeg = 1.5f, LeftLeg = onGround ? 1.38f : 1.5f, Lean = 0.12f, Nod = 0.28f - bite * 0.22f,
                RightArm = Mathf.Lerp(1.0f, 2.1f, bite), RightIn = Mathf.Lerp(0.25f, 0.75f, bite), LeftArm = onGround ? 1.15f : 0.95f, LeftIn = 0.35f,
            },
            Right = Prop.Spoon, Left = onGround ? Prop.Bowl : Prop.None,
        };
    }

    /// <summary>During an alarm: crouching, and with the head covered if the radiation is what comes.</summary>
    public static Motion Shelter(float t, bool covered)
    {
        var m = new Motion { Posture = Kneel(0.25f) };
        var breath = Mathf.Sin(t * 2.6f) * 0.03f;
        m.Posture.Lean = (covered ? 0.42f : 0.25f) + breath;
        m.Posture.Nod = covered ? 0.4f : 0.1f;
        m.Posture.Look = covered ? 0 : Mathf.Sin(t * 0.6f) * 0.6f;
        (m.Posture.RightArm, m.Posture.LeftArm) = covered ? (2.3f, 2.3f) : (0.75f, 0.6f);
        (m.Posture.RightIn, m.Posture.LeftIn) = covered ? (0.75f, 0.75f) : (0.3f, 0.3f);
        return m;
    }

    /// <summary>Guards take the rifle everywhere except to eat and to sleep.</summary>
    public static bool OnDuty(Colonist c) => c.Role == Role.Guard && c.Job is JobType.None or JobType.Wander or JobType.Operate or JobType.Shelter;

    // ---- Dosimetrists ----

    /// <summary>They walk the block sweeping the probe over the ground, and stop to read the meter.</summary>
    private static Motion Measure(float t)
    {
        const float cycle = 9, sweep = 6.4f;
        var n = Mathf.Floor(t / cycle);
        var at = t - n * cycle;
        var walked = n * sweep + Mathf.Min(at, sweep);
        var angle = walked * 0.55f;
        var m = new Motion
        {
            Right = Prop.Probe, Left = Prop.Meter, Offset = new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * 0.95f, Yaw = -angle,
        };
        if (at < sweep)
        {
            var side = Mathf.Sin(t * 2.3f);
            var step = Mathf.Sin(t * 5);
            m.Effect = Effect.Pulse;
            m.Reach = 0.88f;
            m.Posture = new Posture
            {
                Lean = 0.16f, Turn = side * 0.3f, Nod = 0.3f, RightArm = 0.66f, RightIn = 0.15f + side * 0.45f, LeftArm = 1.2f, LeftIn = 0.45f,
                RightLeg = step * 0.32f, LeftLeg = -step * 0.32f, Shift = new Vector3(0, -0.015f, 0),
            };
        }
        else m.Posture = new Posture { Lean = 0.05f, Nod = 0.5f, Look = 0.25f, RightArm = 0.3f, LeftArm = 1.55f + Mathf.Sin(t * 3) * 0.04f, LeftIn = 0.6f };
        return m;
    }

    // ---- Decontaminators ----

    /// <summary>A wash with the lance and then, on one knee, a scrub.</summary>
    private static Motion Clean(float t)
    {
        var at = t % 10;
        var m = new Motion { Back = Prop.Tank, Yaw = Mathf.Floor(t / 10) * 2.1f + Mathf.Sin(t * 0.3f) * 0.5f };
        if (at < 6.4f)
        {
            var side = Mathf.Sin(t * 1.9f);
            m.Right = Prop.Lance;
            (m.Effect, m.Reach) = (Effect.Spray, 0.92f);
            m.Posture = new Posture { Lean = 0.18f, Turn = side * 0.45f, Nod = 0.25f, RightArm = 0.85f, RightIn = 0.35f, LeftArm = 1.05f, LeftIn = 0.75f, RightLeg = -0.22f, LeftLeg = 0.24f, Shift = new Vector3(0, -0.02f, 0) };
        }
        else
        {
            var rub = Mathf.Sin(t * 9);
            m.Right = Prop.Brush;
            (m.Effect, m.Reach) = (Effect.Foam, 0.1f);
            m.Posture = Kneel();
            (m.Posture.Lean, m.Posture.Nod, m.Posture.Turn) = (0.85f, 0.1f, rub * 0.12f);
            (m.Posture.RightArm, m.Posture.RightIn, m.Posture.LeftArm, m.Posture.LeftIn) = (0.85f + rub * 0.3f, 0.2f, 0.7f, 0.1f);
            m.Posture.Grip = -0.6f;
        }
        return m;
    }

    /// <summary>Shovelling: rubble when cleaning, foundations when building.</summary>
    private static Motion Dig(float t, Prop back = Prop.None)
    {
        var at = t * 0.5f % 1;
        // In, up and to the side, and back.
        var (scoop, toss) = (Bump(at, 0, 0.42f), Bump(at, 0.38f, 0.95f));
        return new Motion
        {
            Right = Prop.Shovel, Back = back, Effect = at is > 0.1f and < 0.75f ? Effect.Dust : Effect.None, Reach = 0.8f,
            Posture = new Posture
            {
                Shift = new Vector3(0, -0.05f, 0), Lean = 0.3f + scoop * 0.4f - toss * 0.15f, Turn = -toss * 0.95f, Nod = 0.2f, RightArm = 0.7f + toss * 0.55f - scoop * 0.1f, RightIn = 0.45f,
                LeftArm = 0.95f + toss * 0.5f, LeftIn = 0.85f, RightLeg = -0.35f, LeftLeg = 0.4f, Grip = -0.15f - toss * 0.4f,
            },
        };
    }

    // ---- Technicians ----

    private static Motion Hammer(float t)
    {
        var at = t * 1.15f % 1;
        // It goes up slowly and comes down at once.
        var up = at < 0.62f ? Mathf.SmoothStep(0, 1, at / 0.62f) : 1 - Mathf.Clamp((at - 0.62f) / 0.14f, 0, 1);
        return new Motion
        {
            Right = Prop.Hammer, Effect = at > 0.76f ? Effect.Sparks : Effect.None, Reach = 0.2f,
            Posture = new Posture
            {
                Shift = new Vector3(0, -0.02f, 0), Lean = 0.22f - up * 0.16f, Turn = -up * 0.22f, Nod = 0.22f, RightArm = 1.0f + up * 1.55f, RightIn = 0.25f, LeftArm = 1.0f, LeftIn = 0.45f,
                RightLeg = -0.25f, LeftLeg = 0.28f,
            },
        };
    }

    private static Motion Weld(float t)
    {
        var m = new Motion { Right = Prop.Torch, Effect = t % 2.6f < 1.9f ? Effect.Sparks : Effect.None, Reach = 0.36f, Posture = Kneel() };
        (m.Posture.Lean, m.Posture.Nod) = (0.3f, 0.2f);
        (m.Posture.RightArm, m.Posture.RightIn) = (1.1f + Mathf.Sin(t * 1.3f) * 0.08f, 0.3f + Mathf.Sin(t * 0.9f) * 0.15f);
        (m.Posture.LeftArm, m.Posture.LeftIn) = (1.0f, 0.45f);
        return m;
    }

    /// <summary>On one knee: a few turns of the wrench, and a check.</summary>
    private static Motion Repair(float t)
    {
        var at = t % 6;
        var m = new Motion { Right = Prop.Wrench, Posture = Kneel() };
        // Slowly one way, quickly back.
        var turn = t * 0.9f % 1;
        var ratchet = turn < 0.7f ? turn / 0.7f : 1 - (turn - 0.7f) / 0.3f;
        (m.Posture.Lean, m.Posture.Nod, m.Posture.LeftArm, m.Posture.LeftIn) = (0.25f, 0.15f, 1.35f, 0.3f);
        if (at < 4.5f) (m.Posture.RightArm, m.Posture.RightIn, m.Posture.Grip) = (1.05f + ratchet * 0.5f, 0.3f, ratchet * 0.9f - 0.4f);
        else
        {
            (m.Right, m.Effect, m.Reach) = (Prop.Torch, Effect.Sparks, 0.36f);
            (m.Posture.RightArm, m.Posture.RightIn) = (1.35f, 0.35f);
        }
        return m;
    }

    /// <summary>Each machine asks for something different.</summary>
    private static Motion Machine(float t, string? station)
    {
        switch (station)
        {
            case "smelter":
            {
                // Poking the furnace from a safe distance.
                var push = Mathf.Sin(t * 1.7f);
                return new Motion
                {
                    Right = Prop.Shovel, Effect = push > 0.4f ? Effect.Sparks : Effect.None, Reach = 0.8f,
                    Posture = new Posture { Lean = 0.18f + push * 0.14f, Turn = 0.1f, RightArm = 1.05f + push * 0.2f, RightIn = 0.35f, LeftArm = 1.2f + push * 0.2f, LeftIn = 0.65f, RightLeg = -0.3f, LeftLeg = 0.3f, Shift = new Vector3(0, -0.03f, 0), Grip = -0.1f },
                };
            }
            case "bio_vat":
            {
                // Stirring round and round.
                var (x, y) = (Mathf.Cos(t * 1.8f), Mathf.Sin(t * 1.8f));
                return new Motion
                {
                    Right = Prop.Probe, Posture = new Posture { Lean = 0.2f + y * 0.06f, Turn = x * 0.12f, Nod = 0.25f, RightArm = 1.1f + y * 0.2f, RightIn = 0.35f + x * 0.25f, LeftArm = 1.15f + y * 0.2f, LeftIn = 0.6f - x * 0.25f, Grip = 0.75f },
                };
            }
            case "weapons_machine":
                return (int)(t / 6) % 2 == 0 ? Hammer(t * 0.9f) : Machine(t, "");
            case null when t % 12 > 6: // Out in the open: cutting scrap.
                return Weld(t);
        }
        var at = t % 9;
        if (at < 4.5f)
        {
            // A lever, up and down.
            var pull = 0.5f - 0.5f * Mathf.Cos(t * 2.4f);
            return new Motion { Right = station == "spares_machine" ? Prop.Wrench : Prop.None, Posture = new Posture { Lean = 0.05f + pull * 0.22f, Turn = -pull * 0.15f, RightArm = 1.95f - pull * 1.0f, RightIn = 0.1f, LeftArm = 0.9f, LeftIn = 0.3f, Nod = 0.1f } };
        }
        // And the buttons, one hand after the other.
        var press = Mathf.Sin(t * 7);
        return new Motion { Posture = new Posture { Lean = 0.12f, Nod = 0.3f, Look = Mathf.Sin(t * 0.8f) * 0.3f, RightArm = 1.2f + press * 0.14f, RightIn = 0.15f, LeftArm = 1.2f - press * 0.14f, LeftIn = 0.15f } };
    }

    // ---- Botanists ----

    /// <summary>First they water, then they work the soil with their hands.</summary>
    private static Motion Garden(float t)
    {
        if (t % 12 < 6)
        {
            var side = Mathf.Sin(t * 0.9f);
            return new Motion
            {
                Right = Prop.WateringCan, Effect = Effect.Water, Reach = 0.56f,
                Posture = new Posture { Lean = 0.16f, Turn = side * 0.4f, Nod = 0.28f, RightArm = 1.2f + Mathf.Sin(t * 1.7f) * 0.06f, RightIn = 0.2f, LeftArm = 0.3f, Grip = 0.35f },
            };
        }
        var pick = Mathf.Sin(t * 3.1f);
        var m = new Motion { Posture = Kneel(0.1f) };
        (m.Posture.Lean, m.Posture.Nod, m.Posture.Turn) = (0.4f, 0.3f, Mathf.Sin(t * 0.8f) * 0.3f);
        (m.Posture.RightArm, m.Posture.LeftArm, m.Posture.RightIn, m.Posture.LeftIn) = (1.25f + pick * 0.35f, 1.25f - pick * 0.35f, 0.2f, 0.2f);
        return m;
    }

    // ---- Medics ----

    /// <summary>A look at the flask against the light, and a few drops more.</summary>
    private static Motion Laboratory(float t)
    {
        var at = t % 8;
        if (at < 3.4f)
        {
            var shake = Mathf.Sin(t * 11) * 0.06f;
            return new Motion { Right = Prop.Flask, Posture = new Posture { Lean = -0.04f, Nod = -0.12f, Look = -0.12f, RightArm = 1.95f + shake, RightIn = 0.35f + shake, LeftArm = 0.35f, LeftIn = 0.2f, Grip = -0.35f } };
        }
        var drop = Mathf.Max(0, Mathf.Sin(t * 3.4f));
        return new Motion
        {
            Right = Prop.Dropper, Left = Prop.Flask,
            Posture = new Posture { Lean = 0.18f, Nod = 0.35f, RightArm = 1.45f - drop * 0.12f, RightIn = 0.5f, LeftArm = 1.05f, LeftIn = 0.45f, Grip = 0.9f },
        };
    }

    /// <summary>Leaning over the patient: a bandage and an injection.</summary>
    private static Motion Nurse(float t)
    {
        var at = t % 8;
        if (at < 5)
        {
            var (x, y) = (Mathf.Cos(t * 3.2f), Mathf.Sin(t * 3.2f));
            return new Motion { Left = Prop.None, Posture = new Posture { Lean = 0.5f, Nod = 0.2f, RightArm = 1.0f + y * 0.22f, RightIn = 0.25f + x * 0.25f, LeftArm = 0.95f - y * 0.22f, LeftIn = 0.25f - x * 0.25f, RightLeg = -0.15f, LeftLeg = 0.2f } };
        }
        var press = Mathf.SmoothStep(0, 1, (at - 5) / 2.4f);
        return new Motion { Right = Prop.Dropper, Left = Prop.Kit, Posture = new Posture { Lean = 0.42f + press * 0.08f, Nod = 0.25f, RightArm = 1.2f - press * 0.15f, RightIn = 0.3f, LeftArm = 0.35f, RightLeg = -0.15f, LeftLeg = 0.2f } };
    }

    // ---- Guards ----

    /// <summary>At a terminal they watch the cameras and talk on the radio; at a post, they stand guard.</summary>
    private static Motion Guard(float t, bool raid, bool atTerminal)
    {
        var at = t % 11;
        if (atTerminal && !raid)
        {
            if (at > 7.5f)
                return new Motion { Left = Prop.Radio, Back = Prop.SlungRifle, Posture = new Posture { Look = -0.2f, Nod = 0.05f + Mathf.Sin(t * 5) * 0.03f, LeftArm = 2.35f, LeftIn = 0.75f, RightArm = 0.1f } };
            var press = Mathf.Sin(t * 6);
            return new Motion { Back = Prop.SlungRifle, Posture = new Posture { Lean = 0.1f, Nod = 0.12f, Look = Mathf.Sin(t * 0.7f) * 0.5f, RightArm = 1.15f + press * 0.08f, RightIn = 0.15f, LeftArm = 1.15f - press * 0.08f, LeftIn = 0.15f } };
        }
        // Scanning from side to side, faster if they know that someone is out there.
        var look = Mathf.Sin(t * (raid ? 1.5f : 0.55f));
        return new Motion
        {
            Chest = Prop.Rifle,
            Posture = new Posture { Look = look * 0.6f, Turn = look * (raid ? 0.5f : 0.2f), Lean = raid ? 0.18f : 0, RightArm = 0.62f, RightIn = 0.5f, LeftArm = 1.15f, LeftIn = 0.55f, RightLeg = raid ? -0.35f : -0.04f, LeftLeg = raid ? 0.35f : 0.04f, Shift = new Vector3(0, raid ? -0.04f : 0, 0) },
        };
    }

    // ---- Pieces ----

    /// <summary>One knee on the ground. The higher, the less they bend.</summary>
    private static Posture Kneel(float higher = 0) => new() { Shift = new Vector3(0, -0.3f * (1 - higher), 0), LeftLeg = 1.12f * (1 - higher * 0.5f), RightLeg = -1.12f * (1 - higher * 0.5f) };

    /// <summary>0 at both ends of the interval and 1 in its middle.</summary>
    private static float Bump(float at, float from, float to) => at <= from || at >= to ? 0 : Mathf.Sin((at - from) / (to - from) * Pi);

    /// <summary>The particles of a tool whose end is at a point, moving away from it.</summary>
    public static void Emit(Figures figures, Effect effect, Transform3D hand, float reach, float t, float ground)
    {
        var tip = hand * new Vector3(0, -reach, 0);
        var way = (hand.Basis * Vector3.Down).Normalized();
        switch (effect)
        {
            case Effect.Spray:
                for (var i = 0; i < 14; i++)
                {
                    var age = Age(t, 1.7f, i, 14);
                    var at = tip + (way + Scatter(i, t, 1.7f, 14) * 0.24f) * age * 1.5f + Vector3.Down * age * age * 0.7f;
                    figures.Speck(at with { Y = Mathf.Max(at.Y, ground) }, 0.05f + age * 0.16f, new Color(0.86f, 0.95f, 1, 0.6f * (1 - age)));
                }
                break;
            case Effect.Foam:
                for (var i = 0; i < 6; i++)
                {
                    var age = Age(t, 0.9f, i, 6);
                    var s = Scatter(i, t, 0.9f, 6);
                    figures.Speck(new Vector3(tip.X + s.X * 0.3f, ground + 0.03f + age * 0.05f, tip.Z + s.Z * 0.3f), 0.13f * (1 - age * 0.6f), new Color(0.97f, 0.99f, 1, 0.85f * (1 - age)));
                }
                break;
            case Effect.Sparks:
                var flash = 0.6f + 0.4f * Mathf.Sin(t * 47);
                figures.Speck(tip, 0.1f + 0.05f * flash, new Color(1, 0.95f, 0.75f, 0.9f * flash));
                for (var i = 0; i < 10; i++)
                {
                    var age = Age(t, 2.4f, i, 10);
                    var at = tip + (Scatter(i, t, 2.4f, 10) + Vector3.Up * 0.7f) * age * 0.75f + Vector3.Down * age * age * 1.1f;
                    figures.Speck(at with { Y = Mathf.Max(at.Y, ground) }, 0.045f, new Color(1, 0.86f - age * 0.4f, 0.4f - age * 0.3f, 1 - age * age));
                }
                break;
            case Effect.Dust:
                for (var i = 0; i < 7; i++)
                {
                    var age = Age(t, 1.1f, i, 7);
                    var s = Scatter(i, t, 1.1f, 7);
                    figures.Speck(new Vector3(tip.X, Mathf.Max(ground, tip.Y - 0.1f), tip.Z) + s * age * 0.5f + Vector3.Up * age * 0.25f, 0.07f + age * 0.14f, new Color(0.62f, 0.54f, 0.42f, 0.6f * (1 - age)));
                }
                break;
            case Effect.Water:
                for (var i = 0; i < 9; i++)
                {
                    var age = Age(t, 1.9f, i, 9);
                    var at = tip + (way * 0.4f + Scatter(i, t, 1.9f, 9) * 0.14f) * age + Vector3.Down * age * age * 1.2f;
                    figures.Speck(at with { Y = Mathf.Max(at.Y, ground) }, 0.045f, new Color(0.45f, 0.75f, 0.95f, 0.9f * (1 - age * 0.5f)));
                }
                break;
            case Effect.Pulse:
                for (var i = 0; i < 2; i++)
                {
                    var age = Age(t, 0.75f, i, 2);
                    figures.Ring(new Vector3(tip.X, ground + 0.04f, tip.Z), 0.12f + age * 0.85f, new Color(1, 0.72f, 0.3f, 0.75f * (1 - age)));
                }
                break;
        }
    }

    /// <summary>From 0 to 1 over the life of one of several particles, which start one after another.</summary>
    private static float Age(float t, float rate, int i, int of) => Mathf.PosMod(t * rate + i / (float)of, 1);

    /// <summary>A direction that is different in each life of the particle.</summary>
    private static Vector3 Scatter(int i, float t, float rate, int of)
    {
        var life = Mathf.FloorToInt(t * rate + i / (float)of) * 31 + i;
        return new Vector3(Space.Hash(life, 11) * 2 - 1, Space.Hash(life, 13) * 2 - 1, Space.Hash(life, 17) * 2 - 1);
    }
}
