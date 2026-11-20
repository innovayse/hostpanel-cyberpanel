using Innovayse.Hostpanel.Plugins.CyberPanel.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.CyberPanel.Domain.Exceptions;

/// <summary>
/// A call to CyberPanel ended in a way that leaves the outcome unknown: the panel could not be reached, answered too
/// slowly, answered from another host, answered a server error or something that is not its JSON API, did not accept
/// the saved credentials, or refused for a reason the plugin does not recognise. The host treats the operation as
/// unfinished and retries it. The message names the command and the HTTP status and nothing else: no response body, no
/// address, no credential, no account name and no text of the transport's own fault, which is never kept as an inner
/// exception.
/// </summary>
internal sealed class CyberPanelApiException : Exception
{
    /// <summary>Initializes a new instance of the <see cref="CyberPanelApiException"/> class.</summary>
    /// <param name="command">The panel command that was called, for example <c>createWebsite</c>.</param>
    /// <param name="kind">Why the call failed.</param>
    /// <param name="httpStatus">
    /// The HTTP status the panel answered, or <see langword="null"/> when the failure is not an HTTP status.
    /// </param>
    /// <param name="problem">What was wrong, in words that carry no panel text.</param>
    public CyberPanelApiException(string command, CyberPanelFailureKind kind, int? httpStatus, string problem)
        : base($"CyberPanel {command} failed: {problem} (HTTP status {httpStatus?.ToString() ?? "none"}).")
    {
        Kind = kind;
    }

    /// <summary>Gets why the call failed.</summary>
    public CyberPanelFailureKind Kind { get; }

    /// <summary>Builds the failure for credentials the panel does not accept.</summary>
    /// <param name="command">The panel command that was called.</param>
    /// <param name="httpStatus">The HTTP status the panel answered.</param>
    /// <returns>The exception to throw.</returns>
    public static CyberPanelApiException CredentialsRejected(string command, int httpStatus)
    {
        return new CyberPanelApiException(
            command,
            CyberPanelFailureKind.CredentialsRejected,
            httpStatus,
            "the panel did not accept the saved credentials");
    }
}
