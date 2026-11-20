using System.Diagnostics;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using ImageGridFusion.Composition;

namespace ImageGridFusion.Imaging;

/// <summary>
/// Writes an MP4 file with the Media Foundation Sink Writer: H.264 video from 32-bit RGB frames, and
/// optionally the sounds of video files, each looped with its video and scaled by its volume, and of
/// the soundtrack, looped on its own length, mixed — faded in and out with the fade global effect — and
/// re-encoded to one AAC track. Used from a single thread-pool thread. Written at the frame rate, by the encoder and
/// at the quality-vs-speed its <see cref="VideoEncoding"/> asks for (workfiles/20261120-long-video-export-speed.md).
/// </summary>
internal sealed class VideoEncoder : IFrameEncoder
{
    private const int AacBytesPerSecond = OutputEstimate.AacBytesPerSecond;

    /// <summary>Sound is written this far ahead of the video, so the file interleaves both.</summary>
    private static readonly long SoundLead = TimeSpan.FromSeconds(1).Ticks;

    /// <summary>
    /// Raw frames' worth of bytes the writer may hold in its queue — written, not yet given to the
    /// encoder — before a new frame is written: three, so a renderer faster than the encoder never
    /// piles canvas-sized buffers up there. The frames the encoder itself keeps in its pipeline (the
    /// inbox one holds about seventeen, received and not encoded by the statistics) are its working
    /// set, converted and smaller, not the queue. A queue that does not drain for <see cref="EncoderStall"/>
    /// is given twice the room rather than a deadlock (workfiles/20261010-optimisation-lack-of-memory.md § 2.2) — within
    /// 250 ms: the software encoder takes its first frames before it turns any out, and each 2 s wait it used to cost
    /// added 6 s to every export's start (workfiles/20261120-long-video-export-speed.md § Implementation choices).
    /// </summary>
    private const int QueuedFramesAtFirst = 3;
    private static readonly TimeSpan EncoderStall = TimeSpan.FromMilliseconds(250);

    private readonly IMFSinkWriter _writer;
    private readonly Size _size;
    private readonly int _videoStream;
    private readonly Mixer? _sound;
    private readonly HardwareEncoding.DeviceManager? _device;
    private long _queuedBytesLimit;
    private bool _statisticsUnavailable;

    private VideoEncoder(IMFSinkWriter writer, Size size, int videoStream, Mixer? sound, HardwareEncoding.DeviceManager? device)
    {
        _writer = writer;
        _size = size;
        _videoStream = videoStream;
        _sound = sound;
        this._device = device;
        this._queuedBytesLimit = (long)QueuedFramesAtFirst * size.Width * 4 * size.Height;
        this.UsesGpu = device is not null && HardwareEncoding.UsesHardware(writer, videoStream);
    }

    /// <summary>Whether the writer took the GPU's hardware encoder: asked for, and found.</summary>
    public bool UsesGpu { get; }

    /// <summary>Files whose sound went into the mix.</summary>
    public IReadOnlyList<string> MixedSounds { get; private set; } = [];

    /// <summary>Files whose sound was asked for, but Windows cannot re-encode: left out of the mix.</summary>
    public IReadOnlyList<string> FailedSounds { get; private set; } = [];

    /// <summary>
    /// Creates the file, its sound mixed from <paramref name="sounds"/> for the <paramref name="length"/>
    /// of the video, faded in and out by <paramref name="fade"/> when one is on; a sound Windows cannot
    /// re-encode is left out, listed in <see cref="FailedSounds"/>.
    /// </summary>
    public static VideoEncoder Create(string path, Size size, TimeSpan length, IReadOnlyList<MixedSound> sounds, SoundFade? fade = null, VideoEncoding? encoding = null)
    {
        encoding ??= VideoEncoding.Default;
        var failed = new List<string>();
        var mixer = Mixer.Create(sounds, length.Ticks, fade, failed);
        if (mixer is not null)
        {
            try
            {
                var encoder = Open(path, size, mixer, encoding);
                encoder.MixedSounds = mixer.Paths;
                encoder.FailedSounds = failed;
                return encoder;
            }
            catch (Exception e) when (e is COMException or InvalidOperationException)
            {
                failed.AddRange(mixer.Paths);
            }
        }

        var silent = Open(path, size, sound: null, encoding);
        silent.FailedSounds = failed;
        return silent;
    }

