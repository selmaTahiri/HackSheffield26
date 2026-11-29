using Godot;
using System.Collections.Generic;

/// <summary>
/// Main script. Attach it to the root Node3D of main.tscn - it builds everything else:
/// the forest, the crowds, the energy drinks, the player, the hunter and the UI.
///
/// SOLO
///  IMPOSTOR mode : you are one person in a crowd of ~36 erratic NPCs. Your energy drains: grab energy
///                  drinks or you'll fall asleep and snore - and the AI hunter will hear it. Survive the timer.
///  HUNTER mode   : you are the hunter with a tranquiliser rifle. 3 AI impostors hide in the crowd.
///                  Dart them all before the time runs out (unlimited darts). Darting an innocent costs 45 seconds.
/// LAN (see Game.Net.cs)
///  1 human hunter vs up to 4 human impostors (+ AI impostors so there are always at least 3).
/// </summary>
public partial class Game : Node3D
{
    public enum Mode { Impostor, Hunter }
    private enum State { Menu, Lobby, Waiting, Playing, Ended }

    public static Game Instance { get; private set; }
    private static Mode? _pendingMode; // survives the scene reload for "Play again" (solo)

    [Export] public float MapHalfSize = 25f;   // 50 x 50 m
    [Export] public int CrowdCount = 3;
    [Export] public int PeoplePerCrowd = 15;  // 3 crowds x 15 = 45 NPCs
    [Export] public int ImpostorCount = 3;
    [Export] public int DrinkCount = 10;
    [Export] public float ImpostorRoundSeconds = 180f;
    [Export] public float HunterRoundSeconds = 240f;
    [Export] public float WrongDartPenalty = 45f;   // seconds lost for darting an innocent NPC
    [Export] public float ImpostorStartEnergy = 0.7f; // impostors start with 70% energy

    /// <summary>Rules for this round: your saved settings, or the host's in a LAN game.</summary>
    public GameSettings Settings => _netWorld && NetSession.MatchSettings != null ? NetSession.MatchSettings : GameSettings.Saved;

    public double Now { get; private set; }
    public bool IsPlaying => _state == State.Playing;
    public Mode CurrentMode { get; private set; }
    public List<PersonBody> AllPeople { get; } = new();
    public Node3D HunterNode { get; private set; }

    private State _state = State.Menu;
    private RandomNumberGenerator _rng;
    private Hud _hud;
    private Camera3D _menuCamera;
    private float _menuAngle;
    private float _timeLeft;
    private double _recaptureAt = -10;

    private readonly List<Vector3> _crowdPos = new();
    private readonly List<Vector3> _crowdGoal = new();
    private readonly List<EnergyDrink> _drinks = new();
    private List<Vector3> _obstacles = new();

    private PersonBody _player;
    private HunterAI _hunterAI;
    private HunterPlayer _hunterPlayer;
    private CameraRig _rig;
    private readonly List<DrinkBeacon> _beacons = new();
    private int _impostorsLeft;
    private readonly List<PersonBody> _impostors = new();

    // ================================================================ setup

    public override void _EnterTree()
    {
        Instance = this;
    }

    public override void _Ready()
    {
        GameInput.Setup();
        bool startNetMatch = NetSession.Active && NetSession.MatchPending;
        _netWorld = startNetMatch;

        // In a LAN match every computer uses the same seed, so they all build the same world and crowd
        _rng = new RandomNumberGenerator();
        if (startNetMatch)
            _rng.Seed = (ulong)NetSession.Seed;
        else
            _rng.Randomize();

        _obstacles = ForestBuilder.Build(this, _rng, MapHalfSize, new List<Vector3>());

        for (int i = 0; i < DrinkCount; i++)
        {
            var drink = new EnergyDrink { Position = FreeDrinkSpot() };
            AddChild(drink);
            _drinks.Add(drink);
        }

        for (int c = 0; c < CrowdCount; c++)
        {
            _crowdPos.Add(RandomPointInMap(_rng, 8f));
            _crowdGoal.Add(RandomPointInMap(_rng, 8f));
            for (int i = 0; i < PeoplePerCrowd; i++)
                SpawnPerson(c, NearCrowd(c, 6f), isPlayer: false, isImpostor: false, owner: 1);
        }

        _menuCamera = new Camera3D { Fov = 60f, Far = 300f };
        AddChild(_menuCamera);
        _menuCamera.Current = true;

        AddChild(new AudioDirector { Name = "Audio" });

        _hud = new Hud();
        AddChild(_hud);
        _hud.StartRequested += StartRound;
        _hud.AgainRequested += OnAgainPressed;
        _hud.MenuRequested += OnMenuPressed;
        ConnectNetwork();

        if (startNetMatch)
        {
            NetSession.MatchPending = false;
            SetupNetMatch();
        }
        else if (_pendingMode.HasValue)
        {
            var mode = _pendingMode.Value;
            _pendingMode = null;
            CallDeferred(MethodName.StartRoundDeferred, (int)mode);
        }
        else
        {
            Input.MouseMode = Input.MouseModeEnum.Visible;
            if (NetSession.Active)
                ShowLobby();
            else if (NetSession.Notice != "")
            {
                _hud.SetMenuNotice(NetSession.Notice);
                NetSession.Notice = "";
            }
        }
    }

