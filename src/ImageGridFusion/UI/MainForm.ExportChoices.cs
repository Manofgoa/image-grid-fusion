using System.Runtime.InteropServices;
using ImageGridFusion.Composition;
using ImageGridFusion.Explorer;
using ImageGridFusion.Imaging;
using ImageGridFusion.Resources;

namespace ImageGridFusion.UI;

/// <summary>
/// The MP4 export's choices (workfiles/20261120-long-video-export-speed.md): the encoder and the speed / quality level,
/// checked settings of the Copy ▾ and Save ▾ menus — shared by both, remembered — each choice showing the duration and
/// the size it gives; the duration measured by the exports and, while a choice has no measure, by a trial render of a
/// few frames run while a menu is open.
/// </summary>
internal sealed partial class MainForm
{
    /// <summary>The folder the trial renders write their few frames into, under the app's temp folder.</summary>
    private const string TrialFolderName = "export-trial";

    /// <summary>The frames a trial render writes: enough for the stages to settle, few enough to take a second or two.</summary>
    private const int TrialFrames = 20;

    private static readonly VideoEncoderChoice[] EncoderChoices = [VideoEncoderChoice.Auto, VideoEncoderChoice.Cpu, VideoEncoderChoice.Gpu];
    private static readonly ExportLevel[] LevelChoices = [ExportLevel.Quality, ExportLevel.Balanced, ExportLevel.Fast];

    // The two submenus of each of the Copy ▾ and Save ▾ menus.
    private readonly List<ChoiceItems> _choiceItems = [];

    // The trial renders of the menu open, and the keys they could not measure this session.
    private CancellationTokenSource? _trials;
    private Task? _trialTask;
    private readonly HashSet<string> _trialFailed = [];

    /// <summary>One menu's encoder and level submenus and their entries, in the order of <see cref="EncoderChoices"/> and <see cref="LevelChoices"/>.</summary>
    private sealed record ChoiceItems(ToolStripMenuItem Encoder, ToolStripMenuItem[] Encoders, ToolStripMenuItem Level, ToolStripMenuItem[] Levels);

    /// <summary>What an MP4 export would give with a choice, the grid as it stands: its size, its frames, its duration when one was measured.</summary>
    private sealed record ChoiceFigure(Size Size, FrameRate Rate, bool Gpu, long Bytes, TimeSpan? Duration, string Key);

    /// <summary>The choice the MP4 exports follow, as the settings hold it.</summary>
    private static ExportChoice CurrentExportChoice => new(AppSettings.ExportEncoder, AppSettings.ExportLevel);

    /// <summary>Adds the encoder and level submenus to the Copy ▾ and Save ▾ menus, before their last part.</summary>
    private void SetUpExportChoices()
    {
        foreach (var menu in new[] { this._copyMenu, this._saveMenu })
        {
            var encoders = EncoderChoices.Select(choice =>
            {
                var item = new ToolStripMenuItem(EncoderName(choice, gpuAvailable: false)) { ToolTipText = EncoderTip(choice) };
                item.Click += (_, _) => this.SetExportChoice(CurrentExportChoice with { Encoder = choice });
                return item;
            }).ToArray();
            var levels = LevelChoices.Select(level =>
            {
                var item = new ToolStripMenuItem(LevelName(level)) { ToolTipText = LevelTip(level) };
                item.Click += (_, _) => this.SetExportChoice(CurrentExportChoice with { Level = level });
                return item;
            }).ToArray();
            var encoder = new ToolStripMenuItem(Strings.MainExportEncoder) { ToolTipText = Strings.MainExportEncoderTip };
            encoder.DropDownItems.AddRange(encoders);
            var levelMenu = new ToolStripMenuItem(Strings.MainExportLevel) { ToolTipText = Strings.MainExportLevelTip };
            levelMenu.DropDownItems.AddRange(levels);
            UiIcons.Set(encoder, UiIcons.VideoEncoder);
            UiIcons.Set(levelMenu, UiIcons.ExportSpeed);
            encoder.DropDown.ShowItemToolTips = true;
            levelMenu.DropDown.ShowItemToolTips = true;

            // Before the separator ahead of the last video's entries.
            int at = menu.Items.IndexOf(menu.Items.OfType<ToolStripSeparator>().Last());
            menu.Items.Insert(at, levelMenu);
            menu.Items.Insert(at, encoder);
            menu.Items.Insert(at, new ToolStripSeparator());
            this._choiceItems.Add(new ChoiceItems(encoder, encoders, levelMenu, levels));
            menu.Opening += (_, _) => this.OpenExportChoices();
            menu.Closed += (_, _) => this.CancelTrials();
        }
    }

