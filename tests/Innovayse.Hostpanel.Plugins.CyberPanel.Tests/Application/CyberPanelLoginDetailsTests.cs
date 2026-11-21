using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Provisioning;
using Innovayse.Hostpanel.Plugins.CyberPanel.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.CyberPanel.Tests.Application;

/// <summary>
/// The login details of an account: what the client signs in with, which accounts are refused or not found, and that
/// reading them changes nothing and reveals no secret.
/// </summary>
public sealed class CyberPanelLoginDetailsTests
{
    /// <summary>Gets the harness the test runs on.</summary>
    private ProviderHarness Harness { get; } = new();

    /// <summary>An account the panel holds answers the user name, the domain, the server address and the panel page.</summary>
    [Fact]
    public async Task GetLoginDetails_KnownAccount_AnswersTheDetails()
    {
        Harness.Panel.AddAccount(ProviderHarness.SampleUsername);

        var result = await ProvisioningContract.AssertLoginDetailsAreReadableAsync(
            Harness.Provider,
            ProviderHarness.Account(),
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, result.Outcome);
        var details = Assert.IsType<PanelLoginDetails>(result.Value);
        Assert.Equal(ProviderHarness.SampleUsername, details.Username);
        Assert.Null(details.Password);
        Assert.Equal(ProviderHarness.SampleDomain, details.Domain);
        Assert.Equal("192.0.2.10", details.ServerIp);
        Assert.Equal("https://cp.example.test:8090/", details.LoginUrl);
    }

    /// <summary>An account the panel does not hold is not found, for a reference that names no user.</summary>
    [Fact]
    public async Task GetLoginDetails_UnknownAccount_IsNotFound()
    {
        await ProvisioningContract.AssertUnknownAccountLoginIsNotFoundAsync(
            Harness.Provider,
            ProviderHarness.Account("ghost99@ghost.example.test"),
            CancellationToken.None);
    }

    /// <summary>A reference the plugin never handed out is not found and nothing is sent.</summary>
    [Fact]
    public async Task GetLoginDetails_BadReference_IsNotFoundWithoutARequest()
    {
        var result = await Harness.Provider.GetLoginDetailsAsync(
            ProviderHarness.Account("ghost99"),
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.NotFound, result.Outcome);
        Assert.Empty(Harness.Panel.Requests);
        Assert.Equal(0, Harness.Transport.ClientsCreated);
    }

    /// <summary>A user name that belongs to an administrator is refused, never described as an account.</summary>
    [Fact]
    public async Task GetLoginDetails_Administrator_IsRefusedAsOther()
    {
        Harness.Panel.AddUser(ProviderHarness.SampleUsername, administrator: true);

        var result = await Harness.Provider.GetLoginDetailsAsync(ProviderHarness.Account(), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Refused, result.Outcome);
        Assert.Equal(PanelRefusalReason.Other, result.Reason);
        Assert.Null(result.Value);
    }

    /// <summary>A website listed under another user is not found, because the reference's user does not exist.</summary>
    [Fact]
    public async Task GetLoginDetails_WebsiteOfAnotherUser_IsNotFound()
    {
        Harness.Panel.AddAccount("other01", "other.example.test");

        var result = await Harness.Provider.GetLoginDetailsAsync(
            ProviderHarness.Account("ghost01@other.example.test"),
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.NotFound, result.Outcome);
        Assert.Null(result.Value);
    }

    /// <summary>A server that cannot be called is a refusal of the kind "other", and nothing is sent.</summary>
    [Fact]
    public async Task GetLoginDetails_UnusableServer_IsRefusedAsOtherWithoutARequest()
    {
        var context = new PanelAccountContext(
            ProviderHarness.Server(secret: null),
            ProviderHarness.Service(ProviderHarness.SampleReference));

        var result = await Harness.Provider.GetLoginDetailsAsync(context, CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Refused, result.Outcome);
        Assert.Equal(PanelRefusalReason.Other, result.Reason);
        Assert.Empty(Harness.Panel.Requests);
    }

    /// <summary>The result and its details print without the panel's credentials.</summary>
    [Fact]
    public async Task GetLoginDetails_PrintsWithoutSecrets()
    {
        Harness.Panel.AddAccount(ProviderHarness.SampleUsername);

        var result = await Harness.Provider.GetLoginDetailsAsync(ProviderHarness.Account(), CancellationToken.None);

        ProvisioningContract.AssertHidesSecrets(
            result,
            FakeCyberPanel.AdminSecret,
            FakeCyberPanel.ApiToken,
            ProviderHarness.SamplePassword);
    }

    /// <summary>Reading the details only reads: the panel receives no request that changes anything.</summary>
    [Fact]
    public async Task GetLoginDetails_SendsNoRequestThatChangesData()
    {
        Harness.Panel.AddAccount(ProviderHarness.SampleUsername);

        await Harness.Provider.GetLoginDetailsAsync(ProviderHarness.Account(), CancellationToken.None);

        Assert.All(
            Harness.Panel.Requests,
            request => Assert.Contains(request.Command, new[] { "fetchAccountsFromRemoteServer", "getUserInfo" }));
    }
}
