using System.Net;
using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Http;
using Innovayse.Hostpanel.Plugins.CyberPanel.Domain;
using Innovayse.Hostpanel.Plugins.CyberPanel.Domain.Enums;
using Innovayse.Hostpanel.Plugins.CyberPanel.Domain.Exceptions;
using Innovayse.Hostpanel.Plugins.CyberPanel.Infrastructure;
using Innovayse.Hostpanel.Plugins.CyberPanel.Infrastructure.Configuration;
using Innovayse.Hostpanel.Plugins.CyberPanel.Tests.Support;
using Microsoft.Extensions.Time.Testing;

namespace Innovayse.Hostpanel.Plugins.CyberPanel.Tests.Infrastructure;

/// <summary>
/// The client against the fake panel: what it sends, how it reads the answers, and what a failure reveals and how it is
/// classified.
/// </summary>
public sealed class CyberPanelApiClientTests
{
    /// <summary>The fake panel the client talks to.</summary>
    private readonly FakeCyberPanel _panel = new();

    /// <summary>The clock the client's body deadline runs on; a test moves it to make the deadline pass.</summary>
    private readonly FakeTimeProvider _clock = new();

    /// <summary>Collects the log lines the client writes.</summary>
    private readonly RecordingLogger<CyberPanelApiClient> _logs = new();

    /// <summary>Builds a client for the fake panel.</summary>
    /// <param name="secret">The password to sign with; the fake accepts <see cref="FakeCyberPanel.AdminSecret"/>.
    /// </param>
    /// <param name="handler">The handler the client talks to, or <see langword="null"/> for the fake panel.</param>
    /// <returns>The client.</returns>
    private CyberPanelApiClient Client(string secret = FakeCyberPanel.AdminSecret, HttpMessageHandler? handler = null)
    {
        var endpoint = CyberPanelEndpoint.TryCreate(ProviderHarness.Server(secret))
            ?? throw new InvalidOperationException("The sample server must give an endpoint.");
        var http = new HttpClient(handler ?? _panel, disposeHandler: false);
        return new CyberPanelApiClient(http, endpoint, new PluginHttp(_clock), _logs);
    }

    /// <summary>Builds the sample website the create tests send.</summary>
    /// <returns>The website.</returns>
    private static CyberPanelNewSite NewSite()
    {
        return new CyberPanelNewSite(
            "acme01",
            ProviderHarness.SamplePassword,
            "owner@example.test",
            "example.test",
            "starter");
    }

    /// <summary>Lists the websites on a new client, with a token that is never cancelled.</summary>
    /// <returns>The task of the call.</returns>
    private Task ListWebsitesCall()
    {
        return Client().ListWebsitesAsync(CancellationToken.None);
    }

    /// <summary>Tests the connection on a new client, with a token that is never cancelled.</summary>
    /// <returns>The task of the call.</returns>
    private Task VerifyCall()
    {
        return Client().VerifyConnectionAsync(CancellationToken.None);
    }

    /// <summary>Runs a call that must fail and checks the kind of the failure.</summary>
    /// <param name="kind">The kind the failure must have.</param>
    /// <param name="call">The call.</param>
    /// <returns>The failure, so the test can look at its message.</returns>
    private static async Task<CyberPanelApiException> FailsAsync(CyberPanelFailureKind kind, Func<Task> call)
    {
        var thrown = await Assert.ThrowsAsync<CyberPanelApiException>(call);
        Assert.Equal(kind, thrown.Kind);
        return thrown;
    }

