using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Hostpanel.Sdk.Plugins.Enums;
using Innovayse.Hostpanel.Plugins.CyberPanel.Application.Interfaces;
using Innovayse.Hostpanel.Plugins.CyberPanel.Domain;
using Innovayse.Hostpanel.Plugins.CyberPanel.Domain.Exceptions;
using Innovayse.Hostpanel.Plugins.CyberPanel.Infrastructure.Configuration;
using Innovayse.Hostpanel.Plugins.CyberPanel.Infrastructure.Dtos;
using Innovayse.Hostpanel.Plugins.CyberPanel.Infrastructure.Exceptions;
using Microsoft.Extensions.Logging;

namespace Innovayse.Hostpanel.Plugins.CyberPanel.Infrastructure;

/// <summary>
/// Calls one CyberPanel server's API over the client the host's transport provides. Every command is a POST of a JSON
/// body that carries the API user's credentials, so no secret ever sits in an address. It logs the command and the HTTP
/// status and nothing the panel said. A refusal it understands is a result; a credential the panel does not accept, and
/// every failure it cannot interpret, is an exception, so the host retries instead of acting on a guess.
/// </summary>
internal sealed class CyberPanelApiClient : ICyberPanelApi
{
    /// <summary>The most bytes of an answer the client reads; a longer answer is not the panel's API. The website list of a large server is the biggest answer.</summary>
    public const long MaxResponseBytes = 16 * 1024 * 1024;

    /// <summary>The size of the buffer an answer is read through.</summary>
    private const int ReadChunkBytes = 81920;

    /// <summary>The media type the plugin sends and asks the panel to answer in.</summary>
    private const string JsonMediaType = "application/json";

    /// <summary>The client from the host's transport; the host owns its connection pool.</summary>
    private readonly HttpClient _http;

    /// <summary>Where the server answers and the credentials the commands are signed with.</summary>
    private readonly CyberPanelEndpoint _endpoint;

    /// <summary>Structured logger; it never receives a credential, a name or a panel sentence.</summary>
    private readonly ILogger _logger;

    /// <summary>Initializes the client.</summary>
    /// <param name="http">The client created by the host's transport for this operation.</param>
    /// <param name="endpoint">Where the server answers and the credentials to sign with.</param>
    /// <param name="logger">Structured logger.</param>
    public CyberPanelApiClient(HttpClient http, CyberPanelEndpoint endpoint, ILogger logger)
    {
        _http = http;
        _endpoint = endpoint;
        _logger = logger;
    }

    /// <inheritdoc/>
    public string ControlPanelUrl => _endpoint.BaseAddress.ToString();

    /// <inheritdoc/>
    /// <exception cref="CyberPanelApiException">The answer is not the panel's connection test.</exception>
    public async Task VerifyConnectionAsync(CancellationToken ct)
    {
        var reply = await SendAsync(new CyberPanelCall(CyberPanelCommands.VerifyConnection, CyberPanelFields.VerifyConnectionStatus, [], []), ct);

        // An answer without the member is not the connection test of the panel at all, and the outcome is then unknown.
        var verified = reply.Number(CyberPanelFields.VerifyConnectionStatus)
            ?? throw new CyberPanelApiException(CyberPanelCommands.VerifyConnection, reply.HttpStatus, "the answer is not the connection test's");

        // The panel answers a wrong user or password with status 0 and a 4xx code; either way the saved credentials are not accepted.
        if (verified != CyberPanelFields.Done)
        {
            throw new CyberPanelAccessRejectedException(CyberPanelCommands.VerifyConnection);
        }
    }

