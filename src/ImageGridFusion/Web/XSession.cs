using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ImageGridFusion.UI;

namespace ImageGridFusion.Web;

/// <summary>One cookie of X's session, as the sign-in window read it.</summary>
internal sealed record XCookie(string Name, string Value, string Domain, string Path, DateTimeOffset? Expires, bool Secure, bool HttpOnly);

/// <summary>
/// The X account signed in to inside the app: the cookies of <c>.x.com</c> the sign-in window gave, kept next to the
/// exe encrypted with DPAPI for the current Windows user — never the password, which the app never sees. Used only for
/// the posts the public endpoint refuses, given to yt-dlp as a cookies file written for the run and deleted after it
/// (workfiles/20261114-x-account-login.md § Session Storage).
/// </summary>
internal static class XSession
{
    /// <summary>The session's file, next to the exe.</summary>
    public const string FileName = "x-account.bin";

    /// <summary>The temp folder holding a run's cookies file, in the app's temp folder.</summary>
    public const string CookiesFolderName = "x-cookies";

    /// <summary>The cookie a signed-in session holds, and a guest one never.</summary>
    public const string SessionCookie = "auth_token";

    // Mixed into the DPAPI blob, so another app's blob of the same user is not taken for this one.
    private static readonly byte[] Entropy = "ImageGridFusion.XSession"u8.ToArray();

    public static string FilePath => Path.Combine(AppContext.BaseDirectory, FileName);

    public static string CookiesFolder => Path.Combine(MainForm.TempVideoFolder, CookiesFolderName);

    /// <summary>
    /// The session's file could not be read — another Windows user's, another machine's, damaged — and was deleted:
    /// signed out. Raised on the thread that read it.
    /// </summary>
    public static event EventHandler? Lost;

    /// <summary>An X account is signed in: its file is there. Whether it reads is known when it is loaded.</summary>
    public static bool IsSignedIn => File.Exists(FilePath);

    /// <summary>
    /// The session's cookies; null when signed out, or when its file cannot be read — then deleted, and
    /// <see cref="Lost"/> raised.
    /// </summary>
    public static IReadOnlyList<XCookie>? Load()
    {
        byte[] data;
        try
        {
            if (!File.Exists(FilePath))
            {
                return null;
            }

            data = File.ReadAllBytes(FilePath);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }

        try
        {
            return Unprotect(data);
        }
        catch (Exception e) when (e is CryptographicException or JsonException or InvalidDataException)
        {
            try
            {
                File.Delete(FilePath);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Left there: it reads as signed out all the same.
            }

            Lost?.Invoke(null, EventArgs.Empty);
            return null;
        }
    }

    /// <summary>The sign-in's cookies kept, encrypted, replacing the session before.</summary>
    public static void Save(IReadOnlyList<XCookie> cookies) => File.WriteAllBytes(FilePath, Protect(cookies));

    /// <summary>Signed out: the session's file deleted.</summary>
    public static void SignOut() => File.Delete(FilePath);

    /// <summary>The cookies as JSON, encrypted with DPAPI for the current Windows user.</summary>
    public static byte[] Protect(IReadOnlyList<XCookie> cookies) =>
        ProtectedData.Protect(JsonSerializer.SerializeToUtf8Bytes(cookies), Entropy, DataProtectionScope.CurrentUser);

    /// <summary>
    /// The cookies <see cref="Protect"/> encrypted. Throws a <see cref="CryptographicException"/> for a blob this user
    /// cannot decrypt, a <see cref="JsonException"/> or an <see cref="InvalidDataException"/> for one holding no session.
    /// </summary>
    public static IReadOnlyList<XCookie> Unprotect(byte[] data)
    {
        byte[] json = ProtectedData.Unprotect(data, Entropy, DataProtectionScope.CurrentUser);
        var cookies = JsonSerializer.Deserialize<List<XCookie>>(json);
        return cookies is not null && cookies.Any(c => c.Name == SessionCookie && c.Value.Length > 0)
            ? cookies
            : throw new InvalidDataException("No X session in the file.");
    }

    /// <summary>
    /// The cookies as a Netscape cookies file, the one yt-dlp's <c>--cookies</c> reads: its header, then one line per
    /// cookie — domain (an http-only one's after <c>#HttpOnly_</c>), subdomains included when it starts with a dot,
    /// path, secure, expiry in Unix seconds (0 for a session cookie), name, value — separated by tabs.
    /// </summary>
    public static string ToNetscape(IEnumerable<XCookie> cookies)
    {
        var text = new StringBuilder("# Netscape HTTP Cookie File\n");
        foreach (var cookie in cookies)
        {
            string domain = cookie.HttpOnly ? "#HttpOnly_" + cookie.Domain : cookie.Domain;
            string subdomains = cookie.Domain.StartsWith('.') ? "TRUE" : "FALSE";
            string secure = cookie.Secure ? "TRUE" : "FALSE";
            long expires = cookie.Expires?.ToUnixTimeSeconds() ?? 0;
            text.Append(CultureInfo.InvariantCulture, $"{domain}\t{subdomains}\t{cookie.Path}\t{secure}\t{expires}\t{cookie.Name}\t{cookie.Value}\n");
        }

        return text.ToString();
    }

    /// <summary>
    /// A cookies file for one yt-dlp run, in <see cref="CookiesFolder"/> under a name of its own; the caller deletes it
    /// (<see cref="DeleteCookiesFile"/>). yt-dlp writes its jar back into it, never into the session's file.
    /// </summary>
    public static string WriteCookiesFile(IReadOnlyList<XCookie> cookies)
    {
        Directory.CreateDirectory(CookiesFolder);
        string path = Path.Combine(CookiesFolder, Guid.NewGuid().ToString("N") + ".txt");
        File.WriteAllText(path, ToNetscape(cookies), new UTF8Encoding(false));
        return path;
    }

    /// <summary>A run's cookies file deleted; one still held is left to the temp folder.</summary>
    public static void DeleteCookiesFile(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Left there.
        }
    }
}
