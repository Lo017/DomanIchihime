namespace DomanIchihime.Core;

public sealed record Round(
    int LocalSeat,
    int StartSeatOffset,
    int Dealer,
    int Wind,
    int Honba,
    int Sticks,
    int[] Scores,
    uint[] Tiles,
    uint Dora,
    int RedRule)
{
    public int LocalActor => (LocalSeat - StartSeatOffset) & 3;

    public int Actor(int seat)
    {
        if (seat is < 0 or > 3)
            throw new InvalidDataException("局内座位无效。");
        return (seat + Dealer) & 3;
    }
}
