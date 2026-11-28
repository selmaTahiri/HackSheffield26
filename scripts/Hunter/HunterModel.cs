using Godot;

/// <summary>
/// The hunter: a tall, severe older woman with short white hair, glasses and a charcoal
/// business suit, carrying a tranquiliser rifle. Pale skin, sharp brows and faint red eyes
/// behind the lenses make her unsettling. Faces -Z.
/// </summary>
public partial class HunterModel : Node3D
{
    public float Speed;

    /// <summary>Show her as a glowing silhouette through trees, bushes and people.</summary>
    [Export] public bool XRayHighlight = true;
    [Export] public Color HighlightColor = new(1f, 0.12f, 0.08f);
    public bool Aiming;

    private Node3D _root, _torso, _legL, _legR, _armPivot, _head;
    private float _phase;
    private float _headTwitch;
    private RandomNumberGenerator _rng = new();

    public Node3D Muzzle { get; private set; }

    public override void _Ready()
    {
        _rng.Randomize();

        var suit = MeshUtil.Mat(new Color(0.16f, 0.16f, 0.18f), 0.7f);
        var lapel = MeshUtil.Mat(new Color(0.09f, 0.09f, 0.1f), 0.5f);
        var shirt = MeshUtil.Mat(new Color(0.92f, 0.92f, 0.9f));
        var skin = MeshUtil.Mat(new Color(0.86f, 0.8f, 0.76f));          // pale
        var hair = MeshUtil.Mat(new Color(0.96f, 0.96f, 0.95f), 0.6f);   // white
        var tights = MeshUtil.Mat(new Color(0.12f, 0.11f, 0.11f));
        var heels = MeshUtil.Mat(new Color(0.03f, 0.03f, 0.03f), 0.3f);
        var frame = MeshUtil.Mat(new Color(0.05f, 0.05f, 0.05f), 0.3f);
        var lens = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.7f, 0.85f, 0.9f, 0.35f),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            Metallic = 0.8f,
            Roughness = 0.05f,
        };
        var eyes = MeshUtil.Glow(new Color(0.9f, 0.08f, 0.05f), 2.2f);   // faint red glint
        var lips = MeshUtil.Mat(new Color(0.35f, 0.05f, 0.08f));
        var brows = MeshUtil.Mat(new Color(0.55f, 0.55f, 0.55f));
        var gold = MeshUtil.Mat(new Color(0.85f, 0.65f, 0.2f), 0.3f);
        var gunMetal = MeshUtil.Mat(new Color(0.25f, 0.27f, 0.28f), 0.4f);
        var gunGrip = MeshUtil.Mat(new Color(0.08f, 0.08f, 0.08f));
        var tranq = MeshUtil.Glow(new Color(1f, 0.75f, 0.05f), 0.4f);     // yellow tranquiliser parts

        _root = MeshUtil.Pivot(this, Vector3.Zero);

        // Legs in dark tights + heels (under a pencil skirt)
        _legL = MeshUtil.Pivot(_root, new Vector3(-0.1f, 0.95f, 0f));
        MeshUtil.Box(_legL, new Vector3(0.13f, 0.9f, 0.15f), new Vector3(0f, -0.45f, 0f), tights);
        MeshUtil.Box(_legL, new Vector3(0.12f, 0.07f, 0.24f), new Vector3(0f, -0.9f, -0.05f), heels);
        MeshUtil.Box(_legL, new Vector3(0.03f, 0.1f, 0.03f), new Vector3(0f, -0.86f, 0.06f), heels);
        _legR = MeshUtil.Pivot(_root, new Vector3(0.1f, 0.95f, 0f));
        MeshUtil.Box(_legR, new Vector3(0.13f, 0.9f, 0.15f), new Vector3(0f, -0.45f, 0f), tights);
        MeshUtil.Box(_legR, new Vector3(0.12f, 0.07f, 0.24f), new Vector3(0f, -0.9f, -0.05f), heels);
        MeshUtil.Box(_legR, new Vector3(0.03f, 0.1f, 0.03f), new Vector3(0f, -0.86f, 0.06f), heels);

        // Pencil skirt
        MeshUtil.Box(_root, new Vector3(0.4f, 0.48f, 0.26f), new Vector3(0f, 0.72f, 0f), suit);

        // Torso: jacket with square shoulders
        _torso = MeshUtil.Pivot(_root, new Vector3(0f, 0.95f, 0f));
        MeshUtil.Box(_torso, new Vector3(0.44f, 0.62f, 0.26f), new Vector3(0f, 0.32f, 0f), suit);
        MeshUtil.Box(_torso, new Vector3(0.56f, 0.12f, 0.28f), new Vector3(0f, 0.6f, 0f), suit);         // shoulder pads
        MeshUtil.Box(_torso, new Vector3(0.12f, 0.24f, 0.02f), new Vector3(0f, 0.5f, -0.132f), shirt);    // shirt V
        var lapelL = MeshUtil.Box(_torso, new Vector3(0.07f, 0.32f, 0.02f), new Vector3(-0.08f, 0.45f, -0.135f), lapel);
        lapelL.Rotation = new Vector3(0f, 0f, -0.35f);
        var lapelR = MeshUtil.Box(_torso, new Vector3(0.07f, 0.32f, 0.02f), new Vector3(0.08f, 0.45f, -0.135f), lapel);
        lapelR.Rotation = new Vector3(0f, 0f, 0.35f);
        MeshUtil.Box(_torso, new Vector3(0.04f, 0.04f, 0.02f), new Vector3(-0.15f, 0.48f, -0.137f), gold); // brooch
        MeshUtil.Box(_torso, new Vector3(0.03f, 0.03f, 0.02f), new Vector3(0f, 0.18f, -0.135f), lapel);    // buttons
        MeshUtil.Box(_torso, new Vector3(0.03f, 0.03f, 0.02f), new Vector3(0f, 0.06f, -0.135f), lapel);

        // Head: long face, sharp brows, glasses, red glint behind the lenses
        _head = MeshUtil.Pivot(_torso, new Vector3(0f, 0.68f, 0f));
        MeshUtil.Box(_head, new Vector3(0.1f, 0.1f, 0.1f), new Vector3(0f, 0.02f, 0f), skin);             // neck
        MeshUtil.Box(_head, new Vector3(0.22f, 0.3f, 0.24f), new Vector3(0f, 0.2f, 0f), skin);
        MeshUtil.Box(_head, new Vector3(0.04f, 0.08f, 0.05f), new Vector3(0f, 0.18f, -0.13f), skin);      // sharp nose
        MeshUtil.Box(_head, new Vector3(0.09f, 0.015f, 0.01f), new Vector3(0f, 0.09f, -0.122f), lips);    // thin lips
        MeshUtil.Box(_head, new Vector3(0.035f, 0.025f, 0.01f), new Vector3(-0.055f, 0.235f, -0.121f), eyes);
        MeshUtil.Box(_head, new Vector3(0.035f, 0.025f, 0.01f), new Vector3(0.055f, 0.235f, -0.121f), eyes);
        var browL = MeshUtil.Box(_head, new Vector3(0.07f, 0.015f, 0.015f), new Vector3(-0.055f, 0.285f, -0.122f), brows);
        browL.Rotation = new Vector3(0f, 0f, -0.35f);  // angled down toward the nose = angry
        var browR = MeshUtil.Box(_head, new Vector3(0.07f, 0.015f, 0.015f), new Vector3(0.055f, 0.285f, -0.122f), brows);
        browR.Rotation = new Vector3(0f, 0f, 0.35f);

        // Glasses
        foreach (float side in new[] { -1f, 1f })
        {
            MeshUtil.Box(_head, new Vector3(0.08f, 0.055f, 0.01f), new Vector3(0.055f * side, 0.235f, -0.13f), lens);
            MeshUtil.Box(_head, new Vector3(0.085f, 0.01f, 0.012f), new Vector3(0.055f * side, 0.265f, -0.131f), frame);
            MeshUtil.Box(_head, new Vector3(0.085f, 0.01f, 0.012f), new Vector3(0.055f * side, 0.205f, -0.131f), frame);
            MeshUtil.Box(_head, new Vector3(0.01f, 0.01f, 0.24f), new Vector3(0.11f * side, 0.25f, -0.01f), frame); // arms
        }
        MeshUtil.Box(_head, new Vector3(0.03f, 0.01f, 0.012f), new Vector3(0f, 0.24f, -0.131f), frame);         // bridge

        // Short white hair (pixie cut)
        MeshUtil.Box(_head, new Vector3(0.25f, 0.08f, 0.27f), new Vector3(0f, 0.37f, 0.01f), hair);
        MeshUtil.Box(_head, new Vector3(0.25f, 0.2f, 0.06f), new Vector3(0f, 0.27f, 0.12f), hair);
        MeshUtil.Box(_head, new Vector3(0.03f, 0.12f, 0.16f), new Vector3(-0.125f, 0.3f, 0.04f), hair);
        MeshUtil.Box(_head, new Vector3(0.03f, 0.12f, 0.16f), new Vector3(0.125f, 0.3f, 0.04f), hair);
        var fringe = MeshUtil.Box(_head, new Vector3(0.2f, 0.05f, 0.04f), new Vector3(0.02f, 0.335f, -0.115f), hair);
        fringe.Rotation = new Vector3(0f, 0f, -0.12f);

        // Arms + tranquiliser rifle (lowered when walking, raised when aiming)
        _armPivot = MeshUtil.Pivot(_torso, new Vector3(0f, 0.55f, 0f));
        MeshUtil.Box(_armPivot, new Vector3(0.11f, 0.11f, 0.5f), new Vector3(-0.22f, -0.05f, -0.22f), suit);
        MeshUtil.Box(_armPivot, new Vector3(0.11f, 0.11f, 0.55f), new Vector3(0.2f, -0.05f, -0.28f), suit);
        MeshUtil.Box(_armPivot, new Vector3(0.08f, 0.07f, 0.08f), new Vector3(-0.2f, -0.03f, -0.5f), skin);
        MeshUtil.Box(_armPivot, new Vector3(0.08f, 0.07f, 0.08f), new Vector3(0.14f, -0.06f, -0.1f), skin);
        MeshUtil.Box(_armPivot, new Vector3(0.06f, 0.07f, 0.85f), new Vector3(0.1f, 0.03f, -0.55f), gunMetal);  // barrel
        MeshUtil.Box(_armPivot, new Vector3(0.08f, 0.15f, 0.32f), new Vector3(0.1f, -0.04f, -0.05f), gunGrip);  // stock
        MeshUtil.Cylinder(_armPivot, 0.035f, 0.035f, 0.3f, new Vector3(0.1f, -0.03f, -0.42f), tranq, 8)
            .Rotation = new Vector3(Mathf.Pi / 2f, 0f, 0f);                                                     // CO2 tube
        MeshUtil.Cylinder(_armPivot, 0.025f, 0.025f, 0.22f, new Vector3(0.1f, 0.1f, -0.35f), gunGrip, 8)
            .Rotation = new Vector3(Mathf.Pi / 2f, 0f, 0f);                                                     // scope
        Muzzle = MeshUtil.Pivot(_armPivot, new Vector3(0.1f, 0.03f, -1.0f));

        if (XRayHighlight)
            ApplyXRay(this);
    }

    /// <summary>
    /// Godot's built-in stencil "X-ray" mode: wherever something hides her, her silhouette
    /// is drawn on top in HighlightColor, so the impostors always know where she is.
    /// </summary>
    private void ApplyXRay(Node node)
    {
        foreach (Node child in node.GetChildren())
        {
            if (child is MeshInstance3D mi && mi.MaterialOverride is StandardMaterial3D mat
                && mat.Transparency == BaseMaterial3D.TransparencyEnum.Disabled)
            {
                mat.StencilMode = BaseMaterial3D.StencilModeEnum.Xray;
                mat.StencilColor = HighlightColor;
            }
            ApplyXRay(child);
        }
    }

    public override void _Process(double delta)
    {
        float d = (float)delta;
        float sprint = Mathf.Clamp((Speed - 2.4f) / 2f, 0f, 1f);
        _phase += d * Mathf.Lerp(Speed * 4f, Speed * 2.2f + 4f, sprint);
        float swing = Mathf.Sin(_phase) * Mathf.Clamp(Speed / 2f, 0f, 1f) * Mathf.Lerp(0.4f, 0.8f, sprint);
        _legL.Rotation = new Vector3(swing, 0f, 0f);
        _legR.Rotation = new Vector3(-swing, 0f, 0f);
        _torso.Rotation = new Vector3(-0.2f * sprint, 0f, 0f);
        _root.Position = new Vector3(0f, Mathf.Abs(Mathf.Sin(_phase)) * 0.03f, 0f);

        float armTarget = Aiming ? 0f : 0.75f; // rifle pointing down when walking
        float x = Mathf.Lerp(_armPivot.Rotation.X, -armTarget, 1f - Mathf.Exp(-8f * d));
        _armPivot.Rotation = new Vector3(x, 0f, 0f);

        // Creepy little head twitches while she watches
        _headTwitch -= d;
        if (_headTwitch <= 0f)
        {
            _headTwitch = _rng.RandfRange(1.5f, 4f);
            _head.Rotation = Aiming ? Vector3.Zero : new Vector3(0f, _rng.RandfRange(-0.5f, 0.5f), _rng.RandfRange(-0.12f, 0.12f));
        }
    }
}
