using Godot;
using System.Collections.Generic;

/// <summary>
/// Hunter's screen markers for people who just drank an energy drink:
/// a yellow "!" circle over them, or an arrow at the edge of the screen pointing their way.
/// </summary>
public partial class RevealIndicator : Control
{
    public struct Marker
    {
        public Vector2 Position;   // screen position (already clamped to the edge if off-screen)
        public bool OnScreen;
        public Vector2 Direction;  // from the screen centre, for the arrow
        public float Distance;
        public float Alpha;
    }

    private readonly List<Marker> _markers = new();

    public void SetMarkers(List<Marker> markers)
    {
        _markers.Clear();
        _markers.AddRange(markers);
        QueueRedraw();
    }

    public override void _Draw()
    {
        var font = ThemeDB.FallbackFont;
        foreach (var m in _markers)
        {
            var yellow = new Color(1f, 0.85f, 0.1f, m.Alpha);
            var dark = new Color(0.2f, 0.08f, 0f, m.Alpha);
            DrawCircle(m.Position, 22f, dark);
            DrawArc(m.Position, 22f, 0f, Mathf.Tau, 32, yellow, 4f);
            DrawString(font, m.Position + new Vector2(-6f, 11f), "!", HorizontalAlignment.Left, -1, 30, yellow);
            DrawString(font, m.Position + new Vector2(-24f, 44f), $"{m.Distance:0} m", HorizontalAlignment.Left, -1, 16, yellow);

            if (!m.OnScreen)
            {
                // Arrow pointing toward the person
                Vector2 dir = m.Direction;
                Vector2 tip = m.Position + dir * 38f;
                Vector2 side = new Vector2(-dir.Y, dir.X) * 10f;
                DrawColoredPolygon(new[] { tip, m.Position + dir * 24f + side, m.Position + dir * 24f - side }, yellow);
            }
        }
    }
}
