using Godot;
using System.Collections.Generic;
using System.Linq;

/// <summary>
/// LAN session data that must survive scene reloads (the game reloads main.tscn between rounds).
/// The network connection itself lives on the SceneTree, so it also survives reloads.
/// </summary>
public static class NetSession
{
    public const int Port = 7777;
    public const int MaxClients = 4;          // + the host = 5 players (1 hunter + 4 impostors)

    // Hunter choice values (anything else = a peer id)
    public const long HunterRandom = 0;
    public const long HunterTurns = -1;

    /// <summary>True while hosting or connected to a host.</summary>
    public static bool Active;
    public static bool IsHost;
    public static string MyName = "Player";
    public static string LastIp = "192.168.1.";

    /// <summary>peer id -> player name (host is always id 1).</summary>
    public static readonly Dictionary<long, string> Players = new();
    public static long HunterChoice = HunterRandom;
    public static long LastHunter;

    // Match about to start (set just before the scene reload)
    public static bool MatchPending;
    public static long Seed;
    public static long HunterPeer;
    public static long[] ImpostorPeers = System.Array.Empty<long>();
    /// <summary>The host's game settings for the current match.</summary>
    public static GameSettings MatchSettings;

    /// <summary>Message to show on the main menu (e.g. "The host left").</summary>
    public static string Notice = "";

    public static long[] SortedIds() => Players.Keys.OrderBy(id => id).ToArray();

    public static string NameOf(long id) => Players.TryGetValue(id, out var n) ? n : $"Player {id}";

    public static void Reset()
    {
        Active = false;
        IsHost = false;
        Players.Clear();
        MatchPending = false;
        HunterChoice = HunterRandom;
        LastHunter = 0;
        ImpostorPeers = System.Array.Empty<long>();
    }

    /// <summary>This computer's LAN addresses, to tell your friends which IP to join.</summary>
    public static string LocalAddresses()
    {
        var list = IP.GetLocalAddresses()
            .Where(a => a.StartsWith("192.168.") || a.StartsWith("10.") || a.StartsWith("172."))
            .ToList();
        return list.Count == 0 ? "unknown (check your network settings)" : string.Join("  or  ", list);
    }
}
