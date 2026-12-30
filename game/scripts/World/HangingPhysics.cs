using Godot;

namespace ZonaCero.Game.World;

/// <summary>
/// A rope or ladder tied by its top: points joined by pieces of fixed length, with weight, air and ground. It moves in
/// steps of <see cref="Step"/>, so that the same moments always give the same picture.
/// </summary>
public sealed class Rope(int pieces)
{
    public const float Step = 1 / 120f;
    private const float Gravity = 12, Drag = 0.9f, Ground = 0.07f;
    private const int Passes = 16;

    private readonly Vector3[] _now = new Vector3[pieces + 1], _before = new Vector3[pieces + 1];

    public int Pieces => pieces;
    public Vector3 this[int i] => _now[i];

    public void Reset(Vector3 top, float length)
    {
        for (var i = 0; i <= pieces; i++) _now[i] = _before[i] = top + Vector3.Down * (length * i / pieces);
    }

    /// <summary>From a straight line, when something lets go of its lower end.</summary>
    public void Reset(Vector3 top, Vector3 end)
    {
        for (var i = 0; i <= pieces; i++) _now[i] = _before[i] = top.Lerp(end, i / (float)pieces);
    }

    public void Advance(Vector3 top, float length, Vector3 push)
    {
        var keep = 1 - Drag * Step;
        for (var i = 1; i <= pieces; i++)
        {
            var speed = (_now[i] - _before[i]) * keep;
            _before[i] = _now[i];
            // The lower part catches more air.
            _now[i] += speed + (Vector3.Down * Gravity + push * i / pieces) * Step * Step;
        }
        _now[0] = _before[0] = top;
        var piece = length / pieces;
        for (var pass = 0; pass < Passes; pass++)
            for (var i = 0; i < pieces; i++)
            {
                var way = _now[i + 1] - _now[i];
                var distance = way.Length();
                if (distance < 1e-5f) continue;
                var pull = way * ((distance - piece) / distance);
                if (i == 0) { _now[1] -= pull; continue; }
                _now[i] += pull * 0.5f;
                _now[i + 1] -= pull * 0.5f;
            }
        for (var i = 1; i <= pieces; i++)
        {
            if (_now[i].Y >= Ground) continue;
            // On the ground it hardly slides.
            _now[i] = _now[i].Lerp(_before[i], 0.7f) with { Y = Ground };
        }
    }

    /// <summary>Point at a distance from the top, measured along the rope, and the way it goes there.</summary>
    public (Vector3 Point, Vector3 Way) At(float share)
    {
        var at = Mathf.Clamp(share, 0, 1) * pieces;
        var i = Math.Min((int)at, pieces - 1);
        return (_now[i].Lerp(_now[i + 1], at - i), (_now[i + 1] - _now[i]).Normalized());
    }
}

/// <summary>A heavy box hanging from a cable: a pendulum that also turns on itself, until it rests on the ground.</summary>
public sealed class HangingLoad(float height)
{
    /// <summary>From the hook to the top of the box.</summary>
    public const float Slings = 1.15f;
    private const float Gravity = 20, Drag = 0.5f;

    private Vector3 _now, _before;
    private float _turn = 0.3f, _turning;

    /// <summary>Of the bottom of the box.</summary>
    public Transform3D Transform { get; private set; }
    /// <summary>0 = in the air, 1 = resting on the ground.</summary>
    public float Resting { get; private set; }
    public Vector3 Hook => Transform * new Vector3(0, height + Slings * (1 - 0.4f * Resting), 0);

    public void Reset(Vector3 belly, float cable)
    {
        (_turn, _turning, Resting) = (0.3f, 0, 0);
        _now = _before = belly + Vector3.Down * (cable + Slings + height / 2);
        Place(belly);
    }

    public void Advance(Vector3 belly, float cable, Vector3 push)
    {
        var speed = (_now - _before) * (1 - Drag * Rope.Step);
        _before = _now;
        _now += speed + (Vector3.Down * Gravity + push) * Rope.Step * Rope.Step;
        // The cable can go slack, but not stretch.
        var way = _now - belly;
        var reach = cable + Slings + height / 2;
        if (way.Length() > reach) _now = belly + way.Normalized() * reach;

        // Wound up by the wind, the cable unwinds slowly.
        _turning += (-_turn * 0.9f - _turning * 0.22f + (push.X - push.Z) * 0.05f) * Rope.Step;
        _turn += _turning * Rope.Step;
        if (_now.Y <= height / 2)
        {
            // Friction stops it, and its flat base straightens it.
            _now = _now.Lerp(_before, 0.35f) with { Y = height / 2 };
            Resting = Mathf.Min(1, Resting + Rope.Step * 2.5f);
            _turning *= 1 - 6 * Rope.Step;
        }
        Place(belly);
    }

    private void Place(Vector3 belly)
    {
        var up = (belly - _now).Normalized().Lerp(Vector3.Up, Resting).Normalized();
        var forward = Vector3.Back.Rotated(Vector3.Up, _turn);
        var right = up.Cross(forward).Normalized();
        var basis = new Basis(right, up, right.Cross(up));
        Transform = new Transform3D(basis, _now - up * (height / 2));
    }
}
