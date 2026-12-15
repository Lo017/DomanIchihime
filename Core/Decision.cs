namespace DomanIchihime.Core;

public sealed class Decision(int number, int count, int stage, int step)
{
    private int closed;

    public bool TryClaim(int currentNumber, int currentCount, int currentStage, int currentStep) =>
        number == currentNumber && count == currentCount && stage == currentStage && step == currentStep &&
        Interlocked.Exchange(ref closed, 1) == 0;

    public void Cancel() => Interlocked.Exchange(ref closed, 1);

    public static int[] Rank(float[] values, bool[] mask, IEnumerable<int> allowed)
    {
        if (values.Length != 46 || mask.Length != 46)
            throw new InvalidDataException("模型动作数量与 Mortal v4 不符。");
        return
        [
            .. allowed.Distinct().Where(action => action is >= 0 and < 46 && mask[action] &&
                                                  float.IsFinite(values[action]))
                .OrderByDescending(action => values[action]).Take(3)
        ];
    }

    public static IEnumerable<int> Allowed(Snapshot frame, Replay replay)
    {
        if (replay.Ended)
            yield break;
        if (frame.ChoosingChi)
        {
            for (var action = 38; action <= 40; action++)
                if (replay.CallTiles(21, action).Tiles.Length == 3)
                    yield return action;
            yield break;
        }

        if (frame.Menu == null)
            yield break;
        switch (frame.Stage)
        {
            case 28:
                foreach (var kind in replay.Hand.Select(Tile.Kind).Distinct())
                    yield return kind;
                yield break;
            case 14 when frame.CurrentSeat is >= 0 and < 4 && frame.Round.Actor(frame.CurrentSeat) == replay.LocalActor:
                foreach (var tile in replay.Hand)
                    yield return tile;
                if (frame.ChoosingReach)
                    yield break;
                break;
            case not 21:
                yield break;
        }

        foreach (var item in frame.Menu)
        {
            var action = MenuAction(frame.Stage, item);
            if (action < 0)
                continue;
            yield return action;
            if (action != 38)
                continue;
            yield return 39;
            yield return 40;
        }
    }

    public static int MenuRow(Snapshot frame, int action)
    {
        if (frame.Menu == null || frame.ChoosingReach || action is < 37 or > 45)
            return -1;
        var target = action is 39 or 40 ? 38 : action;
        for (var index = 0; index < frame.Menu.Length; index++)
            if (MenuAction(frame.Stage, frame.Menu[index]) == target)
                return index;

        return -1;
    }

    private static int MenuAction(int stage, int item) => (stage, item) switch
    {
        (14, 1) or (21, 2) => 43,
        (14, 3) => 37,
        (14 or 21, 4) => 42,
        (14, 7) => 44,
        (21, 0) => 45,
        (21, 5) => 41,
        (21, 6) => 38,
        _ => -1
    };
}
