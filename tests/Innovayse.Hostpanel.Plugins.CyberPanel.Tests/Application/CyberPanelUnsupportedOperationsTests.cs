using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Provisioning;
using Innovayse.Hostpanel.Plugins.CyberPanel.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.CyberPanel.Tests.Application;

/// <summary>
/// What CyberPanel's API cannot do is answered honestly as not supported, without a request and without a made up
/// result.
/// </summary>
public sealed class CyberPanelUnsupportedOperationsTests
{
    /// <summary>Gets the harness the test runs on.</summary>
    private ProviderHarness Harness { get; } = new();

    /// <summary>
    /// Single sign on is not supported: the panel's login call takes the account's own password and answers with a
    /// session, not a link.
    /// </summary>
    [Fact]
    public async Task CreateSsoLink_IsNotSupported()
    {
        Harness.Panel.AddAccount(ProviderHarness.SampleUsername);
        var service = ProviderHarness.Service(ProviderHarness.SampleReference);

        var result = await Harness.Provider.CreateSsoLinkAsync(
            new PanelSsoContext(ProviderHarness.Server(), service, "203.0.113.5"),
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.NotSupported, result.Outcome);
        Assert.Null(result.Url);
        Assert.Empty(Harness.Panel.Requests);
    }

    /// <summary>Usage is not supported: the API reports no disk or traffic figures.</summary>
    [Fact]
    public async Task GetUsage_IsNotSupported()
    {
        Harness.Panel.AddAccount(ProviderHarness.SampleUsername);

        var result = await Harness.Provider.GetUsageAsync(ProviderHarness.Account(), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.NotSupported, result.Outcome);
        Assert.Null(result.Usage);
        Assert.Empty(Harness.Panel.Requests);
    }

    /// <summary>
    /// The account listing is not supported: the panel lists websites without owners, so none can be given the
    /// reference of an account.
    /// </summary>
    [Fact]
    public async Task ListAccounts_IsNotSupported()
    {
        Harness.Panel.AddAccount(ProviderHarness.SampleUsername);

        var result = await Harness.Provider.ListAccountsAsync(
            new PanelListAccountsContext(ProviderHarness.Server(), null),
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.NotSupported, result.Outcome);
        Assert.Empty(result.Accounts);
        Assert.Null(result.NextCursor);
        Assert.Empty(Harness.Panel.Requests);
        Assert.Equal(0, Harness.Transport.ClientsCreated);
    }
}
