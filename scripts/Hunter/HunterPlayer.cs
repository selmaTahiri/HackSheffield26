using Godot;

/// <summary>
/// First-person hunter for Hunter mode, with a tranquiliser rifle.
/// Mouse to look, WASD to walk, Shift to sprint, right click to aim through the scope, left click to fire a dart.
/// </summary>
public partial class HunterPlayer : CharacterBody3D
{
    [Export] public float WalkSpeed = 2.4f;
    [Export] public float SprintSpeed = 5.4f;
    [Export] public float Sensitivity = 0.0025f;
    [Export] public float ShotCooldown = 3f;   // seconds between two darts

    public bool Scoped { get; private set; }
    /// <summary>Seconds until the next dart can be fired (0 = ready).</summary>
    public float ReloadLeft => Mathf.Max(0f, _cooldown);
    /// <summary>The person currently under the crosshair while scoped (null if none).</summary>
    public PersonBody ScopedTarget { get; private set; }
    public float Pitch => _pitch;

    public Camera3D Camera { get; private set; }
    private Node3D _rifle;
    private float _pitch;
    private float _cooldown;
    private float _recoil;
    private bool _wantShoot;
    private float _bob;
    private const float NormalFov = 72f;
    private const float ScopeFov = 18f;

    public override void _Ready()
    {
        AddToGroup("hunter");
        CollisionLayer = Layers.Hunter;
        CollisionMask = Layers.World | Layers.People;

        AddChild(new CollisionShape3D
        {
            Shape = new CapsuleShape3D { Radius = 0.33f, Height = 1.8f },
            Position = new Vector3(0f, 0.9f, 0f),
        });

        Camera = new Camera3D { Position = new Vector3(0f, 1.7f, 0f), Fov = NormalFov, Far = 400f };
        AddChild(Camera);
        Camera.Current = true;

        // Tranquiliser rifle in view, held in a suit sleeve
        _rifle = MeshUtil.Pivot(Camera, new Vector3(0.22f, -0.22f, -0.45f));
        var metal = MeshUtil.Mat(new Color(0.25f, 0.27f, 0.28f), 0.4f);
        var grip = MeshUtil.Mat(new Color(0.08f, 0.08f, 0.08f));
        var tranq = MeshUtil.Glow(new Color(1f, 0.75f, 0.05f), 0.4f);
        var sleeve = MeshUtil.Mat(new Color(0.16f, 0.16f, 0.18f));
        var cuff = MeshUtil.Mat(new Color(0.92f, 0.92f, 0.9f));
        var hand = MeshUtil.Mat(new Color(0.86f, 0.8f, 0.76f));
        var dart = MeshUtil.Glow(new Color(1f, 0.2f, 0.4f), 0.8f);

        MeshUtil.Box(_rifle, new Vector3(0.05f, 0.06f, 0.75f), new Vector3(0f, 0f, -0.2f), metal);
        MeshUtil.Box(_rifle, new Vector3(0.07f, 0.12f, 0.32f), new Vector3(0f, -0.04f, 0.2f), grip);
        MeshUtil.Cylinder(_rifle, 0.032f, 0.032f, 0.28f, new Vector3(0f, -0.05f, -0.15f), tranq, 8)
            .Rotation = new Vector3(Mathf.Pi / 2f, 0f, 0f);
        MeshUtil.Cylinder(_rifle, 0.028f, 0.028f, 0.26f, new Vector3(0f, 0.07f, -0.05f), grip, 8)
            .Rotation = new Vector3(Mathf.Pi / 2f, 0f, 0f);
        MeshUtil.Box(_rifle, new Vector3(0.015f, 0.015f, 0.06f), new Vector3(0f, 0f, -0.6f), dart);     // loaded dart tip
        MeshUtil.Box(_rifle, new Vector3(0.1f, 0.1f, 0.35f), new Vector3(0.02f, -0.1f, 0.35f), sleeve); // arm
        MeshUtil.Box(_rifle, new Vector3(0.105f, 0.105f, 0.03f), new Vector3(0.02f, -0.1f, 0.16f), cuff);
        MeshUtil.Box(_rifle, new Vector3(0.08f, 0.07f, 0.09f), new Vector3(0.01f, -0.09f, 0.11f), hand);
    }

