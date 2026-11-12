using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Hostpanel.Sdk.Plugins.Enums;
using Innovayse.Hostpanel.Plugins.CyberPanel.Application.Interfaces;
using Innovayse.Hostpanel.Plugins.CyberPanel.Domain;
using Innovayse.Hostpanel.Plugins.CyberPanel.Domain.Enums;
using Innovayse.Hostpanel.Plugins.CyberPanel.Domain.Exceptions;
using Innovayse.Hostpanel.Plugins.CyberPanel.Infrastructure.Configuration;
using Innovayse.Hostpanel.Plugins.CyberPanel.Infrastructure.Dtos;
using Microsoft.Extensions.Logging;

namespace Innovayse.Hostpanel.Plugins.CyberPanel.Infrastructure;

/// <summary>
/// Calls one CyberPanel server's API over the client the host's transport provides, and disposes that client with
/// itself. Every command is a POST of a JSON body that carries the API user's credentials, so no secret ever sits in an
/// address. It logs the command, the HTTP status and the type of a transport fault, and nothing the panel said. A
/// refusal it understands is a result; a credential the panel does not accept, and every failure it cannot interpret,
/// is a <see cref="CyberPanelApiException"/>, so the host retries instead of acting on a guess. The client never
/// retries: a repeat is the host's decision.
/// </summary>
internal sealed class CyberPanelApiClient : ICyberPanelApi, IDisposable
{
    /// <summary>
    /// The most bytes of an answer the client reads; a longer answer is not the panel's API. The website list of a
    /// large server is the biggest answer.
    /// </summary>
    public const long MaxResponseBytes = 16 * 1024 * 1024;

    /// <summary>
    /// How long reading an answer's body may take, counted from the moment the headers arrived. The host's transport
    /// bounds the wait for the headers; nothing else bounds a body that stops arriving.
    /// </summary>
    public static readonly TimeSpan BodyTimeout = TimeSpan.FromSeconds(60);

    /// <summary>The size of the buffer an answer is read through.</summary>
    private const int ReadChunkBytes = 81920;

    /// <summary>The media type the plugin sends and asks the panel to answer in.</summary>
    private const string JsonMediaType = "application/json";

    /// <summary>The client from the host's transport; the host owns its connection pool.</summary>
    private readonly HttpClient _http;

    /// <summary>Where the server answers and the credentials the commands are signed with.</summary>
    private readonly CyberPanelEndpoint _endpoint;

    /// <summary>The clock the body deadline runs on.</summary>
    private readonly TimeProvider _timeProvider;

    /// <summary>Structured logger; it never receives a credential, a name or a panel sentence.</summary>
    private readonly ILogger _logger;

