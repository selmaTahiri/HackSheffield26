using Godot;
using System;
using System.Collections.Generic;

/// <summary>All the UI, built in code: main menu, LAN lobby, in-game HUD, scope overlay, end screen.</summary>
public partial class Hud : CanvasLayer
{
    private Control _menu;
    private Control _lobby;
    private Control _game;
    private Control _end;
    private SettingsPanel _settings;
    private Control _returnTo;

    // menu
    private Label _menuNotice;

    // lobby
    private Label _lobbyStatus;
    private Control _connectBox;
    private Control _roomBox;
    private LineEdit _nameEdit;
    private LineEdit _ipEdit;
    private Label _playersLabel;
    private OptionButton _hunterPick;
    private Label _hunterText;
    private Button _startBtn;
    private Button _lobbySettingsBtn;
    private readonly List<long> _pickChoices = new();
    private string _pickSignature = "";

    // game
    private Label _info;
    private Label _message;
    private Label _crosshair;
    private Label _warning;
    private Label _prompt;
    private ProgressBar _energy;
    private StyleBoxFlat _energyFill;
    private VBoxContainer _barsBox;
    private Label _suspicionLabel;
    private ProgressBar _suspicion;
    private StyleBoxFlat _suspicionFill;
    private ScopeOverlay _scope;
    private RevealIndicator _reveal;
    private float _messageTime;

    // end
    private Label _endTitle;
    private Label _endText;
    private Button _againBtn;
    private Button _menuBtn;

    public event Action<Game.Mode> StartRequested;
    public event Action AgainRequested;
    public event Action MenuRequested;

    public event Action MultiplayerRequested;
    public event Action LobbyBackRequested;
    public event Action<string> HostRequested;
    public event Action<string, string> JoinRequested;
    public event Action LeaveRequested;
    public event Action LobbyStartRequested;
    public event Action<long> HunterChoiceChanged;

    public override void _Ready()
    {
        BuildMenu();
        BuildLobby();
        BuildGameHud();
        BuildEnd();
        _settings = new SettingsPanel { Visible = false };
        AddChild(_settings);
        _settings.Closed += () =>
        {
            _settings.Visible = false;
            if (_returnTo != null)
                _returnTo.Visible = true;
        };
        ShowMenu();
    }

    // ================================================================ public API

    /// <summary>Open the Game settings screen; Back returns to the screen it was opened from.</summary>
    public void ShowSettings()
    {
        _returnTo = _lobby.Visible ? _lobby : _menu;
        _menu.Visible = false;
        _lobby.Visible = false;
        _settings.Refresh();
        _settings.Visible = true;
    }

    public void ShowMenu()
    {
        _menu.Visible = true;
        _lobby.Visible = false;
        _game.Visible = false;
        _end.Visible = false;
    }

    public void SetMenuNotice(string text) => _menuNotice.Text = text;

    public void ShowLobby(string name, string ip)
    {
        _menu.Visible = false;
        _lobby.Visible = true;
        _game.Visible = false;
        _end.Visible = false;
        _nameEdit.Text = name;
        _ipEdit.Text = ip;
    }

    public void SetLobbyStatus(string text) => _lobbyStatus.Text = text;

