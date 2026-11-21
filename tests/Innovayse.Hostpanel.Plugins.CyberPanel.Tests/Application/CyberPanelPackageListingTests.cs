using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Provisioning;
using Innovayse.Hostpanel.Plugins.CyberPanel.Domain.Enums;
using Innovayse.Hostpanel.Plugins.CyberPanel.Domain.Exceptions;
using Innovayse.Hostpanel.Plugins.CyberPanel.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.CyberPanel.Tests.Application;

/// <summary>The package listing: names from the panel with empty limits, listed once, and how a refusal is answered.</summary>
public sealed class CyberPanelPackageListingTests
{
    /// <summary>The sentence the panel refuses a command with when the API user may not do it.</summary>
    private const string AccessDeniedSentence = "You are not authorized to access this resource.";

    /// <summary>Gets the harness the test runs on.</summary>
    private ProviderHarness Harness { get; } = new();

    /// <summary>Lists the packages of the sample server.</summary>
    /// <returns>The result of the listing.</returns>
    private async Task<IReadOnlyList<PanelPackageDetails>> ListAsync()
    {
        var result = await Harness.Provider.ListPackagesAsync(
            new PanelListPackagesContext(ProviderHarness.Server()),
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, result.Outcome);
        return result.Value ?? throw new InvalidOperationException("A successful listing must carry its packages.");
    }

    /// <summary>The listing satisfies the SDK's contract for a package listing.</summary>
    [Fact]
    public async Task ListPackages_Panel_IsWellFormed()
    {
        var packages = await ProvisioningContract.AssertPackagesAreWellFormedAsync(
            Harness.Provider,
            ProviderHarness.Server(),
            CancellationToken.None);

        Assert.Equal(2, packages.Count);
    }

    /// <summary>Each package the panel lists is answered by name with every limit empty.</summary>
    [Fact]
    public async Task ListPackages_TwoPackages_AreListedWithEmptyLimits()
    {
        var packages = await ListAsync();

        Assert.Equal(
            new[]
            {
                new PanelPackageDetails("starter", null, null, null, null, null, null),
                new PanelPackageDetails("business", null, null, null, null, null, null),
            },
            packages.ToArray());
    }

    /// <summary>A panel without packages gives an empty list, which is not an absent operation.</summary>
    [Fact]
    public async Task ListPackages_NoPackages_IsAnEmptyList()
    {
        Harness.Panel.Packages.Clear();

        Assert.Empty(await ListAsync());
    }

    /// <summary>A name the panel lists twice, or lists blank, is not repeated or given.</summary>
    [Fact]
    public async Task ListPackages_DuplicateAndBlankNames_AreListedOnceAndLeftOut()
    {
        Harness.Panel.Packages.AddRange(["starter", " ", string.Empty]);

        var packages = await ListAsync();

        Assert.Equal(new[] { "starter", "business" }, packages.Select(package => package.Name).ToArray());
    }

    /// <summary>A refusal of the panel is answered with its reason.</summary>
    [Fact]
    public async Task ListPackages_RefusedByThePanel_IsRefusedWithItsReason()
    {
        Harness.Panel.RefuseWith["listPackage"] = AccessDeniedSentence;

        var result = await Harness.Provider.ListPackagesAsync(
            new PanelListPackagesContext(ProviderHarness.Server()),
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Refused, result.Outcome);
        Assert.Equal(PanelRefusalReason.AccessDenied, result.Reason);
        Assert.Null(result.Value);
    }

    /// <summary>Credentials the panel does not accept throw, as in the other operations.</summary>
    [Fact]
    public async Task ListPackages_WrongCredentials_Throw()
    {
        var context = new PanelListPackagesContext(ProviderHarness.Server(secret: "wrong-password"));

        var failure = await Assert.ThrowsAsync<CyberPanelApiException>(
            () => Harness.Provider.ListPackagesAsync(context, CancellationToken.None));

        Assert.Equal(CyberPanelFailureKind.CredentialsRejected, failure.Kind);
    }

    /// <summary>A server that cannot be called is a refusal of the kind "other", and nothing is sent.</summary>
    [Fact]
    public async Task ListPackages_UnusableServer_IsRefusedAsOtherWithoutARequest()
    {
        var result = await Harness.Provider.ListPackagesAsync(
            new PanelListPackagesContext(ProviderHarness.Server(secret: null)),
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Refused, result.Outcome);
        Assert.Equal(PanelRefusalReason.Other, result.Reason);
        Assert.Empty(Harness.Panel.Requests);
    }
}
