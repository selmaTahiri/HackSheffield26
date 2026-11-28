using Godot;

/// <summary>
/// Lets the player control a PersonBody (Impostor mode). Add as a child of the player's PersonBody.
/// WASD move (relative to the camera), Shift sprint, Ctrl slow walk, E drink a can nearby.
/// The crowd is erratic: turn suddenly, change pace, sprint now and then - or the hunter will notice.
/// </summary>
public partial class PlayerController : Node
{
    public CameraRig Rig;
    public const float PickupRange = 1.7f;

    private PersonBody _body;

    public override void _Ready()
    {
        _body = GetParent<PersonBody>();
    }

    public override void _PhysicsProcess(double delta)
    {
        if (_body.IsAsleep || !Game.Instance.IsPlaying)
        {
            _body.MoveIntent = Vector3.Zero;
            _body.WantsSprint = false;
            return;
        }

        Vector2 input = Input.GetVector("move_left", "move_right", "move_forward", "move_back");
        float yaw = Rig != null ? Rig.Yaw : 0f;
        var forward = new Vector3(-Mathf.Sin(yaw), 0f, -Mathf.Cos(yaw));
        var right = new Vector3(Mathf.Cos(yaw), 0f, -Mathf.Sin(yaw));

        Vector3 move = right * input.X + forward * -input.Y;
        if (move.LengthSquared() > 1f)
            move = move.Normalized();
        float pace = Input.IsActionPressed("walk_slow") ? 0.5f : 1f;

        _body.MoveIntent = move * pace;
        _body.WantsSprint = Input.IsActionPressed("sprint");

        if (Input.IsActionJustPressed("use"))
        {
            var drink = Game.Instance.NearestDrink(_body.GlobalPosition);
            if (drink != null && drink.GlobalPosition.DistanceTo(_body.GlobalPosition) < PickupRange)
                Game.Instance.TryPickupDrink(_body, drink);
        }
    }
}
