using Godot;

/// <summary>
/// Sounds. The snore comes from assets/audio/snoring.ogg (your recording).
/// The dart shot and the can "crack" are generated in code, so no other files are needed.
/// </summary>
public static class Sfx
{
    private static AudioStreamWav _dart;
    private static AudioStreamWav _canOpen;
    private static AudioStream _snore;
    private static AudioStreamWav _ping;

    public static AudioStreamWav DartShot => _dart ??= MakeDart();
    public static AudioStreamWav CanOpen => _canOpen ??= MakeCanOpen();
    /// <summary>Alert the hunter hears when an impostor drinks (two quick bell tones).</summary>
    public static AudioStreamWav Ping => _ping ??= MakePing();

    /// <summary>Your snoring recording (falls back to a generated snore if the file is missing).</summary>
    public static AudioStream Snore
    {
        get
        {
            if (_snore == null)
            {
                _snore = ResourceLoader.Exists("res://assets/audio/snoring.ogg")
                    ? GD.Load<AudioStream>("res://assets/audio/snoring.ogg")
                    : null;
                _snore ??= MakeFallbackSnore();
            }
            return _snore;
        }
    }

    // ---------------------------------------------------------------- playback

    public static AudioStreamPlayer3D PlayAt(Node parent, AudioStream stream, Vector3 position,
        float volumeDb = 0f, float unitSize = 10f, float maxDistance = 120f)
    {
        var player = new AudioStreamPlayer3D
        {
            Stream = stream,
            UnitSize = unitSize,
            MaxDistance = maxDistance,
            VolumeDb = volumeDb,
        };
        parent.AddChild(player);
        player.GlobalPosition = position;
        player.Finished += player.QueueFree;
        player.Play();
        return player;
    }

    /// <summary>Plays a sound that isn't positioned in 3D (UI / alerts).</summary>
    public static void PlayUi(Node parent, AudioStream stream, float volumeDb = 0f)
    {
        var player = new AudioStreamPlayer { Stream = stream, VolumeDb = volumeDb };
        parent.AddChild(player);
        player.Finished += player.QueueFree;
        player.Play();
    }

    // ---------------------------------------------------------------- generated sounds

    private static AudioStreamWav MakePing()
    {
        return Build(0.7f, (t, noise, state) =>
        {
            float f1 = Mathf.Sin(Mathf.Tau * 988f * t) * Mathf.Exp(-t * 9f);
            float t2 = Mathf.Max(0f, t - 0.13f);
            float f2 = t >= 0.13f ? Mathf.Sin(Mathf.Tau * 1318f * t2) * Mathf.Exp(-t2 * 7f) : 0f;
            return (f1 + f2) * 0.45f;
        });
    }

    private static AudioStreamWav MakeDart()
    {
        // Short compressed-air "pfft"
        return Build(0.35f, (t, noise, state) =>
        {
            state[0] += (noise - state[0]) * 0.5f; // light filtering
            float hiss = (noise - state[0]) * Mathf.Exp(-t * 18f);
            float pop = Mathf.Sin(Mathf.Tau * 180f * t) * Mathf.Exp(-t * 60f);
            return hiss * 0.9f + pop * 0.5f;
        });
    }

    private static AudioStreamWav MakeCanOpen()
    {
        // "Tssk" of a can opening + a little metallic ping
        return Build(0.4f, (t, noise, state) =>
        {
            float crack = noise * Mathf.Exp(-t * 90f);
            float fizz = noise * 0.35f * Mathf.Exp(-t * 9f);
            float ping = Mathf.Sin(Mathf.Tau * 2300f * t) * 0.25f * Mathf.Exp(-t * 25f);
            return crack + fizz + ping;
        });
    }

    private static AudioStreamWav MakeFallbackSnore()
    {
        return Build(2f, (t, noise, state) =>
        {
            float breath = Mathf.Max(0f, Mathf.Sin(Mathf.Pi * t / 1.2f));
            state[0] += (noise - state[0]) * 0.05f;
            float rumble = Mathf.Sin(Mathf.Tau * 40f * t) * (0.6f + 0.4f * Mathf.Sin(Mathf.Tau * 23f * t));
            return (rumble * 0.6f + state[0] * 2f) * breath * (t < 1.2f ? 1f : 0f);
        });
    }

    private delegate float SampleFunc(float t, float noise, float[] state);

    private static AudioStreamWav Build(float seconds, SampleFunc func)
    {
        const int rate = 22050;
        int count = (int)(rate * seconds);
        var data = new byte[count * 2];
        var rng = new RandomNumberGenerator { Seed = 99 };
        var state = new float[4];
        for (int i = 0; i < count; i++)
        {
            float t = i / (float)rate;
            float s = Mathf.Clamp(func(t, rng.RandfRange(-1f, 1f), state), -1f, 1f);
            short v = (short)(s * 30000f);
            data[i * 2] = (byte)(v & 0xFF);
            data[i * 2 + 1] = (byte)((v >> 8) & 0xFF);
        }
        return new AudioStreamWav
        {
            Format = AudioStreamWav.FormatEnum.Format16Bits,
            MixRate = rate,
            Stereo = false,
            Data = data,
        };
    }
}
