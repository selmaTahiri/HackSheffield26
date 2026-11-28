/// <summary>
/// Physics layers used by the game.
///  World   : ground, trees, rocks, invisible walls (solid, block sight and darts)
///  People  : everybody in the crowd (NPCs, player, impostors)
///  Foliage : bushes - you can walk through them, but they block the hunter's sight
///  Hunter  : the hunter (AI or player)
/// </summary>
public static class Layers
{
    public const uint World = 1;
    public const uint People = 2;
    public const uint Foliage = 4;
    public const uint Hunter = 8;
}
