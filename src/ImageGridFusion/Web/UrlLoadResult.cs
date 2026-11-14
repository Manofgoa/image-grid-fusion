using System.Globalization;

namespace ImageGridFusion.Web;

/// <summary>
/// A URL's media, downloaded: its file, its rating when the source gives one, and whether it needed the X account —
/// what the URL zone's caption says under the media's name (workfiles/20261114-x-account-login.md § URL Zone Caption).
/// </summary>
internal sealed record UrlLoadResult(string Path, ContentRating? Rating = null, bool WithAccount = false);

/// <summary>
/// The age a media is rated for, as its source gives it: X's <c>possibly_sensitive</c>, yt-dlp's <c>age_limit</c>.
/// 18 and over is <see cref="Sensitive"/>.
/// </summary>
internal readonly record struct ContentRating(int Age)
{
    /// <summary>The age from which a rating is sensitive content.</summary>
    public const int AdultAge = 18;

    /// <summary>X's <c>possibly_sensitive</c> post.</summary>
    public static ContentRating SensitiveContent => new(AdultAge);

    public bool IsSensitive => this.Age >= AdultAge;

    /// <summary>yt-dlp's <c>age_limit</c> as printed: a rating for 1 and over; null for 0, <c>NA</c> or anything else.</summary>
    public static ContentRating? FromAgeLimit(string? text) =>
        int.TryParse(text?.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int age) && age > 0 ? new ContentRating(age) : null;
}
