using Godot;

namespace ZonaCero.Game.Audio;

/// <summary>Synthesised Geiger counter: random clicks whose average rate depends on the dose.</summary>
public sealed partial class GeigerAudio : Node
{
    private const float MixRate = 22050;
    private const double MaxClicksPerSecond = 55;

    // Only sound: it does not influence the game, so it needs no seed.
    private readonly RandomNumberGenerator _random = new();
    private AudioStreamPlayer _player = null!;
    private AudioStreamGeneratorPlayback _playback = null!;
    private float _phase, _envelope, _pitch;

    /// <summary>Dose to be heard, in µSv/h. Null = silence.</summary>
    public double? Dose { get; set; }

    public static double ClicksPerSecond(double dose) => Math.Min(MaxClicksPerSecond, 0.4 + 2.2 * Math.Pow(Math.Max(0, dose), 0.8));

    public override void _Ready()
    {
        _player = new AudioStreamPlayer
        {
            Stream = new AudioStreamGenerator { MixRate = MixRate, BufferLength = 0.12f }, Bus = Settings.GeigerBus,
        };
        AddChild(_player);
        _player.Play();
        _playback = (AudioStreamGeneratorPlayback)_player.GetStreamPlayback();
    }

    /// <summary>The engine holds on to a stream that is still playing.</summary>
    public override void _ExitTree()
    {
        _player.Stop();
        _player.Stream = null;
        _playback.Dispose();
    }

    public override void _Process(double delta)
    {
        var count = _playback.GetFramesAvailable();
        if (count <= 0) return;
        var chance = Dose is { } dose ? (float)(ClicksPerSecond(dose) / MixRate) : 0;
        var frames = new Vector2[count];
        for (var i = 0; i < count; i++)
        {
            if (chance > 0 && _random.Randf() < chance)
            {
                _envelope = _random.RandfRange(0.55f, 0.9f);
                _pitch = _random.RandfRange(2300, 3100);
                _phase = 0;
            }
            // A dry tick: a very short ring with some noise.
            var sample = _envelope * (0.7f * Mathf.Sin(_phase) + 0.3f * _random.RandfRange(-1, 1));
            _phase += Mathf.Tau * _pitch / MixRate;
            _envelope *= 0.972f;
            frames[i] = new Vector2(sample, sample) * 0.5f;
        }
        _playback.PushBuffer(frames);
    }
}
