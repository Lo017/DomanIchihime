using System.Text.Json;

namespace DomanIchihime.Core;

public sealed class Replay
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower
    };

    private readonly Round round;
    private readonly List<int> hand;
    private readonly int[] unseen = [.. Enumerable.Repeat(4, 34)];
    private readonly List<string> events = [];
    private readonly Dictionary<(int Actor, int Kind), int[]> triplets = [];
    private readonly bool[,] discards = new bool[4, 34];
    private readonly bool[] reached = new bool[4];
    private readonly int[] dora = new int[34];
    private readonly List<int[]> melds = [];
    private bool open;
    private int concealedKans;
    private ulong activeWaits;
    private int offered = -1;
    private int pendingReach = -1;
    private int lastActor = -1;
    private int lastTile = -1;
    private int drawn = -1;

    public Replay(Round round)
    {
        if (round.LocalSeat is < 0 or > 3 || round.StartSeatOffset is < 0 or > 3 ||
            round.Dealer is < 0 or > 3 || round.Wind is < 0 or > 1 ||
            round.Tiles.Length != 13 || round.Scores.Length != 4)
            throw new InvalidDataException("配牌信息不完整。");

        this.round = round;
        hand = [.. round.Tiles.Select(Tile.FromGame)];
        foreach (var tile in hand)
            Reveal(tile);
        var marker = Tile.FromGame(round.Dora);
        AddIndicator(marker);
        var scores = new int[4];
        var hands = new string[4][];
        for (var actor = 0; actor < 4; actor++)
        {
            scores[actor] = round.Scores[(actor + round.StartSeatOffset) & 3];
            hands[actor] = actor == LocalActor
                ? [.. hand.Select(Tile.Name)]
                : [.. Enumerable.Repeat("?", 13)];
        }

        Emit(new
        {
            Type = "start_kyoku",
            Bakaze = round.Wind == 0 ? "E" : "S",
            DoraMarker = Tile.Name(marker),
            Kyoku = round.Dealer + 1,
            round.Honba,
            Kyotaku = round.Sticks,
            Oya = round.Dealer,
            Scores = scores,
            Tehais = hands
        });
    }

    public int LocalActor => round.LocalActor;
    public IReadOnlyList<string> Events => events;
    public IReadOnlyList<int> Hand => hand;
    public IReadOnlyList<int> Unseen => unseen;
    public int Wall { get; private set; } = 70;
    public bool Ended { get; private set; }
    public int Markers { get; private set; } = 1;

    public int MissedTile { get; private set; } = -1;
    public bool LocalReached => reached[LocalActor] || pendingReach == LocalActor;

    public int DoraCount(int tile) => dora[Tile.Kind(tile)] + (tile >= 34 ? 1 : 0);

    public void ObserveWaits(int[] waits)
    {
        activeWaits = 0;
        foreach (var kind in waits)
            activeWaits |= 1UL << kind;
    }

    public (ulong Discarded, ulong NoYaku, ulong TsumoOnly) WaitRisks(int[] waits, int discard = -1)
    {
        ulong discarded = 0;
        ulong noYaku = 0;
        ulong tsumoOnly = 0;
        foreach (var kind in waits)
        {
            var bit = 1UL << kind;
            if (discards[LocalActor, kind] || kind == Tile.Kind(discard))
                discarded |= bit;
            if (!open || Wall == 0)
                continue;
            var result = OpenYaku.Check(hand, melds, concealedKans, discard, kind, 27 + round.Wind,
                27 + ((LocalActor - round.Dealer) & 3));
            if (!result.Tsumo)
                noYaku |= bit;
            else if (!result.Ron)
                tsumoOnly |= bit;
        }

        return (discarded, noYaku, tsumoOnly);
    }

    private void AddIndicator(int marker)
    {
        Reveal(marker);
        var kind = Tile.Kind(marker);
        var next = kind switch
        {
            < 27 when kind % 9 == 8 => kind - 8,
            30 => 27,
            33 => 31,
            _ => kind + 1
        };
        dora[next]++;
    }

    public (string Event, int[] Hand, int[] Tiles) PreviewCall(int action)
    {
        var (tiles, called) = CallTiles(21, action);
        if (action is < 38 or > 41 || tiles.Length != 3)
            return (string.Empty, [], []);
        var rest = new List<int>(hand);
        var consumed = new List<string>(2);
        for (var index = 0; index < tiles.Length; index++)
        {
            if (index == called)
                continue;
            rest.Remove(tiles[index]);
            consumed.Add(Tile.Name(tiles[index]));
        }

        var json = JsonSerializer.Serialize(new
        {
            Type = action == 41 ? "pon" : "chi",
            Actor = LocalActor,
            Target = lastActor,
            Pai = Tile.Name(lastTile),
            Consumed = consumed
        }, Options);
        return (json, [.. rest], tiles);
    }

    public (int[] Tiles, int CalledIndex) CallTiles(int stage, int action)
    {
        switch (stage)
        {
            case 21 when action is >= 38 and <= 42 && lastActor >= 0 && lastActor != LocalActor && lastTile >= 0:
            {
                var kind = Tile.Kind(lastTile);
                if (action <= 40)
                {
                    var called = action - 38;
                    var start = kind - called;
                    if (((lastActor + 1) & 3) != LocalActor || start < 0 || start >= 27 || start % 9 > 6)
                        return ([], -1);
                    var sequence = new int[3];
                    for (var i = 0; i < sequence.Length; i++)
                    {
                        if (i == called)
                        {
                            sequence[i] = lastTile;
                            continue;
                        }

                        var needed = start + i;
                        var tile = hand.Where(value => Tile.Kind(value) == needed).DefaultIfEmpty(-1).Max();
                        if (tile < 0)
                            return ([], -1);
                        sequence[i] = tile;
                    }

                    return (sequence, called);
                }

                var count = action == 41 ? 2 : 3;
                var used = hand.Where(tile => Tile.Kind(tile) == kind).OrderDescending().Take(count).ToArray();
                return used.Length == count ? ([lastTile, .. used], 0) : ([], -1);
            }
            case 14 when action == 42:
            case 28 when action is >= 0 and < 34:
            {
                int[] quad = [];
                var added = -1;
                foreach (var group in hand.GroupBy(Tile.Kind))
                {
                    if (stage == 28 && group.Key != action)
                        continue;
                    var pon = triplets.GetValueOrDefault((LocalActor, group.Key));
                    if (pon == null && group.Count() != 4)
                        continue;
                    if (quad.Length != 0)
                        return ([], -1);
                    if (pon == null)
                        quad = [.. group];
                    else
                    {
                        quad = [.. pon, group.First()];
                        added = 3;
                    }
                }

                return (quad, added);
            }
            default:
                return ([], -1);
        }
    }

    public string Defence(int discard)
    {
        var kind = Tile.Kind(discard);
        var rank = kind % 9;
        var labels = new List<string>();
        for (var offset = 1; offset < 4; offset++)
        {
            var actor = (LocalActor + offset) & 3;
            if (!reached[actor])
                continue;
            var name = offset switch
            {
                1 => "下家",
                2 => "对家",
                _ => "上家"
            };
            if (discards[actor, kind])
                labels.Add($"{name}现物");
            else if (kind < 27 && (rank < 3 || discards[actor, kind - 3]) &&
                     (rank > 5 || discards[actor, kind + 3]))
                labels.Add($"{name}筋");
        }

        return string.Join("　", labels);
    }

    public void Apply(ActionRecord record, int replacementCost = 1, uint? marker = null)
    {
        var code = record.Code;
        if (Ended)
            throw new InvalidDataException("本局已经结算。");
        if (code is 0x150 or 0x780 or 0x790 or 0x7A0 or 0x7B0 or 0x7D0)
        {
            Emit(new
            {
                Type = "ryukyoku"
            });
            Ended = true;
            return;
        }

        var actor = round.Actor(record.Seat);
        if (offered >= 0 && (activeWaits & (1UL << offered)) != 0 && code is not (0x320 or 0x324))
            MissedTile = offered;
        offered = -1;
        if (pendingReach >= 0)
        {
            if (code is not (0x320 or 0x324))
            {
                reached[pendingReach] = true;
                Emit(new
                {
                    Type = "reach_accepted",
                    Actor = pendingReach
                });
            }

            pendingReach = -1;
        }

        switch (code)
        {
            case 0x100:
            case 0x200:
                if (marker.HasValue)
                {
                    var indicator = Tile.FromGame(marker.Value);
                    AddIndicator(indicator);
                    Markers++;
                    Emit(new
                    {
                        Type = "dora",
                        DoraMarker = Tile.Name(indicator)
                    });
                }

                Wall -= code == 0x100 ? 1 : replacementCost;
                if (Wall < 0)
                    throw new InvalidDataException("剩余摸牌数异常。");
                lastActor = -1;
                drawn = -1;
                if (actor == LocalActor)
                {
                    activeWaits = 0;
                    if (!LocalReached)
                        MissedTile = -1;
                    drawn = Tile.Decode(record.Tile, round.RedRule);
                    Reveal(drawn);
                    hand.Add(drawn);
                }

                Emit(new
                {
                    Type = "tsumo",
                    Actor = actor,
                    Pai = drawn < 0 ? "?" : Tile.Name(drawn)
                });
                break;
            case >= 0x110 and <= 0x113:
            case >= 0x210 and <= 0x213:
            case 0xA10:
                var tile = Tile.Decode(record.Tile, round.RedRule);
                if (actor == LocalActor && (code & 2) != 0 && tile != drawn)
                    throw new InvalidDataException("摸切与最新摸牌不符。");
                Consume(actor, tile);
                drawn = -1;
                lastActor = actor;
                lastTile = tile;
                if (actor != LocalActor)
                    offered = Tile.Kind(tile);
                discards[actor, Tile.Kind(tile)] = true;
                if ((code & 1) != 0)
                {
                    pendingReach = actor;
                    Emit(new
                    {
                        Type = "reach",
                        Actor = actor
                    });
                }

                Emit(new
                {
                    Type = "dahai",
                    Actor = actor,
                    Pai = Tile.Name(tile),
                    Tsumogiri = (code & 2) != 0
                });
                break;
            case 0x600:
            case 0x500:
            case 0x400:
                if (lastActor < 0 || actor == lastActor)
                    throw new InvalidDataException("找不到鸣牌来源。");
                var first = Tile.Decode(record.First, round.RedRule);
                var second = Tile.Decode(record.Second, round.RedRule);
                int[] used = code == 0x400
                    ? [first, second, Tile.Decode(record.Third, round.RedRule)]
                    : [first, second];
                var kind = Tile.Kind(lastTile);
                if (code == 0x600)
                {
                    int[] sequence = [kind, Tile.Kind(first), Tile.Kind(second)];
                    Array.Sort(sequence);
                    if (actor != ((lastActor + 1) & 3) || sequence[2] >= 27 ||
                        sequence[0] / 9 != sequence[2] / 9 || sequence[0] + 1 != sequence[1] ||
                        sequence[1] + 1 != sequence[2])
                        throw new InvalidDataException("吃牌组合不符。");
                }
                else if (used.Any(value => Tile.Kind(value) != kind))
                    throw new InvalidDataException("碰杠牌种不符。");

                foreach (var value in used)
                    Consume(actor, value);
                if (actor == LocalActor)
                {
                    open = true;
                    activeWaits = 0;
                    melds.Add([lastTile, .. used]);
                }

                if (code == 0x500)
                    triplets[(actor, kind)] = [lastTile, first, second];
                Emit(new
                {
                    Type = code switch
                    {
                        0x600 => "chi",
                        0x500 => "pon",
                        _ => "daiminkan"
                    },
                    Actor = actor,
                    Target = lastActor,
                    Pai = Tile.Name(lastTile),
                    Consumed = used.Select(Tile.Name)
                });
                lastActor = -1;
                break;
            case 0x130:
            case 0x230:
                var baseCode = record.First & ~3;
                var quad = Enumerable.Range(baseCode, 4)
                    .Select(value => Tile.Decode((ushort)value, round.RedRule)).ToArray();
                foreach (var value in quad)
                    Consume(actor, value);
                if (actor == LocalActor)
                {
                    melds.Add(quad);
                    concealedKans++;
                }

                lastActor = actor;
                drawn = -1;
                Emit(new
                {
                    Type = "ankan",
                    Actor = actor,
                    Consumed = quad.Select(Tile.Name)
                });
                break;
            case 0x140:
            case 0x240:
                var added = Tile.Decode(record.First, round.RedRule);
                if (!triplets.Remove((actor, Tile.Kind(added)), out var pon))
                    throw new InvalidDataException("加杠缺少原碰牌。");
                Consume(actor, added);
                if (actor == LocalActor)
                {
                    var index = melds.FindIndex(group => group.Length == 3 &&
                                                         group.All(value => Tile.Kind(value) == Tile.Kind(added)));
                    melds[index] = [.. pon, added];
                }
                else
                    offered = Tile.Kind(added);

                lastActor = actor;
                drawn = -1;
                Emit(new
                {
                    Type = "kakan",
                    Actor = actor,
                    Pai = Tile.Name(added),
                    Consumed = pon.Select(Tile.Name)
                });
                break;
            case 0x120:
            case 0x220:
            case 0x320:
            case 0x324:
                var target = code is 0x120 or 0x220 ? actor : lastActor;
                if (target < 0)
                    throw new InvalidDataException("和牌来源无效。");
                Emit(new
                {
                    Type = "hora",
                    Actor = actor,
                    Target = target
                });
                Ended = code != 0x320;
                break;
            default:
                throw new InvalidDataException($"未识别的牌局记录 0x{code:X}。");
        }
    }

    private void Emit<T>(T item) => events.Add(JsonSerializer.Serialize(item, Options));

    private void Consume(int actor, int tile)
    {
        if (actor != LocalActor)
            Reveal(tile);
        else if (!hand.Remove(tile))
            throw new InvalidDataException("舍牌或副露与本家手牌不符。");
    }

    private void Reveal(int tile)
    {
        var kind = Tile.Kind(tile);
        if (unseen[kind] == 0)
            throw new InvalidDataException("同一牌种超过四张。");
        unseen[kind]--;
    }
}
