using Hostpanel.Sdk.Plugins.Provisioning;
using Innovayse.Hostpanel.Plugins.CyberPanel.Application;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Time.Testing;

namespace Innovayse.Hostpanel.Plugins.CyberPanel.Tests.Support;

/// <summary>
/// The provider wired the way the host wires it, with the real classes and only the outside faked: a fake panel behind
/// a fake transport, a clock the test controls and a recording logger. It also builds the contexts the tests send.
/// </summary>
internal sealed class ProviderHarness
{
    /// <summary>The password every sample create uses; synthetic.</summary>
    public const string SamplePassword = "Sample-pass-9154";

    /// <summary>The user name every sample create uses.</summary>
    public const string SampleUsername = "acme01";

    /// <summary>The domain every sample create uses.</summary>
    public const string SampleDomain = "example.test";

    /// <summary>The reference the sample account has: its user name, an at sign and its domain.</summary>
    public const string SampleReference = SampleUsername + "@" + SampleDomain;

    /// <summary>
    /// Initializes the harness with an empty panel that offers the packages <c>starter</c> and <c>business</c>.
    /// </summary>
    public ProviderHarness()
    {
        Panel = new FakeCyberPanel();
        Transport = new FakePanelTransport(Panel);
        Log = new RecordingLogger<CyberPanelProvisioningProvider>();
        Clock = new FakeTimeProvider();
        Provider = new CyberPanelProvisioningProvider(new ConfigurationBuilder().Build(), Log, Transport, Clock);
    }

    /// <summary>Gets the fake panel.</summary>
    public FakeCyberPanel Panel { get; }

    /// <summary>Gets the fake transport.</summary>
    public FakePanelTransport Transport { get; }

    /// <summary>Gets the logger the provider writes to.</summary>
    public RecordingLogger<CyberPanelProvisioningProvider> Log { get; }

    /// <summary>Gets the clock the provider's body deadlines run on.</summary>
    public FakeTimeProvider Clock { get; }

    /// <summary>Gets the provider under test.</summary>
    public CyberPanelProvisioningProvider Provider { get; }

    /// <summary>Builds the saved server of the fake panel, reached over HTTPS on the default port.</summary>
    /// <param name="secret">The password to use; the fake accepts <see cref="FakeCyberPanel.AdminSecret"/>.</param>
    /// <param name="username">The user to use; the fake accepts <see cref="FakeCyberPanel.AdminName"/>.</param>
    /// <returns>The server.</returns>
    public static PanelServerConnection Server(
        string? secret = FakeCyberPanel.AdminSecret,
        string? username = FakeCyberPanel.AdminName)
    {
        return new PanelServerConnection(
            7,
            "server-one",
            "cp.example.test",
            "192.0.2.10",
            null,
            true,
            username,
            null,
            secret);
    }

    /// <summary>Builds the service of an operation.</summary>
    /// <param name="reference">The account's reference, or <see langword="null"/> for a create.</param>
    /// <returns>The service.</returns>
    public static PanelService Service(string? reference)
    {
        return new PanelService(42, reference);
    }

    /// <summary>Builds the context of an operation on one account.</summary>
    /// <param name="reference">The account's reference.</param>
    /// <returns>The context.</returns>
    public static PanelAccountContext Account(string reference = SampleReference)
    {
        return new PanelAccountContext(Server(), Service(reference));
    }

    /// <summary>Builds a create for the sample client.</summary>
    /// <param name="username">The user name the host chose.</param>
    /// <param name="package">The package name.</param>
    /// <param name="email">The client's e-mail address, or <see langword="null"/> when the host has none.</param>
    /// <param name="domain">The primary domain of the account.</param>
    /// <param name="password">The initial password.</param>
    /// <returns>The context.</returns>
    public static PanelCreateAccountContext Create(
        string username = SampleUsername,
        string package = "starter",
        string? email = "owner@example.test",
        string domain = SampleDomain,
        string password = SamplePassword)
    {
        return new PanelCreateAccountContext(
            Server(),
            Service(null),
            new PanelClientRef("client-1", email, "Sample Client"),
            new PanelPackage(package),
            domain,
            username,
            password);
    }

    /// <summary>Builds a provider that reaches the panel through another handler, on the same clock and log.</summary>
    /// <param name="handler">The handler every client of the provider talks to.</param>
    /// <returns>The provider.</returns>
    public CyberPanelProvisioningProvider ProviderOver(HttpMessageHandler handler)
    {
        return new CyberPanelProvisioningProvider(
            new ConfigurationBuilder().Build(),
            Log,
            new FakePanelTransport(handler),
            Clock);
    }
}
