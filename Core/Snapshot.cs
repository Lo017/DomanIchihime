namespace DomanIchihime.Core;

public sealed record Snapshot(
    Round Round,
    ActionRecord[] Records,
    int Wall,
    uint[] Indicators,
    int ReplacementCost,
    int Drawn = -1,
    int Stage = 0,
    int[]? Menu = null,
    int CurrentSeat = -1,
    int[]? RiverCounts = null,
    int[]? MeldCounts = null,
    bool ChoosingReach = false,
    bool ChoosingChi = false)
{
    public int DecisionStage => ChoosingChi ? 21 : Stage;

    public int DiscardAt(int index, int handCount)
    {
        if (DecisionStage != 14 || handCount % 3 != 2 || index < 0 || index >= handCount)
            return -1;
        if (index < Round.Tiles.Length)
            return Tile.FromGame(Round.Tiles[index]);
        return index == Round.Tiles.Length && Drawn >= 0 ? Tile.FromGame((uint)Drawn) : -1;
    }

    public int DiscardIndex(int action, int handCount)
    {
        if (Stage != 14 || action is < 0 or > 36)
            return -1;

        var tiles = Round.Tiles;
        if (Drawn >= 0 && handCount == tiles.Length + 1 && Tile.FromGame((uint)Drawn) == action)
            return tiles.Length;
        for (var index = 0; index < tiles.Length; index++)
            if (Tile.FromGame(tiles[index]) == action)
                return index;
        return -1;
    }
}
