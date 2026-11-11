using System.Net;
using Hostpanel.Sdk.Plugins.Provisioning;
using Innovayse.Hostpanel.Plugins.CyberPanel.Application;
using Innovayse.Hostpanel.Plugins.CyberPanel.Infrastructure.Exceptions;
using Innovayse.Hostpanel.Plugins.CyberPanel.Tests.Support;
using Microsoft.Extensions.Configuration;

namespace Innovayse.Hostpanel.Plugins.CyberPanel.Tests.Application;

/// <summary>What happens when the outcome is unknown: the operations throw so the host retries, a cancellation passes through, and no secret is in what is thrown.</summary>
public sealed class CyberPanelFailureTests
{
    /// <summary>The new password of the password changes; synthetic.</summary>
    private const string NewPassword = "Fresh-pass-6071";

    /// <summary>Gets the harness the test runs on.</summary>
    private ProviderHarness Harness { get; } = new();

    /// <summary>Builds every operation that talks to the panel, each as a call the test can run.</summary>
    /// <param name="ct">The token every call is given.</param>
    /// <returns>The operations.</returns>
    private Func<Task>[] Operations(CancellationToken ct)
    {
        var server = ProviderHarness.Server();
        var service = ProviderHarness.Service(ProviderHarness.SampleReference);
        return
        [
            () => Harness.Provider.CreateAccountAsync(ProviderHarness.Create(), ct),
            () => Harness.Provider.SuspendAccountAsync(new PanelSuspendContext(server, service, "overdue"), ct),
            () => Harness.Provider.UnsuspendAccountAsync(new PanelAccountContext(server, service), ct),
            () => Harness.Provider.TerminateAccountAsync(new PanelTerminateContext(server, service, "cancelled"), ct),
            () => Harness.Provider.ChangePackageAsync(new PanelChangePackageContext(server, service, new PanelPackage("business")), ct),
            () => Harness.Provider.ChangePasswordAsync(new PanelChangePasswordContext(server, service, NewPassword), ct),
        ];
    }

    /// <summary>A server error leaves the outcome unknown for every operation: each throws instead of answering.</summary>
    [Fact]
    public async Task EveryOperation_ServerError_Throws()
    {
        Harness.Panel.AddAccount(ProviderHarness.SampleUsername);
        Harness.Panel.ForcedStatus = HttpStatusCode.BadGateway;

        foreach (var call in Operations(CancellationToken.None))
        {
            await Assert.ThrowsAsync<CyberPanelApiException>(call);
        }
    }

    /// <summary>A page that is not the panel's API leaves the outcome unknown for every operation.</summary>
    [Fact]
    public async Task EveryOperation_ForeignPage_Throws()
    {
        Harness.Panel.AddAccount(ProviderHarness.SampleUsername);
        Harness.Panel.ForcedBody = "<html>login</html>";

        foreach (var call in Operations(CancellationToken.None))
        {
            await Assert.ThrowsAsync<CyberPanelApiException>(call);
        }
    }

    /// <summary>A cancelled call passes the cancellation on for every operation, instead of turning it into an answer.</summary>
    [Fact]
    public async Task EveryOperation_Cancelled_PropagatesTheCancellation()
    {
        Harness.Panel.AddAccount(ProviderHarness.SampleUsername);
        using var source = new CancellationTokenSource();
        await source.CancelAsync();

        foreach (var call in Operations(source.Token))
        {
            await Assert.ThrowsAnyAsync<OperationCanceledException>(call);
        }

        Assert.Empty(Harness.Panel.Requests);
    }

    /// <summary>A network failure passes through every operation as the exception it is, because the outcome is unknown.</summary>
    [Fact]
    public async Task EveryOperation_ConnectionRefused_Throws()
    {
        var provider = new CyberPanelProvisioningProvider(
            new ConfigurationBuilder().Build(),
            new RecordingLogger<CyberPanelProvisioningProvider>(),
            new FakePanelTransport(new UnreachablePanel()));
        var server = ProviderHarness.Server();
        var service = ProviderHarness.Service(ProviderHarness.SampleReference);

        await Assert.ThrowsAsync<HttpRequestException>(() => provider.CreateAccountAsync(ProviderHarness.Create(), CancellationToken.None));
        await Assert.ThrowsAsync<HttpRequestException>(() => provider.SuspendAccountAsync(new PanelSuspendContext(server, service, "overdue"), CancellationToken.None));
        await Assert.ThrowsAsync<HttpRequestException>(() => provider.TerminateAccountAsync(new PanelTerminateContext(server, service, "cancelled"), CancellationToken.None));
        await Assert.ThrowsAsync<HttpRequestException>(() => provider.ChangePasswordAsync(new PanelChangePasswordContext(server, service, NewPassword), CancellationToken.None));
    }

    /// <summary>What is thrown for a server error or for a page that is not the API holds no credential, password, account name, address or page text.</summary>
    /// <param name="status">The status the panel answers.</param>
    /// <param name="body">The body the panel answers.</param>
    [Theory]
    [InlineData(HttpStatusCode.InternalServerError, "trace with acme01 and Sample-pass-9154 and Fresh-pass-6071")]
    [InlineData(HttpStatusCode.OK, "<html>panel-admin-pass-4821 acme01 page-text</html>")]
    public async Task Exceptions_NeverCarrySecretsOrNames(HttpStatusCode status, string body)
    {
        Harness.Panel.AddAccount(ProviderHarness.SampleUsername);
        Harness.Panel.ForcedStatus = status;
        Harness.Panel.ForcedBody = body;

        foreach (var call in Operations(CancellationToken.None))
        {
            var failure = await Assert.ThrowsAsync<CyberPanelApiException>(call);

            foreach (var forbidden in new[] { FakeCyberPanel.AdminSecret, ProviderHarness.SamplePassword, NewPassword, ProviderHarness.SampleUsername, "cp.example.test", "page-text", "trace" })
            {
                Assert.DoesNotContain(forbidden, failure.Message, StringComparison.Ordinal);
            }
        }
    }
}
