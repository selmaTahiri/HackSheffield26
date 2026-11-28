using Godot;

/// <summary>Third-person orbit camera that follows the player. Mouse to look around.</summary>
public partial class CameraRig : Node3D
{
    public Node3D Target;
    public float Sensitivity = 0.003f;

    public float Yaw { get; private set; }
    private float _pitch = -0.25f;

    private SpringArm3D _arm;
    public Camera3D Camera { get; private set; }

    public override void _Ready()
    {
        TopLevel = true;
        _arm = new SpringArm3D
        {
            SpringLength = 3.8f,
            CollisionMask = Layers.World,
            Margin = 0.2f,
        };
        AddChild(_arm);
        Camera = new Camera3D { Fov = 70f, Far = 300f };
        _arm.AddChild(Camera);
        Camera.Current = true;

        if (Target != null)
        {
            Yaw = Target.Rotation.Y;
            GlobalPosition = Target.GlobalPosition + Vector3.Up * 1.6f;
        }
    }

    public override void _Input(InputEvent e)
    {
        if (e is InputEventMouseMotion m && Input.MouseMode == Input.MouseModeEnum.Captured)
        {
            Yaw -= m.Relative.X * Sensitivity;
            _pitch = Mathf.Clamp(_pitch - m.Relative.Y * Sensitivity, -1.2f, 0.35f);
        }
    }

    public override void _Process(double delta)
    {
        if (Target != null && IsInstanceValid(Target))
        {
            Vector3 goal = Target.GlobalPosition + Vector3.Up * 1.6f;
            GlobalPosition = GlobalPosition.Lerp(goal, 1f - Mathf.Exp(-12f * (float)delta));
        }
        Rotation = new Vector3(0f, Yaw, 0f);
        _arm.Rotation = new Vector3(_pitch, 0f, 0f);
    }
}
