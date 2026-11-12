namespace Innovayse.Hostpanel.Plugins.CyberPanel.Domain.Enums;

/// <summary>
/// Why a call to the panel ended without an answer the plugin can act on, so a caller can tell a rejected sign in from
/// a panel that cannot be reached or does not speak its API. The values are written down: they never change.
/// </summary>
internal enum CyberPanelFailureKind
{
    /// <summary>The panel answered an HTTP status that is a server error.</summary>
    UnexpectedStatus = 1,

    /// <summary>
    /// The panel did not accept the saved credentials: HTTP 401, or a status member of 0 on the connection test, or
    /// the sentence the panel writes for a user it does not authorise.
    /// </summary>
    CredentialsRejected = 2,

    /// <summary>
    /// The answer is HTTP 403. The panel's own routes never answer 403 for a credential (its authentication answers
    /// are 400, 401 and 404 on the connection test and HTTP 200 with a sentence on the rest), so a 403 comes from
    /// something in front of the panel, such as a proxy or a firewall, and says nothing about the saved credentials.
    /// </summary>
    AccessDenied = 3,

    /// <summary>The answer is longer than the plugin reads.</summary>
    ResponseTooLarge = 4,

    /// <summary>
    /// The panel did not answer in time: the headers did not arrive before the transport's own timeout, or the body
    /// did not arrive within the time the plugin waits for it.
    /// </summary>
    TimedOut = 5,

    /// <summary>The answer is not the panel's JSON, or lacks a member the command is known to answer with.</summary>
    MalformedAnswer = 6,

    /// <summary>The panel refused a command with a sentence the plugin does not recognise as final.</summary>
    UnrecognisedRefusal = 7,

    /// <summary>The panel started a command and is still working on it: it has neither failed nor finished.</summary>
    StillRunning = 8,

    /// <summary>
    /// The panel could not be reached, or the connection broke before the answer was complete, so the outcome of the
    /// call is unknown.
    /// </summary>
    TransportFailed = 9,

    /// <summary>
    /// The answer did not come from the panel the call was sent to (a redirect to another host), so it is not read.
    /// </summary>
    UnexpectedHost = 10,
}
