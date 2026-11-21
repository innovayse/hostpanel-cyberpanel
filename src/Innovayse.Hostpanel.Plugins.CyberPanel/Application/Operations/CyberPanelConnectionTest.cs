using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Provisioning;
using Innovayse.Hostpanel.Plugins.CyberPanel.Application.Interfaces;
using Innovayse.Hostpanel.Plugins.CyberPanel.Domain.Enums;
using Innovayse.Hostpanel.Plugins.CyberPanel.Domain.Exceptions;
using Microsoft.Extensions.Logging;

namespace Innovayse.Hostpanel.Plugins.CyberPanel.Application.Operations;

/// <summary>
/// The connection test: it answers for every kind of failure instead of throwing, and says why in the host's terms. The
/// outcome of a failed test is decided by the kind of the failure only, never by catching what is not understood: a
/// cancellation the host asked for, and a fault of the plugin itself, are not an answer about the panel and propagate.
/// </summary>
internal sealed class CyberPanelConnectionTest
{
    /// <summary>Structured logger; it never receives a credential, a name or a panel sentence.</summary>
    private readonly ILogger _logger;

    /// <summary>Initializes a new instance of the <see cref="CyberPanelConnectionTest"/> class.</summary>
    /// <param name="logger">Structured logger.</param>
    public CyberPanelConnectionTest(ILogger logger)
    {
        _logger = logger;
    }

    /// <summary>Tests the credentials, then reads the version and the number of websites.</summary>
    /// <param name="api">The client of the server.</param>
    /// <param name="serverId">The server, for the log line.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The answer: connected with the version and the website count, or why not.</returns>
    public async Task<PanelConnectionTestResult> RunAsync(ICyberPanelApi api, int serverId, CancellationToken ct)
    {
        try
        {
            await api.VerifyConnectionAsync(ct);
            var version = await api.ReadVersionAsync(ct);
            var websites = await api.ListWebsitesAsync(ct);
            if (websites.Outcome != CyberPanelOutcome.Refused)
            {
                return PanelConnectionTestResult.Connected(version, websites.Value.Count);
            }

            // Credentials the panel will not let list websites are an authentication failure; any other refusal means
            // the panel did not answer as a CyberPanel API does.
            return PanelConnectionTestResult.Failed(
                websites.Refusal == PanelRefusalReason.AccessDenied
                    ? PanelConnectionOutcome.AuthenticationFailed
                    : PanelConnectionOutcome.Unreachable);
        }
        catch (CyberPanelApiException ex)
        {
            // Finding out that the panel cannot be used is this operation's purpose, so it answers instead of throwing.
            // Only the kind is logged: the message and the fault behind it are never kept.
            _logger.LogWarning("CyberPanel connection test failed for server {ServerId} ({Kind}).", serverId, ex.Kind);
            return PanelConnectionTestResult.Failed(OutcomeOf(ex.Kind));
        }
    }

    /// <summary>Maps the kind of a failed call to the outcome the connection test reports.</summary>
    /// <param name="kind">Why the call failed.</param>
    /// <returns>
    /// <see cref="PanelConnectionOutcome.AuthenticationFailed"/> for credentials the panel did not accept, otherwise
    /// <see cref="PanelConnectionOutcome.Unreachable"/>: the panel gave no usable answer.
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException">The kind is not one the plugin defines.</exception>
    private static PanelConnectionOutcome OutcomeOf(CyberPanelFailureKind kind)
    {
        return kind switch
        {
            CyberPanelFailureKind.CredentialsRejected => PanelConnectionOutcome.AuthenticationFailed,
            CyberPanelFailureKind.UnexpectedStatus
                or CyberPanelFailureKind.AccessDenied
                or CyberPanelFailureKind.ResponseTooLarge
                or CyberPanelFailureKind.TimedOut
                or CyberPanelFailureKind.MalformedAnswer
                or CyberPanelFailureKind.UnrecognisedRefusal
                or CyberPanelFailureKind.StillRunning
                or CyberPanelFailureKind.TransportFailed
                or CyberPanelFailureKind.UnexpectedHost => PanelConnectionOutcome.Unreachable,
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "The failure kind is not defined."),
        };
    }
}
