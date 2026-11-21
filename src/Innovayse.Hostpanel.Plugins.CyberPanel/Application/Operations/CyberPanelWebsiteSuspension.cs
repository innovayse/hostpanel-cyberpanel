using Hostpanel.Sdk.Plugins.Provisioning;
using Innovayse.Hostpanel.Plugins.CyberPanel.Application.Interfaces;
using Innovayse.Hostpanel.Plugins.CyberPanel.Domain;
using Innovayse.Hostpanel.Plugins.CyberPanel.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.CyberPanel.Application.Operations;

/// <summary>
/// Moves a website to the suspended or the active state. The panel is told the wanted state, so a repeat changes
/// nothing.
/// </summary>
internal sealed class CyberPanelWebsiteSuspension
{
    /// <summary>Moves the website to a state.</summary>
    /// <param name="api">The client of the server.</param>
    /// <param name="reference">The account the service holds.</param>
    /// <param name="suspended"><see langword="true"/> to suspend, <see langword="false"/> to activate.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns><c>Succeeded</c>, <c>NotFound</c> or a refusal.</returns>
    public async Task<PanelActionResult> RunAsync(
        ICyberPanelApi api,
        CyberPanelAccountRef reference,
        bool suspended,
        CancellationToken ct)
    {
        var found = await CyberPanelAccountReader.ReadAsync(api, reference, ct);
        if (found.Outcome == CyberPanelOutcome.Refused)
        {
            return PanelActionResult.Refused(found.Refusal);
        }

        if (CyberPanelAccountReader.Unfit(found.Value) is { } unfit)
        {
            return unfit;
        }

        var changed = await api.SetWebsiteSuspendedAsync(reference.Domain, suspended, ct);
        if (changed.Outcome != CyberPanelOutcome.Refused)
        {
            return PanelActionResult.Done();
        }

        // The panel has no way to read the state back, so a refusal is final unless the website has vanished meanwhile.
        return await CyberPanelAccountReader.WebsiteStillExistsAsync(api, reference.Domain, ct)
            ? PanelActionResult.Refused(changed.Refusal)
            : PanelActionResult.NotFound();
    }
}