    /// <summary>
    /// Every command is a POST of a JSON body to <c>/api/{command}</c> with the credentials in the body only.
    /// </summary>
    [Fact]
    public async Task Command_IsAPostWithTheCredentialsInTheBodyOnly()
    {
        await Client().VerifyConnectionAsync(CancellationToken.None);
        await Client().ListPackagesAsync(CancellationToken.None);
        await Client().ListWebsitesAsync(CancellationToken.None);

        Assert.Equal(3, _panel.Requests.Count);
        Assert.All(
            _panel.Requests,
            request =>
            {
                Assert.Equal(HttpMethod.Post, request.Method);
                Assert.Equal("https", request.Scheme);
                Assert.Equal("cp.example.test", request.Host);
                Assert.Equal(8090, request.Port);
                Assert.Equal("https://cp.example.test:8090/api/" + request.Command, request.Address);
                Assert.DoesNotContain(FakeCyberPanel.AdminSecret, request.Address, StringComparison.Ordinal);
                Assert.False(request.HasAuthorizationHeader);
            });
        Assert.Equal(FakeCyberPanel.AdminSecret, _panel.Requests[0].Body["adminPass"]);
        Assert.Equal("admin", _panel.Requests[0].Body["adminUser"]);
    }

    /// <summary>The website list command is signed with the member names that command reads.</summary>
    [Fact]
    public async Task ListWebsites_SignsWithTheLoginMembers()
    {
        await Client().ListWebsitesAsync(CancellationToken.None);

        var body = Assert.Single(_panel.Requests).Body;
        Assert.Equal("admin", body["username"]);
        Assert.Equal(FakeCyberPanel.AdminSecret, body["password"]);
        Assert.DoesNotContain("adminUser", body.Keys);
    }

    /// <summary>The version command is signed with the member names that command reads and joins release and build.</summary>
    [Fact]
    public async Task ReadVersion_SignsWithTheLoginMembersAndJoinsReleaseAndBuild()
    {
        var version = await Client().ReadVersionAsync(CancellationToken.None);

        Assert.Equal("2.3.5", version);
        var body = Assert.Single(_panel.Requests).Body;
        Assert.Equal("cyberPanelVersion", Assert.Single(_panel.Requests).Command);
        Assert.Equal("admin", body["username"]);
        Assert.Equal(FakeCyberPanel.AdminSecret, body["password"]);
        Assert.DoesNotContain("adminUser", body.Keys);
    }

    /// <summary>A panel that refuses the version command for a reason other than the credentials reports no version.</summary>
    [Fact]
    public async Task ReadVersion_PanelRefuses_IsNull()
    {
        _panel.RefuseWith["cyberPanelVersion"] = "Version information is not available.";

        Assert.Null(await Client().ReadVersionAsync(CancellationToken.None));
    }

    /// <summary>A panel that says the credentials are not accepted on the version command is not a usable panel.</summary>
    [Fact]
    public async Task ReadVersion_CredentialsRejected_Throws()
    {
        await FailsAsync(CyberPanelFailureKind.CredentialsRejected, () => Client("wrong-password").ReadVersionAsync(CancellationToken.None));
    }

    /// <summary>The user lookup names the user in the same member the website list reads the API user from.</summary>
    [Fact]
    public async Task FindUser_NamesTheUserInTheUsernameMember()
    {
        await Client().FindUserAsync("acme01", CancellationToken.None);

        Assert.Equal("acme01", Assert.Single(_panel.Requests).Body["username"]);
    }

    /// <summary>Disposing the client disposes the HTTP client the host's transport created.</summary>
    [Fact]
    public async Task Dispose_DisposesTheHttpClient()
    {
        var http = new HttpClient(_panel, disposeHandler: false);
        var endpoint = CyberPanelEndpoint.TryCreate(ProviderHarness.Server())!;
        var client = new CyberPanelApiClient(http, endpoint, new PluginHttp(_clock), _logs);

        client.Dispose();

        await Assert.ThrowsAsync<ObjectDisposedException>(
            () => http.GetAsync("https://cp.example.test:8090/", CancellationToken.None));
    }

    /// <summary>The connection test passes for the right credentials.</summary>
    [Fact]
    public async Task VerifyConnection_RightCredentials_Completes()
    {
        await Client().VerifyConnectionAsync(CancellationToken.None);

        Assert.Equal(1, _panel.CountOf("verifyConn"));
    }

