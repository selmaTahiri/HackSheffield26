using Godot;

/// <summary>
/// Game rules you can change in the Settings screen. They're saved on this computer
/// (user://settings.cfg) and kept between sessions. In a LAN game the host's settings are sent
/// to everyone when the round starts, so all players use the same rules.
/// </summary>
public class GameSettings
{
    public enum BeaconMode { LastPosition = 0, FollowDrinker = 1 }

    private const string Path = "user://settings.cfg";

    /// <summary>How long the beacon stays on the spot in "last position" mode.</summary>
    public const float LastPositionSeconds = 2f;

    // ---- the settings (defaults) ----
    public BeaconMode Beacon = BeaconMode.LastPosition;
    public float FollowSeconds = 3f;       // beacon follow time, 1 - 10 s
    public float RefillFraction = 1f;      // 0.5, 0.75 or 1
    public float HunterReload = 3f;        // seconds between darts, 0.5 - 6
    public float DrinkRespawn = 8f;        // average seconds before a drunk can reappears, 2 - 30

    /// <summary>Seconds the beacon lasts with the current mode.</summary>
    public float BeaconSeconds => Beacon == BeaconMode.FollowDrinker ? FollowSeconds : LastPositionSeconds;

    // ---- the copy saved on this computer ----
    private static GameSettings _saved;
    public static GameSettings Saved => _saved ??= Load();

    public void ResetToDefaults()
    {
        var d = new GameSettings();
        Beacon = d.Beacon;
        FollowSeconds = d.FollowSeconds;
        RefillFraction = d.RefillFraction;
        HunterReload = d.HunterReload;
        DrinkRespawn = d.DrinkRespawn;
    }

    // ---- save / load ----
    public void Save()
    {
        var cf = new ConfigFile();
        cf.SetValue("rules", "beacon", (int)Beacon);
        cf.SetValue("rules", "follow_seconds", FollowSeconds);
        cf.SetValue("rules", "refill_fraction", RefillFraction);
        cf.SetValue("rules", "hunter_reload", HunterReload);
        cf.SetValue("rules", "drink_respawn", DrinkRespawn);
        cf.Save(Path);
    }

    private static GameSettings Load()
    {
        var s = new GameSettings();
        var cf = new ConfigFile();
        if (cf.Load(Path) != Error.Ok)
            return s;
        s.Beacon = (BeaconMode)cf.GetValue("rules", "beacon", (int)s.Beacon).AsInt32();
        s.FollowSeconds = cf.GetValue("rules", "follow_seconds", s.FollowSeconds).AsSingle();
        s.RefillFraction = cf.GetValue("rules", "refill_fraction", s.RefillFraction).AsSingle();
        s.HunterReload = cf.GetValue("rules", "hunter_reload", s.HunterReload).AsSingle();
        s.DrinkRespawn = cf.GetValue("rules", "drink_respawn", s.DrinkRespawn).AsSingle();
        s.Clamp();
        return s;
    }

    private void Clamp()
    {
        FollowSeconds = Mathf.Clamp(FollowSeconds, 1f, 10f);
        RefillFraction = Mathf.Clamp(RefillFraction, 0.5f, 1f);
        HunterReload = Mathf.Clamp(HunterReload, 0.5f, 6f);
        DrinkRespawn = Mathf.Clamp(DrinkRespawn, 2f, 30f);
    }

    // ---- sending over the network ----
    public float[] ToArray() => new[] { (float)Beacon, FollowSeconds, RefillFraction, HunterReload, DrinkRespawn };

    public static GameSettings FromArray(float[] a)
    {
        var s = new GameSettings();
        if (a == null || a.Length < 5)
            return s;
        s.Beacon = (BeaconMode)(int)a[0];
        s.FollowSeconds = a[1];
        s.RefillFraction = a[2];
        s.HunterReload = a[3];
        s.DrinkRespawn = a[4];
        s.Clamp();
        return s;
    }
}
