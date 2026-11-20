using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Http;
using Innovayse.Hostpanel.Plugins.CyberPanel.Domain.Enums;
using Innovayse.Hostpanel.Plugins.CyberPanel.Domain.Exceptions;
using Innovayse.Hostpanel.Plugins.CyberPanel.Infrastructure.Configuration;
using Innovayse.Hostpanel.Plugins.CyberPanel.Infrastructure.Dtos;
using Microsoft.Extensions.Logging;

namespace Innovayse.Hostpanel.Plugins.CyberPanel.Infrastructure;

/// <summary>
/// The HTTP exchange with one CyberPanel server: sends one command as a JSON POST on the client the host's transport
/// provided, reads the answer with a deadline and a size limit, and turns every fault into a
/// <see cref="CyberPanelApiException"/>. It disposes that client with itself. It decides nothing about what an answer
/// means for an account: that is the job of <see cref="CyberPanelApiClient"/>. It logs the command, the HTTP status and
/// the kind of a transport fault, and nothing the panel said.
/// </summary>
internal sealed class CyberPanelChannel : IDisposable
{
    /// <summary>
    /// The most bytes of an answer the client reads; a longer answer is not the panel's API. The website list of a
    /// large server is the biggest answer.
    /// </summary>
    public const int MaxResponseBytes = 16 * 1024 * 1024;

    /// <summary>How long the answer's headers may take to arrive after the request is sent.</summary>
    public static readonly TimeSpan HeadersTimeout = TimeSpan.FromSeconds(60);

    /// <summary>How long reading an answer's body may take, counted from the moment the headers arrived.</summary>
    public static readonly TimeSpan BodyTimeout = TimeSpan.FromSeconds(60);

    /// <summary>The media type the plugin sends and asks the panel to answer in.</summary>
    private const string JsonMediaType = "application/json";

    /// <summary>The client from the host's transport; the host owns its connection pool.</summary>
    private readonly HttpClient _http;

    /// <summary>Where the server answers and the credentials the commands are signed with.</summary>
    private readonly CyberPanelEndpoint _endpoint;

    /// <summary>Sends the requests and reads the answers with a deadline, a size limit and one kind of fault.</summary>
    private readonly PluginHttp _pluginHttp;

    /// <summary>Structured logger; it never receives a credential, a name or a panel sentence.</summary>
    private readonly ILogger _logger;

    /// <summary>Initializes a new instance of the <see cref="CyberPanelChannel"/> class.</summary>
    /// <param name="http">The client the host's transport created for this operation; disposed with this one.</param>
    /// <param name="endpoint">Where the server answers and the credentials to sign with.</param>
    /// <param name="pluginHttp">Sends the requests and reads the answers with a deadline and a size limit.</param>
    /// <param name="logger">Structured logger.</param>
    public CyberPanelChannel(HttpClient http, CyberPanelEndpoint endpoint, PluginHttp pluginHttp, ILogger logger)
    {
        _http = http;
        _endpoint = endpoint;
        _pluginHttp = pluginHttp;
        _logger = logger;
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        _http.Dispose();
    }

    /// <summary>Sends one command and reads its answer.</summary>
    /// <param name="call">The command.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The flattened answer, whatever its status member says.</returns>
    /// <exception cref="CyberPanelApiException">
    /// The panel could not be reached or answered too slowly, the answer came from another host, is too large, is a
    /// server error, an HTTP 401 or 403, or is not the panel's JSON.
    /// </exception>
    public async Task<CyberPanelReplyWire> SendAsync(CyberPanelCall call, CancellationToken ct)
    {
        using var message = BuildRequest(call);
        int? status = null;
        try
        {
            using var response = await _pluginHttp.SendAsync(_http, message, HeadersTimeout, ct);
            status = (int)response.StatusCode;

            // A redirect to another host must not be followed: its answer is not the panel's, whatever status it
            // carries, and its body is not read.
            PluginHttp.EnsureFinalHost(response, _endpoint.BaseAddress);
            ThrowForStatus(call, response.StatusCode);

            // The panel writes its refusals as JSON with a 4xx status too (a wrong user is a 400 or a 404 on the
            // connection test), so the body is read for any status that is not decided above.
            var bytes = await _pluginHttp.ReadBoundedAsync(response, MaxResponseBytes, BodyTimeout, ct);
            return CyberPanelReplyReader.Read(call.Command, status.Value, Encoding.UTF8.GetString(bytes));
        }
        catch (PluginHttpException ex)
        {
            throw Failure(call.Command, status, ex.Fault);
        }
    }

