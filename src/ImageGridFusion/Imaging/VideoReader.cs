using System.Collections.Concurrent;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using ImageGridFusion.Composition;

namespace ImageGridFusion.Imaging;

/// <summary>
/// Decodes a video frame after frame with the Media Foundation Source Reader, converted to 32-bit RGB:
/// fast when read forward, as the live preview and the video export do. Going back (a loop starting
/// over) or far ahead seeks to the key frame before the time asked for.
/// </summary>
internal sealed class VideoReader : AnimationReader
{
    /// <summary>Beyond this jump forward, seeking beats decoding every frame in between.</summary>
    private static readonly TimeSpan SeekAhead = TimeSpan.FromSeconds(2);

    /// <summary>Frames given back by <see cref="Recycle"/> kept to be drawn into again: a few, the export's queue deep.</summary>
    private const int KeptFrames = 4;

    // Frames given back, the size of this video's: drawn into again rather than allocated (§ 2 B).
    private readonly ConcurrentQueue<Bitmap> _kept = new();

    private readonly IMFSourceReader _reader;
    private Format _format;

    /// <summary>Sample read ahead: the first one past the time last asked for.</summary>
    private IMFSample? _ahead;
    private long _aheadTime;
    private bool _ended;

    /// <summary>Time of the frame returned last; <c>null</c> when none since the last seek.</summary>
    private long? _shownTime;

    /// <summary>Where the decoder was last placed: the file's start when opened, the time of the last seek.</summary>
    private long _placedAt;

    private VideoReader(IMFSourceReader reader)
    {
        _reader = reader;
        _format = ReadFormat();
    }

    public static VideoReader Open(string path) => Open(path, 1);

    /// <summary>
    /// Opens <paramref name="path"/>, its frames <paramref name="scale"/> times their size when below 1 — resized by
    /// Media Foundation's video processor as they are decoded, so an export drawing them small neither copies nor
    /// scales full frames (workfiles/20261120-long-video-export-speed.md, Iteration 7). A resize refused opens the
    /// frames at their own size.
    /// </summary>
    public static VideoReader Open(string path, double scale)
    {
        if (scale < 1)
        {
            try
            {
                return Open(path, scale, resize: true);
            }
            catch (COMException)
            {
                // The video processor refused the size: the frames at their own size.
            }
        }

        return Open(path, 1, resize: false);
    }

    private static VideoReader Open(string path, double scale, bool resize)
    {
        var attributes = MediaFoundation.CreateAttributes();
        IMFSourceReader? reader = null;
        try
        {
            attributes.SetUINT32(resize ? MediaFoundation.Keys.EnableAdvancedVideoProcessing : MediaFoundation.Keys.EnableVideoProcessing, 1);
            reader = MediaFoundation.CreateSourceReader(path, attributes);
            reader.SetStreamSelection(MediaFoundation.AllStreams, false);
            reader.SetStreamSelection(MediaFoundation.FirstVideoStream, true);

            var type = MediaFoundation.CreateMediaType();
            try
            {
                type.SetGUID(MediaFoundation.Keys.MajorType, MediaFoundation.Formats.Video);
                type.SetGUID(MediaFoundation.Keys.Subtype, MediaFoundation.Formats.Rgb32);
                if (resize)
                {
                    var shown = NativeVisibleSize(reader);
                    int width = Math.Max(2, (int)Math.Round(shown.Width * scale / 2) * 2);
                    int height = Math.Max(2, (int)Math.Round(shown.Height * scale / 2) * 2);
                    MediaFoundation.SetPair(type, MediaFoundation.Keys.FrameSize, width, height);
                    MediaFoundation.SetPair(type, MediaFoundation.Keys.PixelAspectRatio, 1, 1);
                }

                Marshal.ThrowExceptionForHR(reader.SetCurrentMediaType(MediaFoundation.FirstVideoStream, IntPtr.Zero, type));
            }
            finally
            {
                MediaFoundation.Release(type);
            }

            return new VideoReader(reader);
        }
        catch
        {
            MediaFoundation.Release(reader);
            throw;
        }
        finally
        {
            MediaFoundation.Release(attributes);
        }
    }

