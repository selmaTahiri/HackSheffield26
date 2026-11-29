using Godot;
using System;

/// <summary>
/// In-game "Game settings" screen. Edits GameSettings.Saved and saves after every change.
/// </summary>
public partial class SettingsPanel : Control
{
    public event Action Closed;

    private OptionButton _beacon;
    private HSlider _follow;
    private Label _followValue;
    private Control[] _followRow;
    private OptionButton _refill;
    private HSlider _reload;
    private Label _reloadValue;
    private HSlider _respawn;
    private Label _respawnValue;
    private bool _loading;

    private static readonly float[] RefillChoices = { 0.5f, 0.75f, 1f };

    public override void _Ready()
    {
        SetAnchorsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;

        var shade = new ColorRect { Color = new Color(0f, 0f, 0f, 0.55f), MouseFilter = MouseFilterEnum.Ignore };
        shade.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(shade);

        var center = new CenterContainer { MouseFilter = MouseFilterEnum.Ignore };
        center.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(center);

        var box = new VBoxContainer();
        box.AddThemeConstantOverride("separation", 18);
        center.AddChild(box);

        box.AddChild(Text("GAME SETTINGS", 48, new Color(0.95f, 0.9f, 0.75f), HorizontalAlignment.Center));

        var grid = new GridContainer { Columns = 3 };
        grid.AddThemeConstantOverride("h_separation", 18);
        grid.AddThemeConstantOverride("v_separation", 16);
        box.AddChild(grid);

        // Drink beacon mode
        _beacon = new OptionButton { CustomMinimumSize = new Vector2(320f, 40f) };
        _beacon.AddItem($"Shows where they drank ({GameSettings.LastPositionSeconds:0} s)");
        _beacon.AddItem("Follows the drinker");
        _beacon.ItemSelected += i =>
        {
            Settings.Beacon = (GameSettings.BeaconMode)(int)i;
            Changed();
        };
        AddRow(grid, "Drink beacon", _beacon, new Label());

        // Follow time (only when the beacon follows)
        _follow = Slider(1, 10, 0.5);
        _followValue = Text("", 20, Colors.White, HorizontalAlignment.Left);
        _follow.ValueChanged += v =>
        {
            Settings.FollowSeconds = (float)v;
            Changed();
        };
        _followRow = AddRow(grid, "Follow time", _follow, _followValue);

        // Refill amount
        _refill = new OptionButton { CustomMinimumSize = new Vector2(320f, 40f) };
        _refill.AddItem("50% of the bar");
        _refill.AddItem("75% of the bar");
        _refill.AddItem("100% (full bar)");
        _refill.ItemSelected += i =>
        {
            Settings.RefillFraction = RefillChoices[Mathf.Clamp((int)i, 0, RefillChoices.Length - 1)];
            Changed();
        };
        AddRow(grid, "Energy drink refill", _refill, new Label());

        // Hunter reload time
        _reload = Slider(0.5, 6, 0.5);
        _reloadValue = Text("", 20, Colors.White, HorizontalAlignment.Left);
        _reload.ValueChanged += v =>
        {
            Settings.HunterReload = (float)v;
            Changed();
        };
        AddRow(grid, "Hunter reload time", _reload, _reloadValue);

        // Drink respawn
        _respawn = Slider(2, 30, 1);
        _respawnValue = Text("", 20, Colors.White, HorizontalAlignment.Left);
        _respawn.ValueChanged += v =>
        {
            Settings.DrinkRespawn = (float)v;
            Changed();
        };
        AddRow(grid, "New can appears after", _respawn, _respawnValue);

        box.AddChild(Text("In LAN games, the host's settings are used for everyone.", 15,
            new Color(0.8f, 0.8f, 0.75f), HorizontalAlignment.Center));

        var buttons = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        buttons.AddThemeConstantOverride("separation", 16);
        box.AddChild(buttons);
        var reset = Button("Reset to defaults");
        reset.Pressed += () =>
        {
            Settings.ResetToDefaults();
            Settings.Save();
            Refresh();
        };
        buttons.AddChild(reset);
        var back = Button("Back");
        back.Pressed += () => Closed?.Invoke();
        buttons.AddChild(back);

        Refresh();
    }

    private static GameSettings Settings => GameSettings.Saved;

    /// <summary>Put the saved values into the controls.</summary>
    public void Refresh()
    {
        if (_beacon == null)
            return;
        _loading = true;
        var s = Settings;
        _beacon.Select((int)s.Beacon);
        _follow.Value = s.FollowSeconds;
        _refill.Select(Math.Max(0, Array.IndexOf(RefillChoices, s.RefillFraction)));
        _reload.Value = s.HunterReload;
        _respawn.Value = s.DrinkRespawn;
        _loading = false;
        UpdateLabels();
    }

    private void Changed()
    {
        UpdateLabels();
        if (!_loading)
            Settings.Save();
    }

    private void UpdateLabels()
    {
        var s = Settings;
        _followValue.Text = $"{s.FollowSeconds:0.#} s";
        _reloadValue.Text = $"{s.HunterReload:0.#} s";
        _respawnValue.Text = $"{s.DrinkRespawn:0} s";
        bool follow = s.Beacon == GameSettings.BeaconMode.FollowDrinker;
        foreach (var c in _followRow)
            c.Visible = follow;
    }

    // ---------------------------------------------------------------- helpers

    private static Control[] AddRow(GridContainer grid, string name, Control control, Control value)
    {
        var label = Text(name, 20, Colors.White, HorizontalAlignment.Right);
        label.CustomMinimumSize = new Vector2(240f, 0f);
        grid.AddChild(label);
        grid.AddChild(control);
        value.CustomMinimumSize = new Vector2(70f, 0f);
        grid.AddChild(value);
        return new[] { label, control, value };
    }

    private static HSlider Slider(double min, double max, double step) => new()
    {
        MinValue = min,
        MaxValue = max,
        Step = step,
        CustomMinimumSize = new Vector2(320f, 32f),
        SizeFlagsVertical = SizeFlags.ShrinkCenter,
    };

    private static Label Text(string text, int size, Color color, HorizontalAlignment align)
    {
        var label = new Label { Text = text, HorizontalAlignment = align, VerticalAlignment = VerticalAlignment.Center };
        label.AddThemeFontSizeOverride("font_size", size);
        label.AddThemeColorOverride("font_color", color);
        label.AddThemeColorOverride("font_outline_color", new Color(0f, 0f, 0f, 0.8f));
        label.AddThemeConstantOverride("outline_size", Math.Max(2, size / 8));
        return label;
    }

    private static Button Button(string text)
    {
        var b = new Button { Text = text, CustomMinimumSize = new Vector2(240f, 50f) };
        b.AddThemeFontSizeOverride("font_size", 22);
        return b;
    }
}