    /// <summary>
    /// The writer's statistics on the video stream, for the export's probe; <c>null</c> when the writer
    /// does not give them.
    /// </summary>
    public SinkWriterStatistics? VideoStatistics => this.ReadStatistics();

    /// <summary>Writes a frame the size of the video, shown from <paramref name="time"/> for <paramref name="duration"/>.</summary>
    public void WriteFrame(Bitmap frame, TimeSpan time, TimeSpan duration)
    {
        this.WaitForEncoder();
        int stride = _size.Width * 4;
        int length = stride * _size.Height;
        var buffer = MediaFoundation.CreateMemoryBuffer(length);
        IMFSample? sample = null;
        try
        {
            buffer.Lock(out var destination, out _, out _);
            var data = frame.LockBits(new Rectangle(Point.Empty, _size), ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
            try
            {
                // One native copy, row by row with each side's stride (workfiles/20261120-long-video-export-speed.md § 2 C).
                MediaFoundation.CopyImage(destination, stride, data.Scan0, data.Stride, stride, _size.Height);
            }
            finally
            {
                frame.UnlockBits(data);
                buffer.Unlock();
            }

            buffer.SetCurrentLength(length);
            sample = MediaFoundation.CreateSample();
            sample.AddBuffer(buffer);
            sample.SetSampleTime(time.Ticks);
            sample.SetSampleDuration(duration.Ticks);
            _writer.WriteSample(_videoStream, sample);
        }
        finally
        {
            MediaFoundation.Release(sample);
            MediaFoundation.Release(buffer);
        }

        _sound?.WriteUntil(_writer, time.Ticks + duration.Ticks + SoundLead);
    }

    /// <summary>Writes the rest of the sound and completes the file.</summary>
    public void Finish()
    {
        _sound?.WriteUntil(_writer, long.MaxValue);
        _writer.DoFinalize();
    }

    /// <summary>Without <see cref="Finish"/>, the file is left incomplete: the caller deletes it.</summary>
    public void Dispose()
    {
        _sound?.Dispose();
        MediaFoundation.Release(_writer);
        this._device?.Dispose();
    }

    /// <summary>
    /// Waits until the writer's queue holds at most <see cref="_queuedBytesLimit"/> bytes not yet given
    /// to the encoder, so a renderer faster than the encoder never piles canvas-sized buffers up there —
    /// the writer's own throttling bounds the rate, not the depth. A queue that does not drain for
    /// <see cref="EncoderStall"/> gets twice the room: a slow encoder, never a deadlock.
    /// </summary>
    private void WaitForEncoder()
    {
        long processed = -1;
        var stall = Stopwatch.StartNew();
        while (this.ReadStatistics() is { } statistics)
        {
            if ((uint)statistics.ByteCountQueued <= this._queuedBytesLimit)
            {
                return;
            }

            if (statistics.SamplesProcessed != processed)
            {
                processed = statistics.SamplesProcessed;
                stall.Restart();
            }
            else if (stall.Elapsed >= EncoderStall)
            {
                this._queuedBytesLimit *= 2;
                return;
            }

            Thread.Sleep(1);
        }
    }

    /// <summary>The video stream's statistics; <c>null</c>, once and for all, when the writer refuses them.</summary>
    private SinkWriterStatistics? ReadStatistics()
    {
        if (this._statisticsUnavailable)
        {
            return null;
        }

        try
        {
            return MediaFoundation.Statistics(this._writer, this._videoStream);
        }
        catch (COMException)
        {
            this._statisticsUnavailable = true;
            return null;
        }
    }

    private static VideoEncoder Open(string path, Size size, Mixer? sound, VideoEncoding encoding)
    {
        IMFSinkWriter? writer = null;
        IMFAttributes? attributes = null;
        HardwareEncoding.DeviceManager? device = null;
        try
        {
            // The GPU's encoder: the writer may take a hardware transform, handed a Direct3D device, which some drivers'
            // encoders need to start. No device: the writer is left to the software encoder.
            if (encoding.Gpu && (device = HardwareEncoding.CreateDeviceManager()) is not null)
            {
                attributes = MediaFoundation.CreateAttributes(2);
                attributes.SetUINT32(MediaFoundation.Keys.EnableHardwareTransforms, 1);
                attributes.SetUnknown(MediaFoundation.Keys.SinkWriterD3DManager, device.Manager);
            }

            writer = MediaFoundation.CreateSinkWriter(path, attributes);
            int videoStream = AddVideoStream(writer, size, encoding);
            sound?.AddStream(writer);
            writer.BeginWriting();
            return new VideoEncoder(writer, size, videoStream, sound, device);
        }
        catch
        {
            sound?.Dispose();
            MediaFoundation.Release(writer);
            device?.Dispose();
            TryDelete(path);
            throw;
        }
        finally
        {
            MediaFoundation.Release(attributes);
        }
    }

    private static int AddVideoStream(IMFSinkWriter writer, Size size, VideoEncoding encoding)
    {
        // Enough for sharp stills and text: about 0.12 bit per pixel and frame — the output readout's estimate reads the
        // same formula (workfiles/20261107-status-bar-file-size.md § Estimate).
        long bitrate = OutputEstimate.VideoBitrate(size, encoding.Rate.PerSecond);

        var output = MediaFoundation.CreateMediaType();
        var input = MediaFoundation.CreateMediaType();
        IMFAttributes? parameters = null;
        try
        {
            output.SetGUID(MediaFoundation.Keys.MajorType, MediaFoundation.Formats.Video);
            output.SetGUID(MediaFoundation.Keys.Subtype, MediaFoundation.Formats.H264);
            output.SetUINT32(MediaFoundation.Keys.AverageBitrate, (int)bitrate);
            output.SetUINT32(MediaFoundation.Keys.Mpeg2Profile, MediaFoundation.H264HighProfile);
            SetFrameFormat(output, size, encoding.Rate);
            writer.AddStream(output, out int stream);

            input.SetGUID(MediaFoundation.Keys.MajorType, MediaFoundation.Formats.Video);
            input.SetGUID(MediaFoundation.Keys.Subtype, MediaFoundation.Formats.Rgb32);
            input.SetUINT32(MediaFoundation.Keys.DefaultStride, size.Width * 4);
            SetFrameFormat(input, size, encoding.Rate);

            // The encoder's own balance unless a faster level asks for speed: the writer passes it on to the encoder.
            if (encoding.QualityVsSpeed is { } balance)
            {
                parameters = MediaFoundation.CreateAttributes(1);
                parameters.SetUINT32(MediaFoundation.Keys.QualityVsSpeed, balance);
            }

            writer.SetInputMediaType(stream, input, parameters);
            return stream;
        }
        finally
        {
            MediaFoundation.Release(parameters);
            MediaFoundation.Release(input);
            MediaFoundation.Release(output);
        }
    }

    private static void SetFrameFormat(IMFMediaType type, Size size, FrameRate rate)
    {
        type.SetUINT32(MediaFoundation.Keys.InterlaceMode, MediaFoundation.ProgressiveInterlace);
        MediaFoundation.SetPair(type, MediaFoundation.Keys.FrameSize, size.Width, size.Height);
        MediaFoundation.SetPair(type, MediaFoundation.Keys.FrameRate, rate.Numerator, rate.Denominator);
        MediaFoundation.SetPair(type, MediaFoundation.Keys.PixelAspectRatio, 1, 1);
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Left behind: nothing more to do.
        }
    }