    /// <summary>Update the lobby: connection state, player list and who will be the hunter.</summary>
    public void SetLobby(bool connected, bool isHost, long[] ids, string[] names, long hunterChoice, long myId)
    {
        _connectBox.Visible = !connected;
        _roomBox.Visible = connected;
        if (!connected)
            return;

        var lines = new List<string> { $"Players ({ids.Length}/{NetSession.MaxClients + 1}):" };
        for (int i = 0; i < ids.Length; i++)
        {
            string tags = (ids[i] == 1 ? "  [host]" : "") + (ids[i] == myId ? "  (you)" : "");
            lines.Add($"   {names[i]}{tags}");
        }
        _playersLabel.Text = string.Join("\n", lines);

        // Hunter choice: a dropdown for the host, plain text for everyone else
        _hunterPick.Visible = isHost;
        _hunterText.Visible = !isHost;
        _startBtn.Visible = isHost;
        _lobbySettingsBtn.Visible = isHost; // the host's settings are the ones used
        _startBtn.Disabled = ids.Length < 2;
        _startBtn.Text = ids.Length < 2 ? "Waiting for players..." : "START";

        string signature = string.Join(",", names) + "|" + hunterChoice;
        if (isHost && signature != _pickSignature)
        {
            _pickSignature = signature;
            _hunterPick.Clear();
            _pickChoices.Clear();
            AddPick("Random", NetSession.HunterRandom);
            AddPick("Take turns", NetSession.HunterTurns);
            for (int i = 0; i < ids.Length; i++)
                AddPick(names[i], ids[i]);
            int selected = Math.Max(0, _pickChoices.IndexOf(hunterChoice));
            _hunterPick.Select(selected);
        }

        string choiceName = hunterChoice == NetSession.HunterRandom ? "random"
            : hunterChoice == NetSession.HunterTurns ? "taking turns"
            : Array.IndexOf(ids, hunterChoice) is int k && k >= 0 ? names[k] : "random";
        _hunterText.Text = $"Hunter: {choiceName}";
    }

    private void AddPick(string text, long choice)
    {
        _hunterPick.AddItem(text);
        _pickChoices.Add(choice);
    }

    public void ShowGame(Game.Mode mode, bool online)
    {
        _menu.Visible = false;
        _lobby.Visible = false;
        _end.Visible = false;
        _game.Visible = true;
        _crosshair.Visible = mode == Game.Mode.Hunter;
        _barsBox.Visible = mode == Game.Mode.Impostor;
        // Against a human hunter there is no suspicion meter - only the energy bar
        _suspicionLabel.Visible = !online;
        _suspicion.Visible = !online;
        _prompt.Text = "";
        _warning.Visible = false;
    }

    public void ShowEnd(bool win, string text, bool online, bool isHost)
    {
        _game.Visible = false;
        _end.Visible = true;
        _endTitle.Text = win ? "YOU WIN" : "YOU LOSE";
        _endTitle.AddThemeColorOverride("font_color", win ? new Color(0.5f, 1f, 0.5f) : new Color(1f, 0.4f, 0.35f));
        _endText.Text = online && !isHost ? text + "\n\nWaiting for the host to start the next round..." : text;
        _scope.Visible = false;

        _againBtn.Visible = !online || isHost;
        _menuBtn.Text = !online ? "Main menu" : isHost ? "Back to lobby" : "Leave game";
    }

    public void SetInfo(string text) => _info.Text = text;

    public void Flash(string text, float seconds = 3f)
    {
        _message.Text = text;
        _messageTime = seconds;
    }

    public void SetSuspicion(float value01, bool aimedAt)
    {
        _suspicion.Value = value01;
        _suspicionFill.BgColor = new Color(1f, 0.85f, 0.2f).Lerp(new Color(1f, 0.15f, 0.1f), value01);
        _warning.Visible = aimedAt;
    }

    public void SetWarning(bool aimedAt) => _warning.Visible = aimedAt;

    public void SetScope(bool on) => _scope.Visible = on;

    public void SetEnergy(float value01)
    {
        _energy.Value = value01;
        _energyFill.BgColor = new Color(1f, 0.25f, 0.2f).Lerp(new Color(0.3f, 0.9f, 0.4f), Mathf.Clamp(value01 * 1.6f, 0f, 1f));
    }

    public void SetPrompt(string text) => _prompt.Text = text;

    public void SetBarsVisible(bool on) => _barsBox.Visible = on;

    public void SetRevealMarkers(System.Collections.Generic.List<RevealIndicator.Marker> markers) => _reveal.SetMarkers(markers);

    public void SetCrosshair(bool on) => _crosshair.Visible = on;

    public override void _Process(double delta)
    {
        _messageTime -= (float)delta;
        float alpha = Mathf.Clamp(_messageTime, 0f, 1f);
        _message.Modulate = new Color(1f, 1f, 1f, alpha);
        if (_warning.Visible)
            _warning.Modulate = new Color(1f, 1f, 1f, 0.6f + 0.4f * Mathf.Sin(Time.GetTicksMsec() / 90f));
    }

