using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Provisioning;
using Innovayse.Hostpanel.Plugins.CyberPanel.Domain.Enums;
using Innovayse.Hostpanel.Plugins.CyberPanel.Domain.Exceptions;
using Innovayse.Hostpanel.Plugins.CyberPanel.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.CyberPanel.Tests.Application;

/// <summary>
/// Creating an account: the happy path, the repeats, the create whose job is still running, every refusal, and the
/// inputs that never reach the panel.
/// </summary>
public sealed class CyberPanelCreateAccountTests
{
    /// <summary>The sentence the panel refuses a create with when the reseller has no websites left.</summary>
    private const string LimitSentence = "You've reached maximum websites limit as a reseller.";

    /// <summary>Gets the harness the test runs on.</summary>
    private ProviderHarness Harness { get; } = new();

    /// <summary>Runs a create and checks that it was refused before any request was made.</summary>
    /// <param name="context">The create.</param>
    /// <param name="reason">The reason the create must be refused with.</param>
    /// <returns>A task that completes when the checks passed.</returns>
    private async Task AssertRefusedBeforeAnyRequestAsync(PanelCreateAccountContext context, PanelRefusalReason reason)
    {
        var result = await Harness.Provider.CreateAccountAsync(context, CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Refused, result.Outcome);
        Assert.Equal(reason, result.Reason);
        Assert.Empty(Harness.Panel.Requests);
        Assert.Equal(0, Harness.Transport.ClientsCreated);
    }

    /// <summary>
    /// A new account is accepted and answered as pending, because the panel finishes the website in the background:
    /// the user and the website exist afterwards and the reference names both.
    /// </summary>
    [Fact]
    public async Task Create_Accepted_IsPending()
    {
        var result = await Harness.Provider.CreateAccountAsync(ProviderHarness.Create(), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Pending, result.Outcome);
        Assert.Equal(ProviderHarness.SampleReference, result.ProvisioningRef);
        Assert.Null(result.ControlPanelUrl);
        Assert.Equal("starter", Harness.Panel.FindSite(ProviderHarness.SampleDomain)?.Package);
        Assert.NotNull(Harness.Panel.FindUser(ProviderHarness.SampleUsername));
        var create = Harness.Panel.Requests.Single(request => request.Command == "createWebsite");
        Assert.Equal("owner@example.test", create.Body["ownerEmail"]);
        Assert.Equal(ProviderHarness.SamplePassword, create.Body["ownerPassword"]);
    }

    /// <summary>
    /// An account that exists is answered as already applied, with its domain, even when the package has left the list
    /// since.
    /// </summary>
    [Fact]
    public async Task Create_ExistingAccount_IsAlreadyAppliedEvenWhenThePackageLeftTheList()
    {
        Harness.Panel.AddAccount(ProviderHarness.SampleUsername);
        Harness.Panel.Packages.Remove("starter");

        var result = await Harness.Provider.CreateAccountAsync(ProviderHarness.Create(), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.AlreadyApplied, result.Outcome);
        Assert.Equal(ProviderHarness.SampleReference, result.ProvisioningRef);
        Assert.Equal(ProviderHarness.SampleDomain, result.ExistingDomain);
        Assert.Equal(0, Harness.Panel.CountOf("createWebsite"));
        Assert.Equal(0, Harness.Panel.CountOf("listPackage"));
    }

    /// <summary>
    /// A user without a listed website is the trace of a create whose background job is still running: the answer is
    /// pending and no second create is sent, so two jobs never run at once.
    /// </summary>
    [Fact]
    public async Task Create_UserWithoutItsWebsite_IsPendingWithoutASecondCreate()
    {
        Harness.Panel.AddUser(ProviderHarness.SampleUsername);

        var result = await Harness.Provider.CreateAccountAsync(ProviderHarness.Create(), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Pending, result.Outcome);
        Assert.Equal(ProviderHarness.SampleReference, result.ProvisioningRef);
        Assert.Null(Harness.Panel.FindSite(ProviderHarness.SampleDomain));
        Assert.Equal(0, Harness.Panel.CountOf("createWebsite"));
    }

