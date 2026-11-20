using System.Net;
using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Provisioning;
using Innovayse.Hostpanel.Plugins.CyberPanel.Domain.Enums;
using Innovayse.Hostpanel.Plugins.CyberPanel.Infrastructure;
using Innovayse.Hostpanel.Plugins.CyberPanel.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.CyberPanel.Tests.Application;

/// <summary>
/// The connection test: it answers for every kind of server instead of throwing, and says why in the host's terms. The
/// answer is decided by the kind of the failure, so each kind has a case here.
/// </summary>
public sealed class CyberPanelConnectionTests
{
    /// <summary>Gets the harness the test runs on.</summary>
    private ProviderHarness Harness { get; } = new();

    /// <summary>Tests the connection of a server.</summary>
    /// <param name="server">The server.</param>
    /// <returns>The result.</returns>
    private Task<PanelConnectionTestResult> TestAsync(PanelServerConnection server)
    {
        return Harness.Provider.TestConnectionAsync(new PanelTestConnectionContext(server), CancellationToken.None);
    }

    /// <summary>
    /// A panel that accepts the credentials is connected, and its version and the number of its websites are reported.
    /// </summary>
    [Fact]
    public async Task TestConnection_AcceptedCredentials_ConnectsWithTheVersionAndTheWebsiteCount()
    {
        Harness.Panel.AddAccount("acme01", "example.test");
        Harness.Panel.AddAccount("shop02", "shop.example.test");

        var result = await TestAsync(ProviderHarness.Server());

        Assert.Equal(PanelConnectionOutcome.Connected, result.Outcome);
        Assert.Equal(2, result.AccountCount);
        Assert.Equal("2.3.5", result.Version);
        Assert.All(
            Harness.Panel.Requests,
            request => Assert.True(
                request.Command is "verifyConn" or "cyberPanelVersion" or "fetchAccountsFromRemoteServer"));
    }

    /// <summary>A panel that does not give its version is still connected, and the version is left out.</summary>
    [Fact]
    public async Task TestConnection_PanelGivesNoVersion_ConnectsWithoutIt()
    {
        Harness.Panel.RefuseWith["cyberPanelVersion"] = "Version information is not available.";
        Harness.Panel.AddAccount("acme01", "example.test");

        var result = await TestAsync(ProviderHarness.Server());

        Assert.Equal(PanelConnectionOutcome.Connected, result.Outcome);
        Assert.Null(result.Version);
        Assert.Equal(1, result.AccountCount);
    }

    /// <summary>A server without a user or a password is not configured, and nothing is sent.</summary>
    /// <param name="secret">The saved password.</param>
    /// <param name="username">The saved user.</param>
    [Theory]
    [InlineData(null, "admin")]
    [InlineData("secret-value-1", null)]
    [InlineData("", "admin")]
    public async Task TestConnection_MissingCredentials_IsNotConfigured(string? secret, string? username)
    {
        var result = await TestAsync(ProviderHarness.Server(secret, username));

        Assert.Equal(PanelConnectionOutcome.NotConfigured, result.Outcome);
        Assert.Empty(Harness.Panel.Requests);
        Assert.Equal(0, Harness.Transport.ClientsCreated);
    }

    /// <summary>A wrong password is an authentication failure.</summary>
    [Fact]
    public async Task TestConnection_WrongPassword_IsAuthenticationFailed()
    {
        var result = await TestAsync(ProviderHarness.Server(secret: "wrong-password"));

        Assert.Equal(PanelConnectionOutcome.AuthenticationFailed, result.Outcome);
        Assert.Null(result.Version);
        Assert.Null(result.AccountCount);
    }

    /// <summary>
    /// HTTP 401 is the panel's own answer for credentials it does not accept: an authentication failure.
    /// </summary>
    [Fact]
    public async Task TestConnection_Http401_IsAuthenticationFailed()
    {
        Harness.Panel.ForcedStatus = HttpStatusCode.Unauthorized;

        var result = await TestAsync(ProviderHarness.Server());

        Assert.Equal(PanelConnectionOutcome.AuthenticationFailed, result.Outcome);
    }

    /// <summary>
    /// HTTP 403 does not come from the panel's API: something in front of it refused the request, which says nothing
    /// about the saved credentials, so the panel counts as unreachable and the password is not blamed.
    /// </summary>
    [Fact]
    public async Task TestConnection_Http403_IsUnreachableAndNotAnAuthenticationFailure()
    {
        Harness.Panel.ForcedStatus = HttpStatusCode.Forbidden;

        var result = await TestAsync(ProviderHarness.Server());

        Assert.Equal(PanelConnectionOutcome.Unreachable, result.Outcome);
    }

