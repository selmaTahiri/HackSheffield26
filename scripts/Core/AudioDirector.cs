using Godot;
using System.Collections.Generic;

/// <summary>
/// Music and the "danger" voice lines.
///  - Background music (assets/audio/music.ogg) loops forever.
///  - Danger voices: the closer the player is to the hunter, the louder a voice clip plays
///    (a random one from assets/audio/voices). It fades out as the player gets further away,
///    and the music gets a bit quieter while a voice is audible.
///    Impostor mode: distance between you and the hunter.
///    Hunter mode  : distance between you (the hunter) and the nearest awake impostor - a hot/cold hint.
///                   Set HunterModeHint to false to turn that off.
/// Drop extra .ogg / .wav / .mp3 files into assets/audio/voices and they are picked up automatically.
/// </summary>
public partial class AudioDirector : Node
{
    [Export] public float MusicVolumeDb = -8f;
    [Export] public float MusicDuckDb = 10f;       // how much the music drops when a voice is at full volume
    [Export] public float VoiceVolumeDb = 2f;      // voice volume when the player is right next to the hunter
    [Export] public float NearDistance = 3f;       // full volume at this distance or closer
    [Export] public float FarDistance = 16f;       // silent at this distance or further
    [Export] public bool HunterModeHint = true;

    private const string MusicPath = "res://assets/audio/music.ogg";
    private const string VoicesDir = "res://assets/audio/voices";

    private AudioStreamPlayer _music;
    private AudioStreamPlayer _voice;
    private readonly List<AudioStream> _voices = new();
    private readonly RandomNumberGenerator _rng = new();
    private int _lastVoice = -1;
    private float _closeness;      // 0 = far, 1 = right next to the hunter (smoothed)
    private float _gap;

    public override void _Ready()
    {
        _rng.Randomize();

        _music = new AudioStreamPlayer { VolumeDb = MusicVolumeDb };
        if (ResourceLoader.Exists(MusicPath))
            _music.Stream = GD.Load<AudioStream>(MusicPath);
        AddChild(_music);
        _music.Finished += () => _music.Play(); // loop
        if (_music.Stream != null)
            _music.Play();

        _voice = new AudioStreamPlayer { VolumeDb = -80f };
        AddChild(_voice);
        _voice.Finished += () => _gap = _rng.RandfRange(0.4f, 1.2f);

        LoadVoices();
    }

    private void LoadVoices()
    {
        if (!DirAccess.DirExistsAbsolute(VoicesDir))
            return;
        var seen = new HashSet<string>();
        foreach (string file in DirAccess.GetFilesAt(VoicesDir))
        {
            // In exported games the files are listed as "name.ogg.import"
            string name = file.EndsWith(".import") ? file.Substring(0, file.Length - ".import".Length) : file;
            string ext = name.GetExtension().ToLower();
            if ((ext != "ogg" && ext != "wav" && ext != "mp3") || !seen.Add(name))
                continue;
            var stream = GD.Load<AudioStream>($"{VoicesDir}/{name}");
            if (stream != null)
                _voices.Add(stream);
        }
    }

    public override void _Process(double delta)
    {
        float d = (float)delta;
        float? dist = Game.Instance?.DangerDistance(HunterModeHint);

        float target = 0f;
        if (dist.HasValue)
            target = 1f - Mathf.Clamp((dist.Value - NearDistance) / (FarDistance - NearDistance), 0f, 1f);
        _closeness = Mathf.Lerp(_closeness, target, 1f - Mathf.Exp(-5f * d));

        // Voice: start a clip when we come into range, keep chaining clips while in range
        _gap -= d;
        if (_closeness > 0.02f && !_voice.Playing && _gap <= 0f && _voices.Count > 0)
            PlayNextVoice();
        else if (_closeness <= 0.01f && _voice.Playing)
            _voice.Stop();

        // Loudness follows a curve so it ramps up sharply when she's really close
        float amp = _closeness * _closeness;
        _voice.VolumeDb = amp > 0.0001f ? VoiceVolumeDb + Mathf.LinearToDb(amp) : -80f;
        _music.VolumeDb = MusicVolumeDb - MusicDuckDb * _closeness;
    }

    private void PlayNextVoice()
    {
        int index = _rng.RandiRange(0, _voices.Count - 1);
        if (_voices.Count > 1 && index == _lastVoice)
            index = (index + 1) % _voices.Count;
        _lastVoice = index;
        _voice.Stream = _voices[index];
        _voice.Play();
    }
}
