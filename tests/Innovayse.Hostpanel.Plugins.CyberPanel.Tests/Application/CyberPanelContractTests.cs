using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Provisioning;
using Innovayse.Hostpanel.Plugins.CyberPanel.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.CyberPanel.Tests.Application;

/// <summary>
/// The promises of <see cref="IProvisioningPanelPlugin"/> that the compiler cannot see, checked with the SDK's own
/// <see cref="ProvisioningContract"/> against the fake panel.
/// </summary>
public sealed class CyberPanelContractTests
{
    /// <summary>The password the password change sets; synthetic.</summary>
    private const string NewPassword = "Fresh-pass-6071";

    /// <summary>Gets the harness the test runs on.</summary>
    private ProviderHarness Harness { get; } = new();

    /// <summary>
    /// A repeated create answers pending while the panel finishes the website and already applied once it is listed,
    /// always with the same reference; the create is sent once, never again while the owner exists.
    /// </summary>
    [Fact]
    public async Task Create_Repeated_IsPendingThenAlreadyAppliedWithTheSameReference()
    {
        Harness.Panel.ListingsBeforeANewWebsiteAppears = 1;

        var first = await ProvisioningContract.AssertCreateIsIdempotentAsync(
            Harness.Provider,
            ProviderHarness.Create(),
            3,
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Pending, first.Outcome);
        Assert.Equal(ProviderHarness.SampleReference, first.ProvisioningRef);
        Assert.Equal(1, Harness.Panel.CountOf("createWebsite"));
    }

    /// <summary>A repeated suspend leaves the website suspended and every call is a success.</summary>
    [Fact]
    public async Task Suspend_Repeated_Succeeds()
    {
        Harness.Panel.AddAccount(ProviderHarness.SampleUsername);
        var service = ProviderHarness.Service(ProviderHarness.SampleReference);

        var first = await ProvisioningContract.AssertSuspendIsIdempotentAsync(
            Harness.Provider,
            new PanelSuspendContext(ProviderHarness.Server(), service, "overdue"),
            3,
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, first.Outcome);
        Assert.True(Harness.Panel.FindSite(ProviderHarness.SampleDomain)?.Suspended);
    }

    /// <summary>A repeated unsuspend leaves the website active and every call is a success.</summary>
    [Fact]
    public async Task Unsuspend_Repeated_Succeeds()
    {
        Harness.Panel.AddAccount(ProviderHarness.SampleUsername, suspended: true);

        var first = await ProvisioningContract.AssertUnsuspendIsIdempotentAsync(
            Harness.Provider,
            ProviderHarness.Account(),
            3,
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, first.Outcome);
        Assert.False(Harness.Panel.FindSite(ProviderHarness.SampleDomain)?.Suspended);
    }

    /// <summary>
    /// A repeated terminate answers pending while the panel deletes the website, removes the user once the website is
    /// gone and then answers that everything is already gone.
    /// </summary>
    [Fact]
    public async Task Terminate_Repeated_IsPendingThenRemovesOnce()
    {
        Harness.Panel.AddAccount(ProviderHarness.SampleUsername);
        Harness.Panel.PendingWebsiteDeletionAnswers = 1;
        var service = ProviderHarness.Service(ProviderHarness.SampleReference);

        var first = await ProvisioningContract.AssertTerminateIsIdempotentAsync(
            Harness.Provider,
            new PanelTerminateContext(ProviderHarness.Server(), service, "cancelled"),
            3,
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Pending, first.Outcome);
        Assert.Null(Harness.Panel.FindSite(ProviderHarness.SampleDomain));
        Assert.Null(Harness.Panel.FindUser(ProviderHarness.SampleUsername));
        Assert.Equal(2, Harness.Panel.CountOf("deleteWebsite"));
        Assert.Equal(1, Harness.Panel.CountOf("submitUserDeletion"));
    }

    /// <summary>A repeated package change moves the website once.</summary>
    [Fact]
    public async Task ChangePackage_Repeated_MovesOnce()
    {
        Harness.Panel.AddAccount(ProviderHarness.SampleUsername, package: "starter");
        var service = ProviderHarness.Service(ProviderHarness.SampleReference);

        var first = await ProvisioningContract.AssertChangePackageIsIdempotentAsync(
            Harness.Provider,
            new PanelChangePackageContext(ProviderHarness.Server(), service, new PanelPackage("business")),
            3,
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, first.Outcome);
        Assert.Equal("business", Harness.Panel.FindSite(ProviderHarness.SampleDomain)?.Package);
        Assert.Equal(1, Harness.Panel.CountOf("changePackageAPI"));
    }

    /// <summary>A repeated password change sets the password each time and succeeds.</summary>
    [Fact]
    public async Task ChangePassword_Repeated_Succeeds()
    {
        Harness.Panel.AddAccount(ProviderHarness.SampleUsername);
        var service = ProviderHarness.Service(ProviderHarness.SampleReference);

        var first = await ProvisioningContract.AssertChangePasswordIsIdempotentAsync(
            Harness.Provider,
            new PanelChangePasswordContext(ProviderHarness.Server(), service, NewPassword),
            3,
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, first.Outcome);
        Assert.Equal(NewPassword, Harness.Panel.FindUser(ProviderHarness.SampleUsername)?.Password);
    }

    /// <summary>
    /// An account the panel does not hold is a missing account everywhere, and an already terminated one for terminate.
    /// </summary>
    /// <param name="reference">The reference of an account that does not exist: well formed, or not one.</param>
    [Theory]
    [InlineData("ghost99@ghost.example.test")]
    [InlineData("ghost99")]
    public async Task UnknownAccount_IsNotFoundWithoutThrowing(string reference)
    {
        await ProvisioningContract.AssertUnknownAccountIsNotFoundAsync(
            Harness.Provider,
            ProviderHarness.Account(reference),
            new PanelPackage("starter"),
            CancellationToken.None);
    }

    /// <summary>The connection test answers for a reachable panel.</summary>
    [Fact]
    public async Task TestConnection_ReachablePanel_Connects()
    {
        Harness.Panel.AddAccount(ProviderHarness.SampleUsername);

        var result = await ProvisioningContract.AssertTestConnectionAnswersAsync(
            Harness.Provider,
            new PanelTestConnectionContext(ProviderHarness.Server()),
            CancellationToken.None);

        Assert.Equal(PanelConnectionOutcome.Connected, result.Outcome);
    }
}