    /// <summary>
    /// A wrong password is rejected, whether the panel says it with HTTP 401 or with a status member of 0.
    /// </summary>
    [Fact]
    public async Task VerifyConnection_WrongCredentials_AreRejected()
    {
        await FailsAsync(
            CyberPanelFailureKind.CredentialsRejected,
            () => Client("wrong-password").VerifyConnectionAsync(CancellationToken.None));

        _panel.ForcedBody = """{"verifyConn":0,"error_message":"Administrator not found."}""";
        await FailsAsync(
            CyberPanelFailureKind.CredentialsRejected,
            () => Client().VerifyConnectionAsync(CancellationToken.None));
    }

    /// <summary>
    /// The panel answers a user it does not know with HTTP 404 and invalid input with HTTP 400, both with a JSON body
    /// whose status member is 0; the body is read, so both are credentials the panel does not accept.
    /// </summary>
    /// <param name="status">The status the panel answers.</param>
    [Theory]
    [InlineData(HttpStatusCode.BadRequest)]
    [InlineData(HttpStatusCode.NotFound)]
    public async Task VerifyConnection_PanelsOwnAuthenticationStatusesWithABody_AreRejected(HttpStatusCode status)
    {
        _panel.ForcedStatus = status;
        _panel.ForcedBody = """{"verifyConn":0,"error_message":"Administrator not found."}""";

        await FailsAsync(
            CyberPanelFailureKind.CredentialsRejected,
            () => Client().VerifyConnectionAsync(CancellationToken.None));
    }

    /// <summary>
    /// An answer that is not the connection test of the panel is an unknown outcome, not a wrong password.
    /// </summary>
    [Fact]
    public async Task VerifyConnection_ForeignAnswer_IsMalformed()
    {
        _panel.ForcedBody = """{"hello":"world"}""";

        await FailsAsync(CyberPanelFailureKind.MalformedAnswer, VerifyCall);
    }

    /// <summary>The website list is read with the package of each website.</summary>
    [Fact]
    public async Task ListWebsites_ReadsTheDomainsAndPackages()
    {
        _panel.AddAccount("acme01", "example.test", "business");
        _panel.AddAccount("shop02", "shop.example.test");

        var result = await Client().ListWebsitesAsync(CancellationToken.None);

        Assert.Equal(CyberPanelOutcome.Accepted, result.Outcome);
        Assert.Equal(
            new[]
            {
                new CyberPanelWebsite("example.test", "business"),
                new CyberPanelWebsite("shop.example.test", "starter"),
            },
            result.Value.ToArray());
    }

    /// <summary>
    /// A list answer that holds no website list, a null list or a null entry, or a website without a domain, is not
    /// the panel's list.
    /// </summary>
    /// <param name="body">The body the panel answers.</param>
    [Theory]
    [InlineData("""{"fetchStatus":1,"error_message":"None"}""")]
    [InlineData("""{"fetchStatus":1,"data":"[{\"package\":\"starter\"}]"}""")]
    [InlineData("""{"fetchStatus":1,"data":"not json"}""")]
    [InlineData("""{"fetchStatus":1,"data":"null"}""")]
    [InlineData("""{"fetchStatus":1,"data":"[null]"}""")]
    public async Task ListWebsites_MalformedList_IsMalformed(string body)
    {
        _panel.ForcedBody = body;

        await FailsAsync(CyberPanelFailureKind.MalformedAnswer, ListWebsitesCall);
    }

    /// <summary>The package list is the names the panel gives.</summary>
    [Fact]
    public async Task ListPackages_ReadsTheNames()
    {
        var result = await Client().ListPackagesAsync(CancellationToken.None);

        Assert.Equal(CyberPanelOutcome.Accepted, result.Outcome);
        Assert.Equal(new[] { "starter", "business" }, result.Value.ToArray());
    }

    /// <summary>A refused package list is a classified refusal.</summary>
    [Fact]
    public async Task ListPackages_Refused_IsAClassifiedRefusal()
    {
        _panel.RefuseWith["listPackage"] = "You are not authorized to access this resource.";

        var result = await Client().ListPackagesAsync(CancellationToken.None);

        Assert.Equal(PanelRefusalReason.AccessDenied, result.Refusal);
    }