    public override void Recycle(Bitmap frame)
    {
        if (this._kept.Count < KeptFrames && frame.Size == this._format.Visible.Size && frame.PixelFormat == PixelFormat.Format32bppRgb)
        {
            this._kept.Enqueue(frame);
        }
        else
        {
            frame.Dispose();
        }
    }

    public override void Dispose()
    {
        MediaFoundation.Release(_ahead);
        _ahead = null;
        MediaFoundation.Release(_reader);
        while (this._kept.TryDequeue(out var frame))
        {
            frame.Dispose();
        }
    }

    protected override Bitmap? Read(TimeSpan time)
    {
        long target = time.Ticks;
        // A time far past where the decoder stands is sought, a frame shown or not: a first frame minutes into a long
        // video — its starting point, its trim — was decoded from the file's start otherwise, the preview blank and
        // the export at 0 % meanwhile (workfiles/20261120-long-video-export-speed.md, Iteration 6).
        long from = _shownTime ?? _placedAt;
        if (target < from || target - from > SeekAhead.Ticks)
        {
            Seek(target);
        }

        // The frame shown at the target is the last one starting at or before it.
        IMFSample? candidate = null;
        long candidateTime = 0;
        try
        {
            while (true)
            {
                if (_ahead is null && !ReadAhead())
                {
                    break;
                }

                if (_aheadTime > target && (_shownTime is not null || candidate is not null))
                {
                    break;
                }

                MediaFoundation.Release(candidate);
                candidate = _ahead;
                candidateTime = _aheadTime;
                _ahead = null;
            }

            if (candidate is null)
            {
                return null;
            }

            _shownTime = candidateTime;
            return ToBitmap(candidate);
        }
        finally
        {
            MediaFoundation.Release(candidate);
        }
    }

    protected override void Forget() => Seek(_shownTime ?? 0);

    private void Seek(long target)
    {
        MediaFoundation.Release(_ahead);
        _ahead = null;
        _ended = false;
        _shownTime = null;
        _placedAt = Math.Max(0, target);
        try
        {
            _reader.SetCurrentPosition(Guid.Empty, PropVariant.FromLong(_placedAt));
        }
        catch (COMException)
        {
            // Past the file's end: nothing more to read, the last frame shown stays.
            _ended = true;
        }
    }

    /// <summary>Reads the next frame into <see cref="_ahead"/>; false at the end of the video.</summary>
    private bool ReadAhead()
    {
        while (!_ended)
        {
            _reader.ReadSample(MediaFoundation.FirstVideoStream, 0, out _, out int flags, out long timestamp, out var sample);
            if ((flags & MediaFoundation.CurrentMediaTypeChangedFlag) != 0)
            {
                try
                {
                    _format = ReadFormat();
                }
                catch
                {
                    // The sample just read is not kept: released rather than leaked.
                    MediaFoundation.Release(sample);
                    throw;
                }
            }

            if ((flags & MediaFoundation.EndOfStreamFlag) != 0)
            {
                _ended = true;
            }

            if (sample is not null)
            {
                _ahead = sample;
                _aheadTime = timestamp;
                return true;
            }
        }

        return false;
    }

    /// <summary>Copies the frame's visible area, turned upright when the video says it is rotated.</summary>
    private Bitmap ToBitmap(IMFSample sample)
    {
        sample.ConvertToContiguousBuffer(out var buffer);
        Bitmap? bitmap = null;
        try
        {
            // Inside the try: a bitmap refused for want of memory leaves no buffer behind. A turned video's frame is
            // turned in place, so only an upright one draws into a frame given back.
            bitmap = this.KeptFrame() ?? new Bitmap(_format.Visible.Width, _format.Visible.Height, PixelFormat.Format32bppRgb);
            IntPtr scan0;
            int pitch;
            var buffer2D = buffer as IMF2DBuffer;
            if (buffer2D is not null)
            {
                buffer2D.Lock2D(out scan0, out pitch);
            }
            else
            {
                buffer.Lock(out scan0, out _, out _);
                pitch = _format.Stride;
                if (pitch < 0)
                {
                    scan0 += -pitch * (_format.Height - 1);
                }
            }

            var data = bitmap.LockBits(new Rectangle(Point.Empty, bitmap.Size), ImageLockMode.WriteOnly, PixelFormat.Format32bppRgb);
            try
            {
                // One native copy, each side with its own stride (workfiles/20261120-long-video-export-speed.md § 2 C).
                MediaFoundation.CopyImage(data.Scan0, data.Stride, scan0 + _format.Visible.Y * pitch + _format.Visible.X * 4, pitch, bitmap.Width * 4, bitmap.Height);
            }
            finally
            {
                bitmap.UnlockBits(data);
                if (buffer2D is not null)
                {
                    buffer2D.Unlock2D();
                }
                else
                {
                    buffer.Unlock();
                }
            }

            if (_format.Rotation != RotateFlipType.RotateNoneFlipNone)
            {
                bitmap.RotateFlip(_format.Rotation);
            }

            return bitmap;
        }
        catch
        {
            bitmap?.Dispose();
            throw;
        }
        finally
        {
            MediaFoundation.Release(buffer);
        }
    }

