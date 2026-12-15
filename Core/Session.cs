namespace DomanIchihime.Core;

public sealed class Session
{
    private Snapshot? previous;
    private readonly int[] rivers = new int[4];
    private readonly int[] melds = new int[4];

    public Replay? Current { get; private set; }
    public int Number { get; private set; }
    public string Status { get; private set; } = "等待入桌";

    public void Pause(string reason)
    {
        Current = null;
        Status = reason;
    }

    public void Update(Snapshot? frame)
    {
        if (frame == null)
        {
            previous = null;
            Pause("等待入桌");
            return;
        }

        var last = previous;
        previous = frame;
        var round = frame.Round;
        var count = frame.Records.Length;
        if (round.LocalSeat is < 0 or > 3 || count > 200 || frame.Indicators.Length is < 1 or > 5)
        {
            Pause("等待完整配牌");
            return;
        }

        var start = frame.Wall == 70 && count == 0 && round.Tiles.Length == 13;
        var firstDraw = frame.Wall == 69 && count == 1 && frame.Records[0].Code == 0x100 &&
                        round.Tiles.Length == 13;
        var changed = last == null || last.Round.Dealer != round.Dealer || last.Round.Wind != round.Wind ||
                      last.Round.Honba != round.Honba || last.Round.StartSeatOffset != round.StartSeatOffset ||
                      last.Round.LocalSeat != round.LocalSeat || last.Records.Length > count;
        try
        {
            var index = last?.Records.Length ?? 0;
            if (changed || (start && Current == null))
            {
                if (!start && !firstDraw)
                {
                    Pause("等待下一局完整配牌");
                    return;
                }

                Current = new Replay(round);
                Array.Clear(rivers);
                Array.Clear(melds);
                Number++;
                index = 0;
            }

            var replay = Current;
            if (replay == null)
                return;
            if (index > 0 && last != null && !frame.Records.AsSpan(0, index).SequenceEqual(last.Records))
                throw new InvalidDataException("牌局记录已变更。");

            for (; index < count; index++)
            {
                var item = frame.Records[index];
                uint? marker = null;
                if (item.Code == 0x200 && replay.Markers < frame.Indicators.Length)
                    marker = frame.Indicators[replay.Markers];
                replay.Apply(item, frame.ReplacementCost, marker);
                switch (item.Code)
                {
                    case >= 0x110 and <= 0x113:
                    case >= 0x210 and <= 0x213:
                    case 0xA10:
                        rivers[item.Seat]++;
                        break;
                    case 0x400 or 0x500 or 0x600 or 0x130 or 0x230:
                        melds[item.Seat]++;
                        break;
                }
            }

            if (replay.Ended)
            {
                Status = "本局结束";
                return;
            }

            if (replay.Wall != frame.Wall || replay.Markers != frame.Indicators.Length)
                throw new InvalidDataException("牌山余数或指示牌数量不符。");
            if (frame.RiverCounts != null && !frame.RiverCounts.AsSpan().SequenceEqual(rivers))
                throw new InvalidDataException("牌河张数与牌谱不符。");
            if (frame.MeldCounts != null && !frame.MeldCounts.AsSpan().SequenceEqual(melds))
                throw new InvalidDataException("副露数量与牌谱不符。");

            Span<int> balances = stackalloc int[37];
            balances.Clear();
            foreach (var value in round.Tiles)
                balances[Tile.FromGame(value)]++;
            if (frame.Drawn >= 0 && replay.Hand.Count == round.Tiles.Length + 1)
                balances[Tile.FromGame((uint)frame.Drawn)]++;
            foreach (var tile in replay.Hand)
                balances[tile]--;
            if (balances.ContainsAnyExcept(0))
                throw new InvalidDataException("本家手牌与牌谱不符。");
            Status = "牌谱同步中";
        }
        catch (InvalidDataException error)
        {
            Pause(error.Message);
        }
    }
}
