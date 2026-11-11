namespace Innovayse.Hostpanel.Plugins.CyberPanel.Tests.Support;

/// <summary>A panel that cannot be reached: every request fails the way a refused connection does.</summary>
internal sealed class UnreachablePanel : HttpMessageHandler
{
    /// <summary>Fails the request.</summary>
    /// <param name="request">The request.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Never returns.</returns>
    /// <exception cref="HttpRequestException">Always.</exception>
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        throw new HttpRequestException("connection refused by cp.example.test:8090");
    }
}
