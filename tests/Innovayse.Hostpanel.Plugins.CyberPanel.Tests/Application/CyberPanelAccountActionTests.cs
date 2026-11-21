using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Provisioning;
using Innovayse.Hostpanel.Plugins.CyberPanel.Domain.Enums;
using Innovayse.Hostpanel.Plugins.CyberPanel.Domain.Exceptions;
using Innovayse.Hostpanel.Plugins.CyberPanel.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.CyberPanel.Tests.Application;

/// <summary>
/// The operations on an existing account: suspend, unsuspend, terminate, change package and change password.
/// </summary>
public sealed class CyberPanelAccountActionTests
{
    /// <summary>The new password of the password changes; synthetic.</summary>
    private const string NewPassword = "Fresh-pass-6071";

    /// <summary>The domain of the website that belongs to another customer.</summary>
    private const string OtherDomain = "other.example.test";

    /// <summary>The user that owns <see cref="OtherDomain"/>.</summary>
    private const string OtherUsername = "other01";

    /// <summary>A well formed reference whose user the panel does not hold, naming another customer's domain.</summary>
    private const string ForeignReference = "ghost01@" + OtherDomain;

    /// <summary>The sentence the panel refuses a command with when the API user may not do it.</summary>
    private const string AccessDeniedSentence = "You are not authorized to access this resource.";

    /// <summary>Gets the harness the test runs on.</summary>
    private ProviderHarness Harness { get; } = new();

    /// <summary>Builds a suspend of the sample account.</summary>
    /// <param name="reference">The account's reference.</param>
    /// <returns>The context.</returns>
    private static PanelSuspendContext Suspend(string reference = ProviderHarness.SampleReference)
    {
        return new PanelSuspendContext(ProviderHarness.Server(), ProviderHarness.Service(reference), "overdue");
    }

    /// <summary>Builds a terminate of the sample account.</summary>
    /// <param name="reference">The account's reference.</param>
    /// <returns>The context.</returns>
    private static PanelTerminateContext Terminate(string reference = ProviderHarness.SampleReference)
    {
        return new PanelTerminateContext(ProviderHarness.Server(), ProviderHarness.Service(reference), "cancelled");
    }

    /// <summary>Builds a package change of the sample account.</summary>
    /// <param name="package">The package to move to.</param>
    /// <param name="reference">The account's reference.</param>
    /// <returns>The context.</returns>
    private static PanelChangePackageContext Package(
        string package = "business",
        string reference = ProviderHarness.SampleReference)
    {
        return new PanelChangePackageContext(
            ProviderHarness.Server(),
            ProviderHarness.Service(reference),
            new PanelPackage(package));
    }

    /// <summary>Builds a password change of the sample account.</summary>
    /// <param name="password">The new password.</param>
    /// <param name="reference">The account's reference.</param>
    /// <returns>The context.</returns>
    private static PanelChangePasswordContext Password(
        string password = NewPassword,
        string reference = ProviderHarness.SampleReference)
    {
        return new PanelChangePasswordContext(ProviderHarness.Server(), ProviderHarness.Service(reference), password);
    }

    /// <summary>Suspending an active account suspends its website.</summary>
    [Fact]
    public async Task Suspend_ActiveAccount_SuspendsTheWebsite()
    {
        Harness.Panel.AddAccount(ProviderHarness.SampleUsername);

        var result = await Harness.Provider.SuspendAccountAsync(Suspend(), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, result.Outcome);
        Assert.True(Harness.Panel.FindSite(ProviderHarness.SampleDomain)?.Suspended);
    }

    /// <summary>Activating a suspended account activates its website.</summary>
    [Fact]
    public async Task Unsuspend_SuspendedAccount_ActivatesTheWebsite()
    {
        Harness.Panel.AddAccount(ProviderHarness.SampleUsername, suspended: true);

        var result = await Harness.Provider.UnsuspendAccountAsync(ProviderHarness.Account(), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, result.Outcome);
        Assert.False(Harness.Panel.FindSite(ProviderHarness.SampleDomain)?.Suspended);
    }