    // ================================================================ building

    private void BuildMenu()
    {
        _menu = FullRect(new Control());
        AddChild(_menu);
        _menu.AddChild(FullRect(new ColorRect { Color = new Color(0f, 0f, 0f, 0.35f) }));

        var center = FullRect(new CenterContainer());
        _menu.AddChild(center);
        var box = new VBoxContainer();
        box.AddThemeConstantOverride("separation", 12);
        center.AddChild(box);

        box.AddChild(MakeLabel("HERD HUNT", 64, new Color(0.95f, 0.9f, 0.75f)));
        box.AddChild(MakeLabel("Blend into the crowd... or find who doesn't belong.", 20, new Color(0.85f, 0.85f, 0.8f)));
        _menuNotice = MakeLabel("", 18, new Color(1f, 0.7f, 0.5f));
        box.AddChild(_menuNotice);

        var impostorBtn = MakeButton("Play as an IMPOSTOR");
        impostorBtn.Pressed += () => StartRequested?.Invoke(Game.Mode.Impostor);
        box.AddChild(impostorBtn);
        box.AddChild(MakeLabel("Hide in the crowd until the timer ends. The crowd moves erratically - so must you.\n" +
                               "Energy drains fast: drink a can (E) - but drinking sets off a beacon. Run dry and you SNORE.", 15,
            new Color(0.8f, 0.8f, 0.75f)));

        var hunterBtn = MakeButton("Play as the HUNTER");
        hunterBtn.Pressed += () => StartRequested?.Invoke(Game.Mode.Hunter);
        box.AddChild(hunterBtn);
        box.AddChild(MakeLabel("3 impostors hide in the crowd. Put them to sleep with your tranquiliser rifle.\n" +
                               "Drinkers set off a beacon, snorers flash red. Darting an innocent costs 45 s.", 15,
            new Color(0.8f, 0.8f, 0.75f)));

        var lanBtn = MakeButton("Multiplayer (LAN)");
        lanBtn.Pressed += () => MultiplayerRequested?.Invoke();
        box.AddChild(lanBtn);

        var settingsBtn = MakeButton("Game settings");
        settingsBtn.Pressed += ShowSettings;
        box.AddChild(settingsBtn);

        var quitBtn = MakeButton("Quit");
        quitBtn.Pressed += () => GetTree().Quit();
        box.AddChild(quitBtn);

        box.AddChild(MakeLabel(
            "Impostor: WASD move  |  Shift sprint  |  Ctrl slow walk  |  E drink\n" +
            "Hunter: WASD move  |  Shift sprint  |  Right click aim  |  Left click fire a dart\n" +
            "Esc: free the mouse (click to capture it again)", 14, new Color(0.7f, 0.7f, 0.65f)));
    }

