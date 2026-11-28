using Godot;

/// <summary>Black circle mask with crosshair, drawn when the hunter uses his scope.</summary>
public partial class ScopeOverlay : Control
{
    public override void _Draw()
    {
        Vector2 size = Size;
        Vector2 center = size / 2f;
        float radius = Mathf.Min(size.X, size.Y) * 0.42f;
        float thickness = size.Length();

        // A very thick ring covers everything outside the circle
        DrawArc(center, radius + thickness / 2f, 0f, Mathf.Tau, 96, Colors.Black, thickness);
        DrawArc(center, radius, 0f, Mathf.Tau, 96, new Color(0.05f, 0.05f, 0.05f), 6f);

        var line = new Color(0f, 0f, 0f, 0.85f);
        DrawLine(center - new Vector2(radius, 0f), center - new Vector2(18f, 0f), line, 2f);
        DrawLine(center + new Vector2(18f, 0f), center + new Vector2(radius, 0f), line, 2f);
        DrawLine(center - new Vector2(0f, radius), center - new Vector2(0f, 18f), line, 2f);
        DrawLine(center + new Vector2(0f, 18f), center + new Vector2(0f, radius), line, 2f);
        DrawCircle(center, 2f, new Color(0.9f, 0.1f, 0.1f));
    }

    public override void _Notification(int what)
    {
        if (what == NotificationResized)
            QueueRedraw();
    }
}
