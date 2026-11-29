using Godot;

/// <summary>
/// Appears where an impostor drank an energy drink (like the mushrooms in Oh Deer), through trees and bushes.
/// Depending on the settings it stays on the spot where they drank, or follows the drinker for a while.
/// A glowing yellow silhouette, a ring on the ground, a beam of light and a big "!".
/// </summary>
public partial class DrinkBeacon : Node3D
{
    public float Seconds = 2f;
    /// <summary>If set, the beacon follows this person (settings: "Follows the drinker").</summary>
    public PersonBody Follow;
    public float TimeLeft { get; private set; }

    private StandardMaterial3D _ghostMat;
    private StandardMaterial3D _beamMat;
    private StandardMaterial3D _ringMat;
    private Label3D _mark;

    private static readonly Color Yellow = new(1f, 0.85f, 0.1f);

    public override void _Ready()
    {
        TimeLeft = Seconds;

        _ghostMat = SeeThrough(0.45f);
        _beamMat = SeeThrough(0.3f);
        _ringMat = SeeThrough(0.7f);

        // Person-shaped glow where the drinker stood
        AddChild(new MeshInstance3D
        {
            Mesh = new CapsuleMesh { Radius = 0.3f, Height = 1.8f, RadialSegments = 12, Rings = 4 },
            MaterialOverride = _ghostMat,
            Position = new Vector3(0f, 0.9f, 0f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });
        AddChild(new MeshInstance3D
        {
            Mesh = new TorusMesh { InnerRadius = 0.55f, OuterRadius = 0.72f, Rings = 24, RingSegments = 6 },
            MaterialOverride = _ringMat,
            Position = new Vector3(0f, 0.05f, 0f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });
        AddChild(new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 0.05f, BottomRadius = 0.22f, Height = 16f, RadialSegments = 10, Rings = 1 },
            MaterialOverride = _beamMat,
            Position = new Vector3(0f, 8f, 0f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });
        _mark = new Label3D
        {
            Text = "!",
            FontSize = 220,
            OutlineSize = 40,
            Modulate = Yellow,
            OutlineModulate = new Color(0.25f, 0.1f, 0f),
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            NoDepthTest = true,
            Position = new Vector3(0f, 2.7f, 0f),
        };
        AddChild(_mark);
    }

    private static StandardMaterial3D SeeThrough(float alpha) => new()
    {
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
        Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
        NoDepthTest = true, // visible through everything
        AlbedoColor = new Color(Yellow, alpha),
    };

    public override void _Process(double delta)
    {
        float d = (float)delta;
        if (Follow != null && IsInstanceValid(Follow))
            GlobalPosition = new Vector3(Follow.GlobalPosition.X, 0f, Follow.GlobalPosition.Z);
        TimeLeft -= d;
        if (TimeLeft <= 0f)
        {
            QueueFree();
            return;
        }

        // Pulse, and fade out during the last half second
        float t = Seconds - TimeLeft;
        float fade = Mathf.Clamp(TimeLeft / 0.5f, 0f, 1f);
        float pulse = 0.75f + 0.25f * Mathf.Sin(t * 10f);
        _ghostMat.AlbedoColor = new Color(Yellow, 0.45f * pulse * fade);
        _beamMat.AlbedoColor = new Color(Yellow, 0.3f * fade);
        _ringMat.AlbedoColor = new Color(Yellow, 0.7f * pulse * fade);
        _mark.Modulate = new Color(Yellow, fade);
        _mark.Position = new Vector3(0f, 2.7f + 0.12f * Mathf.Sin(t * 5f), 0f);
    }
}
