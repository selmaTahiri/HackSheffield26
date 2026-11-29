using Godot;
using System.Collections.Generic;
using System.Linq;

/// <summary>
/// LAN multiplayer part of the Game (same class as Game.cs, split in two files).
///
/// How it works:
///  - One player HOSTS (port 7777), the others JOIN with the host's local IP. Up to 5 players.
///  - The host picks who is the hunter (a player, random, or taking turns) and starts the round.
///  - Every computer builds the same world from the same random seed.
///  - The host runs the NPC crowd and the AI impostors (added so there are always at least 3 impostors)
///    and sends their positions 20 times a second.
///  - Each player controls their own character and sends its position; the others show it as a "puppet".
///  - Darts, snoring, energy drinks and the end of the round are sent as events to everyone.
/// </summary>
public partial class Game
{
    [Export] public float LanRoundSeconds = 240f;
    [Export] public int MinImpostors = 3;

    private const float SendInterval = 0.05f;   // 20 updates per second

    private bool _netWorld;      // this scene was built for a LAN match
    private bool _netMatch;      // a LAN match is loading / running / finished
    private long _hunterPeer;
    private RemoteHunter _remoteHunter;
    private readonly HashSet<long> _readyPeers = new();
    private float _readyResend;
    private float _sendTimer;
    private int _hunterScopedIndex = -1;
    private bool _hunterAiming;

    public long MyId => Multiplayer.GetUniqueId();

    // ================================================================ connection

    private void ConnectNetwork()
    {
        Multiplayer.PeerConnected += OnPeerConnected;
        Multiplayer.PeerDisconnected += OnPeerDisconnected;
        Multiplayer.ConnectedToServer += OnConnectedToServer;
        Multiplayer.ConnectionFailed += OnConnectionFailed;
        Multiplayer.ServerDisconnected += OnServerDisconnected;

        _hud.MultiplayerRequested += ShowLobby;
        _hud.LobbyBackRequested += () =>
        {
            _state = State.Menu;
            _hud.ShowMenu();
        };
        _hud.HostRequested += NetHost;
        _hud.JoinRequested += NetJoin;
        _hud.LeaveRequested += NetLeave;
        _hud.LobbyStartRequested += NetStartMatch;
        _hud.HunterChoiceChanged += choice =>
        {
            NetSession.HunterChoice = choice;
            BroadcastLobby();
        };
    }

    private void DisconnectNetwork()
    {
        Multiplayer.PeerConnected -= OnPeerConnected;
        Multiplayer.PeerDisconnected -= OnPeerDisconnected;
        Multiplayer.ConnectedToServer -= OnConnectedToServer;
        Multiplayer.ConnectionFailed -= OnConnectionFailed;
        Multiplayer.ServerDisconnected -= OnServerDisconnected;
    }

    private void NetHost(string name)
    {
        NetSession.MyName = CleanName(name);
        var peer = new ENetMultiplayerPeer();
        Error err = peer.CreateServer(NetSession.Port, NetSession.MaxClients);
        if (err != Error.Ok)
        {
            _hud.SetLobbyStatus($"Could not host ({err}). Is another copy of the game already hosting on this computer?");
            return;
        }
        Multiplayer.MultiplayerPeer = peer;
        NetSession.Active = true;
        NetSession.IsHost = true;
        NetSession.Players.Clear();
        NetSession.Players[1] = NetSession.MyName;
        _hud.SetLobbyStatus($"Hosting! Your friends join with:  {NetSession.LocalAddresses()}");
        RefreshLobbyUi();
    }

    private void NetJoin(string name, string ip)
    {
        NetSession.MyName = CleanName(name);
        ip = ip.Trim();
        NetSession.LastIp = ip;
        var peer = new ENetMultiplayerPeer();
        Error err = peer.CreateClient(ip, NetSession.Port);
        if (err != Error.Ok)
        {
            _hud.SetLobbyStatus($"Could not connect ({err}). Check the IP address.");
            return;
        }
        Multiplayer.MultiplayerPeer = peer;
        _hud.SetLobbyStatus($"Connecting to {ip}...");
    }

    private void NetLeave()
    {
        CloseNet();
        GetTree().ReloadCurrentScene();
    }

    private void CloseNet()
    {
        Multiplayer.MultiplayerPeer?.Close();
        Multiplayer.MultiplayerPeer = new OfflineMultiplayerPeer();
        NetSession.Reset();
    }