    /// <summary>A user that exists is read with its administrator flag, and one that does not is nothing.</summary>
    [Fact]
    public async Task FindUser_ReadsTheUserOrNothing()
    {
        _panel.AddUser("acme01");

        Assert.Equal(new CyberPanelUser(false), await Client().FindUserAsync("acme01", CancellationToken.None));
        Assert.Equal(new CyberPanelUser(true), await Client().FindUserAsync("admin", CancellationToken.None));
        Assert.Null(await Client().FindUserAsync("ghost01", CancellationToken.None));
    }

    /// <summary>A user lookup that answers neither a user nor "none" leaves the outcome unknown.</summary>
    /// <param name="body">The body the panel answers.</param>
    [Theory]
    [InlineData("""{"status":0,"error_message":"Something else went wrong"}""")]
    [InlineData("""{"hello":"world"}""")]
    public async Task FindUser_NeitherUserNorNone_IsAnUnrecognisedRefusal(string body)
    {
        _panel.ForcedBody = body;

        await FailsAsync(
            CyberPanelFailureKind.UnrecognisedRefusal,
            () => Client().FindUserAsync("acme01", CancellationToken.None));
    }

    /// <summary>A user lookup that does not say what the user is leaves the outcome unknown.</summary>
    [Fact]
    public async Task FindUser_AnswerWithoutTheAdministratorFlag_IsMalformed()
    {
        _panel.ForcedBody = """{"status":1,"error_message":"None"}""";

        await FailsAsync(
            CyberPanelFailureKind.MalformedAnswer,
            () => Client().FindUserAsync("acme01", CancellationToken.None));
    }

    /// <summary>The create command carries the owner, the password, the domain, the address and the package.</summary>
    [Fact]
    public async Task CreateWebsite_SendsTheMembersTheCommandReads()
    {
        var result = await Client().CreateWebsiteAsync(
            NewSite(),
            CancellationToken.None);

        Assert.Equal(CyberPanelOutcome.Accepted, result.Outcome);
        var body = Assert.Single(_panel.Requests).Body;
        Assert.Equal("acme01", body["websiteOwner"]);
        Assert.Equal(ProviderHarness.SamplePassword, body["ownerPassword"]);
        Assert.Equal("example.test", body["domainName"]);
        Assert.Equal("owner@example.test", body["ownerEmail"]);
        Assert.Equal("starter", body["packageName"]);
    }

    /// <summary>The suspension command states the wanted state in the words the panel reads.</summary>
    [Fact]
    public async Task SetWebsiteSuspended_SendsTheWantedState()
    {
        _panel.AddAccount("acme01");

        await Client().SetWebsiteSuspendedAsync("example.test", true, CancellationToken.None);
        Assert.Equal("Suspend", _panel.Requests[0].Body["state"]);
        Assert.True(_panel.FindSite("example.test")?.Suspended);

        await Client().SetWebsiteSuspendedAsync("example.test", false, CancellationToken.None);
        Assert.Equal("Un-Suspend", _panel.Requests[1].Body["state"]);
        Assert.False(_panel.FindSite("example.test")?.Suspended);
    }

    /// <summary>The refusals the plugin knows come back as their reasons, whatever the command.</summary>
    /// <param name="sentence">The sentence the panel answers.</param>
    /// <param name="expected">The reason the plugin gives.</param>
    [Theory]
    [InlineData("You've reached maximum websites limit as a reseller.", PanelRefusalReason.LimitReached)]
    [InlineData("Invalid domain.", PanelRefusalReason.DomainInvalid)]
    [InlineData("You are not authorized to access this resource.", PanelRefusalReason.AccessDenied)]
    [InlineData("Package matching query does not exist.", PanelRefusalReason.PackageUnknown)]
    public async Task Command_KnownRefusal_IsClassified(string sentence, PanelRefusalReason expected)
    {
        _panel.RefuseWith["createWebsite"] = sentence;

        var result = await Client().CreateWebsiteAsync(
            NewSite(),
            CancellationToken.None);

        Assert.Equal(expected, result.Refusal);
    }