    public override void _ExitTree()
    {
        DisconnectNetwork();
    }

    private void StartRoundDeferred(int mode) => StartRound((Mode)mode);

    private PersonBody SpawnPerson(int crowd, Vector3 position, bool isPlayer, bool isImpostor, long owner)
    {
        // A person controlled by another computer is a "puppet" here: no AI, no energy, just follows the network
        bool puppet = _netWorld && owner != MyId;
        var person = new PersonBody
        {
            Seed = _rng.Randi(),
            IsPlayer = isPlayer,
            IsImpostor = isImpostor,
            UsesEnergy = isImpostor && !puppet,
            Energy = PersonBody.MaxEnergy * ImpostorStartEnergy * _rng.RandfRange(0.8f, 1f),
            Position = position + Vector3.Up * 0.05f,
            Rotation = new Vector3(0f, _rng.RandfRange(0f, Mathf.Tau), 0f),
            NetIndex = AllPeople.Count,
            OwnerPeer = owner,
            IsPuppet = puppet,
        };
        AddChild(person);
        AllPeople.Add(person);
        person.Darted += OnPersonDarted;

        if (!isPlayer && !puppet)
        {
            NpcAI ai = isImpostor ? new ImpostorAI() : new NpcAI();
            ai.Name = "AI";
            ai.CrowdIndex = crowd;
            person.AddChild(ai);
        }
        return person;
    }

    // ================================================================ solo round flow

    private void StartRound(Mode mode)
    {
        CurrentMode = mode;
        _state = State.Playing;

        if (mode == Mode.Impostor)
        {
            _timeLeft = ImpostorRoundSeconds;
            int crowd = _rng.RandiRange(0, CrowdCount - 1);
            _player = SpawnPerson(crowd, NearCrowd(crowd, 6f), isPlayer: true, isImpostor: true, owner: MyId);
            _player.Energy = PersonBody.MaxEnergy * ImpostorStartEnergy;
            AttachPlayerControls(_player);

            // The hunter starts on the far side of the map
            Vector3 away = -_player.GlobalPosition;
            away.Y = 0f;
            if (away.Length() < 1f)
                away = new Vector3(1f, 0f, 0f);
            _hunterAI = new HunterAI { Position = ClampToMap(away.Normalized() * (MapHalfSize - 6f)), ReloadSeconds = Settings.HunterReload };
            AddChild(_hunterAI);
            _hunterAI.LookAt(Vector3.Zero, Vector3.Up);
            HunterNode = _hunterAI;

            _hud.Flash("Blend in: move erratically like the crowd. Grab energy drinks (E) before you doze off!", 6f);
        }
        else
        {
            _timeLeft = HunterRoundSeconds;
            _impostorsLeft = ImpostorCount;
            for (int i = 0; i < ImpostorCount; i++)
            {
                int crowd = i % CrowdCount;
                _impostors.Add(SpawnPerson(crowd, NearCrowd(crowd, 6f), isPlayer: false, isImpostor: true, owner: MyId));
            }
            _hunterPlayer = new HunterPlayer { Position = new Vector3(0f, 0.1f, MapHalfSize - 5f), ShotCooldown = Settings.HunterReload };
            AddChild(_hunterPlayer);
            HunterNode = _hunterPlayer;

            _hud.Flash($"{ImpostorCount} impostors hide in the crowd. Watch who grabs energy drinks... and listen for snoring.", 6f);
        }

        _menuCamera.Current = false;
        _hud.ShowGame(mode, online: false);
        Input.MouseMode = Input.MouseModeEnum.Captured;
    }

