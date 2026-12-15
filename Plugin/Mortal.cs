using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using DomanIchihime.Core;
using Microsoft.ML.OnnxRuntime;

namespace DomanIchihime;

internal sealed class Mortal : IDisposable
{
    private readonly InferenceSession model;
    private nint encoder;

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private unsafe delegate int EncodeDelegate(byte* input, nuint length, byte actor, byte kan, float* features,
        bool* mask);

    private EncodeDelegate Encode { get; }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private unsafe delegate sbyte AnalyzeDelegate(byte* counts, byte* effective);

    private AnalyzeDelegate Analyze { get; }

    public Mortal(byte[] weights, string encoderPath)
    {
        using var options = new SessionOptions();
        options.IntraOpNumThreads = 2;
        options.InterOpNumThreads = 1;
        encoder = NativeLibrary.Load(encoderPath);
        try
        {
            Encode = Marshal.GetDelegateForFunctionPointer<EncodeDelegate>(
                NativeLibrary.GetExport(encoder, "doma_encode"));
            Analyze = Marshal.GetDelegateForFunctionPointer<AnalyzeDelegate>(
                NativeLibrary.GetExport(encoder, "doma_analyze"));
            model = new InferenceSession(weights, options);
        }
        catch
        {
            NativeLibrary.Free(encoder);
            throw;
        }
    }

    public void Dispose()
    {
        model.Dispose();
        NativeLibrary.Free(Interlocked.Exchange(ref encoder, 0));
    }

    public Suggestion Details(int discard, int[] hand, int[] unseen)
    {
        var (shanten, effective) = AnalyzeHand(hand, discard);
        if (shanten > 0)
            effective = [.. effective.Where(kind => unseen[kind] > 0)];
        return new Suggestion(discard, shanten, effective.Sum(kind => unseen[kind]), effective);
    }

    public int[] CurrentWaits(IReadOnlyList<int> hand, int drawn)
    {
        if (hand.Count % 3 != 1 && drawn < 0)
            return [];
        var (shanten, effective) = AnalyzeHand(hand, hand.Count % 3 == 1 ? -1 : drawn);
        return shanten == 0 ? effective : [];
    }

    private unsafe (int Shanten, int[] Effective) AnalyzeHand(IReadOnlyList<int> hand, int discard)
    {
        Span<byte> counts = stackalloc byte[34];
        counts.Clear();
        Span<byte> effective = stackalloc byte[34];
        foreach (var tile in hand)
            counts[Tile.Kind(tile)]++;
        if (discard >= 0)
            counts[Tile.Kind(discard)]--;
        int shanten;
        fixed (byte* tiles = counts)
        fixed (byte* draws = effective)
            shanten = Analyze(tiles, draws);
        if (shanten < 0)
            throw new InvalidDataException("无法计算该手牌的向听数。");
        var kinds = new List<int>();
        for (var kind = 0; kind < effective.Length; kind++)
            if (effective[kind] != 0)
                kinds.Add(kind);
        return (shanten, [.. kinds]);
    }

    public string CompareReach(int[] hand, float[] scores)
    {
        if (!float.IsFinite(scores[37]))
            return string.Empty;
        foreach (var tile in hand.Distinct().Where(tile => float.IsFinite(scores[tile]))
                     .OrderByDescending(tile => scores[tile]))
        {
            if (AnalyzeHand(hand, tile).Shanten != 0)
                continue;
            var gap = scores[37] - scores[tile];
            return $"立直 {scores[37]:0.000}   默听 {scores[tile]:0.000}   差 {gap:+0.000;-0.000;0}";
        }

        return string.Empty;
    }

    public string CallPlan(string history, int actor, int[] before, int[] unseen, int action,
        (string Event, int[] Hand, int[] Tiles) call)
    {
        var ranked = Evaluate(history + "\n" + call.Event, actor, false, call.Hand);
        if (ranked.Length == 0)
            return string.Empty;
        var discard = ranked[0];
        var start = AnalyzeHand(before, -1).Shanten;
        var next = AnalyzeHand(call.Hand, discard);
        var total = next.Effective.Sum(kind => unseen[kind]);
        var title = action == 41 ? "碰" : "吃";
        var tile = Suggestion.TileName(call.Tiles[0]);
        if (action != 41)
        {
            var rank = Tile.Kind(call.Tiles[0]) % 9 + 1;
            tile = $"{rank}{rank + 1}{rank + 2}{tile[^1]}";
        }

        return $"{title}{tile}  打{Suggestion.TileName(discard)}  {start}→{next.Shanten} 向听  进张 {total}";
    }

    public unsafe int[] Evaluate(string history, int player, bool kan, int[] allowed, float[]? scores = null)
    {
        var input = Encoding.UTF8.GetBytes(history);
        var features = new float[1012 * 34];
        var mask = new bool[46];
        fixed (byte* data = input)
        fixed (float* obs = features)
        fixed (bool* actions = mask)
        {
            var result = Encode(data, (nuint)input.Length, (byte)player, (byte)(kan ? 1 : 0), obs, actions);
            if (result != 0)
                throw new InvalidDataException($"牌谱编码失败，返回值 {result}。");
        }

        using var observation = OrtValue.CreateTensorValueFromMemory(features, [1, 1012, 34]);
        using var valid = OrtValue.CreateTensorValueFromMemory(mask, [1, 46]);
        using var run = new RunOptions();
        using var outputs = model.Run(run, new Dictionary<string, OrtValue>
        {
            ["obs"] = observation,
            ["mask"] = valid
        }, model.OutputNames);
        var values = outputs.Single().GetTensorDataAsSpan<float>().ToArray();
        var ranked = Decision.Rank(values, mask, allowed);
        if (scores == null)
            return ranked;
        Array.Fill(scores, float.NaN);
        foreach (var action in allowed)
            if (action is >= 0 and < 46 && mask[action])
                scores[action] = values[action];
        return ranked;
    }
}
