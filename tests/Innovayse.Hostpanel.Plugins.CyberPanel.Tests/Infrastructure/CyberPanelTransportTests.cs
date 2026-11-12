using Hostpanel.Sdk.Plugins.Http;
using Hostpanel.Sdk.Plugins.Provisioning;
using Innovayse.Hostpanel.Plugins.CyberPanel.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.CyberPanel.Tests.Infrastructure;

/// <summary>
/// The SDK contract checks for the client a plugin gets from the transport: a redirect is returned as it is, and a
/// self signed certificate is trusted only for the server the operator allowed. They run against a transport double
/// with real sockets, because the host's own transport sits behind an address guard.
/// </summary>
public sealed class CyberPanelTransportTests
{
    /// <summary>The id of the server the operator allowed a self signed certificate for.</summary>
    private const int AllowedServerId = 7;

    /// <summary>The client from the transport returns a redirect answer as it is and makes no second request.</summary>
    [Fact]
    public async Task CreateClient_RedirectAnswer_IsNotFollowed()
    {
        var transport = new SelfSignedTransport(AllowedServerId);

        await PluginHttpContract.AssertRedirectIsNotFollowedAsync(() => transport.CreateClient());
    }

    /// <summary>A server whose setting is off is refused a self signed certificate, with or without the server.</summary>
    [Fact]
    public async Task CreateClient_SelfSignedSettingOff_IsRefused()
    {
        await using var listener = SelfSignedListener.Start();

        await PanelTransportContract.AssertSelfSignedIsRefusedByDefaultAsync(
            new SelfSignedTransport(AllowedServerId),
            Server(1, listener.Port));
    }

    /// <summary>A server whose setting is on is trusted at its own host name and port and nowhere else.</summary>
    [Fact]
    public async Task CreateClient_SelfSignedSettingOn_IsAcceptedForTheServerOnly()
    {
        await using var listener = SelfSignedListener.Start();

        await PanelTransportContract.AssertSelfSignedIsAcceptedForTheServerOnlyAsync(
            new SelfSignedTransport(AllowedServerId),
            Server(AllowedServerId, listener.Port));
    }

    /// <summary>Builds a server on the listener's host name.</summary>
    /// <param name="id">The server id.</param>
    /// <param name="port">The port of the listener.</param>
    /// <returns>The connection.</returns>
    private static PanelServerConnection Server(int id, int port)
    {
        return new PanelServerConnection(id, "local", SelfSignedListener.HostName, null, port, true, null, null, null);
    }
}
