using System.Security.Cryptography;
using ImageGridFusion.Web;

namespace ImageGridFusion.Tests.Web;

// The X account's session: kept with DPAPI, given to yt-dlp as a Netscape cookies file
// (workfiles/20261114-x-account-login.md § Session Storage).
[TestClass]
public sealed class XSessionTests
{
    private static readonly XCookie AuthToken = new("auth_token", "secret", ".x.com", "/", new DateTimeOffset(2030, 1, 1, 0, 0, 0, TimeSpan.Zero), Secure: true, HttpOnly: true);
    private static readonly XCookie Ct0 = new("ct0", "csrf", ".x.com", "/", null, Secure: true, HttpOnly: false);
    private static readonly XCookie HostOnly = new("lang", "fr", "x.com", "/", null, Secure: false, HttpOnly: false);

    [TestMethod]
    public void TheNetscapeFileHasItsHeaderThenOneTabbedLinePerCookie()
    {
        string[] lines = XSession.ToNetscape([AuthToken, Ct0, HostOnly]).Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.AreEqual("# Netscape HTTP Cookie File", lines[0]);
        Assert.AreEqual("#HttpOnly_.x.com\tTRUE\t/\tTRUE\t1893456000\tauth_token\tsecret", lines[1]);
        Assert.AreEqual(".x.com\tTRUE\t/\tTRUE\t0\tct0\tcsrf", lines[2]);
        Assert.AreEqual("x.com\tFALSE\t/\tFALSE\t0\tlang\tfr", lines[3]);
        Assert.AreEqual(4, lines.Length);
    }

    [TestMethod]
    public void TheSessionRoundTripsThroughDpapi()
    {
        byte[] data = XSession.Protect([AuthToken, Ct0]);
        CollectionAssert.AreEqual(new[] { AuthToken, Ct0 }, XSession.Unprotect(data).ToArray());
        Assert.IsFalse(System.Text.Encoding.UTF8.GetString(data).Contains("secret", StringComparison.Ordinal));
    }

    [TestMethod]
    public void ADamagedBlobIsRefused()
    {
        byte[] data = XSession.Protect([AuthToken]);
        data[^1] ^= 0xFF;
        Assert.ThrowsExactly<CryptographicException>(() => XSession.Unprotect(data));
    }

    [TestMethod]
    public void CookiesWithoutTheSessionCookieAreNoSession()
    {
        byte[] data = XSession.Protect([Ct0]);
        Assert.ThrowsExactly<InvalidDataException>(() => XSession.Unprotect(data));
    }
}