    /// <inheritdoc/>
    /// <exception cref="CyberPanelApiException">The panel accepted the command but the list is not the list of websites.</exception>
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
            ?? throw new CyberPanelApiException(call.Command, status, "the answer holds no website list");
        var websites = new List<CyberPanelWebsite>();
        foreach (var wire in CyberPanelReplyReader.ReadWebsites(call.Command, status, text))
        {
            if (string.IsNullOrEmpty(wire.Website))
            {
                throw new CyberPanelApiException(call.Command, status, "a website of the list has no domain");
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
    /// <exception cref="CyberPanelApiException">The panel answered neither a user nor that the user is missing.</exception>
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
                ?? throw new CyberPanelApiException(call.Command, reply.HttpStatus, "the answer does not say whether the user is an administrator");
            return new CyberPanelUser(admin == CyberPanelFields.Done);
        }

        ThrowIfCredentialsRejected(call, reply);
        if (string.Equals(reply.Field(CyberPanelFields.ErrorMessage), CyberPanelFields.UserMissing, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        throw new CyberPanelApiException(call.Command, reply.HttpStatus, "the panel answered neither a user nor that none exists");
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
        return CommandAsync(
            new CyberPanelCall(
                CyberPanelCommands.WebsiteStatus,
                CyberPanelFields.WebsiteStatus,
                [
                    Pair(CyberPanelFields.WebsiteName, domain),
                    Pair(CyberPanelFields.State, suspended ? CyberPanelFields.StateSuspend : CyberPanelFields.StateActivate),
                ],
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
                [
                    Pair(CyberPanelFields.WebsiteName, domain),
                    Pair(CyberPanelFields.PackageName, packageName),
                ],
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
                [
                    Pair(CyberPanelFields.WebsiteOwner, username),
                    Pair(CyberPanelFields.OwnerPassword, password),
                ],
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

    /// <summary>Sends a command that returns nothing and turns the answer into accepted or a classified refusal.</summary>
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
    /// <returns>The answer when its status member says the command was carried out, otherwise the classified refusal.</returns>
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
    /// <exception cref="CyberPanelAccessRejectedException">The sentence says the credentials are not accepted.</exception>
    /// <exception cref="CyberPanelApiException">The command is still running, or the sentence is not one the plugin knows.</exception>
    private PanelRefusalReason Reject(CyberPanelCall call, CyberPanelReplyWire reply)
    {
        ThrowIfCredentialsRejected(call, reply);

        // A deletion that was started and is still running has neither failed nor finished, so the outcome is unknown.
        if (reply.Number(call.StatusField) == CyberPanelFields.Pending)
        {
            throw new CyberPanelApiException(call.Command, reply.HttpStatus, "the panel is still working on the command");
        }

        var reason = CyberPanelRefusals.Classify(reply.Field(CyberPanelFields.ErrorMessage), call.CallerInputs);
        if (reason is not { } known)
        {
            throw new CyberPanelApiException(call.Command, reply.HttpStatus, "the panel refused for a reason the plugin does not recognise");
        }

        _logger.LogWarning("CyberPanel {Command} was refused ({Reason}).", call.Command, known);
        return known;
    }

    /// <summary>Stops the operation when the answer says that the saved credentials are not accepted.</summary>
    /// <param name="call">The command.</param>
    /// <param name="reply">The answer.</param>
    /// <exception cref="CyberPanelAccessRejectedException">The sentence says the credentials are not accepted.</exception>
    private void ThrowIfCredentialsRejected(CyberPanelCall call, CyberPanelReplyWire reply)
    {
        if (CyberPanelRefusals.IsCredentialRejection(reply.Field(CyberPanelFields.ErrorMessage), call.CallerInputs))
        {
            _logger.LogWarning("CyberPanel {Command} did not accept the credentials (HTTP {Status}).", call.Command, reply.HttpStatus);
            throw new CyberPanelAccessRejectedException(call.Command);
        }
    }

    /// <summary>Sends one command and reads its answer.</summary>
    /// <param name="call">The command.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The flattened answer, whatever its status member says.</returns>
    /// <exception cref="CyberPanelAccessRejectedException">The panel answered HTTP 401 or 403.</exception>
    /// <exception cref="CyberPanelApiException">The panel answered a server error, or something that is not its JSON.</exception>
    private async Task<CyberPanelReplyWire> SendAsync(CyberPanelCall call, CancellationToken ct)
    {
        var body = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (name, value) in _endpoint.Credentials(call.UserField, call.PasswordField).Concat(call.Arguments))
        {
            body[name] = value;
        }

        using var message = new HttpRequestMessage(HttpMethod.Post, _endpoint.CommandUri(call.Command))
        {
            Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, JsonMediaType),
        };
        message.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue(JsonMediaType));

        using var response = await _http.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, ct);
        var status = (int)response.StatusCode;
        if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
        {
            _logger.LogWarning("CyberPanel {Command} was not allowed (HTTP {Status}).", call.Command, status);
            throw new CyberPanelAccessRejectedException(call.Command);
        }

        if (status >= (int)HttpStatusCode.InternalServerError)
        {
            throw new CyberPanelApiException(call.Command, status, "unexpected status");
        }

        // The panel writes its refusals as JSON with a 4xx status too (a wrong user is a 401 or a 404), so the body is read for any non-server status.
        var text = await ReadBodyAsync(response.Content, call.Command, status, ct);
        return CyberPanelReplyReader.Read(call.Command, status, text);
    }

    /// <summary>Reads an answer body as text, refusing one longer than <see cref="MaxResponseBytes"/>.</summary>
    /// <param name="content">The answer's content; the response was requested with the headers first, so the body is still on the wire.</param>
    /// <param name="command">The command that was called, for the failure message.</param>
    /// <param name="status">The HTTP status, for the failure message.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The body, decoded as UTF-8.</returns>
    /// <exception cref="CyberPanelApiException">The body is longer than the limit, by its declared length or while it is read.</exception>
    private static async Task<string> ReadBodyAsync(HttpContent content, string command, int status, CancellationToken ct)
    {
        if (content.Headers.ContentLength > MaxResponseBytes)
        {
            throw new CyberPanelApiException(command, status, "the answer is too large");
        }

        await using var stream = await content.ReadAsStreamAsync(ct);
        using var buffer = new MemoryStream();
        var chunk = new byte[ReadChunkBytes];
        int read;
        while ((read = await stream.ReadAsync(chunk, ct)) > 0)
        {
            if (buffer.Length + read > MaxResponseBytes)
            {
                throw new CyberPanelApiException(command, status, "the answer is too large");
            }

            buffer.Write(chunk, 0, read);
        }

        return Encoding.UTF8.GetString(buffer.GetBuffer(), 0, (int)buffer.Length);
    }
}