    private void AttachPlayerControls(PersonBody body)
    {
        var rig = new CameraRig { Target = body };
        AddChild(rig);
        body.AddChild(new PlayerController { Rig = rig });
        _rig = rig;
    }

    private void End(bool win, string text)
    {
        if (_state != State.Playing)
            return;
        _state = State.Ended;
        Input.MouseMode = Input.MouseModeEnum.Visible;
        _hud.ShowEnd(win, text, online: false, isHost: false);
    }

    private void OnAgainPressed()
    {
        if (_netMatch)
        {
            NetPlayAgain();
            return;
        }
        _pendingMode = CurrentMode;
        GetTree().ReloadCurrentScene();
    }

    private void OnMenuPressed()
    {
        if (_netMatch)
        {
            NetEndScreenMenu();
            return;
        }
        _pendingMode = null;
        GetTree().ReloadCurrentScene();
    }

    // ================================================================ per frame

    public override void _Process(double delta)
    {
        float d = (float)delta;
        Now += delta;
        MoveCrowds(d);
        if (!_netMatch || NetSession.IsHost)
            RespawnDrinks();

        if (_state == State.Menu || _state == State.Lobby)
        {
            _menuAngle += d * 0.06f;
            float orbit = MapHalfSize * 0.85f + 6f;
            _menuCamera.Position = new Vector3(Mathf.Cos(_menuAngle) * orbit, MapHalfSize * 0.3f + 6f, Mathf.Sin(_menuAngle) * orbit);
            _menuCamera.LookAt(Vector3.Zero, Vector3.Up);
            return;
        }

        if (_netMatch)
        {
            NetProcess(d);
            return;
        }
        if (_state != State.Playing)
            return;

        _timeLeft -= d;
        TrackFollowedDrinkers();
        if (CurrentMode == Mode.Impostor)
            UpdateImpostorMode();
        else
            UpdateHunterMode();
    }

    private void UpdateImpostorMode()
    {
        _hud.SetInfo($"Time left: {FormatTime(_timeLeft)}");
        _hud.SetSuspicion(_hunterAI.GetSuspicion01(_player), _hunterAI.AimTarget == _player);
        _hud.SetEnergy(_player.Energy / PersonBody.MaxEnergy);
        _hud.SetPrompt(PlayerPrompt());

        if (_timeLeft <= 0f)
            End(true, "You stayed hidden until the end!");
    }

    private string PlayerPrompt()
    {
        if (_player == null)
            return "";
        if (_player.IsOut)
            return "You've been darted... Zzz";
        if (_player.IsAsleep)
            return "You dozed off... Zzz";
        var drink = NearestDrink(_player.GlobalPosition);
        if (drink != null && drink.GlobalPosition.DistanceTo(_player.GlobalPosition) < PlayerController.PickupRange)
            return "Press E to drink";
        if (_player.Energy < 25f)
            return "Energy low! Find an energy drink";
        return "";
    }

    private void UpdateHunterMode()
    {
        _hud.SetInfo($"Time left: {FormatTime(_timeLeft)}\nImpostors left: {_impostorsLeft}\n{ReloadText()}");
        _hud.SetScope(_hunterPlayer.Scoped);
        _hud.SetCrosshair(!_hunterPlayer.Scoped);
        UpdateRevealMarkers();

        if (_timeLeft <= 0f)
            End(false, $"Time's up! {_impostorsLeft} impostor(s) got away.");
    }

    private void MoveCrowds(float d)
    {
        for (int c = 0; c < _crowdPos.Count; c++)
        {
            Vector3 to = _crowdGoal[c] - _crowdPos[c];
            if (to.Length() < 2f)
                _crowdGoal[c] = RandomPointInMap(_rng, 8f);
            else
                _crowdPos[c] += to.Normalized() * 0.35f * d;
        }
    }