    /// <summary>
    /// Decides the statuses that need no body. HTTP 401 is the panel's own answer for credentials it does not accept.
    /// HTTP 403 is not: the panel's routes never answer it for a credential, so it comes from something in front of the
    /// panel and says nothing about the saved credentials. A server error leaves the outcome unknown.
    /// </summary>
    /// <param name="call">The command.</param>
    /// <param name="statusCode">The status of the answer.</param>
    /// <exception cref="CyberPanelApiException">The status is 401, 403 or a server error.</exception>
    private void ThrowForStatus(CyberPanelCall call, HttpStatusCode statusCode)
    {
        var status = (int)statusCode;
        if (statusCode == HttpStatusCode.Unauthorized)
        {
            _logger.LogWarning("CyberPanel {Command} was not allowed (HTTP {Status}).", call.Command, status);
            throw CyberPanelApiException.CredentialsRejected(call.Command, status);
        }

        if (statusCode == HttpStatusCode.Forbidden)
        {
            _logger.LogWarning("CyberPanel {Command} was forbidden (HTTP {Status}).", call.Command, status);
            throw new CyberPanelApiException(
                call.Command,
                CyberPanelFailureKind.AccessDenied,
                status,
                "something in front of the panel refused the request");
        }

        if (status >= (int)HttpStatusCode.InternalServerError)
        {
            throw new CyberPanelApiException(
                call.Command,
                CyberPanelFailureKind.UnexpectedStatus,
                status,
                "unexpected status");
        }
    }

    /// <summary>Builds the JSON POST of a command.</summary>
    /// <param name="call">The command.</param>
    /// <returns>The request; the caller disposes it.</returns>
    private HttpRequestMessage BuildRequest(CyberPanelCall call)
    {
        var body = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (name, value) in _endpoint.Credentials(call.UserField, call.PasswordField).Concat(call.Arguments))
        {
            body[name] = value;
        }

        var message = new HttpRequestMessage(HttpMethod.Post, _endpoint.CommandUri(call.Command))
        {
            Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, JsonMediaType),
        };
        message.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue(JsonMediaType));
        return message;
    }

    /// <summary>
    /// Turns a fault <see cref="PluginHttp"/> reported into the failure the host retries on. The fault itself is
    /// dropped: only the command and the kind of fault are logged, because the text of a transport fault can name the
    /// address or a credential.
    /// </summary>
    /// <param name="command">The command that was called.</param>
    /// <param name="status">The HTTP status of the answer, or <see langword="null"/> when none had arrived.</param>
    /// <param name="fault">The kind of fault.</param>
    /// <returns>The exception to throw, with no inner exception.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="fault"/> is not a known fault.</exception>
    private CyberPanelApiException Failure(string command, int? status, PluginHttpFault fault)
    {
        _logger.LogWarning("CyberPanel {Command} could not get a usable answer ({Fault}).", command, fault);
        return fault switch
        {
            PluginHttpFault.TooLarge => new CyberPanelApiException(
                command,
                CyberPanelFailureKind.ResponseTooLarge,
                status,
                "the answer is too large"),
            PluginHttpFault.UnexpectedHost => new CyberPanelApiException(
                command,
                CyberPanelFailureKind.UnexpectedHost,
                status,
                "the answer did not come from the panel's address"),
            PluginHttpFault.Transport => new CyberPanelApiException(
                command,
                CyberPanelFailureKind.TransportFailed,
                status,
                "the connection to the panel failed"),
            PluginHttpFault.TimedOut => new CyberPanelApiException(
                command,
                CyberPanelFailureKind.TimedOut,
                status,
                "the panel did not answer in time"),
            _ => throw new ArgumentOutOfRangeException(nameof(fault), fault, "Unknown plugin HTTP fault."),
        };
    }
}
