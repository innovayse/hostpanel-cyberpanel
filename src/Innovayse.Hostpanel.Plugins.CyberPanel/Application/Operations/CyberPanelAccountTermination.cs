using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Provisioning;
using Innovayse.Hostpanel.Plugins.CyberPanel.Application.Interfaces;
using Innovayse.Hostpanel.Plugins.CyberPanel.Domain;
using Innovayse.Hostpanel.Plugins.CyberPanel.Domain.Enums;
using Microsoft.Extensions.Logging;

namespace Innovayse.Hostpanel.Plugins.CyberPanel.Application.Operations;

/// <summary>
/// Removes the website of an account and then its owner. Each step looks at what the panel still holds first, so a repeat
/// after a lost answer, or after the panel removed the owner together with its last website, still ends in "gone".
/// </summary>
internal sealed class CyberPanelAccountTermination
{
    /// <summary>Structured logger; it never receives a credential, a name or a panel sentence.</summary>
    private readonly ILogger _logger;

    /// <summary>Initializes a new instance of the <see cref="CyberPanelAccountTermination"/> class.</summary>
    /// <param name="logger">Structured logger.</param>
    public CyberPanelAccountTermination(ILogger logger)
    {
        _logger = logger;
    }

    /// <summary>Removes the account.</summary>
    /// <param name="api">The client of the server.</param>
    /// <param name="reference">The account the service holds.</param>
    /// <param name="service">The service, for the log line.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Done, already done, pending while the panel deletes the website, or a refusal.</returns>
    public async Task<PanelActionResult> RunAsync(
        ICyberPanelApi api,
        CyberPanelAccountRef reference,
        PanelService service,
        CancellationToken ct)
    {
        var found = await CyberPanelAccountReader.ReadAsync(api, reference, ct);
        if (found.Outcome == CyberPanelOutcome.Refused)
        {
            return PanelActionResult.Refused(found.Refusal);
        }

        // An administrator is never removed through a service's reference.
        var account = found.Value;
        if (account.IsAdministrator)
        {
            return PanelActionResult.Refused(PanelRefusalReason.Other);
        }

        // Without the user there is no account, and a website listed under the domain is hosted under another account:
        // it is not deleted.
        if (account.User is null)
        {
            return PanelActionResult.AlreadyDone();
        }

        var removed = false;
        if (account.Website is not null)
        {
            var deleted = await api.DeleteWebsiteAsync(reference.Domain, ct);

            // The panel deletes in the background. The repeat reads the website list again: it repeats this call while
            // the website is listed and removes the owner once it is gone.
            if (deleted.Outcome == CyberPanelOutcome.Running)
            {
                return PanelActionResult.Pending();
            }

            if (deleted.Outcome == CyberPanelOutcome.Refused
                && await CyberPanelAccountReader.WebsiteStillExistsAsync(api, reference.Domain, ct))
            {
                return PanelActionResult.Refused(deleted.Refusal);
            }

            removed = true;
        }

        // The panel may remove the owner together with its last website, so the owner is looked up again.
        if (await api.FindUserAsync(reference.Username, ct) is not null)
        {
            var deleted = await api.DeleteUserAsync(reference.Username, ct);
            if (deleted.Outcome == CyberPanelOutcome.Refused
                && await api.FindUserAsync(reference.Username, ct) is not null)
            {
                return PanelActionResult.Refused(deleted.Refusal);
            }

            removed = true;
        }

        if (removed)
        {
            _logger.LogInformation("CyberPanel account of service {ServiceId} terminated.", service.ServiceId);
        }

        return removed ? PanelActionResult.Done() : PanelActionResult.AlreadyDone();
    }
}