    /// <summary>A website the panel does not list is a missing account, and the suspension is not sent.</summary>
    [Fact]
    public async Task Suspend_MissingWebsite_IsNotFound()
    {
        var result = await Harness.Provider.SuspendAccountAsync(Suspend(), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.NotFound, result.Outcome);
        Assert.Equal(0, Harness.Panel.CountOf("submitWebsiteStatus"));
    }

    /// <summary>
    /// A website that is listed while the reference's user does not exist is another customer's: the suspension is not
    /// sent and that website stays active.
    /// </summary>
    [Fact]
    public async Task Suspend_WebsiteOfAnotherCustomer_IsNotFoundAndNeverSuspended()
    {
        var other = Harness.Panel.AddAccount(OtherUsername, OtherDomain);

        var result = await Harness.Provider.SuspendAccountAsync(Suspend(ForeignReference), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.NotFound, result.Outcome);
        Assert.Equal(0, Harness.Panel.CountOf("submitWebsiteStatus"));
        Assert.False(other.Suspended);
    }

    /// <summary>
    /// A website that is listed while the reference's user does not exist is another customer's: the activation is not
    /// sent and that website stays suspended.
    /// </summary>
    [Fact]
    public async Task Unsuspend_WebsiteOfAnotherCustomer_IsNotFoundAndNeverActivated()
    {
        var other = Harness.Panel.AddAccount(OtherUsername, OtherDomain, suspended: true);

        var result = await Harness.Provider.UnsuspendAccountAsync(
            ProviderHarness.Account(ForeignReference),
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.NotFound, result.Outcome);
        Assert.Equal(0, Harness.Panel.CountOf("submitWebsiteStatus"));
        Assert.True(other.Suspended);
    }

    /// <summary>The website of an administrator is never suspended through a service's reference.</summary>
    [Fact]
    public async Task Suspend_ReferenceOfAnAdministrator_IsRefusedAndNothingIsSent()
    {
        Harness.Panel.AddAccount(FakeCyberPanel.AdminName);

        var result = await Harness.Provider.SuspendAccountAsync(Suspend("admin@example.test"), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Refused, result.Outcome);
        Assert.Equal(PanelRefusalReason.Other, result.Reason);
        Assert.Equal(0, Harness.Panel.CountOf("submitWebsiteStatus"));
    }

    /// <summary>A reference that is not one the plugin hands out is a missing account, and nothing is sent.</summary>
    /// <param name="reference">The stored reference.</param>
    [Theory]
    [InlineData("acme01")]
    [InlineData("")]
    [InlineData("Acme01@example.test")]
    [InlineData("acme01@localhost")]
    public async Task EveryOperation_ReferenceThePluginNeverHandedOut_IsNotFoundWithoutARequest(string reference)
    {
        var provider = Harness.Provider;
        var ct = CancellationToken.None;

        var suspended = await provider.SuspendAccountAsync(Suspend(reference), ct);
        var unsuspended = await provider.UnsuspendAccountAsync(ProviderHarness.Account(reference), ct);
        var repackaged = await provider.ChangePackageAsync(Package(reference: reference), ct);
        var repassworded = await provider.ChangePasswordAsync(Password(reference: reference), ct);
        var terminated = await provider.TerminateAccountAsync(Terminate(reference), ct);

        Assert.Equal(PanelOperationOutcome.NotFound, suspended.Outcome);
        Assert.Equal(PanelOperationOutcome.NotFound, unsuspended.Outcome);
        Assert.Equal(PanelOperationOutcome.NotFound, repackaged.Outcome);
        Assert.Equal(PanelOperationOutcome.NotFound, repassworded.Outcome);
        Assert.Equal(PanelOperationOutcome.AlreadyApplied, terminated.Outcome);
        Assert.Empty(Harness.Panel.Requests);
    }