    /// <summary>The menu about to show: its choices refreshed, and a trial render started for each one shown without a measure.</summary>
    private void OpenExportChoices()
    {
        this.RefreshExportChoices();
        if (this.IsExporting || this._trialTask is { IsCompleted: false } || !this.ProducesVideo)
        {
            return;
        }

        var current = CurrentExportChoice;
        var shown = LevelChoices.Select(level => current with { Level = level })
            .Concat(EncoderChoices.Select(encoder => current with { Encoder = encoder }));
        var missing = new List<(bool Gpu, ExportLevel Level)>();
        foreach (var choice in shown)
        {
            if (this.ChoiceFigureOf(choice) is { Duration: null } figure && !this._trialFailed.Contains(figure.Key) && !missing.Contains((figure.Gpu, choice.Level)))
            {
                missing.Add((figure.Gpu, choice.Level));
            }
        }

        if (missing.Count > 0)
        {
            this._trials = new CancellationTokenSource();
            this._trialTask = this.RunTrialsAsync(missing, this._trials.Token);
        }
    }

    /// <summary>Checks the choices in force and writes each entry's estimate, in every menu.</summary>
    private void RefreshExportChoices()
    {
        var current = CurrentExportChoice;
        bool gpuAvailable = HardwareEncoding.Available;
        foreach (var items in this._choiceItems)
        {
            for (int i = 0; i < EncoderChoices.Length; i++)
            {
                var choice = EncoderChoices[i];
                var item = items.Encoders[i];
                item.Checked = choice == current.Encoder;
                item.Enabled = choice != VideoEncoderChoice.Gpu || gpuAvailable;
                item.ToolTipText = item.Enabled ? EncoderTip(choice) : Strings.MainExportEncoderGpuMissing;
                item.Text = this.EstimateText(EncoderName(choice, gpuAvailable), current with { Encoder = choice });
            }

            for (int i = 0; i < LevelChoices.Length; i++)
            {
                var level = LevelChoices[i];
                items.Levels[i].Checked = level == current.Level;
                items.Levels[i].Text = this.EstimateText(LevelName(level), current with { Level = level });
            }
        }
    }

    /// <summary><paramref name="name"/> followed by what <paramref name="choice"/> gives: its duration — or that it is being estimated — and its size; the name alone without a video.</summary>
    private string EstimateText(string name, ExportChoice choice)
    {
        if (this.ChoiceFigureOf(choice) is not { } figure)
        {
            return name;
        }

        string size = FileSizes.Text(figure.Bytes);
        return figure.Duration is { } duration
            ? Texts.Format(Strings.MainExportChoiceEstimate, name, DurationText(duration), size)
            : this._trialFailed.Contains(figure.Key)
            ? Texts.Format(Strings.MainExportChoiceSize, name, size)
            : Texts.Format(Strings.MainExportChoiceEstimating, name, size);
    }

    /// <summary>What an MP4 export would give with <paramref name="choice"/>, the grid as it stands; <c>null</c> while the grid gives no video.</summary>
    private ChoiceFigure? ChoiceFigureOf(ExportChoice choice)
    {
        if (!this.HasContent || !this.ProducesVideo || this.PngSize(AppSettings.VideoMaxSide) is not { } canvas)
        {
            return null;
        }

        var length = Animation.VideoLength(this._preview.Images, this.ActiveSoundtrack, this.ActiveCascade, this.ActiveBesideCells, this._range);
        if (length <= TimeSpan.Zero)
        {
            return null;
        }

        var size = Animation.EvenSize(canvas);
        var contents = this._preview.Images.Concat(this.ActiveBesideCells).ToList();
        var rate = ExportChoice.FrameRateFor(choice.Level, contents
            .Where(i => i.Plays || i.Look.Motion is not null)
            .Select(i => new PlayingContent(i.Plays ? i.DrawnPages?.FrameRate : null, i.Speed, i.Look.Motion is not null)));
        bool sound = this.ActiveSoundtrack is not null || Animation.Heard(contents).Count > 0;
        bool gpu = choice.UsesGpu(HardwareEncoding.Available);
        string key = ExportDuration.Key(gpu, choice.Level);
        double? throughput = AppSettings.ExportThroughputs.TryGetValue(key, out double kept) ? kept : null;
        return new ChoiceFigure(size, rate, gpu, OutputEstimate.Mp4UpperBound(size, length, sound, rate.PerSecond), ExportDuration.Of(size, rate.FrameCount(length), throughput), key);
    }

    /// <summary>Keeps <paramref name="choice"/> for the next MP4 exports; the readout and the menus follow it.</summary>
    private void SetExportChoice(ExportChoice choice)
    {
        try
        {
            AppSettings.SaveExportChoice(choice);
        }
        catch (Exception ex) when (AppSettings.IsSaveError(ex))
        {
            this.ShowStatus(Texts.Format(Strings.MainStatusNotSavedExportChoice, ex.Message), error: true);
        }

        this.RefreshExportChoices();
        this.RefreshOutputReadout();
    }

    /// <summary>
    /// Keeps the throughput an MP4 export or a trial render measured with <paramref name="choice"/>, the GPU asked for
    /// when <paramref name="gpu"/> — the duration the menus and the readout show for it from then on.
    /// </summary>
    private void KeepThroughput(ExportChoice choice, bool gpu, GridExport.Result result)
    {
        if (ExportDuration.Throughput(result.Size, result.Frames, result.Elapsed) is not { } throughput)
        {
            return;
        }

        try
        {
            AppSettings.SaveExportThroughput(ExportDuration.Key(gpu, choice.Level), throughput);
        }
        catch (Exception ex) when (AppSettings.IsSaveError(ex))
        {
            // Not kept: the next export or trial measures it again.
        }
    }

