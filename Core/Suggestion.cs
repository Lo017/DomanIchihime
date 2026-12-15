namespace DomanIchihime.Core;

public sealed class Suggestion
{
    private static readonly string[] Names =
    [
        "一万", "二万", "三万", "四万", "五万", "六万", "七万", "八万", "九万",
        "一筒", "二筒", "三筒", "四筒", "五筒", "六筒", "七筒", "八筒", "九筒",
        "一索", "二索", "三索", "四索", "五索", "六索", "七索", "八索", "九索",
        "东", "南", "西", "北", "白", "发", "中", "赤五万", "赤五筒", "赤五索"
    ];

    public Suggestion(int action, int shanten, int total, int[] effective)
    {
        Action = action;
        Title = $"打 {Names[action]}";
        Waiting = shanten == 0 ? "听牌" : $"{shanten} 向听";
        Progress = $"进张 {total} 张";
        Effective = string.Join(" ", effective.Select(Tile.Name));
        if (shanten == 0)
            Waits = effective;
    }

    public Suggestion(int action, int stage)
    {
        Action = action;
        Title = action switch
        {
            < 37 when stage == 28 => $"杠 {Names[action]}",
            37 => "立直",
            38 => "吃（来牌在左）",
            39 => "吃（来牌居中）",
            40 => "吃（来牌在右）",
            41 => "碰",
            42 => "杠",
            43 when stage == 14 => "自摸",
            43 => "荣和",
            44 => "九种九牌",
            45 => "放弃",
            _ => throw new ArgumentOutOfRangeException(nameof(action))
        };
    }

    public static string TileName(int tile) => Names[tile];

    public string ReachComparison { get; set; } = string.Empty;
    public string[] CallPlans { get; set; } = [];

    public int Action { get; }
    public string Title { get; }
    public string Waiting { get; } = string.Empty;
    public string Progress { get; } = string.Empty;
    public string Effective { get; } = string.Empty;
    public int[] Waits { get; } = [];
    public (int[] Tiles, int CalledIndex) Meld { get; set; } = ([], -1);
}