    /// <summary>A refusal the plugin knows is answered with its reason.</summary>
    [Fact]
    public async Task Suspend_KnownRefusal_IsRefusedWithItsReason()
    {
        Harness.Panel.AddAccount(ProviderHarness.SampleUsername);
        Harness.Panel.RefuseWith["submitWebsiteStatus"] = AccessDeniedSentence;

        var result = await Harness.Provider.SuspendAccountAsync(Suspend(), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Refused, result.Outcome);
        Assert.Equal(PanelRefusalReason.AccessDenied, result.Reason);
    }

    /// <summary>A refusal over a website that has vanished meanwhile is a missing account, not a refusal.</summary>
    [Fact]
    public async Task Suspend_RefusedAndTheWebsiteIsGone_IsNotFound()
    {
        Harness.Panel.AddAccount(ProviderHarness.SampleUsername);
        Harness.Panel.RefuseWith["submitWebsiteStatus"] = AccessDeniedSentence;
        Harness.Panel.OnRequest = command =>
        {
            if (command == "submitWebsiteStatus")
            {
                Harness.Panel.RemoveSite(ProviderHarness.SampleDomain);
            }
        };

        var result = await Harness.Provider.SuspendAccountAsync(Suspend(), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.NotFound, result.Outcome);
    }

    /// <summary>A refusal the plugin does not recognise is thrown for a suspension.</summary>
    [Fact]
    public async Task Suspend_UnrecognisedRefusal_Throws()
    {
        Harness.Panel.AddAccount(ProviderHarness.SampleUsername);
        Harness.Panel.ApplyThenFail.Add("submitWebsiteStatus");

        var failure = await Assert.ThrowsAsync<CyberPanelApiException>(
            () => Harness.Provider.SuspendAccountAsync(Suspend(), CancellationToken.None));

        Assert.Equal(CyberPanelFailureKind.UnrecognisedRefusal, failure.Kind);
    }

    /// <summary>Terminating removes the website and then its owner.</summary>
    [Fact]
    public async Task Terminate_ExistingAccount_RemovesTheWebsiteAndTheOwner()
    {
        Harness.Panel.AddAccount(ProviderHarness.SampleUsername);

        var result = await Harness.Provider.TerminateAccountAsync(Terminate(), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, result.Outcome);
        Assert.Null(Harness.Panel.FindSite(ProviderHarness.SampleDomain));
        Assert.Null(Harness.Panel.FindUser(ProviderHarness.SampleUsername));
    }

    /// <summary>An account that is gone is already terminated, never not found, and nothing is deleted.</summary>
    [Fact]
    public async Task Terminate_AccountAlreadyGone_IsAlreadyApplied()
    {
        var result = await Harness.Provider.TerminateAccountAsync(Terminate(), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.AlreadyApplied, result.Outcome);
        Assert.Equal(0, Harness.Panel.CountOf("deleteWebsite"));
        Assert.Equal(0, Harness.Panel.CountOf("submitUserDeletion"));
    }

    /// <summary>
    /// A website that is listed while the reference's user does not exist is another customer's: it is never deleted,
    /// nor is its owner, and the account of the reference counts as gone.
    /// </summary>
    [Fact]
    public async Task Terminate_WebsiteOfAnotherCustomer_IsAlreadyAppliedAndNothingIsDeleted()
    {
        Harness.Panel.AddAccount(OtherUsername, OtherDomain);

        var result = await Harness.Provider.TerminateAccountAsync(Terminate(ForeignReference), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.AlreadyApplied, result.Outcome);
        Assert.NotNull(Harness.Panel.FindSite(OtherDomain));
        Assert.NotNull(Harness.Panel.FindUser(OtherUsername));
        Assert.Equal(0, Harness.Panel.CountOf("deleteWebsite"));
        Assert.Equal(0, Harness.Panel.CountOf("submitUserDeletion"));
    }

