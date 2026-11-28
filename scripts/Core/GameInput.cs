using Godot;

/// <summary>
/// Registers all controls in code, so you don't have to set up the Input Map by hand.
/// Uses PHYSICAL keys: on an AZERTY keyboard "W A S D" automatically become "Z Q S D".
/// </summary>
public static class GameInput
{
    public static void Setup()
    {
        AddKey("move_forward", Key.W);
        AddKey("move_back", Key.S);
        AddKey("move_left", Key.A);
        AddKey("move_right", Key.D);
        AddKey("sprint", Key.Shift);
        AddKey("walk_slow", Key.Ctrl);
        AddKey("use", Key.E);
        AddKey("pause", Key.Escape);
        AddMouse("shoot", MouseButton.Left);
        AddMouse("aim", MouseButton.Right);
    }

    private static void AddKey(string action, Key key)
    {
        if (InputMap.HasAction(action))
            return;
        InputMap.AddAction(action);
        InputMap.ActionAddEvent(action, new InputEventKey { PhysicalKeycode = key });
    }

    private static void AddMouse(string action, MouseButton button)
    {
        if (InputMap.HasAction(action))
            return;
        InputMap.AddAction(action);
        InputMap.ActionAddEvent(action, new InputEventMouseButton { ButtonIndex = button });
    }
}
