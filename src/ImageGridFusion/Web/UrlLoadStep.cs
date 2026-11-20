using ImageGridFusion.Resources;

namespace ImageGridFusion.Web;

/// <summary>Where a URL's load stands, reported to the URL zone as it goes.</summary>
internal abstract record UrlLoadStep;

/// <summary>The resolvers are looking for the media behind the URL.</summary>
internal sealed record ResolvingStep : UrlLoadStep;

/// <summary>A picture of the media, known before it is downloaded (an X post's poster).</summary>
internal sealed record PosterStep(Uri Url) : UrlLoadStep;

/// <summary>The media is downloading: what is received, of a total the server may not give.</summary>
internal sealed record DownloadingStep(long Received, long? Total, double? Percent = null) : UrlLoadStep;

/// <summary>yt-dlp loads the URL, <paramref name="CompanionsMissing"/> when Deno or ffmpeg is not there.</summary>
internal sealed record YtDlpStep(bool CompanionsMissing) : UrlLoadStep;

/// <summary>ffmpeg is joining the video track and its sound.</summary>
internal sealed record MergingStep : UrlLoadStep;

/// <summary>A load that failed, its message said as is in the URL zone.</summary>
internal class UrlLoadException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>The URL needs yt-dlp, and it is not installed: the URL zone offers to install it.</summary>
internal sealed class YtDlpMissingException() : UrlLoadException(Strings.CompUrlSiteNeedsYtDlp);

/// <summary>yt-dlp failed while one of its companions is missing: the URL zone offers to install them.</summary>
internal sealed class YtDlpCompanionsMissingException(string message) : UrlLoadException(message);

/// <summary>
/// An X post shown to signed-in accounts only — the public endpoint answers a tombstone — and either no X account is
/// signed in, or yt-dlp could not read it with the one signed in (<paramref name="signedIn"/>): the URL zone offers to
/// sign in to X (workfiles/20261114-x-account-login.md § Resolution Chain).
/// </summary>
internal sealed class XPostRefusedException(string message, bool signedIn = false) : UrlLoadException(message)
{
    /// <summary>An account was signed in, and could not read the post: the offer is to sign in again.</summary>
    public bool SignedIn { get; } = signedIn;
}
