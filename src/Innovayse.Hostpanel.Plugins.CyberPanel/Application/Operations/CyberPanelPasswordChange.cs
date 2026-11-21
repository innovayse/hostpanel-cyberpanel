using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Provisioning;
using Innovayse.Hostpanel.Plugins.CyberPanel.Application.Interfaces;
using Innovayse.Hostpanel.Plugins.CyberPanel.Domain;
using Innovayse.Hostpanel.Plugins.CyberPanel.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.CyberPanel.Application.Operations;

/// <summary>Sets the password of the user that owns an account's website.</summary>
internal sealed class CyberPanelPasswordChange
{
    /// <summary>Sets the password.</summary>
    /// <param name="api">The client of the server.</param>
    /// <param name="reference">The account the service holds.</param>
    /// <param name="newPassword">The new password, which passed the input rules. Secret.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Done, not found, or a refusal.</returns>
    public async Task<PanelActionResult> RunAsync(
        ICyberPanelApi api,
        CyberPanelAccountRef reference,
        string newPassword,
        CancellationToken ct)
    {
        var user = await api.FindUserAsync(reference.Username, ct);
        if (user is null)
        {
            return PanelActionResult.NotFound();
        }

        // The password of an administrator is never set through a service's reference.
        if (user.IsAdministrator)
        {
            return PanelActionResult.Refused(PanelRefusalReason.Other);
        }

        var changed = await api.ChangePasswordAsync(reference.Username, newPassword, ct);
        return changed.Outcome == CyberPanelOutcome.Refused
            ? PanelActionResult.Refused(changed.Refusal)
            : PanelActionResult.Done();
    }
}