    /// <summary>
    /// The sounds of the grid, mixed into one 16-bit stereo PCM stream fed to the AAC encoder: each
    /// voice scaled by its gain, the sum scaled by the fade and clipped to full scale, written in steps of
    /// a tenth of a second until the video ends.
    /// </summary>
    private sealed class Mixer : IDisposable
    {
        private readonly List<Voice> _voices;
        private readonly int _rate;
        private readonly long _lengthFrames;
        private readonly SoundFade? _fade;
        private readonly int[] _mix;
        private readonly short[] _clipped;
        private int _stream;
        private long _frames;

        private Mixer(List<Voice> voices, int rate, long length, SoundFade? fade)
        {
            _voices = voices;
            _rate = rate;
            _lengthFrames = length * rate / TimeSpan.TicksPerSecond;
            _fade = fade;
            _mix = new int[StepFrames * 2];
            _clipped = new short[StepFrames * 2];
        }

        public IReadOnlyList<string> Paths => _voices.Select(v => v.Path).ToList();

        private int StepFrames => _rate / 10;

        /// <summary>
        /// Opens every sound, all decoded at one rate: 44.1 kHz when they all are, else 48 kHz. The ones
        /// that fail go to <paramref name="failed"/>; <c>null</c> when none is left.
        /// </summary>
        public static Mixer? Create(IReadOnlyList<MixedSound> sounds, long length, SoundFade? fade, List<string> failed)
        {
            var voices = new List<Voice>();
            foreach (var sound in sounds)
            {
                try
                {
                    voices.Add(new Voice(sound));
                }
                catch (Exception e) when (e is COMException or InvalidOperationException)
                {
                    failed.Add(sound.Path);
                }
            }

            int rate = voices.Count > 0 && voices.All(v => v.NativeRate == 44100) ? 44100 : 48000;
            foreach (var voice in voices.ToList())
            {
                try
                {
                    voice.Decode(rate);
                }
                catch (Exception e) when (e is COMException or InvalidOperationException)
                {
                    failed.Add(voice.Path);
                    voice.Dispose();
                    voices.Remove(voice);
                }
            }

            return voices.Count == 0 ? null : new Mixer(voices, rate, length, fade);
        }