    /// <summary>An owner left without its website, by a create that stopped half way, is removed.</summary>
    [Fact]
    public async Task Terminate_OwnerWithoutItsWebsite_RemovesTheOwner()
    {
        Harness.Panel.AddUser(ProviderHarness.SampleUsername);

        var result = await Harness.Provider.TerminateAccountAsync(Terminate(), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, result.Outcome);
        Assert.Null(Harness.Panel.FindUser(ProviderHarness.SampleUsername));
        Assert.Equal(0, Harness.Panel.CountOf("deleteWebsite"));
    }

    /// <summary>
    /// When the panel removes the owner together with its last website, the plugin does not ask it to delete a user
    /// that is gone.
    /// </summary>
    [Fact]
    public async Task Terminate_PanelRemovesTheOwnerWithTheWebsite_DoesNotDeleteTheUserAgain()
    {
        Harness.Panel.AddAccount(ProviderHarness.SampleUsername);
        Harness.Panel.WebsiteDeletionRemovesTheOwner = true;

        var result = await Harness.Provider.TerminateAccountAsync(Terminate(), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, result.Outcome);
        Assert.Equal(0, Harness.Panel.CountOf("submitUserDeletion"));
    }

    /// <summary>The user of an administrator is never removed through a service's reference.</summary>
    [Fact]
    public async Task Terminate_ReferenceOfAnAdministrator_IsRefusedAndNothingIsDeleted()
    {
        Harness.Panel.AddAccount(FakeCyberPanel.AdminName);

        var result = await Harness.Provider.TerminateAccountAsync(
            Terminate("admin@example.test"),
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Refused, result.Outcome);
        Assert.Equal(PanelRefusalReason.Other, result.Reason);
        Assert.Equal(0, Harness.Panel.CountOf("deleteWebsite"));
        Assert.Equal(0, Harness.Panel.CountOf("submitUserDeletion"));
        Assert.NotNull(Harness.Panel.FindUser(FakeCyberPanel.AdminName));
    }

    /// <summary>A refused deletion of a website that is still there is a refusal, and the owner is kept.</summary>
    [Fact]
    public async Task Terminate_WebsiteDeletionRefused_IsRefusedAndTheOwnerIsKept()
    {
        Harness.Panel.AddAccount(ProviderHarness.SampleUsername);
        Harness.Panel.RefuseWith["deleteWebsite"] = AccessDeniedSentence;

        var result = await Harness.Provider.TerminateAccountAsync(Terminate(), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Refused, result.Outcome);
        Assert.Equal(PanelRefusalReason.AccessDenied, result.Reason);
        Assert.NotNull(Harness.Panel.FindUser(ProviderHarness.SampleUsername));
        Assert.Equal(0, Harness.Panel.CountOf("submitUserDeletion"));
    }

    /// <summary>
    /// A refused deletion of a website that has vanished meanwhile reaches the wanted state and goes on.
    /// </summary>
    [Fact]
    public async Task Terminate_WebsiteDeletionRefusedButTheWebsiteIsGone_GoesOn()
    {
        Harness.Panel.AddAccount(ProviderHarness.SampleUsername);
        Harness.Panel.RefuseWith["deleteWebsite"] = AccessDeniedSentence;
        Harness.Panel.OnRequest = command =>
        {
            if (command == "deleteWebsite")
            {
                Harness.Panel.RemoveSite(ProviderHarness.SampleDomain);
            }
        };

        var result = await Harness.Provider.TerminateAccountAsync(Terminate(), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, result.Outcome);
        Assert.Null(Harness.Panel.FindUser(ProviderHarness.SampleUsername));
    }

    /// <summary>A refused deletion of the owner that is still there is a refusal.</summary>
    [Fact]
    public async Task Terminate_UserDeletionRefused_IsRefused()
    {
        Harness.Panel.AddAccount(ProviderHarness.SampleUsername);
        Harness.Panel.RefuseWith["submitUserDeletion"] = "Not enough privileges.";

        var result = await Harness.Provider.TerminateAccountAsync(Terminate(), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Refused, result.Outcome);
        Assert.Equal(PanelRefusalReason.AccessDenied, result.Reason);
    }

