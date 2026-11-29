using Godot;
using System.Collections.Generic;

/// <summary>
/// AI hunter for Impostor mode. She patrols, stops to scan the crowd and watches everyone she can see.
/// She cannot tell who the player is. Her clues:
///  - SNORING: anyone falling asleep from lack of energy - she hears it from far away and sprints there
///  - picking up an energy drink in front of her
///  - moving "too normally": no sudden turns, same pace for a long time, standing still too long
/// Suspicion builds up per person. When it is high enough she aims (red laser) and fires a dart.
/// Break line of sight (trees, bushes) and act erratic to make her lose interest.
/// </summary>
public partial class HunterAI : CharacterBody3D
{
    private enum State { Patrol, Scan, Investigate, Hunt, Aim, Recover }

    [Export] public float WalkSpeed = 2.0f;
    [Export] public float SprintSpeed = 4.6f;
    [Export] public float ViewDistance = 35f;
    [Export] public float FieldOfViewDegrees = 110f;
    [Export] public float HearingDistance = 90f;
    [Export] public float LockThreshold = 2.2f;
    [Export] public float InvestigateThreshold = 0.9f;
    [Export] public float AimSeconds = 1.5f;
    [Export] public float MaxShotDistance = 28f;
    [Export] public float ReloadSeconds = 3f;   // time between two darts

    public PersonBody AimTarget => _state == State.Aim ? _target : null;

    private readonly Dictionary<PersonBody, float> _suspicion = new();
    private readonly Dictionary<PersonBody, double> _lastSeen = new();
    private readonly Dictionary<PersonBody, Vector3> _lastKnown = new();

    private HunterModel _model;
    private MeshInstance3D _laser;
    private RandomNumberGenerator _rng;
    private State _state = State.Scan;
    private float _stateTime = 2f;
    private Vector3 _goal;
    private PersonBody _target;
    private float _scanDir = 1f;
    private int _visionCursor;
    private Vector3 _stuckPos;
    private float _stuckTimer;