        /// <summary>Adds the AAC stream, stereo at the mix's rate.</summary>
        public void AddStream(IMFSinkWriter writer)
        {
            var output = MediaFoundation.CreateMediaType();
            var input = PcmType(2, _rate);
            try
            {
                output.SetGUID(MediaFoundation.Keys.MajorType, MediaFoundation.Formats.Audio);
                output.SetGUID(MediaFoundation.Keys.Subtype, MediaFoundation.Formats.Aac);
                output.SetUINT32(MediaFoundation.Keys.AudioBitsPerSample, 16);
                output.SetUINT32(MediaFoundation.Keys.AudioSamplesPerSecond, _rate);
                output.SetUINT32(MediaFoundation.Keys.AudioChannels, 2);
                output.SetUINT32(MediaFoundation.Keys.AudioAverageBytesPerSecond, AacBytesPerSecond);
                writer.AddStream(output, out _stream);
                writer.SetInputMediaType(_stream, input, null);
            }
            finally
            {
                MediaFoundation.Release(input);
                MediaFoundation.Release(output);
            }
        }

        public void WriteUntil(IMFSinkWriter writer, long until)
        {
            while (_frames < _lengthFrames && Time(_frames) < until)
            {
                int frames = (int)Math.Min(StepFrames, _lengthFrames - _frames);
                Array.Clear(_mix, 0, frames * 2);
                foreach (var voice in _voices)
                {
                    voice.MixInto(_mix, frames);
                }

                // The fade scales the whole mix, soundtrack included, before it is clipped.
                double length = (double)_lengthFrames / _rate;
                for (int i = 0; i < frames * 2; i++)
                {
                    double sample = _mix[i];
                    if (_fade is { } fade)
                    {
                        sample *= fade.GainAt((double)(_frames + i / 2) / _rate, length);
                    }

                    _clipped[i] = (short)Math.Clamp(Math.Round(sample), short.MinValue, short.MaxValue);
                }

                Write(writer, frames);
                _frames += frames;
            }
        }

        public void Dispose() => _voices.ForEach(v => v.Dispose());

        private long Time(long frames) => frames * TimeSpan.TicksPerSecond / _rate;

        private void Write(IMFSinkWriter writer, int frames)
        {
            int bytes = frames * 4;
            var buffer = MediaFoundation.CreateMemoryBuffer(bytes);
            IMFSample? sample = null;
            try
            {
                buffer.Lock(out var destination, out _, out _);
                try
                {
                    Marshal.Copy(_clipped, 0, destination, frames * 2);
                }
                finally
                {
                    buffer.Unlock();
                }

                buffer.SetCurrentLength(bytes);
                sample = MediaFoundation.CreateSample();
                sample.AddBuffer(buffer);
                sample.SetSampleTime(Time(_frames));
                sample.SetSampleDuration(Time(_frames + frames) - Time(_frames));
                writer.WriteSample(_stream, sample);
            }
            finally
            {
                MediaFoundation.Release(sample);
                MediaFoundation.Release(buffer);
            }
        }
    }

