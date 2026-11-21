using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Provisioning;
using Hostpanel.Sdk.Plugins.Results;
using Innovayse.Hostpanel.Plugins.CyberPanel.Application.Interfaces;
using Innovayse.Hostpanel.Plugins.CyberPanel.Domain;
using Innovayse.Hostpanel.Plugins.CyberPanel.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.CyberPanel.Application.Operations;

/// <summary>
/// Tells the host how the client of an account signs in. CyberPanel has no sign in link, so the client signs in on the
/// panel's own page with the user name of the account, and the panel never reveals the password.
/// </summary>
internal sealed class CyberPanelLoginDetails
{
    /// <summary>Reads the login details of an account the panel holds.</summary>
    /// <param name="api">The client of the server.</param>
    /// <param name="server">The server, for the address the details carry.</param>
    /// <param name="reference">The account the service holds.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The details, not found for an account the panel does not hold, or a refusal.</returns>
    public async Task<ValueResult<PanelLoginDetails, PanelRefusalReason>> RunAsync(
        ICyberPanelApi api,
        PanelServerConnection server,
        CyberPanelAccountRef reference,
        CancellationToken ct)
    {
        var found = await CyberPanelAccountReader.ReadAsync(api, reference, ct);
        if (found.Outcome == CyberPanelOutcome.Refused)
        {
            return ValueResult<PanelLoginDetails, PanelRefusalReason>.Refused(found.Refusal);
        }

        // The same guard as every other operation: an administrator is refused, and a user or website that is not the
        // account's is not found.
        if (CyberPanelAccountReader.Unfit(found.Value) is { } unfit)
        {
            return unfit.Outcome switch
            {
                PanelOperationOutcome.NotFound => ValueResult<PanelLoginDetails, PanelRefusalReason>.NotFound(),
                _ => ValueResult<PanelLoginDetails, PanelRefusalReason>.Refused(
                    unfit.Reason ?? PanelRefusalReason.Other),
            };
        }

        var details = new PanelLoginDetails(
            reference.Username,
            null,
            found.Value.Website?.Domain,
            server.IpAddress,
            api.ControlPanelUrl);
        return ValueResult<PanelLoginDetails, PanelRefusalReason>.Done(details);
    }
}
