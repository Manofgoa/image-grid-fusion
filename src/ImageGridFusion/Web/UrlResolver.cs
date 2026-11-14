using ImageGridFusion.Resources;

namespace ImageGridFusion.Web;

/// <summary>
/// The media behind a URL, downloaded to a file a cell takes like any other: the resolvers tried in
/// order — X / Twitter, a direct link, yt-dlp — the first that recognises the URL answering. A new site
/// adds its resolver here. See workfiles/20261009-url-content.md § Resolution.
/// </summary>
internal static class UrlResolver
{
    /// <summary>
    /// The web address typed or pasted, <c>https://</c> assumed when it names none; null when it is
    /// not an <c>http</c> or <c>https</c> address.
    /// </summary>
    public static Uri? Parse(string text)
    {
        text = text.Trim();
        if (text.Length == 0 || text.Any(char.IsWhiteSpace))
        {
            return null;
        }

        if (!text.Contains("://", StringComparison.Ordinal))
        {
            text = "https://" + text;
        }

        return Uri.TryCreate(text, UriKind.Absolute, out var url) && url.Scheme is "http" or "https" && url.Host.Contains('.')
            ? url
            : null;
    }

    /// <summary>
    /// The downloaded media. Throws a <see cref="UrlLoadException"/> saying why when none can be had — a
    /// <see cref="YtDlpMissingException"/> when only yt-dlp could, and it is missing; an
    /// <see cref="XPostRefusedException"/> when an X post is shown to signed-in accounts only and no account could read it.
    /// </summary>
    public static async Task<UrlLoadResult> LoadAsync(Uri url, IProgress<UrlLoadStep> progress, CancellationToken token)
    {
        progress.Report(new ResolvingStep());
        UrlLoadResult? post;
        try
        {
            post = await XPostResolver.TryLoadAsync(url, progress, token);
        }
        catch (XPostRefusedException)
        {
            return await LoadWithAccountAsync(url, progress, token);
        }

        return post
            ?? (await DirectMediaResolver.TryLoadAsync(url, progress, token) is { } direct ? new UrlLoadResult(direct) : null)
            ?? await YtDlp.LoadAsync(url, progress, token);
    }

    /// <summary>
    /// An X post the public endpoint refuses, read by yt-dlp with the X account signed in — the account a fallback only
    /// (workfiles/20261114-x-account-login.md § Resolution Chain). Signed out, or the account unable to read it: an
    /// <see cref="XPostRefusedException"/>, the URL zone offering to sign in. yt-dlp or its companions missing keep
    /// their own offers.
    /// </summary>
    private static async Task<UrlLoadResult> LoadWithAccountAsync(Uri url, IProgress<UrlLoadStep> progress, CancellationToken token)
    {
        if (XSession.Load() is not { } account)
        {
            throw new XPostRefusedException(Strings.CompXPostSignedInOnly);
        }

        try
        {
            return await YtDlp.LoadAsync(url, progress, token, account);
        }
        catch (UrlLoadException e) when (e is not YtDlpMissingException and not YtDlpCompanionsMissingException)
        {
            throw new XPostRefusedException(e.Message, signedIn: true);
        }
    }
}