    /// <summary>A frame given back, the size of this video's and upright; <c>null</c> when none is kept.</summary>
    private Bitmap? KeptFrame()
    {
        while (this._format.Rotation == RotateFlipType.RotateNoneFlipNone && this._kept.TryDequeue(out var frame))
        {
            if (frame.Size == this._format.Visible.Size)
            {
                return frame;
            }

            frame.Dispose();
        }

        return null;
    }

    private Format ReadFormat()
    {
        _reader.GetCurrentMediaType(MediaFoundation.FirstVideoStream, out var type);
        try
        {
            var (width, height) = MediaFoundation.GetPair(type, MediaFoundation.Keys.FrameSize);
            int stride = MediaFoundation.TryGetInt(type, MediaFoundation.Keys.DefaultStride) ?? width * 4;
            return new Format(width, height, stride, Visible(type, width, height), Rotation(type));
        }
        finally
        {
            MediaFoundation.Release(type);
        }
    }

    /// <summary>
    /// The part of a <paramref name="width"/> × <paramref name="height"/> frame meant to show: decoders pad frames to
    /// whole macroblocks (1080 → 1088), the aperture says what shows.
    /// </summary>
    private static Rectangle Visible(IMFMediaType type, int width, int height)
    {
        var aperture = new byte[16];
        if (type.GetBlob(MediaFoundation.Keys.MinimumDisplayAperture, aperture, aperture.Length, out int size) >= 0 && size == 16)
        {
            var area = new Rectangle(
                BitConverter.ToInt16(aperture, 2),
                BitConverter.ToInt16(aperture, 6),
                BitConverter.ToInt32(aperture, 8),
                BitConverter.ToInt32(aperture, 12));
            if (area.Width > 0 && area.Height > 0 && new Rectangle(0, 0, width, height).Contains(area))
            {
                return area;
            }
        }

        return new Rectangle(0, 0, width, height);
    }

    /// <summary>The size the decoder's own frames show at, before any resize.</summary>
    private static Size NativeVisibleSize(IMFSourceReader reader)
    {
        Marshal.ThrowExceptionForHR(reader.GetNativeMediaType(MediaFoundation.FirstVideoStream, 0, out var type));
        try
        {
            var (width, height) = MediaFoundation.GetPair(type, MediaFoundation.Keys.FrameSize);
            return Visible(type, width, height).Size;
        }
        finally
        {
            MediaFoundation.Release(type);
        }
    }

    /// <summary>Phones store portrait videos sideways, with the rotation to apply in the file.</summary>
    private RotateFlipType Rotation(IMFMediaType current)
    {
        int? degrees = MediaFoundation.TryGetInt(current, MediaFoundation.Keys.VideoRotation);
        if (degrees is null && _reader.GetNativeMediaType(MediaFoundation.FirstVideoStream, 0, out var native) >= 0)
        {
            degrees = MediaFoundation.TryGetInt(native, MediaFoundation.Keys.VideoRotation);
            MediaFoundation.Release(native);
        }

        return degrees switch
        {
            90 => RotateFlipType.Rotate90FlipNone,
            180 => RotateFlipType.Rotate180FlipNone,
            270 => RotateFlipType.Rotate270FlipNone,
            _ => RotateFlipType.RotateNoneFlipNone,
        };
    }

    private sealed record Format(int Width, int Height, int Stride, Rectangle Visible, RotateFlipType Rotation);
}