    private void OnConnectedToServer()
    {
        NetSession.Active = true;
        NetSession.IsHost = false;
        _hud.SetLobbyStatus("Connected! Waiting for the host to start...");
        RpcId(1, MethodName.RpcRegister, NetSession.MyName);
    }

    private void OnConnectionFailed()
    {
        string ip = NetSession.LastIp;
        CloseNet();
        _hud.SetLobbyStatus($"Could not connect to {ip}. Check the IP, that you're on the same Wi-Fi, " +
                            "and that the host's firewall allows the game.");
        RefreshLobbyUi();
    }

    private void OnServerDisconnected()
    {
        CloseNet();
        NetSession.Notice = "The host left the game.";
        CallDeferred(MethodName.ReloadScene);
    }

    private void OnPeerConnected(long id)
    {
        // Nothing to do: new players introduce themselves with RpcRegister
    }

    private void OnPeerDisconnected(long id)
    {
        if (!NetSession.IsHost)
            return;
        string name = NetSession.NameOf(id);
        NetSession.Players.Remove(id);

        if (_netMatch && (_state == State.Waiting || _state == State.Playing))
        {
            if (id == _hunterPeer)
            {
                HostEnd(false, $"{name} (the hunter) left the game.");
            }
            else
            {
                foreach (var p in _impostors.Where(p => p.OwnerPeer == id && !p.IsOut))
                    Rpc(MethodName.RpcPersonLeft, p.NetIndex, name);
                if (_state == State.Waiting)
                    CheckAllReady();
            }
        }
        BroadcastLobby();
    }

    private void ReloadScene() => GetTree().ReloadCurrentScene();

    private static string CleanName(string name)
    {
        name = (name ?? "").Trim();
        if (name.Length == 0)
            name = "Player";
        return name.Length > 16 ? name.Substring(0, 16) : name;
    }

    // ================================================================ lobby

    private void ShowLobby()
    {
        _state = State.Lobby;
        _hud.ShowLobby(NetSession.MyName, NetSession.LastIp);
        if (NetSession.Active)
            _hud.SetLobbyStatus(NetSession.IsHost
                ? $"Hosting! Your friends join with:  {NetSession.LocalAddresses()}"
                : "Connected! Waiting for the host to start...");
        else
            _hud.SetLobbyStatus("Everyone must be on the same Wi-Fi / network. One player hosts, the others join.");
        RefreshLobbyUi();
    }