    /// <summary>
    /// CyberPanel creates the owner at once and the website in the background, and its API cannot tell a create that
    /// has not registered its website yet from one that stopped. The user is the trace of the first attempt, so a
    /// repeat in that window is pending again, sends no second create and never starts two background jobs at once.
    /// </summary>
    [Fact]
    public async Task Create_RepeatedBeforeTheWebsiteIsListed_IsPendingAndSendsNoSecondCreate()
    {
        Harness.Panel.ListingsBeforeANewWebsiteAppears = int.MaxValue;

        var first = await Harness.Provider.CreateAccountAsync(ProviderHarness.Create(), CancellationToken.None);
        var repeat = await Harness.Provider.CreateAccountAsync(ProviderHarness.Create(), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Pending, first.Outcome);
        Assert.Equal(PanelOperationOutcome.Pending, repeat.Outcome);
        Assert.Equal(first.ProvisioningRef, repeat.ProvisioningRef);
        Assert.Equal(1, Harness.Panel.CountOf("createWebsite"));
    }

    /// <summary>
    /// Once the panel lists the website, a repeat answers already applied with the same reference and does not send the
    /// create again.
    /// </summary>
    [Fact]
    public async Task Create_RepeatedAfterTheWebsiteIsListed_IsAlreadyApplied()
    {
        Harness.Panel.ListingsBeforeANewWebsiteAppears = 1;

        var first = await Harness.Provider.CreateAccountAsync(ProviderHarness.Create(), CancellationToken.None);
        var stillPending = await Harness.Provider.CreateAccountAsync(ProviderHarness.Create(), CancellationToken.None);
        var listed = await Harness.Provider.CreateAccountAsync(ProviderHarness.Create(), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Pending, first.Outcome);
        Assert.Equal(PanelOperationOutcome.Pending, stillPending.Outcome);
        Assert.Equal(PanelOperationOutcome.AlreadyApplied, listed.Outcome);
        Assert.Equal(first.ProvisioningRef, listed.ProvisioningRef);
        Assert.Equal(ProviderHarness.SampleDomain, listed.ExistingDomain);
        Assert.Equal(1, Harness.Panel.CountOf("createWebsite"));
    }

    /// <summary>
    /// A reseller create is refused before any request: the plugin never makes a user account in its place.
    /// </summary>
    [Fact]
    public async Task Create_ResellerLevel_RefusedWithoutARequest()
    {
        var context = ProviderHarness.Create() with { Level = PanelAccountLevel.Reseller };

        await AssertRefusedBeforeAnyRequestAsync(context, PanelRefusalReason.Other);
    }

    /// <summary>A create at the user level behaves as one without a level.</summary>
    [Fact]
    public async Task Create_UserLevel_Creates()
    {
        var context = ProviderHarness.Create() with { Level = PanelAccountLevel.User };

        var result = await Harness.Provider.CreateAccountAsync(context, CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Pending, result.Outcome);
        Assert.Equal(1, Harness.Panel.CountOf("createWebsite"));
    }

    /// <summary>
    /// A create whose background job is running stays pending when the package has left the list since: the package is
    /// not looked at and no second create is sent.
    /// </summary>
    [Fact]
    public async Task Create_UserWithoutItsWebsiteAndThePackageGone_IsStillPending()
    {
        Harness.Panel.AddUser(ProviderHarness.SampleUsername);
        Harness.Panel.Packages.Remove("starter");

        var result = await Harness.Provider.CreateAccountAsync(ProviderHarness.Create(), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Pending, result.Outcome);
        Assert.Equal(0, Harness.Panel.CountOf("createWebsite"));
        Assert.Equal(0, Harness.Panel.CountOf("listPackage"));
    }

    /// <summary>A domain that is hosted under another user is refused for the domain, and nothing is created.</summary>
    [Fact]
    public async Task Create_DomainHostedUnderAnotherUser_IsRefusedForTheDomain()
    {
        Harness.Panel.AddAccount("other01");

        var result = await Harness.Provider.CreateAccountAsync(ProviderHarness.Create(), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Refused, result.Outcome);
        Assert.Equal(PanelRefusalReason.DomainInvalid, result.Reason);
        Assert.Equal(0, Harness.Panel.CountOf("createWebsite"));
    }

    /// <summary>A user name that belongs to an administrator of the panel is never taken for an account.</summary>
    [Fact]
    public async Task Create_UsernameOfAnAdministrator_IsRefusedForTheUsername()
    {
        var context = ProviderHarness.Create(username: FakeCyberPanel.AdminName);

        var result = await Harness.Provider.CreateAccountAsync(context, CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Refused, result.Outcome);
        Assert.Equal(PanelRefusalReason.UsernameInvalid, result.Reason);
        Assert.Equal(0, Harness.Panel.CountOf("createWebsite"));
    }