    /// <summary>
    /// Renders a few frames of the grid with each of <paramref name="missing"/> in turn, the preview's readers closed
    /// meanwhile as during an export, and keeps what each measured; the menus show it as it comes.
    /// </summary>
    private async Task RunTrialsAsync(List<(bool Gpu, ExportLevel Level)> missing, CancellationToken token)
    {
        GridExport.Job job;
        try
        {
            job = this.CaptureAnimationJob();
        }
        catch (Exception ex) when (ex is ExternalException or OutOfMemoryException)
        {
            return;
        }

        using (job)
        {
            this._preview.SuspendPlayback();
            try
            {
                string folder = Path.Combine(TempVideoFolder, TrialFolderName);
                Directory.CreateDirectory(folder);
                foreach (var (gpu, level) in missing)
                {
                    if (token.IsCancellationRequested)
                    {
                        break;
                    }

                    var choice = new ExportChoice(gpu ? VideoEncoderChoice.Gpu : VideoEncoderChoice.Cpu, level);
                    string path = Path.Combine(folder, $"trial-{Guid.NewGuid():N}.mp4");
                    try
                    {
                        var result = await Task.Run(() => GridExport.TrialRender(job, path, choice, gpu, TrialFrames, token), token);
                        this.KeepThroughput(choice, gpu, result);
                    }
                    catch (OperationCanceledException)
                    {
                        break;
                    }
                    catch (Exception ex) when (ex is ExternalException or InvalidOperationException or IOException or UnauthorizedAccessException or OutOfMemoryException)
                    {
                        this._trialFailed.Add(ExportDuration.Key(gpu, level));
                    }

                    this.RefreshExportChoices();
                    this.RefreshOutputReadout();
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // No folder for the trials: the estimates wait for an export.
            }
            finally
            {
                this._preview.ResumePlayback();
            }
        }
    }

    /// <summary>The menu closed: the trial running stops after its frame.</summary>
    private void CancelTrials() => this._trials?.Cancel();

    /// <summary>Stops the trial renders and waits for them: an export keeps the preview's readers closed, and nothing else open.</summary>
    private async Task StopTrialsAsync()
    {
        this.CancelTrials();
        if (this._trialTask is { } running)
        {
            await running;
        }
    }

    /// <summary>The estimate line of the readout's tooltip for an MP4: its duration with the choice in force, or that it is not measured yet.</summary>
    private string DurationTip(ExportChoice choice, ChoiceFigure figure)
    {
        string encoder = figure.Gpu ? "GPU" : "CPU";
        return figure.Duration is { } duration
            ? Texts.Format(Strings.MainOutputTipDuration, DurationText(duration), encoder, LevelName(choice.Level), Strings.MainOutputTipMeasured)
            : Texts.Format(Strings.MainOutputTipDurationNone, encoder, LevelName(choice.Level));
    }

    /// <summary>A duration as the estimates and the export's time left show it: <c>45 s</c>, <c>2 min 05 s</c>, <c>1 h 04 min</c>.</summary>
    private static string DurationText(TimeSpan time) =>
        time.TotalSeconds < 59.5 ? Texts.Format(Strings.MainDurationSeconds, Math.Max(1, (int)Math.Round(time.TotalSeconds)))
        : time.TotalHours < 1 ? Texts.Format(Strings.MainDurationMinutes, (int)time.TotalMinutes, time.Seconds)
        : Texts.Format(Strings.MainDurationHours, (int)time.TotalHours, time.Minutes);

    private static string EncoderName(VideoEncoderChoice choice, bool gpuAvailable) => choice switch
    {
        VideoEncoderChoice.Auto => Texts.Format(Strings.MainExportEncoderAuto, gpuAvailable ? Strings.MainExportEncoderGpu : Strings.MainExportEncoderCpu),
        VideoEncoderChoice.Gpu => Strings.MainExportEncoderGpu,
        _ => Strings.MainExportEncoderCpu,
    };

    private static string EncoderTip(VideoEncoderChoice choice) => choice switch
    {
        VideoEncoderChoice.Auto => Strings.MainExportEncoderAutoTip,
        VideoEncoderChoice.Gpu => Strings.MainExportEncoderGpuTip,
        _ => Strings.MainExportEncoderCpuTip,
    };

    private static string LevelName(ExportLevel level) => level switch
    {
        ExportLevel.Balanced => Strings.MainExportLevelBalanced,
        ExportLevel.Fast => Strings.MainExportLevelFast,
        _ => Strings.MainExportLevelQuality,
    };

    private static string LevelTip(ExportLevel level) => level switch
    {
        ExportLevel.Balanced => Strings.MainExportLevelBalancedTip,
        ExportLevel.Fast => Strings.MainExportLevelFastTip,
        _ => Strings.MainExportLevelQualityTip,
    };
}