    /// <summary>
    /// The sound of one video, decoded to 16-bit PCM by a Source Reader: from its starting point, then
    /// from the loop's beginning again every loop — its trim's, else the file's start — cut at the end of each loop, silent where the sound is shorter
    /// than its loop; added to the mix at its gain, as stereo. In the cascade, it plays one loop per turn
    /// and is silent between its turns. At a speed other than 1, it is decoded at the mix's rate divided
    /// by the speed and mixed sample for sample, so it plays faster or slower, its pitch with it
    /// (workfiles/20260926-frames-speed.md).
    /// </summary>
    private sealed class Voice : IDisposable
    {
        private readonly IMFSourceReader _reader;
        private readonly long _loop;
        private readonly long _start;
        private readonly long _from;
        private readonly double _gain;
        private readonly double _speed;

        // The grid's time the video begins at (its range's start), and whether the loop plays once only.
        private readonly long _at;
        private readonly bool _once;

        // The rate the sound is decoded at: the mix's, divided by the speed.
        private int _rate;
        private int _channels;
        private long _loopFrames;

        // Decoded frames, as stereo, starting at frame _pendingFrame of the loop.
        private short[] _pending = [];
        private int _pendingCount;
        private long _pendingFrame;

        // Frame of the loop the next mixed frame comes from; _ended once the sound ended before the loop.
        private long _position;
        private bool _ended;

        // In the cascade: where its turn begins in the cascade, the cascade's length (zero outside it),
        // and the frame of the cascade the next mixed frame stands at.
        private readonly long _turnAt;
        private readonly long _cycle;
        private long _turnFrame;
        private long _cycleFrames;
        private long _cyclePosition;

        // In the surface cascade: the surface's span in each lap of the sequence, on the video's clock, then in frames of
        // the mix with the frame of the lap the next mixed frame stands at; and the starting point in frames.
        private readonly long _windowStart;
        private readonly long _windowLength;
        private readonly long _windowPeriod;
        private long _windowStartFrame;
        private long _windowLengthFrames;
        private long _windowPeriodFrames;
        private long _windowPosition;
        private long _startFrames;
        private int _mixRate;

        public Voice(MixedSound sound)
        {
            this._windowStart = sound.WindowStart.Ticks;
            this._windowLength = sound.WindowLength.Ticks;
            this._windowPeriod = sound.WindowPeriod.Ticks;
            Path = sound.Path;
            _loop = sound.Loop.Ticks;
            _start = sound.Start.Ticks;
            this._from = sound.From.Ticks;
            this._turnAt = sound.TurnAt.Ticks;
            this._cycle = sound.Cycle.Ticks;
            _gain = sound.Gain;
            this._speed = sound.Speed;
            this._at = sound.At.Ticks;
            this._once = sound.Once;
            _reader = MediaFoundation.CreateSourceReader(sound.Path, attributes: null);
            try
            {
                _reader.SetStreamSelection(MediaFoundation.AllStreams, false);
                _reader.SetStreamSelection(MediaFoundation.FirstAudioStream, true);
                Marshal.ThrowExceptionForHR(_reader.GetNativeMediaType(MediaFoundation.FirstAudioStream, 0, out var native));
                try
                {
                    NativeRate = MediaFoundation.TryGetInt(native, MediaFoundation.Keys.AudioSamplesPerSecond) ?? 48000;
                    _channels = Math.Clamp(MediaFoundation.TryGetInt(native, MediaFoundation.Keys.AudioChannels) ?? 2, 1, 2);
                }
                finally
                {
                    MediaFoundation.Release(native);
                }
            }
            catch
            {
                MediaFoundation.Release(_reader);
                throw;
            }
        }

        public string Path { get; }

        public int NativeRate { get; }