    /// <summary>A package the panel does not list is refused for the package, and nothing is created.</summary>
    [Fact]
    public async Task Create_UnknownPackage_IsRefusedForThePackage()
    {
        var context = ProviderHarness.Create(package: "platinum");

        var result = await Harness.Provider.CreateAccountAsync(context, CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Refused, result.Outcome);
        Assert.Equal(PanelRefusalReason.PackageUnknown, result.Reason);
        Assert.Equal(0, Harness.Panel.CountOf("createWebsite"));
    }

    /// <summary>A refusal the plugin knows is answered with its reason.</summary>
    [Fact]
    public async Task Create_KnownRefusal_IsRefusedWithItsReason()
    {
        Harness.Panel.RefuseWith["createWebsite"] = LimitSentence;

        var result = await Harness.Provider.CreateAccountAsync(ProviderHarness.Create(), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.Refused, result.Outcome);
        Assert.Equal(PanelRefusalReason.LimitReached, result.Reason);
        Assert.Null(result.ProvisioningRef);
    }

    /// <summary>
    /// A create that the panel applied but answered with an error nobody can read throws, and the repeat finds the
    /// account and answers already applied.
    /// </summary>
    [Fact]
    public async Task Create_AppliedButAnsweredAnError_ThrowsAndTheRepeatIsAlreadyApplied()
    {
        Harness.Panel.ApplyThenFail.Add("createWebsite");

        await Assert.ThrowsAsync<CyberPanelApiException>(
            () => Harness.Provider.CreateAccountAsync(ProviderHarness.Create(), CancellationToken.None));
        Harness.Panel.ApplyThenFail.Clear();
        var repeat = await Harness.Provider.CreateAccountAsync(ProviderHarness.Create(), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.AlreadyApplied, repeat.Outcome);
        Assert.Equal(ProviderHarness.SampleReference, repeat.ProvisioningRef);
        Assert.Equal(1, Harness.Panel.CountOf("createWebsite"));
    }

    /// <summary>
    /// A refusal that comes while a concurrent attempt creates the same account is not final: the account is found and
    /// answered as already applied.
    /// </summary>
    [Fact]
    public async Task Create_RefusedWhileAnotherAttemptCreatesIt_IsAlreadyApplied()
    {
        Harness.Panel.RefuseWith["createWebsite"] = LimitSentence;
        Harness.Panel.OnRequest = command =>
        {
            if (command == "createWebsite")
            {
                Harness.Panel.AddAccount(ProviderHarness.SampleUsername);
            }
        };

        var result = await Harness.Provider.CreateAccountAsync(ProviderHarness.Create(), CancellationToken.None);

        Assert.Equal(PanelOperationOutcome.AlreadyApplied, result.Outcome);
        Assert.Equal(ProviderHarness.SampleReference, result.ProvisioningRef);
        Assert.Equal(ProviderHarness.SampleDomain, result.ExistingDomain);
    }

    /// <summary>A refusal the plugin does not recognise is thrown, so the host retries.</summary>
    [Fact]
    public async Task Create_UnrecognisedRefusal_Throws()
    {
        Harness.Panel.RefuseWith["createWebsite"] = "Internal server error: the worker could not start";

        var failure = await Assert.ThrowsAsync<CyberPanelApiException>(
            () => Harness.Provider.CreateAccountAsync(ProviderHarness.Create(), CancellationToken.None));

        Assert.Equal(CyberPanelFailureKind.UnrecognisedRefusal, failure.Kind);
    }

    /// <summary>
    /// Credentials the panel does not accept leave the create unfinished and throw, instead of refusing the account.
    /// </summary>
    [Fact]
    public async Task Create_WrongCredentials_Throw()
    {
        var context = ProviderHarness.Create() with { Server = ProviderHarness.Server(secret: "wrong-password") };

        var failure = await Assert.ThrowsAsync<CyberPanelApiException>(
            () => Harness.Provider.CreateAccountAsync(context, CancellationToken.None));

        Assert.Equal(CyberPanelFailureKind.CredentialsRejected, failure.Kind);
    }

