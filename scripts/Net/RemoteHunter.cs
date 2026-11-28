using Godot;

/// <summary>
/// How the hunter looks on the impostors' screens in a LAN game: the businesswoman model,
/// moved smoothly to the positions the hunter's computer sends. She raises her rifle when aiming.
/// </summary>
public partial class RemoteHunter : CharacterBody3D
{
    private HunterModel _model;
    private Vector3 _netPos;
    private float _netYaw;
    private bool _hasState;

    public bool Aiming { get; private set; }

    public override void _Ready()
    {
        AddToGroup("hunter");
        CollisionLayer = Layers.Hunter;
        CollisionMask = 0;
        AddChild(new CollisionShape3D
        {
            Shape = new CapsuleShape3D { Radius = 0.33f, Height = 1.95f },
            Position = new Vector3(0f, 0.975f, 0f),
        });
        _model = new HunterModel();
        AddChild(_model);
        _netPos = GlobalPosition;
    }

    public void ApplyNetState(Vector3 position, float yaw, bool aiming)
    {
        _netPos = position;
        _netYaw = yaw;
        Aiming = aiming;
        if (!_hasState)
        {
            _hasState = true;
            GlobalPosition = position;
            Rotation = new Vector3(0f, yaw, 0f);
        }
    }

    public override void _PhysicsProcess(double delta)
    {
        float d = (float)delta;
        Vector3 before = GlobalPosition;
        GlobalPosition = before.DistanceTo(_netPos) > 4f
            ? _netPos
            : before.Lerp(_netPos, 1f - Mathf.Exp(-14f * d));
        Rotation = new Vector3(0f, Mathf.LerpAngle(Rotation.Y, _netYaw, 1f - Mathf.Exp(-14f * d)), 0f);

        Vector3 moved = GlobalPosition - before;
        moved.Y = 0f;
        _model.Speed = Mathf.Lerp(_model.Speed, moved.Length() / Mathf.Max(d, 0.001f), 0.3f);
        _model.Aiming = Aiming;
    }
}
