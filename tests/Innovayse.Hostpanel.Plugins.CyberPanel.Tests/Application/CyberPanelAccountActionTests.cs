using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Provisioning;
using Innovayse.Hostpanel.Plugins.CyberPanel.Domain.Exceptions;
using Innovayse.Hostpanel.Plugins.CyberPanel.Infrastructure.Exceptions;
using Innovayse.Hostpanel.Plugins.CyberPanel.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.CyberPanel.Tests.Application;

/// <summary>The operations on an existing account: suspend, unsuspend, terminate, change package and change password.</summary>
public sealed class CyberPanelAccountActionTests
{
    /// <summary>The new password of the password changes; synthetic.</summary>
    private const string NewPassword = "Fresh-pass-6071";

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
    private static PanelChangePackageContext Package(string package = "business", string reference = ProviderHarness.SampleReference)
    {
        return new PanelChangePackageContext(ProviderHarness.Server(), ProviderHarness.Service(reference), new PanelPackage(package));
    }

    /// <summary>Builds a password change of the sample account.</summary>
    /// <param name="password">The new password.</param>
    /// <param name="reference">The account's reference.</param>
    /// <returns>The context.</returns>
    private static PanelChangePasswordContext Password(string password = NewPassword, string reference = ProviderHarness.SampleReference)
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

    /// <summary>A reference that is not one the plugin hands out is a missing account, and nothing is sent.</summary>
    /// <param name="reference">The stored reference.</param>
    [Theory]
    [InlineData("acme01")]
    [InlineData("")]
    [InlineData("Acme01@example.test")]
    [InlineData("acme01@localhost")]
    public async Task EveryOperation_ReferenceThePluginNeverHandedOut_IsNotFoundWithoutARequest(string reference)
    {
        Assert.Equal(PanelOperationOutcome.NotFound, (await Harness.Provider.SuspendAccountAsync(Suspend(reference), CancellationToken.None)).Outcome);
        Assert.Equal(PanelOperationOutcome.NotFound, (await Harness.Provider.UnsuspendAccountAsync(ProviderHarness.Account(reference), CancellationToken.None)).Outcome);
        Assert.Equal(PanelOperationOutcome.NotFound, (await Harness.Provider.ChangePackageAsync(Package(reference: reference), CancellationToken.None)).Outcome);
        Assert.Equal(PanelOperationOutcome.NotFound, (await Harness.Provider.ChangePasswordAsync(Password(reference: reference), CancellationToken.None)).Outcome);
        Assert.Equal(PanelOperationOutcome.AlreadyApplied, (await Harness.Provider.TerminateAccountAsync(Terminate(reference), CancellationToken.None)).Outcome);
        Assert.Empty(Harness.Panel.Requests);
    }

    /// <summary>A refusal the plugin knows is answered with its reason.</summary>
    [Fact]
    public async Task Suspend_KnownRefusal_IsRefusedWithItsReason()
    {
        Harness.Panel.AddAccount(ProviderHarness.SampleUsername);
        Harness.Panel.RefuseWith["submitWebsiteStatus"] = "You are not authorized to access this resource.";

        var result = await Harness.Provider.SuspendAccountAsync(Suspend(), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Refused, result.Outcome);
        Assert.Equal(PanelRefusalReason.AccessDenied, result.Reason);
    }

    /// <summary>A refusal over a website that has vanished meanwhile is a missing account, not a refusal.</summary>
    [Fact]
    public async Task Suspend_RefusedAndTheWebsiteIsGone_IsNotFound()
    {
        Harness.Panel.AddAccount(ProviderHarness.SampleUsername);
        Harness.Panel.RefuseWith["submitWebsiteStatus"] = "You are not authorized to access this resource.";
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

        await Assert.ThrowsAsync<CyberPanelApiException>(() => Harness.Provider.SuspendAccountAsync(Suspend(), CancellationToken.None));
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

    /// <summary>When the panel removes the owner together with its last website, the plugin does not ask it to delete a user that is gone.</summary>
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

        var result = await Harness.Provider.TerminateAccountAsync(Terminate("admin@example.test"), CancellationToken.None);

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
        Harness.Panel.RefuseWith["deleteWebsite"] = "You are not authorized to access this resource.";

        var result = await Harness.Provider.TerminateAccountAsync(Terminate(), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Refused, result.Outcome);
        Assert.Equal(PanelRefusalReason.AccessDenied, result.Reason);
        Assert.NotNull(Harness.Panel.FindUser(ProviderHarness.SampleUsername));
        Assert.Equal(0, Harness.Panel.CountOf("submitUserDeletion"));
    }