    /// <summary>
    /// A package name that is itself a known sentence cannot decide the reason when the panel echoes it, so the refusal
    /// is not recognised and throws.
    /// </summary>
    [Fact]
    public async Task Command_RefusalThatEchoesTheCaller_IsNotClassifiedByTheEcho()
    {
        _panel.AddAccount("acme01");
        _panel.RefuseWith["changePackageAPI"] = "Failed for package Invalid domain";

        await FailsAsync(
            CyberPanelFailureKind.UnrecognisedRefusal,
            () => Client().ChangePackageAsync("example.test", "Invalid domain", CancellationToken.None));
    }

    /// <summary>
    /// A refusal the plugin does not recognise throws, so the host retries instead of acting on a guess.
    /// </summary>
    [Fact]
    public async Task Command_UnknownRefusal_IsAnUnrecognisedRefusalWithoutThePanelText()
    {
        _panel.RefuseWith["changeUserPassAPI"] = "Internal server error: the disk is full";

        var failure = await FailsAsync(
            CyberPanelFailureKind.UnrecognisedRefusal,
            () => Client().ChangePasswordAsync("acme01", "Fresh-pass-6071", CancellationToken.None));

        Assert.DoesNotContain("disk", failure.Message, StringComparison.Ordinal);
    }

    /// <summary>A sentence that says the credentials are not accepted throws the rejection for any command.</summary>
    [Fact]
    public async Task Command_WrongCredentials_AreRejected()
    {
        const CyberPanelFailureKind kind = CyberPanelFailureKind.CredentialsRejected;

        await FailsAsync(kind, () => Client("wrong-password").ListWebsitesAsync(CancellationToken.None));
        await FailsAsync(kind, () => Client("wrong-password").ListPackagesAsync(CancellationToken.None));
        await FailsAsync(kind, () => Client("wrong-password").FindUserAsync("acme01", CancellationToken.None));
        await FailsAsync(kind, () => Client("wrong-password").DeleteUserAsync("acme01", CancellationToken.None));
    }

    /// <summary>HTTP 401 is the panel's own answer for credentials it does not accept.</summary>
    [Fact]
    public async Task Command_Http401_IsCredentialsRejected()
    {
        _panel.ForcedStatus = HttpStatusCode.Unauthorized;

        await FailsAsync(CyberPanelFailureKind.CredentialsRejected, ListWebsitesCall);
    }

    /// <summary>
    /// HTTP 403 is not the panel's answer for a credential, so it comes from something in front of the panel: it is
    /// access denied, never rejected credentials, and the connection test must not blame the saved password.
    /// </summary>
    [Fact]
    public async Task Command_Http403_IsAccessDeniedAndNotCredentialsRejected()
    {
        _panel.ForcedStatus = HttpStatusCode.Forbidden;
        _panel.ForcedBody = """{"verifyConn":0,"error_message":"Could not authorize access to API."}""";

        await FailsAsync(CyberPanelFailureKind.AccessDenied, ListWebsitesCall);
        await FailsAsync(CyberPanelFailureKind.AccessDenied, VerifyCall);
    }

    /// <summary>A website deletion the panel reports as still running is a running result, not a failure.</summary>
    [Fact]
    public async Task DeleteWebsite_StillRunning_IsRunning()
    {
        _panel.AddAccount("acme01");
        _panel.PendingWebsiteDeletionAnswers = 1;

        var result = await Client().DeleteWebsiteAsync("example.test", CancellationToken.None);

        Assert.Equal(CyberPanelOutcome.Running, result.Outcome);
        Assert.NotNull(_panel.FindSite("example.test"));
    }

    /// <summary>A command that is not known to run in the background, answered as running, is an unknown outcome.</summary>
    [Fact]
    public async Task NonDeletionCommand_StillRunning_IsStillRunning()
    {
        _panel.ForcedBody = """{"changePackage":2,"error_message":"working"}""";

        await FailsAsync(
            CyberPanelFailureKind.StillRunning,
            () => Client().ChangePackageAsync("example.test", "business", CancellationToken.None));
    }