    /// <summary>A server that cannot be called is a refusal of the kind "other", and nothing is sent.</summary>
    /// <param name="secret">The saved password.</param>
    /// <param name="username">The saved user.</param>
    [Theory]
    [InlineData(null, "admin")]
    [InlineData("", "admin")]
    [InlineData("secret-value-1", null)]
    [InlineData("secret-value-1", "")]
    public async Task Create_UnusableServer_IsRefusedAsOtherWithoutARequest(string? secret, string? username)
    {
        var context = ProviderHarness.Create() with { Server = ProviderHarness.Server(secret, username) };

        await AssertRefusedBeforeAnyRequestAsync(context, PanelRefusalReason.Other);
    }

    /// <summary>A user name the panel cannot hold is refused for the user name before any request.</summary>
    /// <param name="username">The user name.</param>
    [Theory]
    [InlineData("")]
    [InlineData("Acme01")]
    [InlineData("1acme")]
    [InlineData("acme-01")]
    [InlineData("acme\n01")]
    [InlineData("acme01@example.test")]
    public async Task Create_BadUsername_IsRefusedBeforeAnyRequest(string username)
    {
        await AssertRefusedBeforeAnyRequestAsync(
            ProviderHarness.Create(username: username),
            PanelRefusalReason.UsernameInvalid);
    }

    /// <summary>A password that cannot be sent is refused for the password before any request.</summary>
    /// <param name="codeUnit">The UTF-16 code unit put in the middle of the password.</param>
    [Theory]
    [InlineData(0x0A)]
    [InlineData(0x00)]
    [InlineData(0x7F)]
    [InlineData(0xD800)]
    [InlineData(0xDC00)]
    [InlineData(0xFFFE)]
    [InlineData(0xFFFF)]
    public async Task Create_UnsendablePassword_IsRefusedBeforeAnyRequest(int codeUnit)
    {
        await AssertRefusedBeforeAnyRequestAsync(
            ProviderHarness.Create(password: "pass" + (char)codeUnit + "word"),
            PanelRefusalReason.PasswordRejected);
    }

    /// <summary>An empty password is refused for the password before any request.</summary>
    [Fact]
    public async Task Create_EmptyPassword_IsRefusedBeforeAnyRequest()
    {
        await AssertRefusedBeforeAnyRequestAsync(
            ProviderHarness.Create(password: string.Empty),
            PanelRefusalReason.PasswordRejected);
    }

    /// <summary>A domain the panel cannot host is refused for the domain before any request.</summary>
    /// <param name="domain">The domain.</param>
    [Theory]
    [InlineData("")]
    [InlineData("localhost")]
    [InlineData("exa mple.test")]
    [InlineData("example.test;id")]
    [InlineData("example.test\n")]
    [InlineData("-example.test")]
    public async Task Create_BadDomain_IsRefusedBeforeAnyRequest(string domain)
    {
        await AssertRefusedBeforeAnyRequestAsync(
            ProviderHarness.Create(domain: domain),
            PanelRefusalReason.DomainInvalid);
    }

    /// <summary>A package name that cannot be sent is refused for the package before any request.</summary>
    /// <param name="codeUnit">The UTF-16 code unit put in the middle of the package name; zero stands for none.</param>
    [Theory]
    [InlineData(0)]
    [InlineData(0x09)]
    [InlineData(0xD800)]
    [InlineData(0xDFFF)]
    [InlineData(0xFFFE)]
    [InlineData(0xFFFF)]
    public async Task Create_UnsendablePackage_IsRefusedBeforeAnyRequest(int codeUnit)
    {
        var package = codeUnit == 0 ? string.Empty : "pack" + (char)codeUnit + "age";

        await AssertRefusedBeforeAnyRequestAsync(
            ProviderHarness.Create(package: package),
            PanelRefusalReason.PackageUnknown);
    }

    /// <summary>A client without a usable e-mail address is refused, because the plugin does not invent one.</summary>
    /// <param name="email">The client's address.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("not-an-address")]
    [InlineData("own er@example.test")]
    [InlineData("owner@example.test\n")]
    [InlineData("ow--ner@example.test")]
    [InlineData("owner;id@example.test")]
    public async Task Create_BadEmail_IsRefusedBeforeAnyRequest(string? email)
    {
        await AssertRefusedBeforeAnyRequestAsync(ProviderHarness.Create(email: email), PanelRefusalReason.Other);
    }
}
