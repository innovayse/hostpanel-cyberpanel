namespace Innovayse.Hostpanel.Plugins.CyberPanel.Domain.Exceptions;

/// <summary>
/// The panel did not accept the user name and password saved with the server. That is a fault in the server's settings,
/// not a refusal of the account's operation, and it says nothing about the account: the operation is left unfinished so
/// the host retries it once the administrator has corrected the settings. The message names the command and nothing
/// else: no address, no user name and no password.
/// </summary>
public sealed class CyberPanelAccessRejectedException : Exception
{
    /// <summary>Initializes the exception.</summary>
    /// <param name="command">The panel command that was called, for example <c>verifyConn</c>.</param>
    public CyberPanelAccessRejectedException(string command)
        : base($"CyberPanel {command} did not accept the saved credentials.")
    {
    }
}
