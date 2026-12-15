using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using DomanIchihime.Core;

namespace DomanIchihime;

internal sealed class Advisor : IDisposable
{
    private readonly HttpClient client = new();
    private readonly CancellationTokenSource lifetime = new();
    private readonly string modelPath;
    private readonly string encoderPath;
    private Task worker = Task.CompletedTask;
    private Mortal? model;
    private Decision? request;
    private (int Number, int Count, int Stage, int Step) key;
    private int[] options = [];
    private Suggestion[]? result;
    private (int Number, int Count) waitKey;
    private readonly int[]?[] discardWaits = new int[34][];
    private long deadline;
    private volatile string status = "尚未下载 Mortal-S42";
    private volatile int received;

    public Advisor(string directory, FileInfo assemblyLocation)
    {
        modelPath = Path.Combine(directory, "Mortal-S42.onnx");
        encoderPath = Path.Join(assemblyLocation.DirectoryName, "doma_encoder.dll");
        if (File.Exists(modelPath))
            Load(false);
    }

    public string Status => status;
    public int Received => received;
    public bool CanDownload => worker.IsCompleted && model == null;
    public IReadOnlyList<Suggestion> Suggestions { get; private set; } = [];
    public int[] Waits { get; private set; } = [];
    public Snapshot? DiscardFrame { get; private set; }

    public int[] PreviewWaits(Replay replay, int tile)
    {
        var engine = model;
        if (engine == null || tile < 0)
            return [];
        var kind = Tile.Kind(tile);
        try
        {
            return discardWaits[kind] ??= engine.CurrentWaits(replay.Hand, tile);
        }
        catch (InvalidDataException error)
        {
            status = error.Message;
            return discardWaits[kind] = [];
        }
    }

    public void Load(bool download)
    {
        if (!CanDownload)
            return;
        received = 0;
        status = download ? "正在下载 Mortal-S42" : "正在校验模型";
        var token = lifetime.Token;
        worker = Task.Run(async () =>
        {
            try
            {
                var data = await ModelStore.LoadAsync(client, modelPath, download, value => received = value, token);
                token.ThrowIfCancellationRequested();
                model = new Mortal(data, encoderPath);
                status = "模型校验通过，等待操作";
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                status = "下载已取消";
            }
            catch (Exception error)
            {
                status = error.GetBaseException().Message;
            }
        }, token);
    }

    public void Update(Session session, Snapshot? frame)
    {
        var replay = session.Current;
        var engine = model;
        DiscardFrame = frame is { DecisionStage: 14 } && replay != null && replay.Hand.Count % 3 == 2 ? frame : null;
        if (frame == null || replay == null || replay.Ended || engine == null)
        {
            Waits = [];
            waitKey = default;
        }
        else if (waitKey != (session.Number, frame.Records.Length))
        {
            waitKey = (session.Number, frame.Records.Length);
            Array.Clear(discardWaits);
            try
            {
                Waits = replay.Hand.Count % 3 == 1 ? engine.CurrentWaits(replay.Hand, -1) : [];
                replay.ObserveWaits(Waits);
            }
            catch (InvalidDataException error)
            {
                Waits = [];
                status = error.Message;
            }
        }

        if (frame == null || replay == null || replay.Ended || frame.DecisionStage is not (14 or 21 or 28))
        {
            request?.Cancel();
            request = null;
            Suggestions = [];
            return;
        }

        var step = frame.ChoosingReach ? 1 : 0;
        if (frame.ChoosingChi)
            step = 2;
        var next = (session.Number, frame.Records.Length, frame.DecisionStage, step);
        var allowed = Decision.Allowed(frame, replay).Distinct().ToArray();
        if (key != next || !options.AsSpan().SequenceEqual(allowed))
        {
            request?.Cancel();
            request = null;
            Suggestions = [];
            options = allowed;
            key = next;
        }

        if (engine == null || !worker.IsCompleted || allowed.Length == 0)
            return;
        if (request != null)
        {
            if (result == null || !request.TryClaim(key.Number, key.Count, key.Stage, key.Step))
                return;
            if (Environment.TickCount64 > deadline)
            {
                status = "本次建议已超时";
                return;
            }

            if (result.Length > 0 && (frame.DecisionStage == 28 || result[0].Action is >= 38 and <= 42))
                result[0].Meld = replay.CallTiles(frame.DecisionStage, result[0].Action);
            Suggestions = result;
            status = result.Length == 0 ? "当前没有共同可选动作" : "Mortal-S42";
            return;
        }

        var actor = replay.LocalActor;
        var hand = replay.Hand.ToArray();
        var unseen = replay.Unseen.ToArray();
        var history = string.Join('\n', replay.Events);
        if (frame.ChoosingReach)
            history += $"\n{{\"type\":\"reach\",\"actor\":{actor}}}";
        var stage = frame.DecisionStage;
        var kan = stage == 28;
        var compareReach = stage == 14 && allowed.Contains(37);
        var calls = stage == 21
            ? allowed.Where(action => action is >= 38 and <= 41).ToDictionary(action => action, replay.PreviewCall)
            : null;
        request = new Decision(key.Number, key.Count, key.Stage, key.Step);
        result = null;
        deadline = Environment.TickCount64 + 3000;
        status = "正在计算";
        worker = Task.Run(() =>
        {
            try
            {
                var scores = compareReach || calls is { Count: > 0 } ? new float[46] : null;
                var ranked = engine.Evaluate(history, actor, kan, allowed, scores);
                Suggestion[] moves =
                [
                    .. ranked.Select(action => kan || action >= 37
                        ? new Suggestion(action, stage)
                        : engine.Details(action, hand, unseen))
                ];
                if (moves.Length > 0 && scores != null)
                {
                    if (compareReach)
                        moves[0].ReachComparison = engine.CompareReach(hand, scores);
                    if (calls != null)
                        moves[0].CallPlans =
                        [
                            .. calls.Where(pair => pair.Value.Tiles.Length == 3 && float.IsFinite(scores[pair.Key]))
                                .OrderByDescending(pair => scores[pair.Key])
                                .Select(pair => engine.CallPlan(history, actor, hand, unseen, pair.Key, pair.Value))
                                .Where(line => line.Length > 0)
                        ];
                }

                result = moves;
            }
            catch (Exception error)
            {
                status = error.GetBaseException().Message;
            }
        }, lifetime.Token);
    }

    public void Dispose()
    {
        lifetime.Cancel();
        client.Dispose();
        request?.Cancel();
        _ = worker.ContinueWith(_ =>
        {
            model?.Dispose();
            lifetime.Dispose();
        }, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
    }
}