    private void RespawnDrinks()
    {
        for (int i = 0; i < _drinks.Count; i++)
        {
            var drink = _drinks[i];
            if (drink.Active || Now < drink.RespawnAt)
                continue;
            Vector3 spot = FreeDrinkSpot();
            if (_netMatch)
                Rpc(MethodName.RpcDrinkRespawn, i, spot);
            else
                drink.Respawn(spot);
        }
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (_state != State.Playing && _state != State.Waiting)
            return;
        if (e.IsActionPressed("pause"))
        {
            Input.MouseMode = Input.MouseModeEnum.Visible;
        }
        else if (e is InputEventMouseButton { Pressed: true } && Input.MouseMode != Input.MouseModeEnum.Captured)
        {
            Input.MouseMode = Input.MouseModeEnum.Captured;
            _recaptureAt = Now;
        }
    }

    /// <summary>False for a moment after re-capturing the mouse, so that click doesn't fire a dart.</summary>
    public bool CanShoot => Now - _recaptureAt > 0.25;

    // ================================================================ events

    /// <summary>The hunter player fired. Solo: apply now. LAN: tell every computer.</summary>
    public void HunterFired(Vector3 muzzle, Vector3 end, PersonBody victim)
    {
        if (_netMatch)
        {
            Rpc(MethodName.RpcDart, muzzle, end, victim?.NetIndex ?? -1);
            return;
        }
        if (victim != null && !victim.IsOut)
        {
            victim.Dart();
            OnHunterPlayerHit(victim);
        }
        OnDartFired(muzzle, end);
    }

    public bool TryPickupDrink(PersonBody person, EnergyDrink drink)
    {
        if (drink == null || !drink.Active || !person.UsesEnergy || person.IsAsleep)
            return false;

        if (_netMatch)
        {
            int index = _drinks.IndexOf(drink);
            if (NetSession.IsHost)
                HostGrantDrink(index, person.NetIndex);
            else
                RpcId(1, MethodName.RpcRequestDrink, index, person.NetIndex);
            return true;
        }

        person.AddEnergy(PersonBody.MaxEnergy * Settings.RefillFraction);
        drink.Consume(Now + DrinkRespawnDelay());
        PlayCanSound(drink);
        OnDrinkTaken(person);
        return true;
    }

    /// <summary>
    /// Someone drank: a beacon appears at the spot where they drank (it doesn't follow them) for a
    /// couple of seconds, and the hunter gets a ping and a marker on screen - like the mushrooms in Oh Deer.
    /// </summary>
    private void OnDrinkTaken(PersonBody person)
    {
        var s = Settings;
        bool follows = s.Beacon == GameSettings.BeaconMode.FollowDrinker;
        Vector3 spot = new Vector3(person.GlobalPosition.X, 0f, person.GlobalPosition.Z);
        var beacon = new DrinkBeacon { Seconds = s.BeaconSeconds, Position = spot, Follow = follows ? person : null };
        AddChild(beacon);
        _beacons.Add(beacon);

        _hunterAI?.RevealedAt(person, spot);
        if (CurrentMode == Mode.Hunter)
        {
            Sfx.PlayUi(this, Sfx.Ping, -2f);
            _hud.Flash("Someone drank an energy drink!  Look for the  !", 3f);
        }
        else if (person == _player)
            _hud.Flash(follows
                ? $"You drank! The hunter can see you for {s.BeaconSeconds:0.#} s - blend in!"
                : "You drank! The hunter saw where - move away!", 3f);
    }