        /// <summary>
        /// Decodes to PCM for a mix at <paramref name="rate"/> — at that rate divided by the speed — mono or
        /// stereo, and seeks to the starting point.
        /// </summary>
        public void Decode(int rate)
        {
            int decoded = (int)Math.Round(rate / this._speed);
            var pcm = PcmType(_channels, decoded);
            try
            {
                Marshal.ThrowExceptionForHR(_reader.SetCurrentMediaType(MediaFoundation.FirstAudioStream, IntPtr.Zero, pcm));
            }
            finally
            {
                MediaFoundation.Release(pcm);
            }

            _reader.GetCurrentMediaType(MediaFoundation.FirstAudioStream, out var current);
            try
            {
                _channels = MediaFoundation.TryGetInt(current, MediaFoundation.Keys.AudioChannels) ?? _channels;
                if ((MediaFoundation.TryGetInt(current, MediaFoundation.Keys.AudioSamplesPerSecond) ?? decoded) != decoded
                    || (MediaFoundation.TryGetInt(current, MediaFoundation.Keys.AudioBitsPerSample) ?? 16) != 16
                    || _channels is not (1 or 2))
                {
                    throw new InvalidOperationException("Unsupported sound format.");
                }
            }
            finally
            {
                MediaFoundation.Release(current);
            }

            // The loop, the start and the turn are on the video's clock: one decoded frame is one frame of the mix.
            _rate = decoded;
            _loopFrames = _loop * rate / TimeSpan.TicksPerSecond;
            if (_loopFrames <= 0)
            {
                throw new InvalidOperationException("No loop to play the sound in.");
            }

            // The first loop is cut short: the grid's time 0 is the sound's time start, and the video begins at the
            // grid's time _at (workfiles/20261106-video-range.md) — in the cascade, its turn counted from there.
            this._mixRate = rate;
            this._startFrames = _start * rate / TimeSpan.TicksPerSecond;
            long at = this._at * rate / TimeSpan.TicksPerSecond;
            this._turnFrame = this._turnAt * rate / TimeSpan.TicksPerSecond;
            this._cycleFrames = this._cycle * rate / TimeSpan.TicksPerSecond;

            // A surface's sound: placed where the video begins in the surface's span, else when its span begins.
            this._windowStartFrame = this._windowStart * rate / TimeSpan.TicksPerSecond;
            this._windowLengthFrames = this._windowLength * rate / TimeSpan.TicksPerSecond;
            this._windowPeriodFrames = this._windowPeriod * rate / TimeSpan.TicksPerSecond;
            if (this._windowPeriodFrames > 0)
            {
                this._windowPosition = at % this._windowPeriodFrames;
                if (this._windowPosition > this._windowStartFrame && this._windowPosition < this._windowStartFrame + this._windowLengthFrames)
                {
                    this.PlaceAt(this._windowPosition - this._windowStartFrame, initial: true);
                }

                return;
            }

            this.PlaceAt(at, initial: true);
        }

        /// <summary>
        /// Places the sound where it stands <paramref name="at"/> frames after its grid's time 0 — its cascade's turn
        /// included — and seeks the file there; anew, the decoded frames dropped, unless <paramref name="initial"/>.
        /// </summary>
        private void PlaceAt(long at, bool initial)
        {
            long start = this._startFrames;
            if (this._cycleFrames > 0)
            {
                this._cyclePosition = at % this._cycleFrames;
                bool inTurn = this._cyclePosition >= this._turnFrame && this._cyclePosition < this._turnFrame + this._loopFrames;
                _position = (start + (inTurn ? this._cyclePosition - this._turnFrame : 0)) % _loopFrames;
            }
            else
            {
                // Played once, a video beginning past the loop hears nothing of it.
                _position = this._once ? Math.Min(start + at, _loopFrames) : (start + at) % _loopFrames;
            }

            if (!initial)
            {
                this._ended = false;
                this._pendingCount = 0;
                this._pendingFrame = 0;
            }

            if (_position >= _loopFrames)
            {
                return;
            }

            long seek = this._from + (long)(_position * TimeSpan.TicksPerSecond / this._mixRate * this._speed);
            if (seek > 0 || !initial)
            {
                this._reader.SetCurrentPosition(Guid.Empty, PropVariant.FromLong(seek));
            }
        }

