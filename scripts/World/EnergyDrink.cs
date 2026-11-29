using Godot;

/// <summary>
/// A can of energy drink lying on the ground. Impostors pick it up to refill their energy.
/// Normal people ignore cans - so a can disappearing next to someone is a clue for the hunter.
/// The Game moves picked-up cans to a new random spot after a short delay.
/// </summary>
public partial class EnergyDrink : Node3D
{
    public const float EnergyAmount = PersonBody.MaxEnergy; // a can fills the whole bar

    public bool Active { get; private set; } = true;
    public double RespawnAt;

    private Node3D _can;
    private float _spin;

    private static readonly Color[] Brands =
    {
        new(0.1f, 0.85f, 0.25f), new(0.15f, 0.45f, 1f), new(1f, 0.2f, 0.2f), new(1f, 0.8f, 0.1f),
    };

    public override void _Ready()
    {
        var rng = new RandomNumberGenerator();
        rng.Randomize();
        var color = Brands[rng.RandiRange(0, Brands.Length - 1)];
        var metal = MeshUtil.Mat(new Color(0.8f, 0.8f, 0.82f), 0.3f);
        var paint = MeshUtil.Glow(color, 0.6f);

        // Lying on its side, like a can dropped on the grass
        _can = MeshUtil.Pivot(this, new Vector3(0f, 0.07f, 0f));
        _can.Rotation = new Vector3(0f, 0f, Mathf.Pi / 2f);
        MeshUtil.Cylinder(_can, 0.066f, 0.066f, 0.2f, Vector3.Zero, paint, 12);
        MeshUtil.Cylinder(_can, 0.058f, 0.066f, 0.02f, new Vector3(0f, 0.11f, 0f), metal, 12);
        MeshUtil.Cylinder(_can, 0.066f, 0.058f, 0.02f, new Vector3(0f, -0.11f, 0f), metal, 12);
        MeshUtil.Box(_can, new Vector3(0.135f, 0.05f, 0.135f), new Vector3(0f, 0.02f, 0f), metal); // label band

        // Small light so cans are visible in the grass
        AddChild(new OmniLight3D
        {
            LightColor = color,
            LightEnergy = 0.6f,
            OmniRange = 1.2f,
            Position = new Vector3(0f, 0.3f, 0f),
            ShadowEnabled = false,
        });
    }

    public override void _Process(double delta)
    {
        _spin += (float)delta * 0.5f;
        Rotation = new Vector3(0f, _spin, 0f);
    }

    public void Consume(double respawnAt)
    {
        Active = false;
        Visible = false;
        RespawnAt = respawnAt;
    }

    public void Respawn(Vector3 position)
    {
        Position = position;
        Active = true;
        Visible = true;
    }
}