    public override void _Input(InputEvent e)
    {
        if (e is InputEventMouseMotion m && Input.MouseMode == Input.MouseModeEnum.Captured)
        {
            float sens = Sensitivity * (Scoped ? 0.25f : 1f);
            RotateY(-m.Relative.X * sens);
            _pitch = Mathf.Clamp(_pitch - m.Relative.Y * sens, -1.4f, 1.4f);
        }
    }

    public override void _Process(double delta)
    {
        float d = (float)delta;
        bool captured = Input.MouseMode == Input.MouseModeEnum.Captured;
        bool playing = Game.Instance.IsPlaying;

        Scoped = playing && captured && Input.IsActionPressed("aim");
        Camera.Fov = Mathf.Lerp(Camera.Fov, Scoped ? ScopeFov : NormalFov, 1f - Mathf.Exp(-14f * d));
        _rifle.Visible = !Scoped;

        _cooldown -= d;
        if (playing && captured && Game.Instance.CanShoot && Input.IsActionJustPressed("shoot")
            && _cooldown <= 0f)
            _wantShoot = true;

        _recoil = Mathf.MoveToward(_recoil, 0f, d * 0.5f);
        Camera.Rotation = new Vector3(_pitch + _recoil, 0f, 0f);

        // Weapon bob while walking / sprinting
        float speed = new Vector2(Velocity.X, Velocity.Z).Length();
        _bob += d * speed * 2.2f;
        _rifle.Position = new Vector3(0.22f + Mathf.Sin(_bob) * 0.01f * speed, -0.22f - Mathf.Abs(Mathf.Cos(_bob)) * 0.008f * speed, -0.45f);
    }

    public override void _PhysicsProcess(double delta)
    {
        float d = (float)delta;
        Vector3 v = Velocity;

        Vector2 input = Game.Instance.IsPlaying
            ? Input.GetVector("move_left", "move_right", "move_forward", "move_back")
            : Vector2.Zero;
        bool sprinting = Input.IsActionPressed("sprint") && !Scoped;
        float speed = Scoped ? WalkSpeed * 0.5f : sprinting ? SprintSpeed : WalkSpeed;
        Vector3 dir = GlobalBasis * new Vector3(input.X, 0f, input.Y);
        dir.Y = 0f;
        if (dir.LengthSquared() > 1f)
            dir = dir.Normalized();

        v.X = dir.X * speed;
        v.Z = dir.Z * speed;
        v.Y = IsOnFloor() ? 0f : v.Y - 15f * d;
        Velocity = v;
        MoveAndSlide();

        var space = GetWorld3D().DirectSpaceState;
        Vector3 from = Camera.GlobalPosition;
        Vector3 forward = -Camera.GlobalBasis.Z;
        var exclude = new Godot.Collections.Array<Rid> { GetRid() };

        // Let impostors notice the scope pointed at them
        ScopedTarget = null;
        if (Scoped)
        {
            var look = PhysicsRayQueryParameters3D.Create(from, from + forward * 120f, Layers.World | Layers.People, exclude);
            var seen = space.IntersectRay(look);
            if (seen.Count > 0 && seen["collider"].AsGodotObject() is PersonBody watched)
            {
                ScopedTarget = watched;
                watched.NotifyScoped(d);
            }
        }

        if (_wantShoot)
        {
            _wantShoot = false;
            _cooldown = ShotCooldown;
            _recoil = 0.035f;

            Vector3 end = from + forward * 200f;
            PersonBody victim = null;
            var shot = PhysicsRayQueryParameters3D.Create(from, end, Layers.World | Layers.People, exclude);
            var hit = space.IntersectRay(shot);
            if (hit.Count > 0)
            {
                end = hit["position"].AsVector3();
                if (hit["collider"].AsGodotObject() is PersonBody p && !p.IsOut)
                    victim = p;
            }
            Vector3 muzzle = Scoped ? from + forward * 0.5f + Vector3.Down * 0.1f : _rifle.GlobalPosition + forward * 0.7f;
            Game.Instance.HunterFired(muzzle, end, victim);
        }
    }
}
