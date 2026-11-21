using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Provisioning;
using Innovayse.Hostpanel.Plugins.CyberPanel.Application.Interfaces;
using Innovayse.Hostpanel.Plugins.CyberPanel.Domain;
using Innovayse.Hostpanel.Plugins.CyberPanel.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.CyberPanel.Application.Operations;

/// <summary>Moves the website of an account to another package, safe to repeat: a website already on the package is done.</summary>
internal sealed class CyberPanelPackageChange
{
    /// <summary>Moves the website to a package.</summary>
    /// <param name="api">The client of the server.</param>
    /// <param name="reference">The account the service holds.</param>
    /// <param name="package">The package name, which passed the input rules.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Done, already done, not found, or a refusal.</returns>
    public async Task<PanelActionResult> RunAsync(
        ICyberPanelApi api,
        CyberPanelAccountRef reference,
        string package,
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

        // Answered before the package list is read: a website already on the package stays done when the list no longer
        // holds it.
        if (string.Equals(found.Value.Website?.PackageName, package, StringComparison.Ordinal))
        {
            return PanelActionResult.AlreadyDone();
        }

        var packages = await api.ListPackagesAsync(ct);
        if (packages.Outcome == CyberPanelOutcome.Refused)
        {
            return PanelActionResult.Refused(packages.Refusal);
        }

        if (!packages.Value.Contains(package, StringComparer.Ordinal))
        {
            return PanelActionResult.Refused(PanelRefusalReason.PackageUnknown);
        }

        var changed = await api.ChangePackageAsync(reference.Domain, package, ct);
        if (changed.Outcome != CyberPanelOutcome.Refused)
        {
            return PanelActionResult.Done();
        }

        // The answer may have been an error although the panel did it: read the website again before refusing.
        var after = await api.ListWebsitesAsync(ct);
        if (after.Outcome == CyberPanelOutcome.Refused)
        {
            return PanelActionResult.Refused(changed.Refusal);
        }

        return CyberPanelAccountReader.FindWebsite(after.Value, reference.Domain) switch
        {
            null => PanelActionResult.NotFound(),
            { } moved when string.Equals(moved.PackageName, package, StringComparison.Ordinal)
                => PanelActionResult.AlreadyDone(),
            _ => PanelActionResult.Refused(changed.Refusal),
        };
    }
}