    private void BuildLobby()
    {
        _lobby = FullRect(new Control());
        AddChild(_lobby);
        _lobby.AddChild(FullRect(new ColorRect { Color = new Color(0f, 0f, 0f, 0.5f) }));

        var center = FullRect(new CenterContainer());
        _lobby.AddChild(center);
        var box = new VBoxContainer();
        box.AddThemeConstantOverride("separation", 14);
        center.AddChild(box);

        box.AddChild(MakeLabel("LAN MULTIPLAYER", 48, new Color(0.95f, 0.9f, 0.75f)));
        _lobbyStatus = MakeLabel("", 17, new Color(0.9f, 0.9f, 0.85f));
        _lobbyStatus.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _lobbyStatus.CustomMinimumSize = new Vector2(680f, 0f);
        box.AddChild(_lobbyStatus);

        // ---- not connected yet: name, host, join
        var connect = new VBoxContainer();
        connect.AddThemeConstantOverride("separation", 12);
        _connectBox = connect;
        box.AddChild(connect);

        _nameEdit = new LineEdit { PlaceholderText = "Your name", MaxLength = 16, CustomMinimumSize = new Vector2(300f, 42f) };
        connect.AddChild(Row(MakeLabel("Your name", 20, Colors.White), _nameEdit));

        var hostBtn = MakeButton("HOST a game");
        hostBtn.Pressed += () => HostRequested?.Invoke(_nameEdit.Text);
        connect.AddChild(hostBtn);

        _ipEdit = new LineEdit { PlaceholderText = "Host IP, e.g. 192.168.1.23", CustomMinimumSize = new Vector2(300f, 42f) };
        var joinBtn = MakeButton("JOIN");
        joinBtn.CustomMinimumSize = new Vector2(140f, 42f);
        joinBtn.Pressed += () => JoinRequested?.Invoke(_nameEdit.Text, _ipEdit.Text);
        _ipEdit.TextSubmitted += _ => JoinRequested?.Invoke(_nameEdit.Text, _ipEdit.Text);
        connect.AddChild(Row(MakeLabel("Host IP", 20, Colors.White), _ipEdit, joinBtn));

        var backBtn = MakeButton("Back");
        backBtn.Pressed += () => LobbyBackRequested?.Invoke();
        connect.AddChild(backBtn);

        // ---- connected: player list, hunter choice, start
        var room = new VBoxContainer();
        room.AddThemeConstantOverride("separation", 12);
        _roomBox = room;
        box.AddChild(room);

        _playersLabel = MakeLabel("", 20, Colors.White, HorizontalAlignment.Left);
        room.AddChild(_playersLabel);

        _hunterPick = new OptionButton { CustomMinimumSize = new Vector2(300f, 42f) };
        _hunterPick.ItemSelected += index =>
        {
            if (index >= 0 && index < _pickChoices.Count)
                HunterChoiceChanged?.Invoke(_pickChoices[(int)index]);
        };
        _hunterText = MakeLabel("", 20, Colors.White, HorizontalAlignment.Left);
        room.AddChild(Row(MakeLabel("Hunter:", 20, Colors.White), _hunterPick, _hunterText));

        _startBtn = MakeButton("START");
        _startBtn.Pressed += () => LobbyStartRequested?.Invoke();
        room.AddChild(_startBtn);

        _lobbySettingsBtn = MakeButton("Game settings");
        _lobbySettingsBtn.Pressed += ShowSettings;
        room.AddChild(_lobbySettingsBtn);

        var leaveBtn = MakeButton("Leave");
        leaveBtn.Pressed += () => LeaveRequested?.Invoke();
        room.AddChild(leaveBtn);

        room.AddChild(MakeLabel("1 hunter vs everyone else. AI impostors join so there are always at least 3.",
            15, new Color(0.75f, 0.75f, 0.7f)));
    }

