namespace DomanIchihime.Core;

internal static class OpenYaku
{
    public static (bool Ron, bool Tsumo) Check(IReadOnlyList<int> hand, IReadOnlyList<int[]> melds, int concealedKans,
        int discard, int win, int roundWind, int seatWind)
    {
        Span<int> counts = stackalloc int[34];
        counts.Clear();
        foreach (var tile in hand)
            counts[Tile.Kind(tile)]++;
        if (discard >= 0)
            counts[Tile.Kind(discard)]--;
        counts[win]++;

        Span<int> groups = stackalloc int[4];
        var kans = 0;
        for (var i = 0; i < melds.Count; i++)
        {
            var meld = melds[i];
            var first = Tile.Kind(meld[0]);
            if (meld.Length == 4)
                kans++;
            groups[i] = first == Tile.Kind(meld[1]) ? first : SEQUENCE + meld.Min(Tile.Kind);
        }

        var best = 0;
        for (var pair = 0; pair < counts.Length; pair++)
        {
            if (counts[pair] < 2)
                continue;
            counts[pair] -= 2;
            best = Math.Max(best, Split(counts, groups, melds.Count, pair, win, melds.Count, concealedKans, kans,
                roundWind, seatWind));
            counts[pair] += 2;
            if (best == 2)
                break;
        }

        return (best == 2, best > 0);
    }

    private static int Split(Span<int> counts, Span<int> groups, int depth, int pair, int win, int fixedGroups,
        int concealedKans, int kans, int roundWind, int seatWind)
    {
        var kind = counts.IndexOfAnyExcept(0);
        if (depth == 4)
        {
            if (kind >= 0)
                return 0;
            var outside = IsOutside(pair);
            var simple = !outside;
            var suits = pair >= 27 ? 0 : 1 << (pair / 9);
            var concealed = concealedKans;
            var winInSequence = false;
            var winInTriplet = false;
            var sequences = 0;
            var triples = 0;
            for (var i = 0; i < 4; i++)
            {
                var group = groups[i];
                var tile = group % SEQUENCE;
                if (tile < 27)
                    suits |= 1 << (tile / 9);
                if (group >= SEQUENCE)
                {
                    var edge = tile % 9 is 0 or 6;
                    outside &= edge;
                    simple &= !edge;
                    sequences |= 1 << tile;
                    if (i >= fixedGroups && win >= tile && win <= tile + 2)
                        winInSequence = true;
                    continue;
                }

                if (tile >= 31 || tile == roundWind || tile == seatWind)
                    return 2;
                if (tile < 27)
                    triples |= 1 << tile;
                outside &= IsOutside(tile);
                simple &= !IsOutside(tile);
                if (i < fixedGroups)
                    continue;
                concealed++;
                winInTriplet |= tile == win;
            }

            if (simple || outside || sequences == 0 || kans >= 3 || (suits & (suits - 1)) == 0 ||
                (sequences & (sequences >> 9) & (sequences >> 18)) != 0 ||
                (triples & (triples >> 9) & (triples >> 18)) != 0 ||
                (sequences & (sequences >> 3) & (sequences >> 6) & STRAIGHT_STARTS) != 0)
                return 2;
            if (concealed < 3)
                return 0;
            return concealed == 3 && winInTriplet && !winInSequence && win != pair ? 1 : 2;
        }

        if (kind < 0)
            return 0;
        var best = 0;
        if (counts[kind] >= 3)
        {
            groups[depth] = kind;
            counts[kind] -= 3;
            best = Split(counts, groups, depth + 1, pair, win, fixedGroups, concealedKans, kans, roundWind, seatWind);
            counts[kind] += 3;
        }

        if (best == 2 || kind >= 27 || kind % 9 > 6 || counts[kind + 1] == 0 || counts[kind + 2] == 0)
            return best;
        groups[depth] = kind + SEQUENCE;
        counts[kind]--;
        counts[kind + 1]--;
        counts[kind + 2]--;
        best = Math.Max(best,
            Split(counts, groups, depth + 1, pair, win, fixedGroups, concealedKans, kans, roundWind, seatWind));
        counts[kind]++;
        counts[kind + 1]++;
        counts[kind + 2]++;
        return best;
    }

    private static bool IsOutside(int tile) => tile >= 27 || tile % 9 is 0 or 8;

    #region 常量

    private const int SEQUENCE = 34;
    private const int STRAIGHT_STARTS = 1 | (1 << 9) | (1 << 18);

    #endregion
}