    public override void _Ready()
    {
        AddToGroup("hunter");
        CollisionLayer = Layers.Hunter;
        CollisionMask = Layers.World | Layers.People;
        _rng = new RandomNumberGenerator();
        _rng.Randomize();

        AddChild(new CollisionShape3D
        {
            Shape = new CapsuleShape3D { Radius = 0.33f, Height = 1.95f },
            Position = new Vector3(0f, 0.975f, 0f),
        });

        _model = new HunterModel();
        AddChild(_model);

        _laser = new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(0.02f, 0.02f, 1f) },
            MaterialOverride = new StandardMaterial3D
            {
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                AlbedoColor = new Color(1f, 0.05f, 0.05f, 0.55f),
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            },
            TopLevel = true,
            Visible = false,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        AddChild(_laser);
    }

    /// <summary>0..1 - how suspicious she is of this person (used by the HUD).</summary>
    public float GetSuspicion01(PersonBody person)
    {
        return _suspicion.TryGetValue(person, out float s) ? Mathf.Clamp(s / LockThreshold, 0f, 1f) : 0f;
    }

    // ------------------------------------------------------------ clues from the Game

    /// <summary>Someone ran out of energy and is snoring.</summary>
    public void HearSnore(PersonBody sleeper)
    {
        if (GlobalPosition.DistanceTo(sleeper.GlobalPosition) > HearingDistance)
            return;
        _suspicion[sleeper] = Mathf.Max(_suspicion.GetValueOrDefault(sleeper), LockThreshold * 1.4f);
        _lastKnown[sleeper] = sleeper.GlobalPosition;
        if (_state != State.Aim && _state != State.Recover)
        {
            _target = sleeper;
            _state = State.Hunt;
            _stateTime = 25f;
        }
    }

    /// <summary>
    /// Someone drank an energy drink: she knows the spot where they drank and heads there.
    /// She still needs to see someone act strangely to be sure enough to fire.
    /// </summary>
    public void RevealedAt(PersonBody person, Vector3 spot)
    {
        _suspicion[person] = Mathf.Max(_suspicion.GetValueOrDefault(person), InvestigateThreshold + 0.8f);
        _lastKnown[person] = spot; // only where they drank - they may have moved since
        if (_state != State.Aim && _state != State.Recover)
        {
            _target = person;
            _state = State.Hunt;
            _stateTime = 12f;
        }
    }

    /// <summary>The beacon is following this drinker: she knows where they are right now.</summary>
    public void TrackRevealed(PersonBody person)
    {
        _lastKnown[person] = person.GlobalPosition;
    }

    public override void _PhysicsProcess(double delta)
    {
        float d = (float)delta;
        if (!Game.Instance.IsPlaying)
        {
            _laser.Visible = false;
            return;
        }

        UpdateVision();
        UpdateSuspicion(d);
        Think(d);
        _model.Aiming = _state == State.Aim;
    }

    // ------------------------------------------------------------ perception

    private Vector3 Eye => GlobalPosition + Vector3.Up * 1.75f;

    private static Vector3 AimPoint(PersonBody p) => p.GlobalPosition + Vector3.Up * (p.IsAsleep ? 0.3f : 1.1f);

    private void UpdateVision()
    {
        var people = Game.Instance.AllPeople;
        if (people.Count == 0)
            return;

        int checks = Mathf.Min(8, people.Count);
        var space = GetWorld3D().DirectSpaceState;
        Vector3 forward = -GlobalBasis.Z;
        float cosHalfFov = Mathf.Cos(Mathf.DegToRad(FieldOfViewDegrees * 0.5f));

        for (int i = 0; i < checks; i++)
        {
            _visionCursor = (_visionCursor + 1) % people.Count;
            PersonBody target = people[_visionCursor];
            if (target.IsOut)
                continue;

            Vector3 aim = AimPoint(target);
            Vector3 to = aim - Eye;
            float dist = to.Length();
            if (dist > ViewDistance || dist < 0.01f)
                continue;
            if (forward.Dot(to / dist) < cosHalfFov)
                continue;

            var query = PhysicsRayQueryParameters3D.Create(Eye, aim,
                Layers.World | Layers.People | Layers.Foliage, new Godot.Collections.Array<Rid> { GetRid() });
            var hit = space.IntersectRay(query);
            if (hit.Count > 0 && hit["collider"].AsGodotObject() == target)
            {
                _lastSeen[target] = Game.Instance.Now;
                _lastKnown[target] = target.GlobalPosition;
            }
        }
    }

    private bool CanSee(PersonBody p) => _lastSeen.TryGetValue(p, out double t) && Game.Instance.Now - t < 0.35;

    private void UpdateSuspicion(float d)
    {
        foreach (var person in Game.Instance.AllPeople)
        {
            _suspicion.TryGetValue(person, out float s);
            if (person.IsOut)
                s = 0f;
            else if (CanSee(person))
            {
                float dist = person.GlobalPosition.DistanceTo(GlobalPosition);
                float clarity = 1f - Mathf.Clamp(dist / ViewDistance, 0f, 1f) * 0.6f;
                float clue = person.IsAsleep ? 1.5f : person.Unnaturalness; // napping in the open = obvious
                s += (clue * clarity - 0.15f) * d;
            }
            else
                s -= 0.1f * d;
            _suspicion[person] = Mathf.Clamp(s, 0f, LockThreshold * 1.6f);
        }
    }

    private PersonBody MostSuspicious(out float value)
    {
        PersonBody best = null;
        value = 0f;
        foreach (var pair in _suspicion)
        {
            if (!pair.Key.IsOut && pair.Value > value)
            {
                value = pair.Value;
                best = pair.Key;
            }
        }
        return best;
    }

    // ------------------------------------------------------------ decisions

    private void Think(float d)
    {
        _stateTime -= d;
        PersonBody suspect = MostSuspicious(out float level);

        if (_state != State.Aim && _state != State.Recover && suspect != null)
        {
            bool inRange = suspect.GlobalPosition.DistanceTo(GlobalPosition) < MaxShotDistance;
            if (level >= LockThreshold && CanSee(suspect) && inRange)
            {
                _state = State.Aim;
                _target = suspect;
                _stateTime = suspect.IsAsleep ? AimSeconds * 0.6f : AimSeconds;
            }
            else if (level >= LockThreshold)
            {
                _state = State.Hunt;          // knows who, goes after them fast
                _target = suspect;
                if (_stateTime <= 0f) _stateTime = 20f;
            }
            else if (level >= InvestigateThreshold && _state != State.Hunt)
            {
                _state = State.Investigate;
                _target = suspect;
            }
        }
        if (_state == State.Investigate && (suspect == null || level < InvestigateThreshold * 0.7f))
            StartScan();

        switch (_state)
        {
            case State.Patrol:
                MoveToward(_goal, WalkSpeed, d);
                if (GlobalPosition.DistanceTo(_goal) < 2f || _stateTime <= 0f)
                    StartScan();
                break;

            case State.Scan:
                Stand(d);
                RotateY(_scanDir * 0.5f * d);
                if (_stateTime <= 0f)
                    StartPatrol();
                break;

            case State.Investigate:
                if (_target == null || _target.IsOut) { StartScan(); break; }
                if (_target.GlobalPosition.DistanceTo(GlobalPosition) > 10f)
                    MoveToward(_target.GlobalPosition, WalkSpeed, d);
                else
                {
                    Stand(d);
                    FaceTowards(_target.GlobalPosition, d, 3f);
                }
                break;

            case State.Hunt:
                if (_target == null || _target.IsOut || _stateTime <= 0f) { StartScan(); break; }
                Vector3 where = CanSee(_target) ? _target.GlobalPosition : _lastKnown.GetValueOrDefault(_target, _target.GlobalPosition);
                if (GlobalPosition.DistanceTo(where) > 3f)
                    MoveToward(where, SprintSpeed, d);
                else
                {
                    // Arrived where they were - look around for them
                    Stand(d);
                    RotateY(1.2f * d);
                    if (!CanSee(_target))
                        _suspicion[_target] = _suspicion.GetValueOrDefault(_target) - 0.4f * d;
                }
                break;

            case State.Aim:
                UpdateAim(d);
                break;

            case State.Recover:
                Stand(d);
                if (_stateTime <= 0f)
                    StartScan();
                break;
        }

        _laser.Visible = _state == State.Aim && _target != null;
        if (_laser.Visible)
            DrawLaser(_model.Muzzle.GlobalPosition, AimPoint(_target));
    }

    private void UpdateAim(float d)
    {
        Stand(d);
        if (_target == null || _target.IsOut)
        {
            StartScan();
            return;
        }
        FaceTowards(_target.GlobalPosition, d, 5f);

        if (!(_lastSeen.TryGetValue(_target, out double t) && Game.Instance.Now - t < 0.8))
        {
            // Lost sight: chase instead
            _state = State.Hunt;
            _stateTime = 12f;
            return;
        }

        if (_stateTime <= 0f)
            Fire();
    }

    private void Fire()
    {
        Vector3 from = _model.Muzzle.GlobalPosition;
        Vector3 aim = AimPoint(_target);
        float dist = from.DistanceTo(aim);
        float spread = _target.IsAsleep ? 0.05f : 0.12f + dist * 0.01f;
        aim += new Vector3(_rng.RandfRange(-spread, spread), _rng.RandfRange(-spread, spread) * 0.5f,
            _rng.RandfRange(-spread, spread));
        Vector3 to = from + (aim - from).Normalized() * (dist + 5f);

        var query = PhysicsRayQueryParameters3D.Create(from, to, Layers.World | Layers.People,
            new Godot.Collections.Array<Rid> { GetRid() });
        var hit = GetWorld3D().DirectSpaceState.IntersectRay(query);
        Vector3 end = to;
        if (hit.Count > 0)
        {
            end = hit["position"].AsVector3();
            if (hit["collider"].AsGodotObject() is PersonBody victim)
                victim.Dart();
        }

        Game.Instance.OnDartFired(from, end);
        _suspicion[_target] = 0f;
        _target = null;
        _state = State.Recover;
        _stateTime = ReloadSeconds;
    }

    // ------------------------------------------------------------ movement

    private void StartScan()
    {
        _state = State.Scan;
        _stateTime = _rng.RandfRange(3f, 6f);
        _scanDir = _rng.Randf() < 0.5f ? -1f : 1f;
    }

    private void StartPatrol()
    {
        _state = State.Patrol;
        _stateTime = 25f;
        var people = Game.Instance.AllPeople;
        if (people.Count > 0 && _rng.Randf() < 0.7f)
        {
            var p = people[_rng.RandiRange(0, people.Count - 1)];
            Vector3 dir = (GlobalPosition - p.GlobalPosition).Normalized();
            _goal = p.GlobalPosition + dir * _rng.RandfRange(9f, 15f);
        }
        else
            _goal = Game.Instance.RandomPointInMap(_rng);
        _goal = Game.Instance.ClampToMap(_goal);
        _stuckPos = GlobalPosition;
        _stuckTimer = 0f;
    }

    private void MoveToward(Vector3 point, float speed, float d)
    {
        Vector3 to = point - GlobalPosition;
        to.Y = 0f;
        Vector3 v = Velocity;
        if (to.Length() > 0.5f)
        {
            Vector3 dir = to.Normalized();
            v.X = dir.X * speed;
            v.Z = dir.Z * speed;
            FaceTowards(point, d, 4f);
        }
        else
        {
            v.X = 0f;
            v.Z = 0f;
        }
        v.Y = IsOnFloor() ? 0f : v.Y - 15f * d;
        Velocity = v;
        MoveAndSlide();
        _model.Speed = new Vector2(Velocity.X, Velocity.Z).Length();

        _stuckTimer += d;
        if (_stuckTimer > 2.5f)
        {
            if (GlobalPosition.DistanceTo(_stuckPos) < 0.6f)
            {
                // Sidestep around whatever is in the way
                RotateY(_rng.RandfRange(-1.5f, 1.5f));
                if (_state == State.Patrol)
                    StartScan();
            }
            _stuckPos = GlobalPosition;
            _stuckTimer = 0f;
        }
    }

    private void Stand(float d)
    {
        Vector3 v = Velocity;
        v.X = 0f;
        v.Z = 0f;
        v.Y = IsOnFloor() ? 0f : v.Y - 15f * d;
        Velocity = v;
        MoveAndSlide();
        _model.Speed = 0f;
    }

    private void FaceTowards(Vector3 point, float d, float turnSpeed)
    {
        Vector3 to = point - GlobalPosition;
        to.Y = 0f;
        if (to.LengthSquared() < 0.01f)
            return;
        float targetYaw = Mathf.Atan2(-to.X, -to.Z);
        float diff = Mathf.AngleDifference(Rotation.Y, targetYaw);
        Rotation = new Vector3(0f, Rotation.Y + Mathf.Clamp(diff, -turnSpeed * d, turnSpeed * d), 0f);
    }

    private void DrawLaser(Vector3 from, Vector3 to)
    {
        float length = from.DistanceTo(to);
        if (length < 0.1f)
            return;
        _laser.GlobalPosition = (from + to) * 0.5f;
        _laser.LookAt(to, Vector3.Up);
        _laser.Scale = new Vector3(1f, 1f, length);
    }
}