    /// <summary>Credentials that connect but may not list the websites are an authentication failure too.</summary>
    [Fact]
    public async Task TestConnection_ListingDenied_IsAuthenticationFailed()
    {
        Harness.Panel.RefuseWith["fetchAccountsFromRemoteServer"] = "You are not authorized to access this resource.";

        var result = await TestAsync(ProviderHarness.Server());

        Assert.Equal(PanelConnectionOutcome.AuthenticationFailed, result.Outcome);
    }

    /// <summary>
    /// A refusal of the website list that is not an access denial means the panel did not answer as a CyberPanel API
    /// does: it is unreachable, and the password is not blamed.
    /// </summary>
    /// <param name="sentence">The sentence the panel refuses the list with.</param>
    [Theory]
    [InlineData("You have reached the maximum websites limit.")]
    [InlineData("Package matching query does not exist.")]
    public async Task TestConnection_ListingRefusedForAnotherReason_IsUnreachable(string sentence)
    {
        Harness.Panel.RefuseWith["fetchAccountsFromRemoteServer"] = sentence;

        var result = await TestAsync(ProviderHarness.Server());

        Assert.Equal(PanelConnectionOutcome.Unreachable, result.Outcome);
    }

    /// <summary>
    /// A listing the panel refuses with a sentence the plugin does not know, or reports as still running, is
    /// unreachable, and the log names the kind of the failure. The kind is passed by name because the enum is internal
    /// and a public test method cannot take it.
    /// </summary>
    /// <param name="body">The answer the panel gives to every command.</param>
    /// <param name="kind">The name of the failure kind the plugin logs.</param>
    [Theory]
    [InlineData(
        """{"verifyConn":1,"fetchStatus":0,"error_message":"The disk is on fire."}""",
        nameof(CyberPanelFailureKind.UnrecognisedRefusal))]
    [InlineData("""{"verifyConn":1,"fetchStatus":2}""", nameof(CyberPanelFailureKind.StillRunning))]
    public async Task TestConnection_ListingNotFinalised_IsUnreachableAndLogsTheKind(string body, string kind)
    {
        Harness.Panel.ForcedBody = body;

        var result = await TestAsync(ProviderHarness.Server());

        Assert.Equal(PanelConnectionOutcome.Unreachable, result.Outcome);
        Assert.Contains(Harness.Log.Lines, line => line.Contains(kind, StringComparison.Ordinal));
    }

    /// <summary>A panel that answers a server error or a page that is not its API is unreachable.</summary>
    /// <param name="status">The status the panel answers.</param>
    /// <param name="body">The body the panel answers.</param>
    [Theory]
    [InlineData(HttpStatusCode.InternalServerError, "trace panel-admin-pass-4821")]
    [InlineData(HttpStatusCode.BadGateway, "")]
    [InlineData(HttpStatusCode.OK, "<html>login</html>")]
    [InlineData(HttpStatusCode.OK, """{"hello":"world"}""")]
    public async Task TestConnection_ServerErrorOrForeignAnswer_IsUnreachable(HttpStatusCode status, string body)
    {
        Harness.Panel.ForcedStatus = status;
        Harness.Panel.ForcedBody = body;

        var result = await TestAsync(ProviderHarness.Server());

        Assert.Equal(PanelConnectionOutcome.Unreachable, result.Outcome);
        Assert.DoesNotContain(
            Harness.Log.Lines,
            line => line.Contains(FakeCyberPanel.AdminSecret, StringComparison.Ordinal));
    }

    /// <summary>
    /// A website list that is a null, or holds a null entry, after a connection test that passed is not the panel's
    /// list and the panel is unreachable.
    /// </summary>
    /// <param name="list">The text the panel writes into the data member.</param>
    [Theory]
    [InlineData("null")]
    [InlineData("[null]")]
    public async Task TestConnection_NullInTheWebsiteList_IsUnreachable(string list)
    {
        Harness.Panel.ForcedBody = $$"""{"verifyConn":1,"fetchStatus":1,"data":"{{list}}"}""";

        var result = await TestAsync(ProviderHarness.Server());

        Assert.Equal(PanelConnectionOutcome.Unreachable, result.Outcome);
    }

