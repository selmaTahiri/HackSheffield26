using Godot;
using System;

/// <summary>
/// A person in the crowd. A controller (NpcAI, ImpostorAI or PlayerController) writes the intent;
/// this class moves the body with the same speeds for everyone.
///
/// Impostors (UsesEnergy) have an energy bar that drains over time. A can of energy drink refills it.
/// At 0 they fall asleep for 3 seconds and SNORE - which alerts the hunter.
/// Darted people fall asleep for the rest of the round.
///
/// It also measures how "natural" the movement looks. NPCs move erratically: abrupt turns,
/// random sprints, slow/fast changes. Anyone who moves too smoothly, too steadily or with
/// an obvious goal stands out. The AI hunter only sees this value - never who is who.
/// </summary>
public partial class PersonBody : CharacterBody3D
{
    public const float WalkSpeed = 1.7f;
    public const float SprintSpeed = 5.2f;
    public const float Gravity = 15f;
    public const float MaxEnergy = 100f;

    // ---- Intent, written by the controller ----
    /// <summary>Direction to move. Its length (0..1) is the pace: 0.5 = slow stroll, 1 = normal walk.</summary>
    public Vector3 MoveIntent;
    public bool WantsSprint;

    // ---- Identity (used by the Game for win/lose, never by the AI hunter) ----
    public bool IsPlayer;
    public bool IsImpostor;
    public ulong Seed;

    // ---- Networking (LAN) ----
    /// <summary>Index in Game.AllPeople - identical on every computer.</summary>
    public int NetIndex;
    /// <summary>Which computer controls this person (1 = the host).</summary>
    public long OwnerPeer = 1;
    /// <summary>Controlled by another computer: just follow the positions it sends.</summary>
    public bool IsPuppet;

    // ---- Energy (impostors only) ----
    public bool UsesEnergy;
    public float Energy = MaxEnergy;
    [Export] public float DrainWalking = 2.2f;     // per second
    [Export] public float DrainSprinting = 6.5f;
    [Export] public float DrainIdle = 1.4f;
    [Export] public float SleepSeconds = 3f;
    [Export] public float EnergyAfterNap = 25f;
    [Export] public float SleepHighlightSeconds = 1f; // red flash through walls when an impostor dozes off

    // ---- State ----
    public bool IsAsleep { get; private set; }
    /// <summary>Darted: asleep until the end of the round.</summary>
    public bool IsOut { get; private set; }
    public float HorizontalSpeed { get; private set; }
    public float Unnaturalness { get; private set; }
    public float ScopedFor { get; private set; }
    public PersonModel Model { get; private set; }

    public event Action<PersonBody> Darted;

    private float _sleepTimer;
    private CollisionShape3D _shape;
    private Vector3 _netPos;
    private float _netYaw;
    private float _netSpeed;
    private bool _hasNetState;
    private float _remoteSnoreTimer;

    // Reveal (after drinking): glow through walls + "!" + light beam
    private float _revealTime;
    private StandardMaterial3D _revealMat;
    private Node3D _revealMarker;
    private Label3D _revealMark;
    private float _sleepFlashTime;
    private StandardMaterial3D _sleepFlashMat;
    private AudioStreamPlayer3D _snorePlayer;

    // behaviour tracking
    private Vector3 _lastDir = Vector3.Forward;
    private float _sinceAbruptTurn;
    private int _paceCategory;
    private float _sincePaceChange;
    private float _stillTime;
    private float _metricTimer;
    private float _cachedNearest;
    private double _lastScopedAt;

    public override void _Ready()
    {
        AddToGroup("people");
        CollisionLayer = Layers.People;
        CollisionMask = Layers.World | Layers.People | Layers.Hunter;
        FloorSnapLength = 0.3f;

        _shape = new CollisionShape3D
        {
            Shape = new CapsuleShape3D { Radius = 0.3f, Height = 1.8f },
        };
        AddChild(_shape);
        SetLyingShape(false);

        Model = new PersonModel();
        AddChild(Model);
        Model.Build(new RandomNumberGenerator { Seed = Seed });
    }