    /// <summary>
    /// A website deletion the panel reports as still running is answered as pending, and the owner is left alone until
    /// the website is gone.
    /// </summary>
    [Fact]
    public async Task Terminate_DeletionRunning_IsPending()
    {
        Harness.Panel.AddAccount(ProviderHarness.SampleUsername);
        Harness.Panel.PendingWebsiteDeletionAnswers = 1;

        var result = await Harness.Provider.TerminateAccountAsync(Terminate(), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Pending, result.Outcome);
        Assert.NotNull(Harness.Panel.FindUser(ProviderHarness.SampleUsername));
        Assert.Equal(0, Harness.Panel.CountOf("submitUserDeletion"));
    }

    /// <summary>
    /// A repeat while the panel is still deleting stays pending, then removes the website's owner, then is already
    /// done.
    /// </summary>
    [Fact]
    public async Task Terminate_RepeatedWhileRunning_StaysPendingThenAlreadyApplied()
    {
        Harness.Panel.AddAccount(ProviderHarness.SampleUsername);
        Harness.Panel.PendingWebsiteDeletionAnswers = 2;

        var first = await Harness.Provider.TerminateAccountAsync(Terminate(), CancellationToken.None);
        var second = await Harness.Provider.TerminateAccountAsync(Terminate(), CancellationToken.None);
        var third = await Harness.Provider.TerminateAccountAsync(Terminate(), CancellationToken.None);
        var fourth = await Harness.Provider.TerminateAccountAsync(Terminate(), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Pending, first.Outcome);
        Assert.Equal(PanelOperationOutcome.Pending, second.Outcome);
        Assert.Equal(PanelOperationOutcome.Succeeded, third.Outcome);
        Assert.Equal(PanelOperationOutcome.AlreadyApplied, fourth.Outcome);
        Assert.Null(Harness.Panel.FindUser(ProviderHarness.SampleUsername));
        Assert.Equal(3, Harness.Panel.CountOf("deleteWebsite"));
    }

    /// <summary>
    /// A user deletion the panel reports as still running is an unknown outcome and throws, because the panel is not
    /// known to run that deletion in the background.
    /// </summary>
    [Fact]
    public async Task Terminate_UserDeletionReportedRunning_Throws()
    {
        Harness.Panel.AddUser(ProviderHarness.SampleUsername);
        Harness.Panel.OnRequest = command =>
        {
            if (command == "submitUserDeletion")
            {
                Harness.Panel.ForcedBody = """{"status":1,"deleteStatus":2,"error_message":"None"}""";
            }
        };

        var failure = await Assert.ThrowsAsync<CyberPanelApiException>(
            () => Harness.Provider.TerminateAccountAsync(Terminate(), CancellationToken.None));

        Assert.Equal(CyberPanelFailureKind.StillRunning, failure.Kind);
    }

    /// <summary>A package change moves the website to the package.</summary>
    [Fact]
    public async Task ChangePackage_KnownPackage_MovesTheWebsite()
    {
        Harness.Panel.AddAccount(ProviderHarness.SampleUsername, package: "starter");

        var result = await Harness.Provider.ChangePackageAsync(Package(), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, result.Outcome);
        Assert.Equal("business", Harness.Panel.FindSite(ProviderHarness.SampleDomain)?.Package);
    }

    /// <summary>
    /// A website already on the package is already applied even when the package has left the list, and the list is not
    /// read.
    /// </summary>
    [Fact]
    public async Task ChangePackage_AlreadyOnThePackage_IsAlreadyAppliedBeforeTheListIsRead()
    {
        Harness.Panel.AddAccount(ProviderHarness.SampleUsername, package: "business");
        Harness.Panel.Packages.Remove("business");

        var result = await Harness.Provider.ChangePackageAsync(Package(), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.AlreadyApplied, result.Outcome);
        Assert.Equal(0, Harness.Panel.CountOf("listPackage"));
        Assert.Equal(0, Harness.Panel.CountOf("changePackageAPI"));
    }

