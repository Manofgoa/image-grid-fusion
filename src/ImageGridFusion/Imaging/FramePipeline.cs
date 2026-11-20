using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.ExceptionServices;

namespace ImageGridFusion.Imaging;

/// <summary>
/// Three stages run at once over the frames of an export (workfiles/20261120-long-video-export-speed.md § 2 A): the
/// first produces frame after frame on a thread of its own, the second transforms them on another, the third consumes
/// them on the caller's thread — each in order, joined by queues a few frames deep, so memory stays bounded
/// (RULES.md § Export Memory). The first failure stops every stage and is thrown on the caller's thread, as it was
/// raised; a cancellation stops them too, as an <see cref="OperationCanceledException"/>.
/// </summary>
internal static class FramePipeline
{
    /// <summary>
    /// Runs <paramref name="produce"/>, <paramref name="transform"/> and <paramref name="consume"/> over frames 0 to
    /// <paramref name="count"/> − 1. <paramref name="transform"/> owns its input once called, <paramref name="consume"/>
    /// its output; a frame left in a queue when the stages stop is handed to <paramref name="dropInput"/> or
    /// <paramref name="dropOutput"/>. Each stage's busy time is added to <paramref name="times"/>.
    /// </summary>
    public static void Run<TIn, TOut>(
        int count,
        Func<int, TIn> produce,
        Func<int, TIn, TOut> transform,
        Action<int, TOut> consume,
        Action<TIn> dropInput,
        Action<TOut> dropOutput,
        int inputDepth,
        int outputDepth,
        PipelineTimes times,
        CancellationToken cancellation)
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        using var inputs = new BlockingCollection<(int Frame, TIn Item)>(Math.Max(1, inputDepth));
        using var outputs = new BlockingCollection<(int Frame, TOut Item)>(Math.Max(1, outputDepth));
        var gate = new object();
        ExceptionDispatchInfo? fault = null;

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
                        times.Produce += Stopwatch.GetElapsedTime(started);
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

        var transformer = Task.Factory.StartNew(
            () =>
            {
                try
                {
                    foreach (var (k, item) in inputs.GetConsumingEnumerable(stop.Token))
                    {
                        long started = Stopwatch.GetTimestamp();
                        var result = transform(k, item);
                        times.Transform += Stopwatch.GetElapsedTime(started);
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
                    outputs.CompleteAdding();
                }
            },
            CancellationToken.None,
            TaskCreationOptions.LongRunning,
            TaskScheduler.Default);

        try
        {
            foreach (var (k, item) in outputs.GetConsumingEnumerable(stop.Token))
            {
                long started = Stopwatch.GetTimestamp();
                consume(k, item);
                times.Consume += Stopwatch.GetElapsedTime(started);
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
            Task.WaitAll(producer, transformer);
            while (inputs.TryTake(out var left))
            {
                dropInput(left.Item);
            }

            while (outputs.TryTake(out var left))
            {
                dropOutput(left.Item);
            }

            times.Wall += wall.Elapsed;
        }

        fault?.Throw();
        cancellation.ThrowIfCancellationRequested();
    }
}

/// <summary>
/// The time each stage of a <see cref="FramePipeline"/> spent working — waiting for another excluded — and the whole
/// run's: what the export's probe logs (workfiles/20261120-long-video-export-speed.md § 1).
/// </summary>
internal sealed class PipelineTimes
{
    /// <summary>The first stage's: the export's decoding.</summary>
    public TimeSpan Produce { get; set; }

    /// <summary>The second stage's: the export's composition.</summary>
    public TimeSpan Transform { get; set; }

    /// <summary>The third stage's: the export's hand-over to the encoder, its wait for room included.</summary>
    public TimeSpan Consume { get; set; }

    /// <summary>The whole run, start to end.</summary>
    public TimeSpan Wall { get; set; }
}
