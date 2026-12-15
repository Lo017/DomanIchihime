namespace DomanIchihime.Core;

public static class Tile
{
    private static readonly string[] Names =
    [
        "1m", "2m", "3m", "4m", "5m", "6m", "7m", "8m", "9m",
        "1p", "2p", "3p", "4p", "5p", "6p", "7p", "8p", "9p",
        "1s", "2s", "3s", "4s", "5s", "6s", "7s", "8s", "9s",
        "E", "S", "W", "N", "P", "F", "C", "5mr", "5pr", "5sr"
    ];

    public static string Name(int tile) => Names[tile];

    public static int Kind(int tile) => tile < 34 ? tile : 4 + (tile - 34) * 9;

    public static int FromGame(uint value)
    {
        var kind = (int)(value & 255);
        if (kind > 33)
            throw new InvalidDataException("牌种超出范围。");
        if ((value & 0x100) == 0)
            return kind;
        if (kind is not (4 or 13 or 22))
            throw new InvalidDataException("赤牌与牌种不符。");
        return 34 + kind / 9;
    }

    public static int Decode(ushort raw, int rule)
    {
        if (raw >= 136)
            throw new InvalidDataException("事件没有有效牌码。");
        var kind = raw >> 2;
        var copy = raw & 3;
        var red = rule switch
        {
            0 => false,
            1 => kind == 13 && copy is 1 or 2,
            2 => kind is 4 or 13 or 22 && copy == 1,
            4 => kind is 4 or 13 or 22 && copy is 1 or 2,
            5 => (kind is 4 or 13 or 22 && copy == 1) || (kind == 13 && copy == 2),
            _ => throw new InvalidDataException("当前赤牌规则尚未核对。")
        };
        return red ? 34 + kind / 9 : kind;
    }
}