    /// <summary>Hunter's screen markers pointing at the drink beacons.</summary>
    private void UpdateRevealMarkers()
    {
        var markers = new List<RevealIndicator.Marker>();
        var cam = _hunterPlayer?.Camera;
        if (cam != null && CurrentMode == Mode.Hunter)
        {
            Vector2 size = GetViewport().GetVisibleRect().Size;
            Vector2 center = size / 2f;
            const float margin = 60f;
            _beacons.RemoveAll(b => !IsInstanceValid(b) || b.TimeLeft <= 0f);
            foreach (var b in _beacons)
            {
                Vector3 world = b.GlobalPosition + Vector3.Up * 2.7f;
                bool behind = cam.IsPositionBehind(world);
                Vector2 screen = cam.UnprojectPosition(world);
                if (behind)
                    screen = size - screen; // flip so the arrow points the right way
                bool onScreen = !behind && screen.X > margin && screen.X < size.X - margin
                                && screen.Y > margin && screen.Y < size.Y - margin;
                Vector2 dir = (screen - center).LengthSquared() > 1f ? (screen - center).Normalized() : Vector2.Down;
                if (!onScreen)
                {
                    // Push the marker to the screen edge in that direction
                    float sx = Mathf.Abs(dir.X) > 0.0001f ? (center.X - margin) / Mathf.Abs(dir.X) : float.MaxValue;
                    float sy = Mathf.Abs(dir.Y) > 0.0001f ? (center.Y - margin) / Mathf.Abs(dir.Y) : float.MaxValue;
                    screen = center + dir * Mathf.Min(sx, sy);
                }
                markers.Add(new RevealIndicator.Marker
                {
                    Position = screen,
                    OnScreen = onScreen,
                    Direction = dir,
                    Distance = b.GlobalPosition.DistanceTo(_hunterPlayer.GlobalPosition),
                    Alpha = Mathf.Clamp(b.TimeLeft / 0.5f, 0f, 1f),
                });
            }
        }
        _hud.SetRevealMarkers(markers);
    }

    private void PlayCanSound(EnergyDrink drink)
    {
        Sfx.PlayAt(this, Sfx.CanOpen, drink.GlobalPosition + Vector3.Up * 0.5f, volumeDb: -4f, unitSize: 4f, maxDistance: 30f);
    }

    public void OnSnore(PersonBody sleeper)
    {
        if (_state != State.Playing)
            return;
        if (_netMatch)
        {
            // Our own body (or a host-run AI impostor) fell asleep: let everyone hear it
            Rpc(MethodName.RpcSnore, sleeper.NetIndex);
            if (CurrentMode == Mode.Hunter)
                _hud.Flash("You hear someone snoring...", 2.5f); // host-run AI impostor, host is the hunter
            else if (sleeper == _player)
                _hud.Flash("Out of energy! You're snoring - the hunter can hear you!", 3f);
            return;
        }
        _hunterAI?.HearSnore(sleeper);
        if (CurrentMode == Mode.Hunter)
            _hud.Flash("You hear someone snoring...", 2.5f);
        else if (sleeper == _player)
            _hud.Flash("Out of energy! You're snoring - the hunter heard you!", 3f);
    }

    public void OnDartFired(Vector3 from, Vector3 to)
    {
        AddChild(new DartFx { From = from, To = to });
        Sfx.PlayAt(this, Sfx.DartShot, from, volumeDb: 2f, unitSize: 8f, maxDistance: 70f);
    }

    public void OnHunterPlayerHit(PersonBody victim)
    {
        if (_state != State.Playing)
            return;
        if (victim.IsImpostor)
        {
            _impostorsLeft--;
            if (_impostorsLeft <= 0)
                End(true, "You put every impostor to sleep. Sweet dreams!");
            else
                _hud.Flash($"Impostor down! {_impostorsLeft} left.", 3f);
        }
        else
        {
            _timeLeft -= WrongDartPenalty;
            _hud.Flash($"That was an innocent person!  -{WrongDartPenalty:0} seconds", 3f);
        }
    }

    private void OnPersonDarted(PersonBody person)
    {
        if (_netMatch || _state != State.Playing || CurrentMode != Mode.Impostor)
            return; // LAN games handle darts in RpcDart
        if (person == _player)
            End(false, "Darted! You're fast asleep. Try to move more like the crowd.");
        else
            _hud.Flash("The hunter darted an innocent person!", 2.5f);
    }

    // ================================================================ queries used by people & the hunter

    /// <summary>
    /// Distance that drives the danger voices (see AudioDirector), or null when nothing should play.
    /// Impostor: you to the hunter. Hunter: you to the nearest awake impostor.
    /// </summary>
    public float? DangerDistance(bool hunterModeHint)
    {
        if (_state != State.Playing)
            return null;
        if (CurrentMode == Mode.Impostor)
        {
            if (_player == null || _player.IsOut || HunterNode == null)
                return null;
            return _player.GlobalPosition.DistanceTo(HunterNode.GlobalPosition);
        }
        if (!hunterModeHint || _hunterPlayer == null)
            return null;
        float best = float.MaxValue;
        foreach (var imp in _impostors)
        {
            if (!imp.IsOut)
                best = Mathf.Min(best, imp.GlobalPosition.DistanceTo(_hunterPlayer.GlobalPosition));
        }
        return best == float.MaxValue ? null : best;
    }