    /// <summary>A refused deletion of a website that has vanished meanwhile reaches the wanted state and goes on.</summary>
    [Fact]
    public async Task Terminate_WebsiteDeletionRefusedButTheWebsiteIsGone_GoesOn()
    {
        Harness.Panel.AddAccount(ProviderHarness.SampleUsername);
        Harness.Panel.RefuseWith["deleteWebsite"] = "You are not authorized to access this resource.";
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

    /// <summary>A deletion the panel reports as still running leaves the outcome unknown and throws, so the host retries.</summary>
    [Fact]
    public async Task Terminate_DeletionStillRunning_Throws()
    {
        Harness.Panel.AddAccount(ProviderHarness.SampleUsername);
        Harness.Panel.WebsiteDeletionIsPending = true;

        await Assert.ThrowsAsync<CyberPanelApiException>(() => Harness.Provider.TerminateAccountAsync(Terminate(), CancellationToken.None));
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

    /// <summary>A website already on the package is already applied even when the package has left the list, and the list is not read.</summary>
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

    /// <summary>A package name that cannot be sent is refused for the package before any request.</summary>
    [Fact]
    public async Task ChangePackage_UnsendablePackage_IsRefusedBeforeAnyRequest()
    {
        var result = await Harness.Provider.ChangePackageAsync(Package("pack\nage"), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Refused, result.Outcome);
        Assert.Equal(PanelRefusalReason.PackageUnknown, result.Reason);
        Assert.Empty(Harness.Panel.Requests);
    }

    /// <summary>A package change the panel applied but answered with an error nobody can read throws, and the repeat is already applied.</summary>
    [Fact]
    public async Task ChangePackage_AppliedButAnsweredAnError_ThrowsAndTheRepeatIsAlreadyApplied()
    {
        Harness.Panel.AddAccount(ProviderHarness.SampleUsername, package: "starter");
        Harness.Panel.ApplyThenFail.Add("changePackageAPI");

        await Assert.ThrowsAsync<CyberPanelApiException>(() => Harness.Provider.ChangePackageAsync(Package(), CancellationToken.None));
        var repeat = await Harness.Provider.ChangePackageAsync(Package(), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.AlreadyApplied, repeat.Outcome);
    }

    /// <summary>A refused package change over a website that moved to the package meanwhile is already applied.</summary>
    [Fact]
    public async Task ChangePackage_RefusedButTheWebsiteIsOnThePackageNow_IsAlreadyApplied()
    {
        var site = Harness.Panel.AddAccount(ProviderHarness.SampleUsername, package: "starter");
        Harness.Panel.RefuseWith["changePackageAPI"] = "You are not authorized to access this resource.";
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
        Harness.Panel.RefuseWith["changePackageAPI"] = "You are not authorized to access this resource.";

        var result = await Harness.Provider.ChangePackageAsync(Package(), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Refused, result.Outcome);
        Assert.Equal(PanelRefusalReason.AccessDenied, result.Reason);
    }

    /// <summary>A refused package change over a website that vanished meanwhile is a missing account.</summary>
    [Fact]
    public async Task ChangePackage_RefusedAndTheWebsiteIsGone_IsNotFound()
    {
        Harness.Panel.AddAccount(ProviderHarness.SampleUsername, package: "starter");
        Harness.Panel.RefuseWith["changePackageAPI"] = "You are not authorized to access this resource.";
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
        var result = await Harness.Provider.ChangePasswordAsync(Password(reference: "admin@example.test"), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Refused, result.Outcome);
        Assert.Equal(PanelRefusalReason.Other, result.Reason);
        Assert.Equal(FakeCyberPanel.AdminSecret, Harness.Panel.FindUser(FakeCyberPanel.AdminName)?.Password);
    }

    /// <summary>A password that cannot be sent is refused for the password before any request.</summary>
    /// <param name="codeUnit">The UTF-16 code unit put in the middle of the password; zero stands for an empty password.</param>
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

    /// <summary>A server that cannot be called is a refusal of the kind "other" for every operation, and nothing is sent.</summary>
    [Fact]
    public async Task EveryOperation_UnusableServer_IsRefusedAsOther()
    {
        var server = ProviderHarness.Server(secret: null);
        var service = ProviderHarness.Service(ProviderHarness.SampleReference);

        var results = new[]
        {
            (await Harness.Provider.SuspendAccountAsync(new PanelSuspendContext(server, service, "overdue"), CancellationToken.None)).Reason,
            (await Harness.Provider.UnsuspendAccountAsync(new PanelAccountContext(server, service), CancellationToken.None)).Reason,
            (await Harness.Provider.TerminateAccountAsync(new PanelTerminateContext(server, service, "cancelled"), CancellationToken.None)).Reason,
            (await Harness.Provider.ChangePackageAsync(new PanelChangePackageContext(server, service, new PanelPackage("business")), CancellationToken.None)).Reason,
            (await Harness.Provider.ChangePasswordAsync(new PanelChangePasswordContext(server, service, NewPassword), CancellationToken.None)).Reason,
        };

        Assert.All(results, reason => Assert.Equal(PanelRefusalReason.Other, reason));
        Assert.Empty(Harness.Panel.Requests);
    }

    /// <summary>Credentials the panel does not accept throw for an operation on an account, instead of refusing it.</summary>
    [Fact]
    public async Task EveryOperation_WrongCredentials_Throw()
    {
        var server = ProviderHarness.Server(secret: "wrong-password");
        var service = ProviderHarness.Service(ProviderHarness.SampleReference);

        await Assert.ThrowsAsync<CyberPanelAccessRejectedException>(() => Harness.Provider.SuspendAccountAsync(new PanelSuspendContext(server, service, "overdue"), CancellationToken.None));
        await Assert.ThrowsAsync<CyberPanelAccessRejectedException>(() => Harness.Provider.TerminateAccountAsync(new PanelTerminateContext(server, service, "cancelled"), CancellationToken.None));
        await Assert.ThrowsAsync<CyberPanelAccessRejectedException>(() => Harness.Provider.ChangePasswordAsync(new PanelChangePasswordContext(server, service, NewPassword), CancellationToken.None));
    }
}