        /// <summary>
        /// Adds the next <paramref name="frames"/> frames, at the voice's gain, to <paramref name="mix"/>
        /// (stereo, interleaved); in the cascade, only those falling in its turn, the loop moving on with
        /// them alone — a turn is one whole loop, so the next one starts where this one did.
        /// </summary>
        public void MixInto(int[] mix, int frames)
        {
            if (this._windowPeriodFrames <= 0)
            {
                this.MixContent(mix, 0, frames);
                return;
            }

            // A surface's sound: mixed during its span only, from its starting point at each span's beginning.
            int done = 0;
            while (done < frames)
            {
                if (this._windowPosition >= this._windowPeriodFrames)
                {
                    this._windowPosition = 0;
                }

                long end = this._windowStartFrame + this._windowLengthFrames;
                bool inside = this._windowPosition >= this._windowStartFrame && this._windowPosition < end;
                long until = inside ? end : this._windowPosition < this._windowStartFrame ? this._windowStartFrame : this._windowPeriodFrames;
                int count = (int)Math.Min(frames - done, Math.Max(1, Math.Min(until, this._windowPeriodFrames) - this._windowPosition));
                if (this._windowPosition == this._windowStartFrame)
                {
                    this.PlaceAt(0, initial: false);
                }

                if (inside)
                {
                    this.MixContent(mix, done, count);
                }

                done += count;
                this._windowPosition += count;
            }
        }

        /// <summary>
        /// Adds the next <paramref name="frames"/> frames of the sound to <paramref name="mix"/> from frame
        /// <paramref name="offset"/> of it; in the cascade, only those falling in its turn.
        /// </summary>
        private void MixContent(int[] mix, int offset, int frames)
        {
            if (this._cycleFrames <= 0)
            {
                this.MixLoop(mix, offset, frames);
                return;
            }

            int done = 0;
            while (done < frames)
            {
                if (this._cyclePosition >= this._cycleFrames)
                {
                    this._cyclePosition = 0;
                }

                long turnEnd = this._turnFrame + this._loopFrames;
                bool inTurn = this._cyclePosition >= this._turnFrame && this._cyclePosition < turnEnd;
                long until = inTurn ? turnEnd
                    : this._cyclePosition < this._turnFrame ? this._turnFrame
                    : this._cycleFrames;
                int count = (int)Math.Min(frames - done, Math.Max(1, Math.Min(until, this._cycleFrames) - this._cyclePosition));
                if (inTurn)
                {
                    this.MixLoop(mix, offset + done, count);
                }

                done += count;
                this._cyclePosition += count;
            }
        }

        /// <summary>Adds the next <paramref name="frames"/> frames of the loop to <paramref name="mix"/>, from frame <paramref name="at"/> of it.</summary>
        private void MixLoop(int[] mix, int at, int frames)
        {
            int done = 0;
            while (done < frames)
            {
                if (_position >= _loopFrames)
                {
                    // Played once: silent from the end of its loop on.
                    if (this._once)
                    {
                        return;
                    }

                    Rewind();
                }

                int wanted = (int)Math.Min(frames - done, _loopFrames - _position);
                int count;
                if (!Fill())
                {
                    // The sound ended before its loop: silent until it starts over.
                    count = wanted;
                }
                else if (_pendingFrame > _position)
                {
                    // A gap in the sound.
                    count = (int)Math.Min(wanted, _pendingFrame - _position);
                }
                else
                {
                    int offset = (int)(_position - _pendingFrame);
                    count = Math.Min(wanted, _pendingCount - offset);
                    for (int i = 0; i < count * 2; i++)
                    {
                        mix[(at + done) * 2 + i] += (int)Math.Round(_pending[offset * 2 + i] * _gain);
                    }
                }

                done += count;
                _position += count;
            }
        }

        public void Dispose() => MediaFoundation.Release(_reader);

        private void Rewind()
        {
            _position = 0;
            _ended = false;
            _pendingCount = 0;
            _pendingFrame = 0;
            _reader.SetCurrentPosition(Guid.Empty, PropVariant.FromLong(this._from));
        }

        /// <summary>Decodes until the pending frames reach the position; <c>false</c> once the sound ended in this loop.</summary>
        private bool Fill()
        {
            while (!_ended && _pendingFrame + _pendingCount <= _position)
            {
                ReadNext();
            }

            return _pendingFrame + _pendingCount > _position;
        }

