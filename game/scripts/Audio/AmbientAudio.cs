using Godot;
using ZonaCero.Sim.Colony;

namespace ZonaCero.Game.Audio;

/// <summary>Quiet synthesised background: a low breeze that follows the wind when it rains, soft rain, the rotor of the helicopters and, for a few seconds, the siren of the alarm. No clicks.</summary>
public sealed partial class AmbientAudio : Node
{
    private const float MixRate = 22050;

    // Only sound: it does not influence the game, so it needs no seed.
    private readonly RandomNumberGenerator _random = new();
    private AudioStreamPlayer _player = null!;
    private AudioStreamGenerator _stream = null!;
    private AudioStreamGeneratorPlayback _playback = null!;
    private float _windLevel, _rainLevel, _rotorLevel, _time;
    // Memory of the filters, one per ear.
    private Vector2 _breeze, _breezeSlow, _drops, _dropsSlow, _blades, _bladesSlow;

    private AlarmLevel _siren;
    private float _sirenLeft, _sirenTime, _sirenPhase, _sirenLevel;

    /// <summary>The siren of an alarm or, for None, the two notes that lift it. Then it is quiet: the screen keeps telling.</summary>
    public void Sound(AlarmLevel level) => (_siren, _sirenLeft, _sirenTime) = (level, level == AlarmLevel.None ? 1.1f : 6.5f, 0);

    /// <summary>Each level can be told apart by its rhythm.</summary>
    private float SirenNote() => _siren switch
    {
        AlarmLevel.Yellow => _sirenTime % 1.3f < 0.65f ? 440 : 554,
        AlarmLevel.Orange => _sirenTime % 0.6f < 0.3f ? 523 : 392,
        AlarmLevel.Red => 465 - 155 * Mathf.Cos(_sirenTime * Mathf.Tau / 2.4f),
        _ => _sirenTime < 0.5f ? 523 : 392,
    };

    /// <summary>0 to 1.</summary>
    public float Wind { get; set; }
    public bool Rain { get; set; }
    /// <summary>Distant helicopter, 0 to 1.</summary>
    public float Rotor { get; set; }

    public override void _Ready()
    {
        _stream = new AudioStreamGenerator { MixRate = MixRate, BufferLength = 0.15f };
        _player = new AudioStreamPlayer { Stream = _stream, Bus = Settings.AmbientBus };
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
        _stream.Dispose();
    }

    public override void _Process(double delta)
    {
        var count = _playback.GetFramesAvailable();
        if (count <= 0) return;
        var frames = new Vector2[count];
        for (var i = 0; i < count; i++)
        {
            _time += 1 / MixRate;
            // Everything changes slowly: nothing starts or stops abruptly.
            _windLevel += (Wind - _windLevel) * 0.00002f;
            _rainLevel += ((Rain ? 1 : 0) - _rainLevel) * 0.00003f;
            var noise = new Vector2(_random.Randf() * 2 - 1, _random.Randf() * 2 - 1);

            // Two low-pass filters in a row leave only the deep part of the noise.
            var gust = 0.75f + 0.25f * Mathf.Sin(_time * 0.5f) * Mathf.Sin(_time * 0.17f);
            _breeze += (noise - _breeze) * 0.045f;
            _breezeSlow += (_breeze - _breezeSlow) * 0.035f;
            _drops += (noise - _drops) * 0.35f;
            _dropsSlow += (_drops - _dropsSlow) * 0.06f;

            // The blades: the same deep noise coming and going eleven times per second.
            _rotorLevel += (Rotor - _rotorLevel) * 0.0001f;
            _blades += (noise - _blades) * 0.06f;
            _bladesSlow += (_blades - _bladesSlow) * 0.05f;
            var beat = 0.5f + 0.5f * Mathf.Sin(_time * Mathf.Tau * 11);
            var rotor = _bladesSlow * (0.5f + 2.6f * beat * beat) + Vector2.One * (0.02f * beat * Mathf.Sin(_time * Mathf.Tau * 58));

            // Round, like a loudspeaker in the distance.
            _sirenLevel += ((_sirenLeft > 0 ? 1 : 0) - _sirenLevel) * 0.0006f;
            var siren = 0f;
            if (_sirenLevel > 0.001f)
            {
                _sirenLeft -= 1 / MixRate;
                _sirenTime += 1 / MixRate;
                _sirenPhase = (_sirenPhase + SirenNote() / MixRate) % 1;
                siren = (Mathf.Sin(_sirenPhase * Mathf.Tau) + 0.25f * Mathf.Sin(_sirenPhase * 2 * Mathf.Tau)) * 0.16f * _sirenLevel;
            }

            frames[i] = Vector2.One * siren + _breezeSlow * ((0.5f + 1.6f * _windLevel) * gust) + (_drops - _dropsSlow) * (0.09f * _rainLevel) + rotor * (0.9f * _rotorLevel);
        }
        _playback.PushBuffer(frames);
    }
}
