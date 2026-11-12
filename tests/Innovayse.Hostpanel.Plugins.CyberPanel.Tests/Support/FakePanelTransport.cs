using Hostpanel.Sdk.Plugins.Provisioning;

namespace Innovayse.Hostpanel.Plugins.CyberPanel.Tests.Support;

/// <summary>
/// The fake of the host's transport: it hands the plugin a client that talks to the fake panel and keeps every client
/// it created, so a test can count them and tell whether one was disposed.
/// </summary>
internal sealed class FakePanelTransport : IPanelTransport
{
    /// <summary>The handler every client talks to.</summary>
    private readonly HttpMessageHandler _panel;

    /// <summary>Initializes the transport.</summary>
    /// <param name="panel">The handler every client talks to.</param>
    public FakePanelTransport(HttpMessageHandler panel)
    {
        _panel = panel;
    }

    /// <summary>Gets every client the transport created, in order.</summary>
    public List<HttpClient> Clients { get; } = [];

    /// <summary>Gets how many clients the plugin asked for.</summary>
    public int ClientsCreated => Clients.Count;

    /// <inheritdoc/>
    public HttpClient CreateClient()
    {
        // The handler is the test's, shared by every client, so a client must not dispose it.
        var client = new HttpClient(_panel, disposeHandler: false);
        Clients.Add(client);
        return client;
    }
}
