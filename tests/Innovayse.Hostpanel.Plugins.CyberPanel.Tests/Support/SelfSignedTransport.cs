using System.Net.Security;
using Hostpanel.Sdk.Plugins.Provisioning;

namespace Innovayse.Hostpanel.Plugins.CyberPanel.Tests.Support;

/// <summary>
/// A transport double that reaches real sockets and trusts a self signed certificate the way the SDK contract describes:
/// only for a server the operator allowed, and only for that server's own host name and port. It never follows a
/// redirect, as a host must not. It exists so the SDK contract checks can run against something that behaves like the
/// host's transport; the fake panel of the other tests has no sockets.
/// </summary>
internal sealed class SelfSignedTransport : IPanelTransport
{
    /// <summary>The id of the server the operator allowed a self signed certificate for.</summary>
    private readonly int _allowedServerId;

    /// <summary>Initializes the transport.</summary>
    /// <param name="allowedServerId">The id of the server the operator allowed a self signed certificate for.</param>
    public SelfSignedTransport(int allowedServerId)
    {
        _allowedServerId = allowedServerId;
    }

    /// <inheritdoc/>
    public HttpClient CreateClient()
    {
        return new HttpClient(new HttpClientHandler { AllowAutoRedirect = false });
    }

    /// <inheritdoc/>
    public HttpClient CreateClient(PanelServerConnection server)
    {
        if (server.ServerId != _allowedServerId)
        {
            return CreateClient();
        }

        var handler = new HttpClientHandler
        {
            AllowAutoRedirect = false,
            ServerCertificateCustomValidationCallback = (message, _, _, errors) =>
                errors == SslPolicyErrors.None
                || (message.RequestUri is { } uri && uri.Host == server.Hostname && uri.Port == server.Port),
        };
        return new HttpClient(handler);
    }
}