    /// <summary>A user deletion answered as running is an unknown outcome, because only website deletions are known to run.</summary>
    [Fact]
    public async Task DeleteUser_StillRunning_IsStillRunning()
    {
        _panel.ForcedBody = """{"status":1,"deleteStatus":2,"error_message":"None"}""";

        await FailsAsync(
            CyberPanelFailureKind.StillRunning,
            () => Client().DeleteUserAsync("acme01", CancellationToken.None));
    }

    /// <summary>A server error is an unexpected status.</summary>
    /// <param name="status">The status the panel answers.</param>
    [Theory]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.BadGateway)]
    public async Task Command_ServerError_IsAnUnexpectedStatus(HttpStatusCode status)
    {
        _panel.ForcedStatus = status;

        await FailsAsync(CyberPanelFailureKind.UnexpectedStatus, ListWebsitesCall);
    }

    /// <summary>A page that is not JSON is a malformed answer, whatever the status that carries it.</summary>
    /// <param name="status">The status the panel answers.</param>
    [Theory]
    [InlineData(HttpStatusCode.OK)]
    [InlineData(HttpStatusCode.NotFound)]
    public async Task Command_ForeignPage_IsMalformed(HttpStatusCode status)
    {
        _panel.ForcedStatus = status;
        _panel.ForcedBody = "<html>login</html>";

        await FailsAsync(CyberPanelFailureKind.MalformedAnswer, ListWebsitesCall);
    }

    /// <summary>
    /// A server error or a page that is not JSON throws a message that holds nothing of the exchange.
    /// </summary>
    /// <param name="status">The status the panel answers.</param>
    /// <param name="body">The body the panel answers.</param>
    [Theory]
    [InlineData(HttpStatusCode.InternalServerError, "trace acme01 panel-admin-pass-4821")]
    [InlineData(HttpStatusCode.BadGateway, "")]
    [InlineData(HttpStatusCode.OK, "<html>panel-admin-pass-4821 acme01</html>")]
    [InlineData(HttpStatusCode.NotFound, "<html>acme01</html>")]
    public async Task Command_ServerErrorOrForeignPage_ThrowsWithoutSecrets(HttpStatusCode status, string body)
    {
        _panel.ForcedStatus = status;
        _panel.ForcedBody = body;

        var failure = await Assert.ThrowsAsync<CyberPanelApiException>(
            () => Client().ChangePasswordAsync("acme01", "Fresh-pass-6071", CancellationToken.None));

        var forbiddenTexts = new[]
        {
            FakeCyberPanel.AdminSecret,
            "Fresh-pass-6071",
            "acme01",
            "cp.example.test",
            "trace",
        };
        foreach (var forbidden in forbiddenTexts)
        {
            Assert.DoesNotContain(forbidden, failure.Message, StringComparison.Ordinal);
        }
    }

    /// <summary>
    /// An answer that declares a length over the limit is refused before a single byte of it is read: the body here
    /// would never deliver one, so reading it would hang the test.
    /// </summary>
    [Fact]
    public async Task Command_DeclaredLengthOverTheLimit_IsRefusedBeforeAnyRead()
    {
        var body = new ScriptedBodyStream(0, stallAtEnd: true);
        _panel.ForcedStream = body;
        _panel.ForcedContentLength = CyberPanelChannel.MaxResponseBytes + 1;

        await FailsAsync(CyberPanelFailureKind.ResponseTooLarge, ListWebsitesCall);

        Assert.Equal(0, body.Reads);
    }

    /// <summary>
    /// An answer that declares no length but delivers more than the limit is refused while it is read, instead of being
    /// held in memory.
    /// </summary>
    [Fact]
    public async Task Command_StreamedAnswerOverTheLimit_IsTooLarge()
    {
        _panel.ForcedStream = new ScriptedBodyStream(CyberPanelChannel.MaxResponseBytes + 1, stallAtEnd: false);

        await FailsAsync(CyberPanelFailureKind.ResponseTooLarge, ListWebsitesCall);
    }

    /// <summary>
    /// An answer of exactly the limit is read in full, so it fails only because it is not JSON, not because of its
    /// size.
    /// </summary>
    [Fact]
    public async Task Command_StreamedAnswerAtTheLimit_IsReadInFull()
    {
        _panel.ForcedStream = new ScriptedBodyStream(CyberPanelChannel.MaxResponseBytes, stallAtEnd: false);

        await FailsAsync(CyberPanelFailureKind.MalformedAnswer, ListWebsitesCall);
    }

    /// <summary>
    /// A body that stops arriving is cut off when the body deadline passes, and the failure is a timed-out one, not a
    /// bare cancellation.
    /// </summary>
    [Fact]
    public async Task Command_BodyThatStopsArriving_TimesOutWhenTheDeadlinePasses()
    {
        var body = new ScriptedBodyStream(0, stallAtEnd: true);
        _panel.ForcedStream = body;
        var call = Client().ListWebsitesAsync(CancellationToken.None);
        await body.Stalled;

        _clock.Advance(CyberPanelChannel.BodyTimeout + TimeSpan.FromSeconds(1));

        await FailsAsync(CyberPanelFailureKind.TimedOut, () => call);
    }

    /// <summary>
    /// The body deadline does not fire early: a body that is still arriving just before it is not cut off, so the call
    /// is still waiting.
    /// </summary>
    [Fact]
    public async Task Command_BodyBeforeTheDeadline_KeepsWaiting()
    {
        var body = new ScriptedBodyStream(0, stallAtEnd: true);
        _panel.ForcedStream = body;
        var call = Client().ListWebsitesAsync(CancellationToken.None);
        await body.Stalled;

        _clock.Advance(CyberPanelChannel.BodyTimeout - TimeSpan.FromSeconds(1));

        Assert.False(call.IsCompleted);
        _clock.Advance(TimeSpan.FromSeconds(2));
        await FailsAsync(CyberPanelFailureKind.TimedOut, () => call);
    }

    /// <summary>
    /// A caller that cancels while the body is stalled gets the cancellation back, not a timed-out failure: the
    /// deadline is only blamed when it is the deadline that fired.
    /// </summary>
    [Fact]
    public async Task Command_CallerCancelsWhileTheBodyStalls_PassesTheCancellationOn()
    {
        using var cancel = new CancellationTokenSource();
        var body = new ScriptedBodyStream(0, stallAtEnd: true);
        _panel.ForcedStream = body;
        var call = Client().ListWebsitesAsync(cancel.Token);
        await body.Stalled;

        await cancel.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => call);
    }

    /// <summary>A cancelled token stops the call and passes the cancellation on.</summary>
    [Fact]
    public async Task Command_Cancelled_PassesTheCancellationOn()
    {
        using var source = new CancellationTokenSource();
        await source.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Client().ListWebsitesAsync(source.Token));
        Assert.Empty(_panel.Requests);
    }

    /// <summary>
    /// A panel that cannot be reached surfaces as a transport failure with no inner exception, because the outcome is
    /// unknown and the transport's own text can name the address. Only the command and the kind of fault are logged.
    /// </summary>
    [Fact]
    public async Task Command_PanelOffline_IsTransportFailedWithoutTheFault()
    {
        var failure = await FailsAsync(
            CyberPanelFailureKind.TransportFailed,
            () => Client(handler: new UnreachablePanel()).ListWebsitesAsync(CancellationToken.None));

        Assert.Null(failure.InnerException);
        Assert.DoesNotContain("cp.example.test", failure.Message, StringComparison.Ordinal);
        var line = Assert.Single(_logs.Lines);
        Assert.Contains(nameof(PluginHttpFault.Transport), line, StringComparison.Ordinal);
        Assert.DoesNotContain("cp.example.test", line, StringComparison.Ordinal);
    }

    /// <summary>
    /// A panel that does not send its headers in time, when the caller has not cancelled, is a timed-out failure with
    /// no status and no inner exception, not a bare cancellation. Only the command and the kind of fault are logged.
    /// </summary>
    [Fact]
    public async Task Command_HeadersThatNeverArrive_TimeOutWithoutTheFault()
    {
        _panel.HeaderTimeout = true;

        var failure = await FailsAsync(CyberPanelFailureKind.TimedOut, ListWebsitesCall);

        Assert.Contains("HTTP status none", failure.Message, StringComparison.Ordinal);
        Assert.Null(failure.InnerException);
        Assert.DoesNotContain("fake panel", failure.Message, StringComparison.OrdinalIgnoreCase);
        var line = Assert.Single(_logs.Lines);
        Assert.Contains(nameof(PluginHttpFault.TimedOut), line, StringComparison.Ordinal);
        Assert.DoesNotContain("fake panel", line, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// A connection that breaks in the middle of the body is a transport failure too, not a raw
    /// <see cref="IOException"/>.
    /// </summary>
    [Fact]
    public async Task Command_ConnectionBreaksInTheMiddleOfTheBody_IsTransportFailed()
    {
        _panel.ForcedStream = new ScriptedBodyStream(10, stallAtEnd: false, breakAtEnd: true);

        var failure = await FailsAsync(CyberPanelFailureKind.TransportFailed, ListWebsitesCall);

        Assert.Null(failure.InnerException);
        var line = Assert.Single(_logs.Lines);
        Assert.Contains(nameof(PluginHttpFault.Transport), line, StringComparison.Ordinal);
        Assert.DoesNotContain("reset by the peer", line, StringComparison.Ordinal);
    }

    /// <summary>
    /// An answer that comes from another host, as after a redirect, is refused before its body is read, whatever status
    /// it carries.
    /// </summary>
    /// <param name="address">The address the answer claims to come from.</param>
    [Theory]
    [InlineData("https://other.example.test:8090/api/fetchAccountsFromRemoteServer")]
    [InlineData("https://cp.example.test:8091/api/fetchAccountsFromRemoteServer")]
    [InlineData("http://cp.example.test:8090/api/fetchAccountsFromRemoteServer")]
    public async Task Command_AnswerFromAnotherAddress_IsUnexpectedHostWithoutReadingTheBody(string address)
    {
        var body = new ScriptedBodyStream(0, stallAtEnd: true);
        _panel.ForcedStream = body;
        _panel.AnswerFromAddress = new Uri(address);

        await FailsAsync(CyberPanelFailureKind.UnexpectedHost, ListWebsitesCall);

        Assert.Equal(0, body.Reads);
    }

    /// <summary>
    /// The host check comes before every decision on the status: a 401 from another host says nothing about the saved
    /// credentials.
    /// </summary>
    [Fact]
    public async Task Command_Http401FromAnotherAddress_IsUnexpectedHostNotCredentialsRejected()
    {
        _panel.ForcedStatus = HttpStatusCode.Unauthorized;
        _panel.AnswerFromAddress = new Uri("https://other.example.test:8090/api/verifyConn");

        await FailsAsync(CyberPanelFailureKind.UnexpectedHost, VerifyCall);
    }

    /// <summary>An answer that names no request cannot be tied to the panel, so it is refused.</summary>
    [Fact]
    public async Task Command_AnswerWithNoRequest_IsUnexpectedHost()
    {
        _panel.OmitAnsweredRequest = true;

        await FailsAsync(CyberPanelFailureKind.UnexpectedHost, ListWebsitesCall);
    }

    /// <summary>The same host written in another case is the same address.</summary>
    [Fact]
    public async Task Command_AnswerFromTheSameAddressInAnotherCase_IsRead()
    {
        _panel.AnswerFromAddress = new Uri("https://CP.example.test:8090/other/path");

        var result = await Client().ListPackagesAsync(CancellationToken.None);

        Assert.Equal(CyberPanelOutcome.Accepted, result.Outcome);
    }
}
