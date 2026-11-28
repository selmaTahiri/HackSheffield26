using Godot;

/// <summary>
/// "Fake player" for Hunter mode. Tries to blend in with the erratic crowd, but like a human player:
///  - is a bit less erratic than real NPCs (turns less often)
///  - when energy gets low, heads straight for the nearest energy drink and picks it up
///  - sometimes waits too long, runs out of energy, falls asleep and SNORES
///  - panics and sprints away when the hunter keeps the scope on it
/// </summary>
public partial class ImpostorAI : NpcAI
{
    private float _drinkThreshold;
    private EnergyDrink _drink;
    private float _nervousCooldown;
    private float _fakeJink;
    private Vector3 _seekCheckPos;
    private float _seekCheckTimer;
    private float _sidestep;

    protected override float AbruptTurnChance => 0.35f;

    public override void _Ready()
    {
        base._Ready();
        PickThreshold();
    }

    private void PickThreshold()
    {
        // Sometimes careless: waits until the bar is nearly empty
        _drinkThreshold = Rng.Randf() < 0.3f ? Rng.RandfRange(4f, 12f) : Rng.RandfRange(22f, 45f);
    }

    protected override bool Think(float d)
    {
        _nervousCooldown -= d;
        if (Body.ScopedFor > 1.4f && _nervousCooldown <= 0f)
        {
            _nervousCooldown = 6f;
            if (Rng.Randf() < 0.55f)
            {
                _drink = null;
                ForceSprint(Rng.RandfRange(1.5f, 3f));
                return false;
            }
        }

        // Need a drink?
        if (Body.Energy < _drinkThreshold)
        {
            if (_drink == null || !_drink.Active)
                _drink = Game.Instance.NearestDrink(Body.GlobalPosition);
            if (_drink != null)
            {
                Vector3 to = _drink.GlobalPosition - Body.GlobalPosition;
                to.Y = 0f;
                if (to.Length() < 1.1f)
                {
                    Game.Instance.TryPickupDrink(Body, _drink);
                    _drink = null;
                    PickThreshold();
                    NextAct();
                    return false;
                }

                // Tries to look casual with the odd fake swerve - but the goal shows
                _fakeJink -= d;
                Vector3 dir = to.Normalized();
                if (_fakeJink < 0f && Rng.Randf() < 0.3f * d)
                    _fakeJink = 0.4f;
                if (_fakeJink > 0f)
                    dir = dir.Rotated(Vector3.Up, 1.1f).Normalized();

                // Blocked by a tree or a rock? Sidestep for a moment.
                _seekCheckTimer += d;
                if (_seekCheckTimer > 1.5f)
                {
                    if (Body.GlobalPosition.DistanceTo(_seekCheckPos) < 0.6f)
                        _sidestep = 1f;
                    _seekCheckPos = Body.GlobalPosition;
                    _seekCheckTimer = 0f;
                }
                _sidestep -= d;
                if (_sidestep > 0f)
                    dir = dir.Rotated(Vector3.Up, Mathf.Pi / 2f).Normalized();

                bool panic = Body.Energy < 12f;
                Steer(dir, 1f, panic);
                return true;
            }
        }
        return false;
    }
}