    /// <summary>A package the panel does not list is refused for the package, and nothing is sent.</summary>
    [Fact]
    public async Task ChangePackage_UnknownPackage_IsRefusedForThePackage()
    {
        Harness.Panel.AddAccount(ProviderHarness.SampleUsername);

        var result = await Harness.Provider.ChangePackageAsync(Package("platinum"), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Refused, result.Outcome);
        Assert.Equal(PanelRefusalReason.PackageUnknown, result.Reason);
        Assert.Equal(0, Harness.Panel.CountOf("changePackageAPI"));
    }

    /// <summary>A website the panel does not list is a missing account for a package change.</summary>
    [Fact]
    public async Task ChangePackage_MissingWebsite_IsNotFound()
    {
        var result = await Harness.Provider.ChangePackageAsync(Package(), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.NotFound, result.Outcome);
    }

    /// <summary>
    /// A website that is listed while the reference's user does not exist is another customer's: it is not moved to
    /// another package, not even to the package it is already on.
    /// </summary>
    [Fact]
    public async Task ChangePackage_WebsiteOfAnotherCustomer_IsNotFoundAndKeepsItsPackage()
    {
        var other = Harness.Panel.AddAccount(OtherUsername, OtherDomain, package: "starter");

        var result = await Harness.Provider.ChangePackageAsync(
            Package(reference: ForeignReference),
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.NotFound, result.Outcome);
        Assert.Equal(0, Harness.Panel.CountOf("changePackageAPI"));
        Assert.Equal("starter", other.Package);
    }

    /// <summary>
    /// The website of an administrator is never moved to another package through a service's reference.
    /// </summary>
    [Fact]
    public async Task ChangePackage_ReferenceOfAnAdministrator_IsRefusedAndNothingIsSent()
    {
        Harness.Panel.AddAccount(FakeCyberPanel.AdminName);

        var result = await Harness.Provider.ChangePackageAsync(
            Package(reference: "admin@example.test"),
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Refused, result.Outcome);
        Assert.Equal(PanelRefusalReason.Other, result.Reason);
        Assert.Equal(0, Harness.Panel.CountOf("changePackageAPI"));
    }

    /// <summary>A package name that cannot be sent is refused for the package before any request.</summary>
    [Fact]
    public async Task ChangePackage_UnsendablePackage_IsRefusedBeforeAnyRequest()
    {
        var result = await Harness.Provider.ChangePackageAsync(Package("pack\nage"), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Refused, result.Outcome);
        Assert.Equal(PanelRefusalReason.PackageUnknown, result.Reason);
        Assert.Empty(Harness.Panel.Requests);
    }

    /// <summary>
    /// A package change the panel applied but answered with an error nobody can read throws, and the repeat is already
    /// applied.
    /// </summary>
    [Fact]
    public async Task ChangePackage_AppliedButAnsweredAnError_ThrowsAndTheRepeatIsAlreadyApplied()
    {
        Harness.Panel.AddAccount(ProviderHarness.SampleUsername, package: "starter");
        Harness.Panel.ApplyThenFail.Add("changePackageAPI");

        await Assert.ThrowsAsync<CyberPanelApiException>(
            () => Harness.Provider.ChangePackageAsync(Package(), CancellationToken.None));
        var repeat = await Harness.Provider.ChangePackageAsync(Package(), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.AlreadyApplied, repeat.Outcome);
    }

