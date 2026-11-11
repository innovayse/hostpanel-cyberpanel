using System.Net;
using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Provisioning;
using Innovayse.Hostpanel.Plugins.CyberPanel.Application;
using Innovayse.Hostpanel.Plugins.CyberPanel.Tests.Support;
using Microsoft.Extensions.Configuration;

namespace Innovayse.Hostpanel.Plugins.CyberPanel.Tests.Application;

/// <summary>The connection test: it answers for every kind of server instead of throwing, and says why in the host's terms.</summary>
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

    /// <summary>A panel that accepts the credentials is connected, and the number of its websites is reported; the version is not.</summary>
    [Fact]
    public async Task TestConnection_AcceptedCredentials_ConnectsWithTheWebsiteCount()
    {
        Harness.Panel.AddAccount("acme01", "example.test");
        Harness.Panel.AddAccount("shop02", "shop.example.test");

        var result = await TestAsync(ProviderHarness.Server());

        Assert.Equal(PanelConnectionOutcome.Connected, result.Outcome);
        Assert.Equal(2, result.AccountCount);
        Assert.Null(result.Version);
        Assert.All(Harness.Panel.Requests, request => Assert.True(request.Command is "verifyConn" or "fetchAccountsFromRemoteServer"));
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

    /// <summary>Credentials that connect but may not list the websites are an authentication failure too.</summary>
    [Fact]
    public async Task TestConnection_ListingDenied_IsAuthenticationFailed()
    {
        Harness.Panel.RefuseWith["fetchAccountsFromRemoteServer"] = "You are not authorized to access this resource.";

        var result = await TestAsync(ProviderHarness.Server());

        Assert.Equal(PanelConnectionOutcome.AuthenticationFailed, result.Outcome);
    }

    /// <summary>A panel that cannot be reached, or answers a server error or a page that is not its API, is unreachable.</summary>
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
        Assert.DoesNotContain(Harness.Log.Lines, line => line.Contains(FakeCyberPanel.AdminSecret, StringComparison.Ordinal));
    }

    /// <summary>A connection refused by the network is unreachable, and the log keeps the exception type but not its text.</summary>
    [Fact]
    public async Task TestConnection_ConnectionRefused_IsUnreachable()
    {
        var log = new RecordingLogger<CyberPanelProvisioningProvider>();
        var provider = new CyberPanelProvisioningProvider(new ConfigurationBuilder().Build(), log, new FakePanelTransport(new UnreachablePanel()));

        var result = await provider.TestConnectionAsync(new PanelTestConnectionContext(ProviderHarness.Server()), CancellationToken.None);

        Assert.Equal(PanelConnectionOutcome.Unreachable, result.Outcome);
        Assert.Contains(log.Lines, line => line.Contains(nameof(HttpRequestException), StringComparison.Ordinal));
        Assert.DoesNotContain(log.Lines, line => line.Contains("cp.example.test", StringComparison.Ordinal));
    }

    /// <summary>A cancelled test passes the cancellation on instead of answering that the panel is unreachable.</summary>
    [Fact]
    public async Task TestConnection_Cancelled_PropagatesTheCancellation()
    {
        using var source = new CancellationTokenSource();
        await source.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => Harness.Provider.TestConnectionAsync(new PanelTestConnectionContext(ProviderHarness.Server()), source.Token));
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