        private void ReadNext()
        {
            _reader.ReadSample(MediaFoundation.FirstAudioStream, 0, out _, out int flags, out long timestamp, out var sample);
            try
            {
                // Frames of the loop, counted from where it begins in the file.
                long frame = (timestamp - this._from) * _rate / TimeSpan.TicksPerSecond;
                if ((flags & MediaFoundation.EndOfStreamFlag) != 0 || (sample is not null && frame >= _loopFrames))
                {
                    _ended = true;
                    return;
                }

                if (sample is null)
                {
                    return;
                }

                sample.ConvertToContiguousBuffer(out var buffer);
                try
                {
                    buffer.Lock(out var source, out _, out int bytes);
                    try
                    {
                        int count = bytes / (_channels * 2);
                        if (_pending.Length < count * 2)
                        {
                            _pending = new short[count * 2];
                        }

                        Marshal.Copy(source, _pending, 0, count * _channels);

                        // A mono sound goes to both sides: spread from the end, so no sample is overwritten before it is read.
                        if (_channels == 1)
                        {
                            for (int i = count - 1; i >= 0; i--)
                            {
                                _pending[2 * i + 1] = _pending[i];
                                _pending[2 * i] = _pending[i];
                            }
                        }

                        _pendingCount = count;
                        _pendingFrame = frame;
                    }
                    finally
                    {
                        buffer.Unlock();
                    }
                }
                finally
                {
                    MediaFoundation.Release(buffer);
                }
            }
            finally
            {
                MediaFoundation.Release(sample);
            }
        }
    }

    private static IMFMediaType PcmType(int channels, int rate)
    {
        var type = MediaFoundation.CreateMediaType();
        type.SetGUID(MediaFoundation.Keys.MajorType, MediaFoundation.Formats.Audio);
        type.SetGUID(MediaFoundation.Keys.Subtype, MediaFoundation.Formats.Pcm);
        type.SetUINT32(MediaFoundation.Keys.AudioBitsPerSample, 16);
        type.SetUINT32(MediaFoundation.Keys.AudioChannels, channels);
        type.SetUINT32(MediaFoundation.Keys.AudioSamplesPerSecond, rate);
        type.SetUINT32(MediaFoundation.Keys.AudioBlockAlignment, channels * 2);
        type.SetUINT32(MediaFoundation.Keys.AudioAverageBytesPerSecond, channels * 2 * rate);
        return type;
    }
}

/// <summary>
/// A sound of an exported video's mix: a video or audio file, looping every <paramref name="Loop"/> from
/// <paramref name="Start"/>, scaled by <paramref name="Gain"/>; the loop begins at <paramref name="From"/>
/// in the file — a trimmed video's (workfiles/20261008-video-trim.md). In the Cascade, a
/// <paramref name="Cycle"/> above zero: heard only during its turn, one loop from <paramref name="TurnAt"/>
/// in every cascade of that length (workfiles/20261008-video-cascade.md). <paramref name="Loop"/>,
/// <paramref name="Start"/> and the turn are on the video's clock, <paramref name="From"/> in the file:
/// the sound plays at <paramref name="Speed"/>, its frames effect's (workfiles/20260926-frames-speed.md).
/// The video begins at the grid's time <paramref name="At"/>, its range's start; <paramref name="Once"/>, the loop
/// plays once from the grid's time 0, silence following — a soundtrack not looped (workfiles/20261106-video-range.md).
/// A <see cref="WindowPeriod"/> above zero: a surface's sound in the surface cascade, heard from
/// <see cref="WindowStart"/> for <see cref="WindowLength"/> in every lap of that length, starting over from its starting
/// point — its turn counted from there — at each (workfiles/20261106-surface-cascade.md § Export).
/// </summary>
internal sealed record MixedSound(string Path, TimeSpan Loop, TimeSpan Start, double Gain, TimeSpan From = default, TimeSpan TurnAt = default, TimeSpan Cycle = default, double Speed = 1, TimeSpan At = default, bool Once = false)
{
    public TimeSpan WindowStart { get; init; }

    public TimeSpan WindowLength { get; init; }

    public TimeSpan WindowPeriod { get; init; }
}

/// <summary>
/// How an MP4's video is encoded (workfiles/20261120-long-video-export-speed.md § Choices): on the GPU when asked and
/// found, at the encoder's quality-vs-speed — its own balance when <c>null</c> —, at <see cref="Rate"/>.
/// </summary>
internal sealed record VideoEncoding(bool Gpu, int? QualityVsSpeed, FrameRate Rate)
{
    /// <summary>The file every export wrote before: the software encoder, its own balance, 30 fps.</summary>
    public static readonly VideoEncoding Default = new(false, null, FrameRate.Default);
}
