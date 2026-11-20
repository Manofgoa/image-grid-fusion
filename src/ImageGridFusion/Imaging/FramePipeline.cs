using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.ExceptionServices;

namespace ImageGridFusion.Imaging;

/// <summary>
/// Three stages run at once over the frames of an export (workfiles/20261120-long-video-export-speed.md § 2 A): the
/// first produces frame after frame on a thread of its own, the second transforms them on one thread or more
/// (Iteration 7: two frames composed at once), the third consumes them on the caller's thread — the first and the
/// third in order, the second's results put back in order before the third — joined by queues a few frames deep, so
/// memory stays bounded (RULES.md § Export Memory). The first failure stops every stage and is thrown on the caller's
/// thread, as it was raised; a cancellation stops them too, as an <see cref="OperationCanceledException"/>.
/// </summary>
internal static class FramePipeline
{
    /// <summary>
    /// Runs <paramref name="produce"/>, <paramref name="transform"/> — on <paramref name="transformers"/> threads,
    /// handed the token that stops the stages, for any wait of its own — and <paramref name="consume"/> over frames 0
    /// to <paramref name="count"/> − 1. <paramref name="transform"/> owns its input once called,
    /// <paramref name="consume"/> its output; a frame left in a queue when the stages stop is handed to
    /// <paramref name="dropInput"/> or <paramref name="dropOutput"/>. Each stage's busy time is added to
    /// <paramref name="times"/>, the transformers' summed.
    /// </summary>
    public static void Run<TIn, TOut>(
        int count,
        Func<int, TIn> produce,
        Func<int, TIn, CancellationToken, TOut> transform,
        Action<int, TOut> consume,
        Action<TIn> dropInput,
        Action<TOut> dropOutput,
        int inputDepth,
        int outputDepth,
        PipelineTimes times,
        CancellationToken cancellation,
        int transformers = 1)
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        using var inputs = new BlockingCollection<(int Frame, TIn Item)>(Math.Max(1, inputDepth));
        using var outputs = new BlockingCollection<(int Frame, TOut Item)>(Math.Max(1, outputDepth));
        var gate = new object();
        ExceptionDispatchInfo? fault = null;
        int running = Math.Max(1, transformers);

        void Fail(Exception e)
        {
            lock (gate)
            {
                fault ??= ExceptionDispatchInfo.Capture(e);
            }

            stop.Cancel();
        }

        var wall = Stopwatch.StartNew();
        var producer = Task.Factory.StartNew(
            () =>
            {
                try
                {
                    for (int k = 0; k < count; k++)
                    {
                        stop.Token.ThrowIfCancellationRequested();
                        long started = Stopwatch.GetTimestamp();
                        var item = produce(k);
                        times.AddProduce(Stopwatch.GetElapsedTime(started));
                        try
                        {
                            inputs.Add((k, item), stop.Token);
                        }
                        catch
                        {
                            dropInput(item);
                            throw;
                        }
                    }
                }
                catch (OperationCanceledException) when (stop.IsCancellationRequested)
                {
                    // Stopped by another stage, or by the caller.
                }
                catch (Exception e)
                {
                    Fail(e);
                }
                finally
                {
                    inputs.CompleteAdding();
                }
            },
            CancellationToken.None,
            TaskCreationOptions.LongRunning,
            TaskScheduler.Default);

        var workers = Enumerable.Range(0, running).Select(_ => Task.Factory.StartNew(
            () =>
            {
                try
                {
                    foreach (var (k, item) in inputs.GetConsumingEnumerable(stop.Token))
                    {
                        long started = Stopwatch.GetTimestamp();
                        var result = transform(k, item, stop.Token);
                        times.AddTransform(Stopwatch.GetElapsedTime(started));
                        try
                        {
                            outputs.Add((k, result), stop.Token);
                        }
                        catch
                        {
                            dropOutput(result);
                            throw;
                        }
                    }
                }
                catch (OperationCanceledException) when (stop.IsCancellationRequested)
                {
                    // Stopped by another stage, or by the caller.
                }
                catch (Exception e)
                {
                    Fail(e);
                }
                finally
                {
                    if (Interlocked.Decrement(ref running) == 0)
                    {
                        outputs.CompleteAdding();
                    }
                }
            },
            CancellationToken.None,
            TaskCreationOptions.LongRunning,
            TaskScheduler.Default)).ToArray();

        // The transformers' results, put back in order: those ahead of the next frame wait here.
        var ahead = new Dictionary<int, TOut>();
        try
        {
            int next = 0;
            foreach (var (k, item) in outputs.GetConsumingEnumerable(stop.Token))
            {
                ahead[k] = item;
                while (ahead.Remove(next, out var due))
                {
                    long started = Stopwatch.GetTimestamp();
                    consume(next, due);
                    times.AddConsume(Stopwatch.GetElapsedTime(started));
                    next++;
                }
            }
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
            // Another stage failed, or the caller cancelled: told below.
        }
        catch (Exception e)
        {
            Fail(e);
        }
        finally
        {
            stop.Cancel();
            Task.WaitAll([producer, .. workers]);
            while (inputs.TryTake(out var left))
            {
                dropInput(left.Item);
            }

            while (outputs.TryTake(out var left))
            {
                dropOutput(left.Item);
            }

            foreach (var left in ahead.Values)
            {
                dropOutput(left);
            }

            times.AddWall(wall.Elapsed);
        }

        fault?.Throw();
        cancellation.ThrowIfCancellationRequested();
    }
}

/// <summary>
/// The time each stage of a <see cref="FramePipeline"/> spent working — waiting for another excluded, the
/// transformers' times summed — and the whole run's: what the export's probe logs
/// (workfiles/20261120-long-video-export-speed.md § 1). Safe from any thread.
/// </summary>
internal sealed class PipelineTimes
{
    private long _produce;
    private long _transform;
    private long _consume;
    private long _wall;

    /// <summary>The first stage's: the export's decoding.</summary>
    public TimeSpan Produce => TimeSpan.FromTicks(Interlocked.Read(ref this._produce));

    /// <summary>The second stage's, summed over its threads: the export's composition.</summary>
    public TimeSpan Transform => TimeSpan.FromTicks(Interlocked.Read(ref this._transform));

    /// <summary>The third stage's: the export's hand-over to the encoder, its wait for room included.</summary>
    public TimeSpan Consume => TimeSpan.FromTicks(Interlocked.Read(ref this._consume));

    /// <summary>The whole run, start to end.</summary>
    public TimeSpan Wall => TimeSpan.FromTicks(Interlocked.Read(ref this._wall));

    public void AddProduce(TimeSpan time) => Interlocked.Add(ref this._produce, time.Ticks);

    public void AddTransform(TimeSpan time) => Interlocked.Add(ref this._transform, time.Ticks);

    public void AddConsume(TimeSpan time) => Interlocked.Add(ref this._consume, time.Ticks);

    public void AddWall(TimeSpan time) => Interlocked.Add(ref this._wall, time.Ticks);
}