    /// <summary>
    /// A refused package change over a website that moved to the package meanwhile is already applied.
    /// </summary>
    [Fact]
    public async Task ChangePackage_RefusedButTheWebsiteIsOnThePackageNow_IsAlreadyApplied()
    {
        var site = Harness.Panel.AddAccount(ProviderHarness.SampleUsername, package: "starter");
        Harness.Panel.RefuseWith["changePackageAPI"] = AccessDeniedSentence;
        Harness.Panel.OnRequest = command =>
        {
            if (command == "changePackageAPI")
            {
                site.Package = "business";
            }
        };

        var result = await Harness.Provider.ChangePackageAsync(Package(), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.AlreadyApplied, result.Outcome);
    }

    /// <summary>A refused package change over a website that is still on its old package is a refusal.</summary>
    [Fact]
    public async Task ChangePackage_Refused_IsRefusedWithItsReason()
    {
        Harness.Panel.AddAccount(ProviderHarness.SampleUsername, package: "starter");
        Harness.Panel.RefuseWith["changePackageAPI"] = AccessDeniedSentence;

        var result = await Harness.Provider.ChangePackageAsync(Package(), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Refused, result.Outcome);
        Assert.Equal(PanelRefusalReason.AccessDenied, result.Reason);
    }

    /// <summary>A refused package change over a website that vanished meanwhile is a missing account.</summary>
    [Fact]
    public async Task ChangePackage_RefusedAndTheWebsiteIsGone_IsNotFound()
    {
        Harness.Panel.AddAccount(ProviderHarness.SampleUsername, package: "starter");
        Harness.Panel.RefuseWith["changePackageAPI"] = AccessDeniedSentence;
        Harness.Panel.OnRequest = command =>
        {
            if (command == "changePackageAPI")
            {
                Harness.Panel.RemoveSite(ProviderHarness.SampleDomain);
            }
        };

        var result = await Harness.Provider.ChangePackageAsync(Package(), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.NotFound, result.Outcome);
    }

    /// <summary>A password change sets the password of the owner.</summary>
    [Fact]
    public async Task ChangePassword_ExistingUser_SetsThePassword()
    {
        Harness.Panel.AddAccount(ProviderHarness.SampleUsername);

        var result = await Harness.Provider.ChangePasswordAsync(Password(), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Succeeded, result.Outcome);
        Assert.Equal(NewPassword, Harness.Panel.FindUser(ProviderHarness.SampleUsername)?.Password);
    }

    /// <summary>A user the panel does not hold is a missing account for a password change.</summary>
    [Fact]
    public async Task ChangePassword_MissingUser_IsNotFound()
    {
        var result = await Harness.Provider.ChangePasswordAsync(Password(), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.NotFound, result.Outcome);
        Assert.Equal(0, Harness.Panel.CountOf("changeUserPassAPI"));
    }

    /// <summary>The password of an administrator is never set through a service's reference.</summary>
    [Fact]
    public async Task ChangePassword_ReferenceOfAnAdministrator_IsRefusedAndTheAdministratorIsUntouched()
    {
        var result = await Harness.Provider.ChangePasswordAsync(
            Password(reference: "admin@example.test"),
            CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Refused, result.Outcome);
        Assert.Equal(PanelRefusalReason.Other, result.Reason);
        Assert.Equal(FakeCyberPanel.AdminSecret, Harness.Panel.FindUser(FakeCyberPanel.AdminName)?.Password);
    }

    /// <summary>A password that cannot be sent is refused for the password before any request.</summary>
    /// <param name="codeUnit">The UTF-16 code unit put in the middle of the password; zero is an empty one.</param>
    [Theory]
    [InlineData(0)]
    [InlineData(0x0A)]
    [InlineData(0xD800)]
    [InlineData(0xDC00)]
    [InlineData(0xFFFE)]
    [InlineData(0xFFFF)]
    public async Task ChangePassword_UnsendablePassword_IsRefusedBeforeAnyRequest(int codeUnit)
    {
        var password = codeUnit == 0 ? string.Empty : "pass" + (char)codeUnit + "word";

        var result = await Harness.Provider.ChangePasswordAsync(Password(password), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Refused, result.Outcome);
        Assert.Equal(PanelRefusalReason.PasswordRejected, result.Reason);
        Assert.Empty(Harness.Panel.Requests);
    }