    public override void _PhysicsProcess(double delta)
    {
        float d = (float)delta;
        UpdateReveal(d);
        if (IsPuppet)
        {
            PuppetProcess(d);
            return;
        }
        Vector3 v = Velocity;
        v.Y = IsOnFloor() ? 0f : v.Y - Gravity * d;

        if (IsAsleep)
        {
            v.X = Mathf.MoveToward(v.X, 0f, 12f * d);
            v.Z = Mathf.MoveToward(v.Z, 0f, 12f * d);
            Velocity = v;
            MoveAndSlide();
            HorizontalSpeed = 0f;
            Model.Speed = 0f;
            UpdateSleep(d);
            return;
        }

        Vector3 intent = new Vector3(MoveIntent.X, 0f, MoveIntent.Z);
        if (intent.LengthSquared() > 1f)
            intent = intent.Normalized();

        float speed = WantsSprint && intent.LengthSquared() > 0.01f
            ? SprintSpeed
            : WalkSpeed * intent.Length();
        Vector3 dir = intent.LengthSquared() > 0.0001f ? intent.Normalized() : Vector3.Zero;

        // People can change direction almost instantly, so velocity follows quickly
        Vector3 horizontal = new Vector3(v.X, 0f, v.Z);
        horizontal = horizontal.MoveToward(dir * speed, 22f * d);
        Velocity = new Vector3(horizontal.X, v.Y, horizontal.Z);
        MoveAndSlide();

        HorizontalSpeed = new Vector3(Velocity.X, 0f, Velocity.Z).Length();

        // Face the way we move (fast turn)
        if (HorizontalSpeed > 0.2f)
        {
            float targetYaw = Mathf.Atan2(-Velocity.X, -Velocity.Z);
            float diff = Mathf.AngleDifference(Rotation.Y, targetYaw);
            Rotation = new Vector3(0f, Rotation.Y + Mathf.Clamp(diff, -14f * d, 14f * d), 0f);
        }

        Model.Speed = HorizontalSpeed;

        if (Game.Instance.Now - _lastScopedAt > 0.15)
            ScopedFor = 0f;

        UpdateEnergy(d);
        UpdateNaturalness(d, dir);
    }

    // ---------------------------------------------------------------- energy & sleep

    private void UpdateEnergy(float d)
    {
        if (!UsesEnergy || !Game.Instance.IsPlaying)
            return;

        float drain = HorizontalSpeed > 3f ? DrainSprinting : HorizontalSpeed > 0.2f ? DrainWalking : DrainIdle;
        Energy = Mathf.Max(0f, Energy - drain * d);
        if (Energy <= 0f)
            FallAsleep(SleepSeconds, snore: true);
    }

    public void AddEnergy(float amount)
    {
        Energy = Mathf.Min(MaxEnergy, Energy + amount);
        Model.PlayDrink();
    }

    private void FallAsleep(float seconds, bool snore)
    {
        IsAsleep = true;
        _sleepTimer = seconds;
        Model.Asleep = true;
        MoveIntent = Vector3.Zero;
        SetLyingShape(true);

        if (snore)
        {
            StartSnore(volumeDb: 6f);
            FlashAsleep(SleepHighlightSeconds);
            Game.Instance.OnSnore(this);
        }
    }

    private void StartSnore(float volumeDb)
    {
        StopSnore();
        _snorePlayer = new AudioStreamPlayer3D
        {
            Stream = Sfx.Snore,
            VolumeDb = volumeDb,
            UnitSize = 14f,
            MaxDistance = 160f,
            Position = new Vector3(0f, 0.4f, 0f),
        };
        AddChild(_snorePlayer);
        _snorePlayer.Play();
    }

    private void StopSnore()
    {
        if (_snorePlayer != null && IsInstanceValid(_snorePlayer))
            _snorePlayer.QueueFree();
        _snorePlayer = null;
    }

    /// <summary>Standing: upright capsule. Asleep: capsule lying along the body, so darts and sight still hit it.</summary>
    private void SetLyingShape(bool lying)
    {
        _shape.Rotation = lying ? new Vector3(Mathf.Pi / 2f, 0f, 0f) : Vector3.Zero;
        _shape.Position = lying ? new Vector3(0f, 0.3f, 0.05f) : new Vector3(0f, 0.9f, 0f);
    }

    private void UpdateSleep(float d)
    {
        // Keep snoring for the whole nap (the recording is shorter than the nap)
        if (_snorePlayer != null && !_snorePlayer.Playing && !IsOut)
            _snorePlayer.Play();

        if (IsOut)
            return;

        _sleepTimer -= d;
        if (_sleepTimer <= 0f)
        {
            IsAsleep = false;
            Model.Asleep = false;
            Energy = EnergyAfterNap;
            StopSnore();
            SetLyingShape(false);
        }
    }

