using System.Net;
using Hostpanel.Sdk.Plugins.Provisioning;
using Innovayse.Hostpanel.Plugins.CyberPanel.Application;
using Innovayse.Hostpanel.Plugins.CyberPanel.Domain.Enums;
using Innovayse.Hostpanel.Plugins.CyberPanel.Domain.Exceptions;
using Innovayse.Hostpanel.Plugins.CyberPanel.Infrastructure;
using Innovayse.Hostpanel.Plugins.CyberPanel.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.CyberPanel.Tests.Application;

/// <summary>
/// What happens when the outcome is unknown: the operations throw so the host retries, a cancellation passes through,
/// and no secret is in what is thrown.
/// </summary>
public sealed class CyberPanelFailureTests
{
    /// <summary>The new password of the password changes; synthetic.</summary>
    private const string NewPassword = "Fresh-pass-6071";

    /// <summary>Gets the harness the test runs on.</summary>
    private ProviderHarness Harness { get; } = new();

    /// <summary>Builds every operation that talks to the panel, each as a call the test can run.</summary>
    /// <param name="provider">The provider the calls go to.</param>
    /// <param name="ct">The token every call is given.</param>
    /// <returns>The operations.</returns>
    private static Func<Task>[] Operations(CyberPanelProvisioningProvider provider, CancellationToken ct)
    {
        var server = ProviderHarness.Server();
        var service = ProviderHarness.Service(ProviderHarness.SampleReference);
        return
        [
            () => provider.CreateAccountAsync(ProviderHarness.Create(), ct),
            () => provider.SuspendAccountAsync(new PanelSuspendContext(server, service, "overdue"), ct),
            () => provider.UnsuspendAccountAsync(new PanelAccountContext(server, service), ct),
            () => provider.TerminateAccountAsync(new PanelTerminateContext(server, service, "cancelled"), ct),
            () => provider.ChangePackageAsync(
                new PanelChangePackageContext(server, service, new PanelPackage("business")),
                ct),
            () => provider.ChangePasswordAsync(new PanelChangePasswordContext(server, service, NewPassword), ct),
        ];
    }

    /// <summary>Runs every operation and checks that each one throws a failure of the given kind.</summary>
    /// <param name="provider">The provider the calls go to.</param>
    /// <param name="kind">The kind every failure must have.</param>
    /// <returns>The failures, one per operation.</returns>
    private static async Task<List<CyberPanelApiException>> EveryOperationFailsWithAsync(
        CyberPanelProvisioningProvider provider,
        CyberPanelFailureKind kind)
    {
        var failures = new List<CyberPanelApiException>();
        foreach (var call in Operations(provider, CancellationToken.None))
        {
            var failure = await Assert.ThrowsAsync<CyberPanelApiException>(call);
            Assert.Equal(kind, failure.Kind);
            failures.Add(failure);
        }

        return failures;
    }

    /// <summary>
    /// A server error leaves the outcome unknown for every operation: each throws instead of answering.
    /// </summary>
    [Fact]
    public async Task EveryOperation_ServerError_ThrowsAnUnexpectedStatus()
    {
        Harness.Panel.AddAccount(ProviderHarness.SampleUsername);
        Harness.Panel.ForcedStatus = HttpStatusCode.BadGateway;

        await EveryOperationFailsWithAsync(Harness.Provider, CyberPanelFailureKind.UnexpectedStatus);
    }

    /// <summary>A page that is not the panel's API leaves the outcome unknown for every operation.</summary>
    [Fact]
    public async Task EveryOperation_ForeignPage_ThrowsAMalformedAnswer()
    {
        Harness.Panel.AddAccount(ProviderHarness.SampleUsername);
        Harness.Panel.ForcedBody = "<html>login</html>";

        await EveryOperationFailsWithAsync(Harness.Provider, CyberPanelFailureKind.MalformedAnswer);
    }

    /// <summary>
    /// A cancelled call passes the cancellation on for every operation, instead of turning it into an answer.
    /// </summary>
    [Fact]
    public async Task EveryOperation_Cancelled_PropagatesTheCancellation()
    {
        Harness.Panel.AddAccount(ProviderHarness.SampleUsername);
        using var source = new CancellationTokenSource();
        await source.CancelAsync();

        foreach (var call in Operations(Harness.Provider, source.Token))
        {
            await Assert.ThrowsAnyAsync<OperationCanceledException>(call);
        }

        Assert.Empty(Harness.Panel.Requests);
    }

    /// <summary>
    /// A network failure becomes a transport failure for every operation, because the outcome is unknown: the
    /// framework's exception, which can name the address, is not passed on and is not kept as an inner exception.
    /// </summary>
    [Fact]
    public async Task EveryOperation_ConnectionRefused_ThrowsATransportFailureWithoutTheFault()
    {
        var provider = Harness.ProviderOver(new UnreachablePanel());

        var failures = await EveryOperationFailsWithAsync(provider, CyberPanelFailureKind.TransportFailed);

        Assert.All(failures, failure => Assert.Null(failure.InnerException));
        Assert.All(
            failures,
            failure => Assert.DoesNotContain("cp.example.test", failure.Message, StringComparison.Ordinal));
    }

    /// <summary>A wait the transport cut off, which nobody cancelled, is a timeout for every operation.</summary>
    [Fact]
    public async Task EveryOperation_HeadersThatNeverArrive_ThrowATimeout()
    {
        Harness.Panel.HeaderTimeout = true;

        await EveryOperationFailsWithAsync(Harness.Provider, CyberPanelFailureKind.TimedOut);
    }

    /// <summary>An answer from another host is refused for every operation, whatever its status says.</summary>
    [Fact]
    public async Task EveryOperation_AnswerFromAnotherHost_ThrowsUnexpectedHost()
    {
        Harness.Panel.ForcedStatus = HttpStatusCode.Unauthorized;
        Harness.Panel.AnswerFromAddress = new Uri("https://other.example.test:8090/api/anything");

        await EveryOperationFailsWithAsync(Harness.Provider, CyberPanelFailureKind.UnexpectedHost);
    }

    /// <summary>
    /// An answer longer than the plugin reads is refused for every operation, before its body is read.
    /// </summary>
    [Fact]
    public async Task EveryOperation_AnswerOverTheLimit_ThrowsResponseTooLarge()
    {
        var body = new ScriptedBodyStream(0, stallAtEnd: true);
        Harness.Panel.ForcedStream = body;
        Harness.Panel.ForcedContentLength = CyberPanelApiClient.MaxResponseBytes + 1;

        await EveryOperationFailsWithAsync(Harness.Provider, CyberPanelFailureKind.ResponseTooLarge);

        Assert.Equal(0, body.Reads);
    }

    /// <summary>
    /// What is thrown for a server error or for a page that is not the API holds no credential, password, account name,
    /// address or page text.
    /// </summary>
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
        var forbiddenTexts = new[]
        {
            FakeCyberPanel.AdminSecret,
            ProviderHarness.SamplePassword,
            NewPassword,
            ProviderHarness.SampleUsername,
            "cp.example.test",
            "page-text",
            "trace",
        };

        foreach (var call in Operations(Harness.Provider, CancellationToken.None))
        {
            var failure = await Assert.ThrowsAsync<CyberPanelApiException>(call);

            foreach (var forbidden in forbiddenTexts)
            {
                Assert.DoesNotContain(forbidden, failure.Message, StringComparison.Ordinal);
            }
        }
    }
}