    private void RefreshLobbyUi()
    {
        if (_state != State.Lobby)
            return;
        long[] ids = NetSession.SortedIds();
        _hud.SetLobby(NetSession.Active, NetSession.IsHost, ids, ids.Select(NetSession.NameOf).ToArray(),
            NetSession.HunterChoice, MyId);
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void RpcRegister(string name)
    {
        if (!NetSession.IsHost)
            return;
        long id = Multiplayer.GetRemoteSenderId();
        name = CleanName(name);
        // Avoid two players with the same name
        string unique = name;
        int n = 2;
        while (NetSession.Players.Values.Contains(unique))
            unique = $"{name} {n++}";
        NetSession.Players[id] = unique;
        BroadcastLobby();
    }

    private void BroadcastLobby()
    {
        if (!NetSession.IsHost || !NetSession.Active)
            return;
        long[] ids = NetSession.SortedIds();
        string[] names = ids.Select(NetSession.NameOf).ToArray();
        Rpc(MethodName.RpcLobbyState, ids, names, NetSession.HunterChoice);
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void RpcLobbyState(long[] ids, string[] names, long hunterChoice)
    {
        if (!NetSession.IsHost)
        {
            NetSession.Players.Clear();
            for (int i = 0; i < ids.Length && i < names.Length; i++)
                NetSession.Players[ids[i]] = names[i];
            NetSession.HunterChoice = hunterChoice;
        }
        RefreshLobbyUi();
    }

    // ================================================================ starting a match

    private void NetStartMatch()
    {
        if (!NetSession.IsHost)
            return;
        long[] ids = NetSession.SortedIds();
        if (ids.Length < 2)
        {
            _hud.SetLobbyStatus("You need at least 2 players.");
            return;
        }

        var rng = new RandomNumberGenerator();
        rng.Randomize();
        long hunter;
        long choice = NetSession.HunterChoice;
        if (choice == NetSession.HunterTurns)
        {
            int last = System.Array.IndexOf(ids, NetSession.LastHunter);
            hunter = ids[(last + 1) % ids.Length];
        }
        else if (choice != NetSession.HunterRandom && NetSession.Players.ContainsKey(choice))
            hunter = choice;
        else
            hunter = ids[rng.RandiRange(0, ids.Length - 1)];

        long[] impostors = ids.Where(id => id != hunter).ToArray();
        long seed = rng.Randi();
        Multiplayer.MultiplayerPeer.RefuseNewConnections = true;
        Rpc(MethodName.RpcPrepareMatch, seed, hunter, impostors, GameSettings.Saved.ToArray());
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void RpcPrepareMatch(long seed, long hunter, long[] impostors, float[] settings)
    {
        NetSession.MatchSettings = GameSettings.FromArray(settings); // everyone plays with the host's rules
        NetSession.Seed = seed;
        NetSession.HunterPeer = hunter;
        NetSession.ImpostorPeers = impostors;
        NetSession.LastHunter = hunter;
        NetSession.MatchPending = true;
        CallDeferred(MethodName.ReloadScene);
    }

    /// <summary>Called from _Ready after the reload: spawn the players for this match.</summary>
    private void SetupNetMatch()
    {
        _netMatch = true;
        _hunterPeer = NetSession.HunterPeer;
        CurrentMode = MyId == _hunterPeer ? Mode.Hunter : Mode.Impostor;
        _state = State.Waiting;
        _timeLeft = LanRoundSeconds;

        // Human impostors, then AI impostors - same order on every computer
        int slot = 0;
        foreach (long peer in NetSession.ImpostorPeers)
        {
            int crowd = slot++ % CrowdCount;
            var body = SpawnPerson(crowd, NearCrowd(crowd, 6f), isPlayer: peer == MyId, isImpostor: true, owner: peer);
            _impostors.Add(body);
            if (peer == MyId)
            {
                _player = body;
                body.Energy = PersonBody.MaxEnergy * ImpostorStartEnergy;
                AttachPlayerControls(body);
            }
        }
        int aiCount = Mathf.Max(0, MinImpostors - NetSession.ImpostorPeers.Length);
        for (int i = 0; i < aiCount; i++)
        {
            int crowd = slot++ % CrowdCount;
            _impostors.Add(SpawnPerson(crowd, NearCrowd(crowd, 6f), isPlayer: false, isImpostor: true, owner: 1));
        }
        _impostorsLeft = _impostors.Count;

        var hunterStart = new Vector3(0f, 0.1f, MapHalfSize - 5f);
        if (CurrentMode == Mode.Hunter)
        {
            _hunterPlayer = new HunterPlayer { Position = hunterStart, ShotCooldown = Settings.HunterReload };
            AddChild(_hunterPlayer);
            HunterNode = _hunterPlayer;
        }
        else
        {
            _remoteHunter = new RemoteHunter { Position = hunterStart };
            AddChild(_remoteHunter);
            HunterNode = _remoteHunter;
        }

        _menuCamera.Current = false;
        _hud.ShowGame(CurrentMode, online: true);
        _hud.Flash("Waiting for everyone to load...", 60f);
        Input.MouseMode = Input.MouseModeEnum.Visible;

        if (NetSession.IsHost)
        {
            _readyPeers.Clear();
            _readyPeers.Add(1);
            CheckAllReady();
        }
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void RpcClientReady()
    {
        if (!NetSession.IsHost || !_netMatch || _state != State.Waiting)
            return;
        _readyPeers.Add(Multiplayer.GetRemoteSenderId());
        CheckAllReady();
    }

    private void CheckAllReady()
    {
        if (_state != State.Waiting)
            return;
        if (NetSession.Players.Keys.All(_readyPeers.Contains))
            Rpc(MethodName.RpcBeginRound);
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void RpcBeginRound()
    {
        if (!_netMatch || _state != State.Waiting)
            return;
        _state = State.Playing;
        Input.MouseMode = Input.MouseModeEnum.Captured;
        _hud.Flash(CurrentMode == Mode.Hunter
            ? $"You are the HUNTER. {_impostors.Count} impostors hide in the crowd. Watch who drinks, listen for snoring."
            : $"You are an IMPOSTOR. {NetSession.NameOf(_hunterPeer)} is the hunter. Blend in, drink (E), don't snore!", 6f);
    }

    // ================================================================ end of round

    private void NetPlayAgain()
    {
        if (NetSession.IsHost)
            NetStartMatch();
    }

    private void NetEndScreenMenu()
    {
        if (NetSession.IsHost)
            Rpc(MethodName.RpcBackToLobby);
        else
            NetLeave();
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void RpcBackToLobby()
    {
        NetSession.MatchPending = false;
        if (NetSession.IsHost)
            Multiplayer.MultiplayerPeer.RefuseNewConnections = false;
        CallDeferred(MethodName.ReloadScene);
    }

    private void HostCheckEnd(float d)
    {
        int awake = _impostors.Count(p => !p.IsOut);

        if (awake == 0)
            HostEnd(true, "Every impostor is fast asleep. The hunter wins!");
        else if (_timeLeft <= 0f)
            HostEnd(false, $"Time's up! {awake} impostor(s) stayed awake. The impostors win!");
    }

    private void HostEnd(bool hunterWon, string reason)
    {
        if (_state == State.Ended)
            return;
        Rpc(MethodName.RpcEnd, hunterWon, reason);
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void RpcEnd(bool hunterWon, string reason)
    {
        if (!_netMatch || _state == State.Ended)
            return;
        _state = State.Ended;
        Input.MouseMode = Input.MouseModeEnum.Visible;
        bool win = (CurrentMode == Mode.Hunter) == hunterWon;
        _hud.ShowEnd(win, reason, online: true, isHost: NetSession.IsHost);
    }

    // ================================================================ per frame

    private void NetProcess(float d)
    {
        if (_state == State.Waiting && !NetSession.IsHost)
        {
            // Keep telling the host we're ready until the round starts
            _readyResend -= d;
            if (_readyResend <= 0f)
            {
                _readyResend = 1f;
                RpcId(1, MethodName.RpcClientReady);
            }
        }

        if (_state != State.Playing)
            return;

        if (NetSession.IsHost)
        {
            _timeLeft -= d;
            HostCheckEnd(d);
        }

        _sendTimer -= d;
        if (_sendTimer <= 0f)
        {
            _sendTimer = SendInterval;
            SendStates();
        }
        UpdateNetHud(d);
    }

    private void UpdateNetHud(float d)
    {
        int awake = _impostors.Count(p => !p.IsOut);
        if (CurrentMode == Mode.Hunter)
        {
            _hud.SetInfo($"Time left: {FormatTime(_timeLeft)}\nImpostors awake: {awake}\n{ReloadText()}");
            _hud.SetScope(_hunterPlayer.Scoped);
            _hud.SetCrosshair(!_hunterPlayer.Scoped);
            UpdateRevealMarkers();
            return;
        }
        _hud.SetInfo($"Time left: {FormatTime(_timeLeft)}\nImpostors awake: {awake}");
        if (_player != null && _player.IsOut)
        {
            UpdateSpectator(d);
            return;
        }
        if (_player != null)
        {
            _hud.SetEnergy(_player.Energy / PersonBody.MaxEnergy);
            _hud.SetPrompt(PlayerPrompt());
            _hud.SetWarning(_hunterAiming && _hunterScopedIndex == _player.NetIndex && !_player.IsOut);
        }
    }

    // ================================================================ spectator

    private bool _spectating;
    private int _spectateIndex;
    private float _spectateDelay = 2.5f;

    /// <summary>
    /// Darted impostors watch the rest of the round: the camera follows the impostors still awake
    /// (players and AI) or the hunter. Left click = next, right click = previous.
    /// </summary>
    private void UpdateSpectator(float d)
    {
        _hud.SetWarning(false);
        _hud.SetBarsVisible(false);

        // Stay on your own sleeping body for a moment first
        if (!_spectating)
        {
            _spectateDelay -= d;
            _hud.SetPrompt("You've been darted... Zzz");
            if (_spectateDelay > 0f)
                return;
            _spectating = true;
        }

        var targets = SpectateTargets();
        if (targets.Count == 0 || _rig == null)
            return;

        if (Input.MouseMode == Input.MouseModeEnum.Captured && CanShoot)
        {
            if (Input.IsActionJustPressed("shoot"))
                _spectateIndex++;
            else if (Input.IsActionJustPressed("aim"))
                _spectateIndex--;
        }
        _spectateIndex = ((_spectateIndex % targets.Count) + targets.Count) % targets.Count;

        var (node, label) = targets[_spectateIndex];
        _rig.Target = node;
        _hud.SetPrompt($"SPECTATING:  {label}     (left click: next  |  right click: previous)");
    }

    /// <summary>Who you can watch: impostors still awake (with names for real players), then the hunter.</summary>
    private List<(Node3D node, string label)> SpectateTargets()
    {
        var list = new List<(Node3D, string)>();
        foreach (var p in _impostors)
        {
            if (p == _player || p.IsOut)
                continue;
            list.Add((p, IsAiImpostor(p) ? "AI impostor" : NetSession.NameOf(p.OwnerPeer)));
        }
        if (HunterNode != null)
            list.Add((HunterNode, $"{NetSession.NameOf(_hunterPeer)} (the hunter)"));
        return list;
    }

    /// <summary>Human impostors are spawned first, AI impostors after them (same order on every computer).</summary>
    private bool IsAiImpostor(PersonBody p) => _impostors.IndexOf(p) >= NetSession.ImpostorPeers.Length;

    // ================================================================ state sync (unreliable, 20 per second)

    private void SendStates()
    {
        if (NetSession.IsHost)
        {
            // Everyone the host controls: the crowd, AI impostors and the host's own impostor
            var data = new List<float>(AllPeople.Count * 7 + 1) { _timeLeft };
            foreach (var p in AllPeople)
            {
                if (p.OwnerPeer != 1)
                    continue;
                Vector3 pos = p.GlobalPosition;
                data.Add(p.NetIndex);
                data.Add(pos.X);
                data.Add(pos.Y);
                data.Add(pos.Z);
                data.Add(p.Rotation.Y);
                data.Add(p.HorizontalSpeed);
                data.Add(p.NetFlags);
            }
            Rpc(MethodName.RpcCrowdState, data.ToArray());
        }
        else if (_player != null)
        {
            Vector3 pos = _player.GlobalPosition;
            Rpc(MethodName.RpcPersonState, new float[]
            {
                _player.NetIndex, pos.X, pos.Y, pos.Z, _player.Rotation.Y, _player.HorizontalSpeed, _player.NetFlags,
            });
        }

        if (_hunterPlayer != null)
        {
            Vector3 pos = _hunterPlayer.GlobalPosition;
            Rpc(MethodName.RpcHunterState, new float[]
            {
                pos.X, pos.Y, pos.Z, _hunterPlayer.Rotation.Y, _hunterPlayer.Pitch,
                _hunterPlayer.Scoped ? 1f : 0f, 0f,
                _hunterPlayer.ScopedTarget?.NetIndex ?? -1,
            });
        }
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, TransferMode = MultiplayerPeer.TransferModeEnum.UnreliableOrdered)]
    private void RpcCrowdState(float[] data)
    {
        if (!_netMatch || NetSession.IsHost || data.Length < 1)
            return;
        _timeLeft = data[0];
        for (int i = 1; i + 6 < data.Length; i += 7)
            ApplyPersonState(data, i);
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, TransferMode = MultiplayerPeer.TransferModeEnum.UnreliableOrdered)]
    private void RpcPersonState(float[] data)
    {
        if (!_netMatch || data.Length < 7)
            return;
        int index = (int)data[0];
        if (index < 0 || index >= AllPeople.Count || AllPeople[index].OwnerPeer != Multiplayer.GetRemoteSenderId())
            return;
        ApplyPersonState(data, 0);
    }

    private void ApplyPersonState(float[] data, int i)
    {
        int index = (int)data[i];
        if (index < 0 || index >= AllPeople.Count)
            return;
        var p = AllPeople[index];
        if (p.IsPuppet)
            p.ApplyNetState(new Vector3(data[i + 1], data[i + 2], data[i + 3]), data[i + 4], data[i + 5], (int)data[i + 6]);
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, TransferMode = MultiplayerPeer.TransferModeEnum.UnreliableOrdered)]
    private void RpcHunterState(float[] data)
    {
        if (!_netMatch || data.Length < 8 || Multiplayer.GetRemoteSenderId() != _hunterPeer)
            return;
        _hunterAiming = data[5] > 0.5f;
        _hunterScopedIndex = (int)data[7];
        _remoteHunter?.ApplyNetState(new Vector3(data[0], data[1], data[2]), data[3], _hunterAiming);

        // AI impostors (run by the host) get nervous when the hunter's scope stays on them
        if (NetSession.IsHost && _hunterScopedIndex >= 0 && _hunterScopedIndex < AllPeople.Count)
            AllPeople[_hunterScopedIndex].NotifyScoped(SendInterval);
    }

    // ================================================================ events (reliable)

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, CallLocal = true, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void RpcDart(Vector3 from, Vector3 to, int victimIndex)
    {
        long sender = Multiplayer.GetRemoteSenderId();
        if (sender == 0)
            sender = MyId; // local call
        if (!_netMatch || sender != _hunterPeer)
            return;

        OnDartFired(from, to);
        if (victimIndex < 0 || victimIndex >= AllPeople.Count)
            return;

        var victim = AllPeople[victimIndex];
        if (victim.IsOut)
            return;
        victim.Dart();

        int awake = _impostors.Count(p => !p.IsOut);
        if (CurrentMode == Mode.Hunter)
        {
            _hud.Flash(victim.IsImpostor
                ? (awake > 0 ? $"Impostor down! {awake} left." : "That was the last impostor!")
                : $"That was an innocent person!  -{WrongDartPenalty:0} seconds", 3f);
        }
        else if (victim == _player)
            _hud.Flash("You've been darted! You're out - watch the rest of the round.", 4f);
        else if (victim.IsImpostor)
            _hud.Flash($"An impostor was darted! {awake} still awake.", 3f);
        else
            _hud.Flash("The hunter darted an innocent person!", 2.5f);

        if (NetSession.IsHost && !victim.IsImpostor && _state == State.Playing)
            _timeLeft -= WrongDartPenalty;
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void RpcSnore(int index)
    {
        if (!_netMatch || index < 0 || index >= AllPeople.Count)
            return;
        var p = AllPeople[index];
        if (p.OwnerPeer != Multiplayer.GetRemoteSenderId())
            return;
        if (p.IsPuppet)
            p.PlayRemoteSnore();
        if (CurrentMode == Mode.Hunter)
            _hud.Flash("You hear someone snoring...", 2.5f);
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void RpcRequestDrink(int drinkIndex, int personIndex)
    {
        if (!NetSession.IsHost || personIndex < 0 || personIndex >= AllPeople.Count)
            return;
        if (AllPeople[personIndex].OwnerPeer != Multiplayer.GetRemoteSenderId())
            return;
        HostGrantDrink(drinkIndex, personIndex);
    }

    /// <summary>The host decides who gets a can (two players can't drink the same one).</summary>
    private void HostGrantDrink(int drinkIndex, int personIndex)
    {
        if (drinkIndex < 0 || drinkIndex >= _drinks.Count || personIndex < 0 || personIndex >= AllPeople.Count)
            return;
        var drink = _drinks[drinkIndex];
        var person = AllPeople[personIndex];
        if (!drink.Active || person.IsAsleep || person.GlobalPosition.DistanceTo(drink.GlobalPosition) > 3f)
            return;
        Rpc(MethodName.RpcDrinkConsumed, drinkIndex, personIndex);
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void RpcDrinkConsumed(int drinkIndex, int personIndex)
    {
        if (drinkIndex < 0 || drinkIndex >= _drinks.Count || personIndex < 0 || personIndex >= AllPeople.Count)
            return;
        var drink = _drinks[drinkIndex];
        if (!drink.Active)
            return;
        drink.Consume(Now + DrinkRespawnDelay());
        PlayCanSound(drink);

        var person = AllPeople[personIndex];
        if (!person.IsPuppet && person.UsesEnergy)
            person.AddEnergy(PersonBody.MaxEnergy * Settings.RefillFraction);
        else
            person.Model.PlayDrink();
        OnDrinkTaken(person);
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void RpcDrinkRespawn(int drinkIndex, Vector3 position)
    {
        if (drinkIndex >= 0 && drinkIndex < _drinks.Count)
            _drinks[drinkIndex].Respawn(position);
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, CallLocal = true, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void RpcPersonLeft(int index, string name)
    {
        if (!_netMatch || index < 0 || index >= AllPeople.Count)
            return;
        var p = AllPeople[index];
        if (!p.IsOut)
            p.Dart(); // falls asleep for the rest of the round
        _hud.Flash($"{name} left the game.", 3f);
    }
}