    /// <summary>Hit by a tranquiliser dart: asleep until the end of the round.</summary>
    public void Dart()
    {
        if (IsOut)
            return;
        IsOut = true;
        IsAsleep = true;
        Model.Asleep = true;
        MoveIntent = Vector3.Zero;
        SetLyingShape(true);
        StopSnore();
        // Snoring is only for impostors (the "players"). Darted innocent NPCs sleep silently.
        if (IsImpostor)
            Sfx.PlayAt(this, Sfx.Snore, GlobalPosition + Vector3.Up * 0.4f, volumeDb: -10f, unitSize: 5f, maxDistance: 40f);
        Darted?.Invoke(this);
    }

    // ---------------------------------------------------------------- behaviour measurement

    private void UpdateNaturalness(float d, Vector3 dir)
    {
        var game = Game.Instance;
        float u = 0f;

        _metricTimer -= d;
        if (_metricTimer <= 0f)
        {
            _metricTimer = 0.3f;
            _cachedNearest = game.NearestPersonDistance(this);
        }

        bool moving = HorizontalSpeed > 0.25f;

        // 1. Direction: NPCs turn abruptly every few seconds. Steady straight lines stand out.
        if (moving && dir != Vector3.Zero)
        {
            if (Mathf.RadToDeg(_lastDir.AngleTo(dir)) > 50f)
                _sinceAbruptTurn = 0f;
            _lastDir = dir;
            _sinceAbruptTurn += d;
            if (_sinceAbruptTurn > 6f)
                u += 0.9f;
        }

        // 2. Pace: NPCs keep switching between stopping, strolling, walking and sprinting.
        int pace = !moving ? 0 : HorizontalSpeed < WalkSpeed * 0.75f ? 1 : HorizontalSpeed < 3f ? 2 : 3;
        if (pace != _paceCategory)
        {
            _paceCategory = pace;
            _sincePaceChange = 0f;
        }
        _sincePaceChange += d;
        if (_sincePaceChange > 9f)
            u += 0.5f;

        // 3. Standing still for too long
        _stillTime = moving ? 0f : _stillTime + d;
        if (_stillTime > 9f)
            u += 0.4f;

        // 4. Alone, far from the crowd
        if (_cachedNearest > 10f)
            u += 0.3f;

        // 5. Walking toward the hunter
        if (game.HunterNode != null)
        {
            Vector3 toHunter = game.HunterNode.GlobalPosition - GlobalPosition;
            toHunter.Y = 0f;
            float dist = toHunter.Length();
            if (dist < 10f && moving && dir.Dot(toHunter / dist) > 0.6f)
                u += 0.6f;
        }

        Unnaturalness = Mathf.Lerp(Unnaturalness, u, 1f - Mathf.Exp(-3f * d));
    }

    // ---------------------------------------------------------------- reveal

    /// <summary>True while this person is highlighted after drinking an energy drink.</summary>
    public bool IsRevealed => _revealTime > 0f;
    public float RevealTimeLeft => _revealTime;

    /// <summary>
    /// Like the deer eating a mushroom in Oh Deer: for a few seconds this person glows yellow
    /// through trees and bushes, with a big "!" and a beam of light above them.
    /// </summary>
    public void Reveal(float seconds)
    {
        _revealTime = seconds;

        _revealMat ??= new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            NoDepthTest = true,                         // visible through everything
            AlbedoColor = new Color(1f, 0.85f, 0.1f, 0.55f),
        };
        SetOverlay(Model, _revealMat);

