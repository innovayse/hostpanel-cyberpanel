using System.Net;
using Hostpanel.Sdk.Plugins.Provisioning;
using Innovayse.Hostpanel.Plugins.CyberPanel.Domain.Enums;
using Innovayse.Hostpanel.Plugins.CyberPanel.Domain.Exceptions;
using Innovayse.Hostpanel.Plugins.CyberPanel.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.CyberPanel.Tests.Application;

/// <summary>
/// No credential or password reaches a result, a context's printed form, a log line or the message of an exception.
/// </summary>
public sealed class CyberPanelSecretsTests
{
    /// <summary>The new password of the password change; synthetic.</summary>
    private const string NewPassword = "Fresh-pass-6071";

    /// <summary>Gets the harness the test runs on.</summary>
    private ProviderHarness Harness { get; } = new();

    /// <summary>Builds the password change of the sample account.</summary>
    /// <returns>The context.</returns>
    private static PanelChangePasswordContext ChangePassword()
    {
        return new PanelChangePasswordContext(
            ProviderHarness.Server(),
            ProviderHarness.Service(ProviderHarness.SampleReference),
            NewPassword);
    }

    /// <summary>
    /// After a create, a password change, a refusal, a wrong password and a failing call, the log holds none of the
    /// secrets.
    /// </summary>
    [Fact]
    public async Task Operations_NeverLogASecret()
    {
        var secrets = new[]
        {
            FakeCyberPanel.AdminSecret,
            FakeCyberPanel.ApiToken,
            ProviderHarness.SamplePassword,
            NewPassword,
            "wrong-password",
        };
        var wrongServer = ProviderHarness.Server(secret: "wrong-password");
        var second = ProviderHarness.Create(username: "acme02", domain: "second.example.test");
        var third = ProviderHarness.Create(username: "acme03", domain: "third.example.test");

        await Harness.Provider.CreateAccountAsync(ProviderHarness.Create(), CancellationToken.None);
        await Harness.Provider.ChangePasswordAsync(ChangePassword(), CancellationToken.None);
        await Harness.Provider.TestConnectionAsync(
            new PanelTestConnectionContext(ProviderHarness.Server()),
            CancellationToken.None);
        await Harness.Provider.TestConnectionAsync(new PanelTestConnectionContext(wrongServer), CancellationToken.None);
        Harness.Panel.RefuseWith["createWebsite"] = "You've reached maximum websites limit as a reseller.";
        await Harness.Provider.CreateAccountAsync(second, CancellationToken.None);
        Harness.Panel.RefuseWith.Clear();
        Harness.Panel.ForcedStatus = HttpStatusCode.InternalServerError;
        await Assert.ThrowsAnyAsync<Exception>(
            () => Harness.Provider.CreateAccountAsync(third, CancellationToken.None));

        Assert.NotEmpty(Harness.Log.Lines);
        foreach (var line in Harness.Log.Lines)
        {
            foreach (var secret in secrets)
            {
                Assert.DoesNotContain(secret, line, StringComparison.Ordinal);
            }
        }
    }

    /// <summary>
    /// The message of the exception for credentials the panel does not accept names the command and nothing else.
    /// </summary>
    [Fact]
    public async Task CredentialsRejected_MessageHoldsNoUserNoPasswordAndNoAddress()
    {
        var context = ProviderHarness.Create() with { Server = ProviderHarness.Server(secret: "wrong-password") };
        var forbiddenTexts = new[]
        {
            "wrong-password",
            FakeCyberPanel.AdminSecret,
            FakeCyberPanel.AdminName,
            "cp.example.test",
            ProviderHarness.SampleUsername,
            ProviderHarness.SamplePassword,
        };

        var failure = await Assert.ThrowsAsync<CyberPanelApiException>(
            () => Harness.Provider.CreateAccountAsync(context, CancellationToken.None));

        Assert.Equal(CyberPanelFailureKind.CredentialsRejected, failure.Kind);
        foreach (var forbidden in forbiddenTexts)
        {
            Assert.DoesNotContain(forbidden, failure.Message, StringComparison.Ordinal);
        }
    }

    /// <summary>The results the host receives, and the contexts it sends, print without the passwords.</summary>
    [Fact]
    public async Task Results_PrintWithoutSecrets()
    {
        var created = await Harness.Provider.CreateAccountAsync(ProviderHarness.Create(), CancellationToken.None);
        var changed = await Harness.Provider.ChangePasswordAsync(ChangePassword(), CancellationToken.None);

        ProvisioningContract.AssertHidesSecrets(created, ProviderHarness.SamplePassword, FakeCyberPanel.AdminSecret);
        ProvisioningContract.AssertHidesSecrets(changed, NewPassword, FakeCyberPanel.AdminSecret);
        ProvisioningContract.AssertHidesSecrets(
            ProviderHarness.Create(),
            ProviderHarness.SamplePassword,
            FakeCyberPanel.AdminSecret);
    }
}