    /// <summary>
    /// A connection refused by the network is unreachable, and the log keeps the kind of fault but not its text.
    /// </summary>
    [Fact]
    public async Task TestConnection_ConnectionRefused_IsUnreachable()
    {
        var provider = Harness.ProviderOver(new UnreachablePanel());

        var result = await provider.TestConnectionAsync(
            new PanelTestConnectionContext(ProviderHarness.Server()),
            CancellationToken.None);

        Assert.Equal(PanelConnectionOutcome.Unreachable, result.Outcome);
        Assert.Contains(
            Harness.Log.Lines,
            line => line.Contains(nameof(PluginHttpFault.Transport), StringComparison.Ordinal));
        Assert.DoesNotContain(
            Harness.Log.Lines,
            line => line.Contains("cp.example.test", StringComparison.Ordinal));
    }

    /// <summary>
    /// A wait the transport's own timeout cut off, which the caller did not ask for, is a timed-out failure and
    /// therefore an unreachable panel, not a cancellation.
    /// </summary>
    [Fact]
    public async Task TestConnection_HeadersThatNeverArrive_IsUnreachable()
    {
        Harness.Panel.HeaderTimeout = true;

        var result = await TestAsync(ProviderHarness.Server());

        Assert.Equal(PanelConnectionOutcome.Unreachable, result.Outcome);
    }

    /// <summary>A body that stops arriving is cut off at the deadline and the panel is unreachable.</summary>
    [Fact]
    public async Task TestConnection_BodyThatStopsArriving_IsUnreachableOnceTheDeadlinePasses()
    {
        var body = new ScriptedBodyStream(0, stallAtEnd: true);
        Harness.Panel.ForcedStream = body;
        var call = TestAsync(ProviderHarness.Server());
        await body.Stalled;

        Harness.Clock.Advance(CyberPanelChannel.BodyTimeout + TimeSpan.FromSeconds(1));

        var result = await call;
        Assert.Equal(PanelConnectionOutcome.Unreachable, result.Outcome);
    }

    /// <summary>An answer longer than the plugin reads is unreachable, and its body is never read.</summary>
    [Fact]
    public async Task TestConnection_AnswerOverTheLimit_IsUnreachable()
    {
        var body = new ScriptedBodyStream(0, stallAtEnd: true);
        Harness.Panel.ForcedStream = body;
        Harness.Panel.ForcedContentLength = CyberPanelChannel.MaxResponseBytes + 1;

        var result = await TestAsync(ProviderHarness.Server());

        Assert.Equal(PanelConnectionOutcome.Unreachable, result.Outcome);
        Assert.Equal(0, body.Reads);
    }

    /// <summary>
    /// An answer from another host is unreachable, even when it is a 401 that would otherwise blame the password.
    /// </summary>
    [Fact]
    public async Task TestConnection_AnswerFromAnotherHost_IsUnreachable()
    {
        Harness.Panel.ForcedStatus = HttpStatusCode.Unauthorized;
        Harness.Panel.AnswerFromAddress = new Uri("https://other.example.test:8090/api/verifyConn");

        var result = await TestAsync(ProviderHarness.Server());

        Assert.Equal(PanelConnectionOutcome.Unreachable, result.Outcome);
    }

    /// <summary>
    /// A cancelled test passes the cancellation on instead of answering that the panel is unreachable.
    /// </summary>
    [Fact]
    public async Task TestConnection_Cancelled_PropagatesTheCancellation()
    {
        using var source = new CancellationTokenSource();
        await source.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => Harness.Provider.TestConnectionAsync(
                new PanelTestConnectionContext(ProviderHarness.Server()),
                source.Token));
    }

    /// <summary>The session token the panel answers the test with, and the password, are in no log line.</summary>
    [Fact]
    public async Task TestConnection_NeverLogsASecret()
    {
        await TestAsync(ProviderHarness.Server());
        await TestAsync(ProviderHarness.Server(secret: "wrong-password"));

        foreach (var line in Harness.Log.Lines)
        {
            Assert.DoesNotContain(FakeCyberPanel.ApiToken, line, StringComparison.Ordinal);
            Assert.DoesNotContain(FakeCyberPanel.AdminSecret, line, StringComparison.Ordinal);
            Assert.DoesNotContain("wrong-password", line, StringComparison.Ordinal);
        }
    }
}