        if (_revealMarker == null)
        {
            _revealMarker = new Node3D();
            AddChild(_revealMarker);

            _revealMark = new Label3D
            {
                Text = "!",
                FontSize = 220,
                OutlineSize = 40,
                Modulate = new Color(1f, 0.85f, 0.1f),
                OutlineModulate = new Color(0.25f, 0.1f, 0f),
                Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
                NoDepthTest = true,
                Position = new Vector3(0f, 2.7f, 0f),
            };
            _revealMarker.AddChild(_revealMark);

            _revealMarker.AddChild(new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = 0.05f, BottomRadius = 0.22f, Height = 16f, RadialSegments = 10, Rings = 1 },
                MaterialOverride = new StandardMaterial3D
                {
                    ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                    Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                    NoDepthTest = true,
                    AlbedoColor = new Color(1f, 0.85f, 0.1f, 0.3f),
                },
                Position = new Vector3(0f, 8f, 0f),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            });
        }
        _revealMarker.Visible = true;
    }

    /// <summary>
    /// An impostor dozed off from lack of energy: their sleeping body flashes red through trees
    /// and bushes for a moment, giving the hunter a direction to go with the snoring.
    /// </summary>
    public void FlashAsleep(float seconds)
    {
        _sleepFlashTime = seconds;
        _sleepFlashMat ??= new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            NoDepthTest = true,
            AlbedoColor = new Color(1f, 0.1f, 0.08f, 0.65f),
        };
        SetOverlay(Model, _sleepFlashMat);
    }

    private void UpdateReveal(float d)
    {
        if (_sleepFlashTime > 0f)
        {
            _sleepFlashTime -= d;
            if (_sleepFlashTime <= 0f)
                SetOverlay(Model, _revealTime > 0f ? _revealMat : null);
        }

        if (_revealTime <= 0f)
            return;
        _revealTime -= d;
        if (_revealTime <= 0f)
        {
            SetOverlay(Model, _sleepFlashTime > 0f ? _sleepFlashMat : null);
            _revealMarker.Visible = false;
            return;
        }
        // Pulse, and bob the "!"
        float t = (float)Game.Instance.Now;
        _revealMat.AlbedoColor = new Color(1f, 0.85f, 0.1f, 0.35f + 0.25f * Mathf.Sin(t * 8f));
        _revealMark.Position = new Vector3(0f, 2.7f + 0.12f * Mathf.Sin(t * 5f), 0f);
    }

    private static void SetOverlay(Node node, Material material)
    {
        foreach (Node child in node.GetChildren())
        {
            if (child is MeshInstance3D mi)
                mi.MaterialOverlay = material;
            SetOverlay(child, material);
        }
    }

    // ---------------------------------------------------------------- networking

    /// <summary>Flags sent over the network: 1 = asleep, 2 = darted.</summary>
    public int NetFlags => (IsAsleep ? 1 : 0) | (IsOut ? 2 : 0);

    /// <summary>State received from the computer that controls this person.</summary>
    public void ApplyNetState(Vector3 position, float yaw, float speed, int flags)
    {
        _netPos = position;
        _netYaw = yaw;
        _netSpeed = speed;
        if (!_hasNetState)
        {
            _hasNetState = true;
            GlobalPosition = position;
        }

        bool asleep = (flags & 1) != 0;
        if ((flags & 2) != 0 && !IsOut)
        {
            IsOut = true;
            asleep = true;
        }
        if (asleep != IsAsleep && !(IsOut && !asleep))
        {
            IsAsleep = asleep;
            Model.Asleep = asleep;
            SetLyingShape(asleep);
        }
    }

    private void PuppetProcess(float d)
    {
        if (!_hasNetState)
            return;
        float k = 1f - Mathf.Exp(-14f * d);
        GlobalPosition = GlobalPosition.DistanceTo(_netPos) > 3f ? _netPos : GlobalPosition.Lerp(_netPos, k);
        Rotation = new Vector3(0f, Mathf.LerpAngle(Rotation.Y, _netYaw, k), 0f);
        HorizontalSpeed = _netSpeed;
        Model.Speed = IsAsleep ? 0f : _netSpeed;

        if (_remoteSnoreTimer > 0f)
        {
            _remoteSnoreTimer -= d;
            if (_snorePlayer != null && !_snorePlayer.Playing && _remoteSnoreTimer > 0f)
                _snorePlayer.Play();
            if (_remoteSnoreTimer <= 0f)
                StopSnore();
        }
    }

    /// <summary>Another computer says this person ran out of energy: play the loud snore here too.</summary>
    public void PlayRemoteSnore()
    {
        StartSnore(volumeDb: 6f);
        FlashAsleep(SleepHighlightSeconds);
        _remoteSnoreTimer = SleepSeconds;
    }

    /// <summary>Called by the hunter player each frame the scope is on this person.</summary>
    public void NotifyScoped(float delta)
    {
        ScopedFor += delta;
        _lastScopedAt = Game.Instance.Now;
    }
}
