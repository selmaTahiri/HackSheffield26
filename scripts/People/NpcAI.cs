using Godot;

/// <summary>
/// Brain of a normal person in the crowd. Add as a child of a PersonBody (named "AI").
/// Deliberately erratic: random bursts of walking at random paces, sudden stops,
/// random sprints, and abrupt changes of direction - while loosely staying with its crowd.
/// </summary>
public partial class NpcAI : Node
{
    protected enum Act { Idle, Walk, Sprint }

    public int CrowdIndex;

    protected PersonBody Body;
    protected RandomNumberGenerator Rng;
    protected Act Current;
    protected float ActTime;
    protected Vector3 Dir = Vector3.Forward;
    protected float Pace = 1f;

    private Vector3 _stuckPos;
    private float _stuckTimer;

    /// <summary>Chance per second of a sudden direction change while moving.</summary>
    protected virtual float AbruptTurnChance => 0.6f;
    protected virtual float SprintChance => 0.18f;

    public override void _Ready()
    {
        Body = GetParent<PersonBody>();
        Rng = new RandomNumberGenerator { Seed = Body.Seed ^ 0xC0FFEEUL };
        NextAct();
        ActTime = Rng.RandfRange(0f, 3f); // start out of sync
    }

    public override void _PhysicsProcess(double delta)
    {
        if (Body.IsAsleep)
        {
            Body.MoveIntent = Vector3.Zero;
            Body.WantsSprint = false;
            return;
        }

        float d = (float)delta;
        if (Think(d))
            return; // a subclass took control this frame

        ActTime -= d;
        if (ActTime <= 0f)
            NextAct();

        if (Current != Act.Idle)
        {
            if (Rng.Randf() < AbruptTurnChance * d)
                Dir = PickDirection();      // sudden turn
            if (Rng.Randf() < 0.25f * d)
                Pace = Rng.RandfRange(0.45f, 1f); // speed up / slow down mid-walk
            CheckStuck(d);
        }

        Steer(Current == Act.Idle ? Vector3.Zero : Dir, Pace, Current == Act.Sprint);
    }

    /// <summary>Override to take over the body. Return true if handled.</summary>
    protected virtual bool Think(float d) => false;

    protected void NextAct()
    {
        float r = Rng.Randf();
        if (r < 0.25f)
        {
            Current = Act.Idle;
            ActTime = Rng.RandfRange(0.8f, 3.5f);
        }
        else if (r < 0.25f + SprintChance)
        {
            Current = Act.Sprint;
            ActTime = Rng.RandfRange(0.7f, 2.5f);
            Dir = PickDirection();
        }
        else
        {
            Current = Act.Walk;
            ActTime = Rng.RandfRange(1f, 4f);
            Pace = Rng.RandfRange(0.45f, 1f);
            Dir = PickDirection();
        }
    }

    protected void ForceSprint(float seconds)
    {
        Current = Act.Sprint;
        ActTime = seconds;
        Dir = PickDirection();
    }

    /// <summary>Random direction, pulled back toward the crowd the further we wander.</summary>
    protected Vector3 PickDirection()
    {
        float angle = Rng.RandfRange(0f, Mathf.Tau);
        Vector3 random = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
        Vector3 toCrowd = Game.Instance.GetCrowdAnchor(CrowdIndex) - Body.GlobalPosition;
        toCrowd.Y = 0f;
        float pull = Mathf.Clamp(toCrowd.Length() / 10f, 0f, 2.5f);
        Vector3 dir = random + (toCrowd.LengthSquared() > 0.01f ? toCrowd.Normalized() * pull : Vector3.Zero);
        return dir.LengthSquared() > 0.001f ? dir.Normalized() : random;
    }

    protected void Steer(Vector3 dir, float pace, bool sprint)
    {
        if (dir == Vector3.Zero)
        {
            Body.MoveIntent = Vector3.Zero;
            Body.WantsSprint = false;
            return;
        }
        Vector3 inward = Game.Instance.InwardPush(Body.GlobalPosition);
        Vector3 final = (dir + Separation() * 0.5f + inward * 1.5f).Normalized();
        Body.MoveIntent = final * pace;
        Body.WantsSprint = sprint;
    }

    private void CheckStuck(float d)
    {
        _stuckTimer += d;
        if (_stuckTimer < 1.5f)
            return;
        if (Body.GlobalPosition.DistanceTo(_stuckPos) < 0.5f)
            Dir = PickDirection();
        _stuckPos = Body.GlobalPosition;
        _stuckTimer = 0f;
    }

    private Vector3 Separation()
    {
        Vector3 push = Vector3.Zero;
        foreach (var other in Game.Instance.AllPeople)
        {
            if (other == Body)
                continue;
            Vector3 diff = Body.GlobalPosition - other.GlobalPosition;
            diff.Y = 0f;
            float dist = diff.Length();
            if (dist > 0.01f && dist < 1.4f)
                push += diff / dist * (1.4f - dist);
        }
        return push;
    }
}