    /// <summary>Initializes a new instance of the <see cref="CyberPanelApiClient"/> class.</summary>
    /// <param name="http">The client the host's transport created for this operation; disposed with this one.</param>
    /// <param name="endpoint">Where the server answers and the credentials to sign with.</param>
    /// <param name="timeProvider">The clock the body deadline runs on.</param>
    /// <param name="logger">Structured logger.</param>
    public CyberPanelApiClient(
        HttpClient http,
        CyberPanelEndpoint endpoint,
        TimeProvider timeProvider,
        ILogger logger)
    {
        _http = http;
        _endpoint = endpoint;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    /// <inheritdoc/>
    public string ControlPanelUrl => _endpoint.BaseAddress.ToString();

    /// <inheritdoc/>
    public void Dispose()
    {
        _http.Dispose();
    }

    /// <inheritdoc/>
    /// <exception cref="CyberPanelApiException">
    /// The panel did not accept the credentials, the answer is not the panel's connection test, or the panel could not
    /// be reached.
    /// </exception>
    public async Task VerifyConnectionAsync(CancellationToken ct)
    {
        var call = new CyberPanelCall(
            CyberPanelCommands.VerifyConnection,
            CyberPanelFields.VerifyConnectionStatus,
            [],
            []);
        var reply = await SendAsync(call, ct);

        // An answer without the member is not the connection test of the panel at all, and the outcome is then unknown.
        var verified = reply.Number(CyberPanelFields.VerifyConnectionStatus)
            ?? throw new CyberPanelApiException(
                call.Command,
                CyberPanelFailureKind.MalformedAnswer,
                reply.HttpStatus,
                "the answer is not the connection test's");

        // The panel answers a wrong user or password with status 0 and a 4xx code; either way the saved credentials
        // are not accepted.
        if (verified != CyberPanelFields.Done)
        {
            throw CredentialsRejected(call, reply.HttpStatus);
        }
    }

    /// <inheritdoc/>
    public async Task<CyberPanelResult<IReadOnlyList<CyberPanelWebsite>>> ListWebsitesAsync(CancellationToken ct)
    {
        var call = new CyberPanelCall(
            CyberPanelCommands.ListWebsites,
            CyberPanelFields.ListWebsitesStatus,
            [],
            [],
            CyberPanelFields.LoginUser,
            CyberPanelFields.LoginPassword);
        var executed = await ExecuteAsync(call, ct);
        if (executed.Refusal is { } refusal)
        {
            return CyberPanelResult<IReadOnlyList<CyberPanelWebsite>>.Refuse(refusal);
        }

        var status = executed.Value.HttpStatus;
        var text = executed.Value.Field(CyberPanelFields.Data)
            ?? throw Malformed(call, status, "the answer holds no website list");
        var websites = new List<CyberPanelWebsite>();
        foreach (var wire in CyberPanelReplyReader.ReadWebsites(call.Command, status, text))
        {
            if (string.IsNullOrEmpty(wire.Website))
            {
                throw Malformed(call, status, "a website of the list has no domain");
            }

            websites.Add(new CyberPanelWebsite(wire.Website, wire.Package));
        }

        return CyberPanelResult<IReadOnlyList<CyberPanelWebsite>>.Ok(websites);
    }

    /// <inheritdoc/>
    public async Task<CyberPanelResult<IReadOnlyList<string>>> ListPackagesAsync(CancellationToken ct)
    {
        var call = new CyberPanelCall(CyberPanelCommands.ListPackages, CyberPanelFields.Status, [], []);
        var reply = await SendAsync(call, ct);

        // A list is the answer of an accepted command; a refusal is an object.
        if (reply.Names is { } names)
        {
            return CyberPanelResult<IReadOnlyList<string>>.Ok(names);
        }

        return CyberPanelResult<IReadOnlyList<string>>.Refuse(Reject(call, reply));
    }

    /// <inheritdoc/>
    public async Task<CyberPanelUser?> FindUserAsync(string username, CancellationToken ct)
    {
        var call = new CyberPanelCall(
            CyberPanelCommands.UserInfo,
            CyberPanelFields.Status,
            [Pair(CyberPanelFields.Username, username)],
            [username]);
        var reply = await SendAsync(call, ct);
        if (reply.Number(CyberPanelFields.Status) == CyberPanelFields.Done)
        {
            var admin = reply.Number(CyberPanelFields.AdminStatus)
                ?? throw Malformed(call, reply.HttpStatus, "the answer does not say what the user is");
            return new CyberPanelUser(admin == CyberPanelFields.Done);
        }

        ThrowIfCredentialsRejected(call, reply);
        var sentence = reply.Field(CyberPanelFields.ErrorMessage);
        if (string.Equals(sentence, CyberPanelFields.UserMissing, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        throw new CyberPanelApiException(
            call.Command,
            CyberPanelFailureKind.UnrecognisedRefusal,
            reply.HttpStatus,
            "the panel answered neither a user nor that none exists");
    }

    /// <inheritdoc/>
    public Task<CyberPanelResult> CreateWebsiteAsync(CyberPanelNewSite site, CancellationToken ct)
    {
        return CommandAsync(
            new CyberPanelCall(
                CyberPanelCommands.CreateWebsite,
                CyberPanelFields.CreateWebsiteStatus,
                [
                    Pair(CyberPanelFields.DomainName, site.Domain),
                    Pair(CyberPanelFields.OwnerEmail, site.Email),
                    Pair(CyberPanelFields.PackageName, site.PackageName),
                    Pair(CyberPanelFields.WebsiteOwner, site.Username),
                    Pair(CyberPanelFields.OwnerPassword, site.Password),
                ],
                [site.Username, site.Email, site.Password, site.Domain, site.PackageName]),
            ct);
    }

    /// <inheritdoc/>
    public Task<CyberPanelResult> SetWebsiteSuspendedAsync(string domain, bool suspended, CancellationToken ct)
    {
        var state = suspended ? CyberPanelFields.StateSuspend : CyberPanelFields.StateActivate;
        return CommandAsync(
            new CyberPanelCall(
                CyberPanelCommands.WebsiteStatus,
                CyberPanelFields.WebsiteStatus,
                [Pair(CyberPanelFields.WebsiteName, domain), Pair(CyberPanelFields.State, state)],
                [domain]),
            ct);
    }

    /// <inheritdoc/>
    public Task<CyberPanelResult> DeleteWebsiteAsync(string domain, CancellationToken ct)
    {
        return CommandAsync(
            new CyberPanelCall(
                CyberPanelCommands.DeleteWebsite,
                CyberPanelFields.WebsiteDeleteStatus,
                [Pair(CyberPanelFields.DomainName, domain)],
                [domain]),
            ct);
    }

    /// <inheritdoc/>
    public Task<CyberPanelResult> DeleteUserAsync(string username, CancellationToken ct)
    {
        return CommandAsync(
            new CyberPanelCall(
                CyberPanelCommands.DeleteUser,
                CyberPanelFields.UserDeleteStatus,
                [Pair(CyberPanelFields.AccountUsername, username)],
                [username]),
            ct);
    }

    /// <inheritdoc/>
    public Task<CyberPanelResult> ChangePackageAsync(string domain, string packageName, CancellationToken ct)
    {
        return CommandAsync(
            new CyberPanelCall(
                CyberPanelCommands.ChangePackage,
                CyberPanelFields.ChangePackageStatus,
                [Pair(CyberPanelFields.WebsiteName, domain), Pair(CyberPanelFields.PackageName, packageName)],
                [domain, packageName]),
            ct);
    }

    /// <inheritdoc/>
    public Task<CyberPanelResult> ChangePasswordAsync(string username, string password, CancellationToken ct)
    {
        return CommandAsync(
            new CyberPanelCall(
                CyberPanelCommands.ChangePassword,
                CyberPanelFields.ChangePasswordStatus,
                [Pair(CyberPanelFields.WebsiteOwner, username), Pair(CyberPanelFields.OwnerPassword, password)],
                [username, password]),
            ct);
    }

    /// <summary>Builds one member of a body.</summary>
    /// <param name="name">The member name.</param>
    /// <param name="value">The member value in clear text.</param>
    /// <returns>The pair.</returns>
    private static KeyValuePair<string, string> Pair(string name, string value)
    {
        return new KeyValuePair<string, string>(name, value);
    }

    /// <summary>Tells whether a fault is the connection failing rather than the panel answering.</summary>
    /// <param name="ex">The fault.</param>
    /// <returns><see langword="true"/> when the fault is a failed request or a broken stream.</returns>
    private static bool IsTransportFault(Exception ex)
    {
        return ex is HttpRequestException or IOException;
    }

    /// <summary>Builds the failure for an answer whose content is not what the command is known to answer.</summary>
    /// <param name="call">The command.</param>
    /// <param name="status">The HTTP status of the answer.</param>
    /// <param name="problem">A short description of what was wrong, with no panel text in it.</param>
    /// <returns>The exception to throw.</returns>
    private static CyberPanelApiException Malformed(CyberPanelCall call, int status, string problem)
    {
        return new CyberPanelApiException(call.Command, CyberPanelFailureKind.MalformedAnswer, status, problem);
    }

    /// <summary>Builds the failure for credentials the panel does not accept.</summary>
    /// <param name="call">The command.</param>
    /// <param name="status">The HTTP status of the answer.</param>
    /// <returns>The exception to throw.</returns>
    private static CyberPanelApiException CredentialsRejected(CyberPanelCall call, int status)
    {
        return new CyberPanelApiException(
            call.Command,
            CyberPanelFailureKind.CredentialsRejected,
            status,
            "the panel did not accept the saved credentials");
    }

    /// <summary>
    /// Tells whether the answer was produced by the address the call was sent to: same scheme, host and port. A missing
    /// request on the response means the origin cannot be told, so the answer is not trusted.
    /// </summary>
    /// <param name="response">The response, whose headers have arrived.</param>
    /// <returns><see langword="true"/> when the answer came from the endpoint's own scheme, host and port.</returns>
    private bool CameFrom(HttpResponseMessage response)
    {
        var answered = response.RequestMessage?.RequestUri;
        return answered is not null
            && Uri.Compare(
                answered,
                _endpoint.BaseAddress,
                UriComponents.SchemeAndServer,
                UriFormat.Unescaped,
                StringComparison.OrdinalIgnoreCase) == 0;
    }

    /// <summary>Sends a command that returns nothing; the answer becomes accepted or a classified refusal.</summary>
    /// <param name="call">The command.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Accepted, or the reason the panel refused.</returns>
    private async Task<CyberPanelResult> CommandAsync(CyberPanelCall call, CancellationToken ct)
    {
        var executed = await ExecuteAsync(call, ct);
        return executed.Refusal is { } refusal ? CyberPanelResult.Refuse(refusal) : CyberPanelResult.Accept();
    }

    /// <summary>Sends a command and tells whether the panel carried it out.</summary>
    /// <param name="call">The command.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// The answer when its status member says the command was carried out, otherwise the classified refusal.
    /// </returns>
    private async Task<CyberPanelResult<CyberPanelReplyWire>> ExecuteAsync(CyberPanelCall call, CancellationToken ct)
    {
        var reply = await SendAsync(call, ct);
        return reply.Number(call.StatusField) == CyberPanelFields.Done
            ? CyberPanelResult<CyberPanelReplyWire>.Ok(reply)
            : CyberPanelResult<CyberPanelReplyWire>.Refuse(Reject(call, reply));
    }

    /// <summary>Picks the refusal reason for an answer that says the command was not carried out.</summary>
    /// <param name="call">The command, whose caller values are removed from the sentence first.</param>
    /// <param name="reply">The answer.</param>
    /// <returns>The reason.</returns>
    /// <exception cref="CyberPanelApiException">
    /// The sentence says the credentials are not accepted, the command is still running, or the sentence is not one the
    /// plugin knows.
    /// </exception>
    private PanelRefusalReason Reject(CyberPanelCall call, CyberPanelReplyWire reply)
    {
        ThrowIfCredentialsRejected(call, reply);

        // A deletion that was started and is still running has neither failed nor finished, so the outcome is unknown.
        if (reply.Number(call.StatusField) == CyberPanelFields.Pending)
        {
            throw new CyberPanelApiException(
                call.Command,
                CyberPanelFailureKind.StillRunning,
                reply.HttpStatus,
                "the panel is still working on the command");
        }

        var reason = CyberPanelRefusals.Classify(reply.Field(CyberPanelFields.ErrorMessage), call.CallerInputs);
        if (reason is not { } known)
        {
            throw new CyberPanelApiException(
                call.Command,
                CyberPanelFailureKind.UnrecognisedRefusal,
                reply.HttpStatus,
                "the panel refused for a reason the plugin does not recognise");
        }

        _logger.LogWarning("CyberPanel {Command} was refused ({Reason}).", call.Command, known);
        return known;
    }

    /// <summary>Stops the operation when the answer says that the saved credentials are not accepted.</summary>
    /// <param name="call">The command.</param>
    /// <param name="reply">The answer.</param>
    /// <exception cref="CyberPanelApiException">The sentence says the credentials are not accepted.</exception>
    private void ThrowIfCredentialsRejected(CyberPanelCall call, CyberPanelReplyWire reply)
    {
        if (CyberPanelRefusals.IsCredentialRejection(reply.Field(CyberPanelFields.ErrorMessage), call.CallerInputs))
        {
            _logger.LogWarning(
                "CyberPanel {Command} did not accept the credentials (HTTP {Status}).",
                call.Command,
                reply.HttpStatus);
            throw CredentialsRejected(call, reply.HttpStatus);
        }
    }

    /// <summary>Sends one command and reads its answer.</summary>
    /// <param name="call">The command.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The flattened answer, whatever its status member says.</returns>
    /// <exception cref="CyberPanelApiException">
    /// The panel could not be reached or answered too slowly, the answer came from another host, is too large, is a
    /// server error, an HTTP 401 or 403, or is not the panel's JSON.
    /// </exception>
    private async Task<CyberPanelReplyWire> SendAsync(CyberPanelCall call, CancellationToken ct)
    {
        using var message = BuildRequest(call);
        using var response = await PostAsync(message, call.Command, ct);
        var status = (int)response.StatusCode;

        // A redirect to another host must not be followed: its answer is not the panel's, whatever status it carries,
        // and its body is not read.
        if (!CameFrom(response))
        {
            throw new CyberPanelApiException(
                call.Command,
                CyberPanelFailureKind.UnexpectedHost,
                status,
                "the answer did not come from the panel's address");
        }

        ThrowForStatus(call, response.StatusCode);

        // The panel writes its refusals as JSON with a 4xx status too (a wrong user is a 400 or a 404 on the
        // connection test), so the body is read for any status that is not decided above.
        var text = await ReadBodyAsync(response, call.Command, ct);
        return CyberPanelReplyReader.Read(call.Command, status, text);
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
            throw CredentialsRejected(call, status);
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
    /// Sends the request and reads the headers of the answer, wrapping a failed connection and a wait the transport's
    /// own timeout cut off.
    /// </summary>
    /// <param name="message">The request.</param>
    /// <param name="command">The command that was called, for the failure.</param>
    /// <param name="ct">Cancellation token of the caller.</param>
    /// <returns>The response; the caller disposes it.</returns>
    /// <exception cref="CyberPanelApiException">
    /// The panel could not be reached, the connection broke, or the headers did not arrive in time.
    /// </exception>
    private async Task<HttpResponseMessage> PostAsync(HttpRequestMessage message, string command, CancellationToken ct)
    {
        try
        {
            return await _http.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, ct);
        }
        catch (OperationCanceledException ex) when (!ct.IsCancellationRequested)
        {
            // The caller did not cancel, so the client's own timeout fired: the outcome is unknown, not cancelled. The
            // fault is dropped like a transport fault: only the command and its type are logged.
            _logger.LogWarning(
                "CyberPanel {Command} timed out waiting for the panel ({ErrorType}).",
                command,
                ex.GetType().Name);
            throw new CyberPanelApiException(
                command,
                CyberPanelFailureKind.TimedOut,
                null,
                "the panel did not answer in time");
        }
        catch (Exception ex) when (IsTransportFault(ex))
        {
            throw TransportFailure(command, ex);
        }
    }

    /// <summary>
    /// Logs a failed connection and builds the failure that replaces it. The fault itself is dropped: its text and its
    /// inner exceptions can name the address or a credential, so only the command and the fault's type are recorded.
    /// </summary>
    /// <param name="command">The command that was called.</param>
    /// <param name="fault">The connection fault.</param>
    /// <returns>The exception to throw, with no inner exception.</returns>
    private CyberPanelApiException TransportFailure(string command, Exception fault)
    {
        _logger.LogWarning(
            "CyberPanel {Command} could not reach the panel ({ErrorType}).",
            command,
            fault.GetType().Name);
        return new CyberPanelApiException(
            command,
            CyberPanelFailureKind.TransportFailed,
            null,
            "the connection to the panel failed");
    }

    /// <summary>
    /// Reads an answer body as text, refusing one longer than <see cref="MaxResponseBytes"/> and one that does not
    /// arrive within <see cref="BodyTimeout"/>. A declared length over the limit is refused before a byte is read.
    /// </summary>
    /// <param name="response">The response, whose headers have arrived; the body is still on the wire.</param>
    /// <param name="command">The command that was called, for the failure message.</param>
    /// <param name="ct">Cancellation token of the caller.</param>
    /// <returns>The body, decoded as UTF-8.</returns>
    /// <exception cref="CyberPanelApiException">
    /// The body is longer than the limit, arrives too slowly, or the connection broke while it was read.
    /// </exception>
    private async Task<string> ReadBodyAsync(HttpResponseMessage response, string command, CancellationToken ct)
    {
        var status = (int)response.StatusCode;
        if (response.Content.Headers.ContentLength > MaxResponseBytes)
        {
            throw TooLarge(command, status);
        }

        using var deadline = new CancellationTokenSource(BodyTimeout, _timeProvider);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, deadline.Token);
        try
        {
            await using var stream = await response.Content.ReadAsStreamAsync(linked.Token);
            using var buffer = new MemoryStream();
            var chunk = new byte[ReadChunkBytes];
            int read;
            while ((read = await stream.ReadAsync(chunk, linked.Token)) > 0)
            {
                if (buffer.Length + read > MaxResponseBytes)
                {
                    throw TooLarge(command, status);
                }

                buffer.Write(chunk, 0, read);
            }

            return Encoding.UTF8.GetString(buffer.GetBuffer(), 0, (int)buffer.Length);
        }
        catch (OperationCanceledException) when (deadline.IsCancellationRequested && !ct.IsCancellationRequested)
        {
            throw new CyberPanelApiException(
                command,
                CyberPanelFailureKind.TimedOut,
                status,
                "the answer did not arrive in time");
        }
        catch (Exception ex) when (IsTransportFault(ex))
        {
            throw TransportFailure(command, ex);
        }
    }

    /// <summary>Builds the failure for an answer longer than the plugin reads.</summary>
    /// <param name="command">The command that was called.</param>
    /// <param name="status">The HTTP status of the answer.</param>
    /// <returns>The exception to throw.</returns>
    private static CyberPanelApiException TooLarge(string command, int status)
    {
        return new CyberPanelApiException(
            command,
            CyberPanelFailureKind.ResponseTooLarge,
            status,
            "the answer is too large");
    }
}
