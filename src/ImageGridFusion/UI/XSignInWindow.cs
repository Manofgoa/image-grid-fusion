using System.Runtime.InteropServices;
using ImageGridFusion.Resources;
using ImageGridFusion.Web;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace ImageGridFusion.UI;

/// <summary>A sign-in to X asked for: whether an account is signed in once the window has closed.</summary>
internal sealed class XSignInRequest : EventArgs
{
    public bool SignedIn { get; set; }
}

/// <summary>
/// X's own sign-in page in a WebView2 window: the user types their identifier, password and second factor there, the
/// app reading none of it. The window closes by itself once X's session cookie is there, its cookies given in
/// <see cref="Cookies"/>; closed before, it gives none. Its browser profile is a temp folder, deleted once its browser
/// has exited (workfiles/20261114-x-account-login.md § Sign-In Window).
/// </summary>
internal sealed class XSignInWindow : Form
{
    /// <summary>The browser profile's folder, in the app's temp folder.</summary>
    public const string FolderName = "x-sign-in";

    private const string SignInUrl = "https://x.com/i/flow/login";
    private const string CookiesUrl = "https://x.com";

    // How often the cookies are looked at: X signs in inside its page, without always a navigation.
    private const int PollInterval = 1000;

    private readonly WebView2 _web = new() { Dock = DockStyle.Fill };
    private readonly System.Windows.Forms.Timer _poll = new() { Interval = PollInterval };
    private CoreWebView2Environment? _environment;
    private bool _checking;

    public XSignInWindow()
    {
        this.Text = Strings.MainXSignInTitle;
        this.StartPosition = FormStartPosition.CenterParent;
        this.ShowInTaskbar = false;
        this.MinimizeBox = false;
        this.ClientSize = new Size(this.LogicalToDeviceUnits(520), this.LogicalToDeviceUnits(720));
        this.Controls.Add(this._web);
        this._poll.Tick += async (_, _) => await this.CheckAsync();
    }

    /// <summary>The cookies of X's session once signed in; null while not, or when the window was closed before.</summary>
    public IReadOnlyList<XCookie>? Cookies { get; private set; }

    public static string ProfileFolder => Path.Combine(MainForm.TempVideoFolder, FolderName);

    /// <summary>The WebView2 runtime is installed: the window can show X's page.</summary>
    public static bool RuntimeAvailable()
    {
        try
        {
            return CoreWebView2Environment.GetAvailableBrowserVersionString() is { Length: > 0 };
        }
        catch (WebView2RuntimeNotFoundException)
        {
            return false;
        }
    }

    protected override async void OnShown(EventArgs e)
    {
        base.OnShown(e);
        try
        {
            // A profile left by a window before — its browser not yet gone then — starts over.
            DeleteProfile();
            this._environment = await CoreWebView2Environment.CreateAsync(null, ProfileFolder);
            this._environment.BrowserProcessExited += (_, _) => DeleteProfile();
            await this._web.EnsureCoreWebView2Async(this._environment);
            this._web.CoreWebView2.NavigationCompleted += async (_, _) => await this.CheckAsync();
            this._web.CoreWebView2.Navigate(SignInUrl);
            this._poll.Start();
        }
        catch (Exception ex) when (ex is WebView2RuntimeNotFoundException or COMException or InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(this, ex.Message, Strings.MainXSignInTitle, MessageBoxButtons.OK, MessageBoxIcon.Error);
            this.Close();
        }
    }

    /// <summary>X's cookies read: once its session cookie is there, they are kept and the window closes.</summary>
    private async Task CheckAsync()
    {
        if (this._checking || this.IsDisposed || this._web.CoreWebView2 is not { } core)
        {
            return;
        }

        this._checking = true;
        try
        {
            var cookies = await core.CookieManager.GetCookiesAsync(CookiesUrl);
            if (!cookies.Any(c => c.Name == XSession.SessionCookie && c.Value.Length > 0))
            {
                return;
            }

            this.Cookies = [.. cookies.Select(c => new XCookie(
                c.Name, c.Value, c.Domain, c.Path, c.IsSession ? null : new DateTimeOffset(c.Expires.ToUniversalTime(), TimeSpan.Zero), c.IsSecure, c.IsHttpOnly))];
            this._poll.Stop();
            this.DialogResult = DialogResult.OK;
            this.Close();
        }
        catch (Exception ex) when (ex is COMException or InvalidOperationException or ObjectDisposedException)
        {
            // The page is going: looked at again on the next tick, if the window is still there.
        }
        finally
        {
            this._checking = false;
        }
    }

    /// <summary>The browser profile's folder deleted; one still held by its browser is deleted when it exits.</summary>
    private static void DeleteProfile()
    {
        try
        {
            if (Directory.Exists(ProfileFolder))
            {
                Directory.Delete(ProfileFolder, recursive: true);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Still held: its browser's exit, or the next window, deletes it.
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            this._poll.Dispose();
            this._web.Dispose();
        }

        base.Dispose(disposing);
    }
}
