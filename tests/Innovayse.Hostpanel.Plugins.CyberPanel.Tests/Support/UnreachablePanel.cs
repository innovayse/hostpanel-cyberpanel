namespace Innovayse.Hostpanel.Plugins.CyberPanel.Tests.Support;

/// <summary>A panel that cannot be reached: every request fails the way a refused connection does.</summary>
internal sealed class UnreachablePanel : HttpMessageHandler
{
    /// <summary>The text of the fault; it names an address, which no failure of the plugin may repeat.</summary>
    public const string FaultText = "connection refused by cp.example.test:8090";

    /// <summary>Fails the request.</summary>
    /// <param name="request">The request.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Never returns.</returns>
    /// <exception cref="HttpRequestException">Always.</exception>
    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        throw new HttpRequestException(FaultText);
    }
}
