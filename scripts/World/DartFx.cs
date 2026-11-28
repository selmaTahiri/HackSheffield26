using Godot;

/// <summary>A tranquiliser dart flying from the gun to where it hit, then sticking there for a moment.</summary>
public partial class DartFx : Node3D
{
    public Vector3 From;
    public Vector3 To;
    public float Speed = 90f;

    private float _t;
    private float _travel;
    private float _stuck = 1.5f;

    public override void _Ready()
    {
        TopLevel = true;
        var body = MeshUtil.Mat(new Color(0.75f, 0.75f, 0.78f), 0.3f);
        var fluff = MeshUtil.Glow(new Color(1f, 0.2f, 0.45f), 1.2f);
        // Built along -Z so LookAt points it at the target
        MeshUtil.Box(this, new Vector3(0.015f, 0.015f, 0.12f), new Vector3(0f, 0f, -0.02f), body);
        MeshUtil.Box(this, new Vector3(0.035f, 0.035f, 0.04f), new Vector3(0f, 0f, 0.05f), fluff);

        _travel = Mathf.Max(0.02f, From.DistanceTo(To) / Speed);
        GlobalPosition = From;
        if (From.DistanceSquaredTo(To) > 0.001f)
            LookAt(To, Vector3.Up);
    }

    public override void _Process(double delta)
    {
        float d = (float)delta;
        if (_t < _travel)
        {
            _t += d;
            GlobalPosition = From.Lerp(To, Mathf.Clamp(_t / _travel, 0f, 1f));
            return;
        }
        _stuck -= d;
        if (_stuck <= 0f)
            QueueFree();
    }
}