    private void BuildGameHud()
    {
        _game = FullRect(new Control());
        AddChild(_game);

        _scope = FullRect(new ScopeOverlay());
        _scope.Visible = false;
        _game.AddChild(_scope);

        _reveal = FullRect(new RevealIndicator());
        _game.AddChild(_reveal);

        _info = MakeLabel("", 20, Colors.White, HorizontalAlignment.Left);
        _info.Position = new Vector2(20f, 16f);
        _game.AddChild(_info);

        _message = MakeLabel("", 28, new Color(1f, 0.95f, 0.8f));
        _message.SetAnchorsPreset(Control.LayoutPreset.CenterTop);
        _message.Position = new Vector2(-500f, 70f);
        _message.Size = new Vector2(1000f, 40f);
        _game.AddChild(_message);

        _crosshair = MakeLabel("+", 30, new Color(1f, 1f, 1f, 0.8f));
        _crosshair.SetAnchorsPreset(Control.LayoutPreset.Center);
        _crosshair.Position = new Vector2(-20f, -22f);
        _crosshair.Size = new Vector2(40f, 40f);
        _game.AddChild(_crosshair);

        _warning = MakeLabel("SHE IS AIMING AT YOU", 30, new Color(1f, 0.2f, 0.15f));
        _warning.SetAnchorsPreset(Control.LayoutPreset.Center);
        _warning.Position = new Vector2(-400f, 80f);
        _warning.Size = new Vector2(800f, 40f);
        _game.AddChild(_warning);

        _barsBox = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        _barsBox.SetAnchorsPreset(Control.LayoutPreset.CenterBottom);
        _barsBox.Position = new Vector2(-180f, -130f);
        _barsBox.Size = new Vector2(360f, 100f);
        _game.AddChild(_barsBox);

        _suspicionLabel = MakeLabel("Hunter suspicion", 16, new Color(1f, 1f, 1f, 0.85f));
        _barsBox.AddChild(_suspicionLabel);
        _suspicionFill = new StyleBoxFlat { BgColor = new Color(1f, 0.85f, 0.2f) };
        _suspicion = MakeBar(_suspicionFill, 0);
        _barsBox.AddChild(_suspicion);

        _barsBox.AddChild(MakeLabel("Energy", 16, new Color(1f, 1f, 1f, 0.85f)));
        _energyFill = new StyleBoxFlat { BgColor = new Color(0.3f, 0.9f, 0.4f) };
        _energy = MakeBar(_energyFill, 1);
        _barsBox.AddChild(_energy);

        _prompt = MakeLabel("", 22, new Color(1f, 1f, 0.85f));
        _prompt.SetAnchorsPreset(Control.LayoutPreset.CenterBottom);
        _prompt.Position = new Vector2(-400f, -190f);
        _prompt.Size = new Vector2(800f, 36f);
        _game.AddChild(_prompt);
    }

    private void BuildEnd()
    {
        _end = FullRect(new Control());
        AddChild(_end);
        _end.AddChild(FullRect(new ColorRect { Color = new Color(0f, 0f, 0f, 0.55f) }));

        var center = FullRect(new CenterContainer());
        _end.AddChild(center);
        var box = new VBoxContainer();
        box.AddThemeConstantOverride("separation", 16);
        center.AddChild(box);

        _endTitle = MakeLabel("", 60, Colors.White);
        box.AddChild(_endTitle);
        _endText = MakeLabel("", 22, new Color(0.9f, 0.9f, 0.85f));
        box.AddChild(_endText);

        _againBtn = MakeButton("Play again");
        _againBtn.Pressed += () => AgainRequested?.Invoke();
        box.AddChild(_againBtn);
        _menuBtn = MakeButton("Main menu");
        _menuBtn.Pressed += () => MenuRequested?.Invoke();
        box.AddChild(_menuBtn);
    }

    // ================================================================ helpers

    private static T FullRect<T>(T control) where T : Control
    {
        control.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        control.MouseFilter = Control.MouseFilterEnum.Ignore;
        return control;
    }

    private static HBoxContainer Row(params Control[] children)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 12);
        foreach (var c in children)
            row.AddChild(c);
        return row;
    }

    private static ProgressBar MakeBar(StyleBoxFlat fill, double value)
    {
        var bar = new ProgressBar
        {
            MinValue = 0,
            MaxValue = 1,
            Step = 0.001,
            Value = value,
            ShowPercentage = false,
            CustomMinimumSize = new Vector2(360f, 16f),
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        bar.AddThemeStyleboxOverride("fill", fill);
        bar.AddThemeStyleboxOverride("background", new StyleBoxFlat { BgColor = new Color(0f, 0f, 0f, 0.5f) });
        return bar;
    }

    private static Label MakeLabel(string text, int size, Color color,
        HorizontalAlignment align = HorizontalAlignment.Center)
    {
        var label = new Label
        {
            Text = text,
            HorizontalAlignment = align,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        label.AddThemeFontSizeOverride("font_size", size);
        label.AddThemeColorOverride("font_color", color);
        label.AddThemeColorOverride("font_outline_color", new Color(0f, 0f, 0f, 0.8f));
        label.AddThemeConstantOverride("outline_size", Math.Max(2, size / 8));
        return label;
    }

    private static Button MakeButton(string text)
    {
        var button = new Button { Text = text, CustomMinimumSize = new Vector2(360f, 52f) };
        button.AddThemeFontSizeOverride("font_size", 24);
        return button;
    }
}
