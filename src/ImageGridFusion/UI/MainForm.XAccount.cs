using System.Diagnostics;
using ImageGridFusion.Resources;
using ImageGridFusion.Web;

namespace ImageGridFusion.UI;

/// <summary>
/// The X account, in the ⚙ menu's X account submenu and the URL zone's sign-in offer: signing in through X's own page
/// (<see cref="XSignInWindow"/>), the session kept encrypted by <see cref="XSession"/>, signing out. See
/// workfiles/20261114-x-account-login.md § ⚙ Menu, § Sign-In Window.
/// </summary>
internal sealed partial class MainForm
{
    private const string WebViewDownloadUrl = "https://developer.microsoft.com/microsoft-edge/webview2/";

    private readonly ToolStripMenuItem _xAccountMenu = new(Strings.MainSettingsXAccount);
    private readonly ToolStripMenuItem _xSignInItem = new(Strings.MainSettingsXSignIn) { ToolTipText = Strings.MainSettingsXSignInTip };
    private readonly ToolStripMenuItem _xSignedInItem = new(Strings.MainSettingsXSignedIn) { Enabled = false };
    private readonly ToolStripMenuItem _xSignOutItem = new(Strings.MainSettingsXSignOut) { ToolTipText = Strings.MainSettingsXSignOutTip };

    /// <summary>The X account submenu of the ⚙ menu, the URL zone's sign-in offer, and the session lost said.</summary>
    private void InitXAccount()
    {
        UiIcons.Set(this._xAccountMenu, UiIcons.XAccount);
        UiIcons.Set(this._xSignInItem, UiIcons.XSignIn);
        UiIcons.Set(this._xSignOutItem, UiIcons.XSignOut);
        this._xSignInItem.Click += (_, _) => this.SignInToX();
        this._xSignOutItem.Click += (_, _) => this.SignOutOfX();
        this._xAccountMenu.DropDownItems.AddRange([this._xSignInItem, this._xSignedInItem, this._xSignOutItem]);
        this._explorer.XSignInRequested += (_, request) => request.SignedIn = this.SignInToX();
        XSession.Lost += (_, _) => this.OnXSessionLost();
    }

    /// <summary>The submenu as the session stands: Sign in while signed out; the greyed state and Sign out while signed in.</summary>
    private void SyncXAccount()
    {
        bool signedIn = XSession.IsSignedIn;
        this._xSignInItem.Visible = !signedIn;
        this._xSignedInItem.Visible = signedIn;
        this._xSignOutItem.Visible = signedIn;
    }

    /// <summary>
    /// The sign-in window, modal; its cookies kept once signed in. Whether an account is signed in when it closes. The
    /// WebView2 runtime missing, its download page offered instead.
    /// </summary>
    private bool SignInToX()
    {
        if (!XSignInWindow.RuntimeAvailable())
        {
            if (MessageBox.Show(this, Strings.MainXWebViewMissing, Strings.MainXSignInTitle, MessageBoxButtons.YesNo, MessageBoxIcon.Information) == DialogResult.Yes)
            {
                Process.Start(new ProcessStartInfo(WebViewDownloadUrl) { UseShellExecute = true });
            }

            return false;
        }

        using var window = new XSignInWindow();
        if (window.ShowDialog(this) != DialogResult.OK || window.Cookies is not { } cookies)
        {
            return false;
        }

        try
        {
            XSession.Save(cookies);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.Cryptography.CryptographicException)
        {
            this.ShowStatus(Texts.Format(Strings.MainStatusXNotSaved, ex.Message), error: true);
            return false;
        }

        this.ShowStatus(Strings.MainStatusXSignedIn);
        return true;
    }

    /// <summary>Signed out, after a confirmation: the session's file deleted.</summary>
    private void SignOutOfX()
    {
        if (MessageBox.Show(this, Strings.MainXSignOutConfirm, Strings.MainXSignOutTitle, MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
        {
            return;
        }

        try
        {
            XSession.SignOut();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            this.ShowStatus(Texts.Format(Strings.MainStatusXNotDeleted, ex.Message), error: true);
            return;
        }

        this.ShowStatus(Strings.MainStatusXSignedOut);
    }

    /// <summary>The session's file could not be read and was deleted — on whichever thread read it: the status line says so.</summary>
    private void OnXSessionLost()
    {
        if (this.IsDisposed || !this.IsHandleCreated)
        {
            return;
        }

        if (this.InvokeRequired)
        {
            this.BeginInvoke(this.OnXSessionLost);
            return;
        }

        this.ShowStatus(Strings.MainStatusXSessionLost, error: true);
    }
}