    public Vector3 GetCrowdAnchor(int crowd) => _crowdPos.Count == 0 ? Vector3.Zero : _crowdPos[crowd % _crowdPos.Count];

    public float NearestPersonDistance(PersonBody me)
    {
        float best = float.MaxValue;
        foreach (var other in AllPeople)
        {
            if (other == me || other.IsOut)
                continue;
            float dist = other.GlobalPosition.DistanceSquaredTo(me.GlobalPosition);
            if (dist < best)
                best = dist;
        }
        return best == float.MaxValue ? 999f : Mathf.Sqrt(best);
    }

    public EnergyDrink NearestDrink(Vector3 from)
    {
        EnergyDrink best = null;
        float bestDist = float.MaxValue;
        foreach (var drink in _drinks)
        {
            if (!drink.Active)
                continue;
            float dist = drink.GlobalPosition.DistanceSquaredTo(from);
            if (dist < bestDist)
            {
                bestDist = dist;
                best = drink;
            }
        }
        return best;
    }

    public Vector3 ClampToMap(Vector3 p)
    {
        float m = MapHalfSize - 2f;
        return new Vector3(Mathf.Clamp(p.X, -m, m), 0f, Mathf.Clamp(p.Z, -m, m));
    }

    public Vector3 InwardPush(Vector3 p)
    {
        float edge = MapHalfSize - 8f;
        var push = Vector3.Zero;
        if (p.X > edge) push.X = -1f;
        if (p.X < -edge) push.X = 1f;
        if (p.Z > edge) push.Z = -1f;
        if (p.Z < -edge) push.Z = 1f;
        return push;
    }

    public Vector3 RandomPointInMap(RandomNumberGenerator rng, float margin = 5f)
    {
        float m = MapHalfSize - margin;
        return new Vector3(rng.RandfRange(-m, m), 0f, rng.RandfRange(-m, m));
    }

    // ================================================================ helpers

    private Vector3 NearCrowd(int crowd, float radius)
    {
        float angle = _rng.RandfRange(0f, Mathf.Tau);
        float r = _rng.RandfRange(0f, radius);
        return ClampToMap(_crowdPos[crowd] + new Vector3(Mathf.Cos(angle) * r, 0f, Mathf.Sin(angle) * r));
    }

    /// <summary>A random spot in the open, away from trees, rocks and bushes.</summary>
    private Vector3 FreeDrinkSpot()
    {
        Vector3 p = RandomPointInMap(_rng, 6f);
        for (int attempt = 0; attempt < 30; attempt++)
        {
            bool clear = true;
            foreach (var o in _obstacles)
            {
                if (o.DistanceSquaredTo(p) < 2.5f * 2.5f)
                {
                    clear = false;
                    break;
                }
            }
            if (clear)
                return p;
            p = RandomPointInMap(_rng, 6f);
        }
        return p;
    }

    /// <summary>When a drunk can comes back: around the "New can appears after" setting.</summary>
    private float DrinkRespawnDelay()
    {
        float avg = Settings.DrinkRespawn;
        return _rng.RandfRange(avg * 0.7f, avg * 1.3f);
    }

    /// <summary>While a beacon follows a drinker, the AI hunter keeps track of where they are.</summary>
    private void TrackFollowedDrinkers()
    {
        if (_hunterAI == null)
            return;
        foreach (var b in _beacons)
        {
            if (IsInstanceValid(b) && b.TimeLeft > 0f && b.Follow != null && IsInstanceValid(b.Follow))
                _hunterAI.TrackRevealed(b.Follow);
        }
    }

    private string ReloadText()
    {
        float left = _hunterPlayer?.ReloadLeft ?? 0f;
        return left > 0f ? $"Reloading... {left:0.0} s" : "Dart ready";
    }

    private static string FormatTime(float seconds)
    {
        int s = Mathf.Max(0, Mathf.CeilToInt(seconds));
        return $"{s / 60}:{s % 60:00}";
    }
}