    /// <summary>A refusal the plugin knows is answered with its reason for a password change.</summary>
    [Fact]
    public async Task ChangePassword_KnownRefusal_IsRefusedWithItsReason()
    {
        Harness.Panel.AddAccount(ProviderHarness.SampleUsername);
        Harness.Panel.RefuseWith["changeUserPassAPI"] = "Not authorized to modify this account.";

        var result = await Harness.Provider.ChangePasswordAsync(Password(), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Refused, result.Outcome);
        Assert.Equal(PanelRefusalReason.AccessDenied, result.Reason);
    }

    /// <summary>
    /// A server that cannot be called is a refusal of the kind "other" for every operation, and nothing is sent.
    /// </summary>
    [Fact]
    public async Task EveryOperation_UnusableServer_IsRefusedAsOther()
    {
        var server = ProviderHarness.Server(secret: null);
        var service = ProviderHarness.Service(ProviderHarness.SampleReference);
        var provider = Harness.Provider;
        var ct = CancellationToken.None;

        var suspended = await provider.SuspendAccountAsync(new PanelSuspendContext(server, service, "overdue"), ct);
        var unsuspended = await provider.UnsuspendAccountAsync(new PanelAccountContext(server, service), ct);
        var terminated = await provider.TerminateAccountAsync(new PanelTerminateContext(server, service, "gone"), ct);
        var repackaged = await provider.ChangePackageAsync(
            new PanelChangePackageContext(server, service, new PanelPackage("business")),
            ct);
        var repassworded = await provider.ChangePasswordAsync(
            new PanelChangePasswordContext(server, service, NewPassword),
            ct);

        var reasons = new[]
        {
            suspended.Reason,
            unsuspended.Reason,
            terminated.Reason,
            repackaged.Reason,
            repassworded.Reason,
        };
        Assert.All(reasons, reason => Assert.Equal(PanelRefusalReason.Other, reason));
        Assert.Empty(Harness.Panel.Requests);
    }

    /// <summary>
    /// Credentials the panel does not accept throw for an operation on an account, instead of refusing it.
    /// </summary>
    [Fact]
    public async Task EveryOperation_WrongCredentials_Throw()
    {
        var server = ProviderHarness.Server(secret: "wrong-password");
        var service = ProviderHarness.Service(ProviderHarness.SampleReference);
        var provider = Harness.Provider;
        var ct = CancellationToken.None;
        var calls = new Func<Task>[]
        {
            () => provider.SuspendAccountAsync(new PanelSuspendContext(server, service, "overdue"), ct),
            () => provider.TerminateAccountAsync(new PanelTerminateContext(server, service, "gone"), ct),
            () => provider.ChangePasswordAsync(new PanelChangePasswordContext(server, service, NewPassword), ct),
        };

        foreach (var call in calls)
        {
            var failure = await Assert.ThrowsAsync<CyberPanelApiException>(call);
            Assert.Equal(CyberPanelFailureKind.CredentialsRejected, failure.Kind);
        }
    }

    /// <summary>Every operation disposes the client the host's transport created for it.</summary>
    [Fact]
    public async Task EveryOperation_DisposesTheClientItUsed()
    {
        Harness.Panel.AddAccount(ProviderHarness.SampleUsername);

        await Harness.Provider.SuspendAccountAsync(Suspend(), CancellationToken.None);
        await Harness.Provider.ChangePasswordAsync(Password(), CancellationToken.None);
        await Harness.Provider.TerminateAccountAsync(Terminate(), CancellationToken.None);

        Assert.Equal(3, Harness.Transport.ClientsCreated);
        foreach (var client in Harness.Transport.Clients)
        {
            await Assert.ThrowsAsync<ObjectDisposedException>(
                () => client.GetAsync("https://cp.example.test:8090/", CancellationToken.None));
        }
    }
}
