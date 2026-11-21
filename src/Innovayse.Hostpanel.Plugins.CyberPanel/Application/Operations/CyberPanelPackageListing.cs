using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Provisioning;
using Hostpanel.Sdk.Plugins.Results;
using Innovayse.Hostpanel.Plugins.CyberPanel.Application.Interfaces;
using Innovayse.Hostpanel.Plugins.CyberPanel.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.CyberPanel.Application.Operations;

/// <summary>
/// Lists the packages of a server for the admin who builds a product. The panel's package list carries names only, so
/// every limit of a listed package is left empty rather than guessed.
/// </summary>
internal sealed class CyberPanelPackageListing
{
    /// <summary>Lists the packages the API user may create websites on.</summary>
    /// <param name="api">The client of the server.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The packages, each name once and in the panel's order, or the refusal of the panel.</returns>
    public async Task<ValueResult<IReadOnlyList<PanelPackageDetails>, PanelRefusalReason>> RunAsync(
        ICyberPanelApi api,
        CancellationToken ct)
    {
        var packages = await api.ListPackagesAsync(ct);
        if (packages.Outcome == CyberPanelOutcome.Refused)
        {
            return ValueResult<IReadOnlyList<PanelPackageDetails>, PanelRefusalReason>.Refused(packages.Refusal);
        }

        // The contract wants every name filled in and listed once.
        IReadOnlyList<PanelPackageDetails> details = packages.Value
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .Distinct(StringComparer.Ordinal)
            .Select(name => new PanelPackageDetails(name, null, null, null, null, null, null))
            .ToList();
        return ValueResult<IReadOnlyList<PanelPackageDetails>, PanelRefusalReason>.Done(details);
    }
}
