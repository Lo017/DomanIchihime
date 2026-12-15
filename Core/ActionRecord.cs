using System.Runtime.InteropServices;

namespace DomanIchihime.Core;

[StructLayout(LayoutKind.Sequential, Pack = 4)]
public readonly record struct ActionRecord(
    int Seat,
    int Code,
    ushort Tile = ushort.MaxValue,
    ushort Marker = ushort.MaxValue,
    ushort First = ushort.MaxValue,
    ushort Second = ushort.MaxValue,
    ushort Third = ushort.MaxValue,
    ushort Fourth = ushort.MaxValue);
