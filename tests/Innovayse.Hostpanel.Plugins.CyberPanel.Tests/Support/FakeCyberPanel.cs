using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace Innovayse.Hostpanel.Plugins.CyberPanel.Tests.Support;

/// <summary>
/// The fake CyberPanel: an HTTP handler that keeps users and websites in memory and answers the API commands the plugin
/// calls, with the member names and sentences of CyberPanel's source. Like the real panel it answers most refusals with
/// HTTP 200 and a status member of 0, it checks the credentials in the body, and it finishes a website in the
/// background, so a website can be missing while its owner exists. Every request is recorded. Like a real HTTP stack it
/// names the request on every response, unless a test asks it not to.
/// </summary>
internal sealed class FakeCyberPanel : HttpMessageHandler
{
    /// <summary>The administrator the fake accepts.</summary>
    public const string AdminName = "admin";

    /// <summary>The password of <see cref="AdminName"/>; synthetic.</summary>
    public const string AdminSecret = "panel-admin-pass-4821";

    /// <summary>The session token the connection test answers with; synthetic.</summary>
    public const string ApiToken = "api-token-secret-5521";

    /// <summary>The sentence of the panel for credentials it does not accept.</summary>
    public const string NotAuthorizedSentence = "Could not authorize access to API.";

    /// <summary>The sentence of the panel for a user name it does not hold, on the commands that name a user.</summary>
    private const string AdministratorMissingSentence = "Administrator matching query does not exist.";

    /// <summary>The status member of each command, by command name.</summary>
    private static readonly Dictionary<string, string> StatusMembers = new(StringComparer.Ordinal)
    {
        ["verifyConn"] = "verifyConn",
        ["cyberPanelVersion"] = "getVersion",
        ["fetchAccountsFromRemoteServer"] = "fetchStatus",
        ["listPackage"] = "status",
        ["getUserInfo"] = "status",
        ["createWebsite"] = "createWebSiteStatus",
        ["submitWebsiteStatus"] = "websiteStatus",
        ["deleteWebsite"] = "websiteDeleteStatus",
        ["submitUserDeletion"] = "deleteStatus",
        ["changePackageAPI"] = "changePackage",
        ["changeUserPassAPI"] = "changeStatus",
    };

    /// <summary>The users, by user name.</summary>
    private readonly Dictionary<string, FakeUser> _users = new(StringComparer.Ordinal)
    {
        [AdminName] = new FakeUser { Password = AdminSecret, IsAdministrator = true },
    };

    /// <summary>The websites.</summary>
    private readonly List<FakeSite> _sites = [];

    /// <summary>Gets the package names the fake offers.</summary>
    public List<string> Packages { get; } = ["starter", "business"];

    /// <summary>Gets or sets the release the fake reports as its version.</summary>
    public string ReleaseVersion { get; set; } = "2.3";

    /// <summary>Gets or sets the build the fake reports as its version.</summary>
    public string Build { get; set; } = "5";

    /// <summary>Gets every request received, in order.</summary>
    public List<RecordedRequest> Requests { get; } = [];

    /// <summary>
    /// Gets the sentence a command is refused with, by command name; the command then changes nothing.
    /// </summary>
    public Dictionary<string, string> RefuseWith { get; } = new(StringComparer.Ordinal);

    /// <summary>Gets the commands that apply and then answer an error, the way a lost answer looks.</summary>
    public HashSet<string> ApplyThenFail { get; } = new(StringComparer.Ordinal);

    /// <summary>
    /// Gets or sets a status every request is answered with before it is looked at; <see langword="null"/> answers
    /// normally.
    /// </summary>
    public HttpStatusCode? ForcedStatus { get; set; }

    /// <summary>
    /// Gets or sets a body every request is answered with before it is looked at; <see langword="null"/> answers
    /// normally.
    /// </summary>
    public string? ForcedBody { get; set; }

    /// <summary>
    /// Gets or sets a stream every request is answered with as the body, or <see langword="null"/> to answer normally.
    /// The stream has no known length unless <see cref="ForcedContentLength"/> declares one.
    /// </summary>
    public Stream? ForcedStream { get; set; }

    /// <summary>
    /// Gets or sets the length the answer declares in its <c>Content-Length</c> header when it is sent as
    /// <see cref="ForcedStream"/>, or <see langword="null"/> to declare none.
    /// </summary>
    public long? ForcedContentLength { get; set; }

    /// <summary>
    /// Gets or sets the address every answer claims to come from, as after a redirect to another host, or
    /// <see langword="null"/> to answer from the address the request was sent to.
    /// </summary>
    public Uri? AnswerFromAddress { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the answers carry no request at all, as a response that was built
    /// without one.
    /// </summary>
    public bool OmitAnsweredRequest { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the panel never sends its headers, so the client's own timeout cuts the
    /// wait off the way the host's transport does.
    /// </summary>
    public bool HeaderTimeout { get; set; }

    /// <summary>
    /// Gets or sets how many website lists the panel answers without a website a create added, as when the background
    /// work has not registered it yet; <see cref="int.MaxValue"/> stands for a background job that never finishes.
    /// </summary>
    public int ListingsBeforeANewWebsiteAppears { get; set; }

    /// <summary>
    /// Gets or sets a value that makes the deletion of a website remove its owner too, as the panel does for a last
    /// website.
    /// </summary>
    public bool WebsiteDeletionRemovesTheOwner { get; set; }

    /// <summary>
    /// Gets or sets how many deletions of a website are answered as still running, changing nothing; the next one
    /// completes.
    /// </summary>
    public int PendingWebsiteDeletionAnswers { get; set; }

    /// <summary>
    /// Gets or sets an action run with the command name when a request arrives, before it is answered; a test uses it
    /// to change the panel in between two calls of the plugin.
    /// </summary>
    public Action<string>? OnRequest { get; set; }

    /// <summary>Adds a user.</summary>
    /// <param name="username">The user name.</param>
    /// <param name="administrator">Whether the user is an administrator.</param>
    /// <returns>The user, so a test can adjust it.</returns>
    public FakeUser AddUser(string username, bool administrator = false)
    {
        var user = new FakeUser { IsAdministrator = administrator };
        _users[username] = user;
        return user;
    }

    /// <summary>Adds an account: the owner and its website.</summary>
    /// <param name="username">The owner's user name.</param>
    /// <param name="domain">The domain of the website.</param>
    /// <param name="package">The package the website is on.</param>
    /// <param name="suspended">Whether the website starts suspended.</param>
    /// <returns>The website, so a test can adjust it.</returns>
    public FakeSite AddAccount(
        string username,
        string domain = "example.test",
        string package = "starter",
        bool suspended = false)
    {
        _users.TryAdd(username, new FakeUser());
        var site = new FakeSite { Domain = domain, Owner = username, Package = package, Suspended = suspended };
        _sites.Add(site);
        return site;
    }

    /// <summary>Removes a website, as when another administrator deletes it.</summary>
    /// <param name="domain">The domain.</param>
    public void RemoveSite(string domain)
    {
        _sites.RemoveAll(site => string.Equals(site.Domain, domain, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Finds a user.</summary>
    /// <param name="username">The user name.</param>
    /// <returns>The user, or <see langword="null"/> when the fake holds none.</returns>
    public FakeUser? FindUser(string username)
    {
        return _users.GetValueOrDefault(username);
    }

    /// <summary>Finds a website.</summary>
    /// <param name="domain">The domain.</param>
    /// <returns>The website, or <see langword="null"/> when the fake holds none.</returns>
    public FakeSite? FindSite(string domain)
    {
        return _sites.FirstOrDefault(site => string.Equals(site.Domain, domain, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Counts the requests of one command.</summary>
    /// <param name="command">The command name.</param>
    /// <returns>How many requests of that command arrived.</returns>
    public int CountOf(string command)
    {
        return Requests.Count(request => request.Command == command);
    }

    /// <summary>Answers one request and names the address the answer claims to come from.</summary>
    /// <param name="request">The request.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The answer.</returns>
    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        var response = await AnswerAsync(request, cancellationToken);
        if (AnswerFromAddress is { } other)
        {
            response.RequestMessage = new HttpRequestMessage(request.Method, other);
        }
        else if (!OmitAnsweredRequest)
        {
            response.RequestMessage = request;
        }

        return response;
    }

    /// <summary>Builds the failure of a command: its status member at 0 and the sentence.</summary>
    /// <param name="command">The command name.</param>
    /// <param name="sentence">The panel's sentence.</param>
    /// <returns>The members of the answer.</returns>
    private static Dictionary<string, object> Failure(string command, string sentence)
    {
        return new Dictionary<string, object> { [StatusMembers[command]] = 0, ["error_message"] = sentence };
    }

    /// <summary>Reads the JSON body of a request into text members.</summary>
    /// <param name="request">The request.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The members, or an empty set when the request has no JSON object body.</returns>
    private static async Task<Dictionary<string, string>> ReadBodyAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        var members = new Dictionary<string, string>(StringComparer.Ordinal);
        if (request.Content is null)
        {
            return members;
        }

        using var document = JsonDocument.Parse(await request.Content.ReadAsStringAsync(cancellationToken));
        foreach (var member in document.RootElement.EnumerateObject())
        {
            members[member.Name] = member.Value.ToString();
        }

        return members;
    }

    /// <summary>Builds an answer with a body.</summary>
    /// <param name="status">The HTTP status.</param>
    /// <param name="body">The body text.</param>
    /// <returns>The answer.</returns>
    private static HttpResponseMessage Answer(HttpStatusCode status, string body)
    {
        return new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
    }

    /// <summary>Builds an HTTP 200 answer whose body is read from a stream the test controls.</summary>
    /// <param name="body">The stream the body is read from.</param>
    /// <param name="declaredLength">The length to declare in the headers, or <see langword="null"/> for none.</param>
    /// <returns>The answer.</returns>
    private static HttpResponseMessage AnswerWithStream(Stream body, long? declaredLength)
    {
        var content = new StreamContent(body);
        content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        if (declaredLength is { } length)
        {
            content.Headers.ContentLength = length;
        }

        return new HttpResponseMessage(HttpStatusCode.OK) { Content = content };
    }

    /// <summary>Builds an answer from JSON members.</summary>
    /// <param name="status">The HTTP status.</param>
    /// <param name="members">The members of the object.</param>
    /// <returns>The answer.</returns>
    private static HttpResponseMessage Json(HttpStatusCode status, Dictionary<string, object> members)
    {
        return Answer(status, JsonSerializer.Serialize(members));
    }

    /// <summary>Answers a request the way the panel would and records it.</summary>
    /// <param name="request">The request.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The answer.</returns>
    private async Task<HttpResponseMessage> AnswerAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var uri = request.RequestUri ?? throw new InvalidOperationException("The request has no address.");
        var command = uri.Segments[^1];
        var body = await ReadBodyAsync(request, cancellationToken);
        Requests.Add(
            new RecordedRequest(
                request.Method,
                uri.Scheme,
                uri.Host,
                uri.Port,
                uri.ToString(),
                command,
                body,
                request.Headers.Authorization is not null));

        OnRequest?.Invoke(command);
        if (HeaderTimeout)
        {
            throw new TaskCanceledException("The fake panel did not answer in time.");
        }

        if (ForcedStream is not null)
        {
            return AnswerWithStream(ForcedStream, ForcedContentLength);
        }

        if (ForcedStatus is { } status)
        {
            return Answer(status, ForcedBody ?? string.Empty);
        }

        if (ForcedBody is { } forcedBody)
        {
            return Answer(HttpStatusCode.OK, forcedBody);
        }

        var credentials = command is "fetchAccountsFromRemoteServer" or "cyberPanelVersion"
            ? ("username", "password")
            : ("adminUser", "adminPass");
        var known = body.TryGetValue(credentials.Item1, out var user)
            && body.TryGetValue(credentials.Item2, out var secret)
            && _users.TryGetValue(user, out var admin)
            && admin.IsAdministrator
            && admin.Password == secret;
        if (!known)
        {
            if (command == "verifyConn")
            {
                return Json(
                    HttpStatusCode.Unauthorized,
                    new() { ["verifyConn"] = 0, ["error_message"] = NotAuthorizedSentence });
            }

            return Json(HttpStatusCode.OK, Failure(command, NotAuthorizedSentence));
        }

        if (RefuseWith.TryGetValue(command, out var sentence))
        {
            return Json(HttpStatusCode.OK, Failure(command, sentence));
        }

        var reply = Handle(command, body);
        return ApplyThenFail.Contains(command)
            ? Json(HttpStatusCode.OK, Failure(command, "Internal server error: the worker stopped"))
            : reply;
    }

    /// <summary>Carries out a command for the administrator and builds the panel's answer.</summary>
    /// <param name="command">The command name.</param>
    /// <param name="body">The members of the request.</param>
    /// <returns>The answer.</returns>
    private HttpResponseMessage Handle(string command, Dictionary<string, string> body)
    {
        switch (command)
        {
            case "verifyConn":
                return Json(HttpStatusCode.OK, new() { ["verifyConn"] = 1, ["apiToken"] = ApiToken });
            case "cyberPanelVersion":
                return Json(
                    HttpStatusCode.OK,
                    new()
                    {
                        ["getVersion"] = 1,
                        ["error_message"] = "none",
                        ["currentVersion"] = ReleaseVersion,
                        ["build"] = Build,
                    });
            case "listPackage":
                return Answer(HttpStatusCode.OK, JsonSerializer.Serialize(Packages));
            case "fetchAccountsFromRemoteServer":
                return ListWebsites();
            case "getUserInfo":
                return UserInfo(body["username"]);
            case "createWebsite":
                return CreateWebsite(body);
            case "submitWebsiteStatus":
                return SetStatus(body["websiteName"], body["state"]);
            case "deleteWebsite":
                return DeleteWebsite(body["domainName"]);
            case "submitUserDeletion":
                return DeleteUser(body["accountUsername"]);
            case "changePackageAPI":
                return ChangePackage(body["websiteName"], body["packageName"]);
            case "changeUserPassAPI":
                return ChangePassword(body["websiteOwner"], body["ownerPassword"]);
            default:
                return Answer(HttpStatusCode.NotFound, string.Empty);
        }
    }

    /// <summary>Answers the website list, whose entries the panel writes as a text that is itself JSON.</summary>
    /// <returns>The answer.</returns>
    private HttpResponseMessage ListWebsites()
    {
        var visible = _sites.Where(site => site.ListingsBeforeVisible == 0).ToList();
        foreach (var hidden in _sites.Where(site => site.ListingsBeforeVisible > 0))
        {
            hidden.ListingsBeforeVisible--;
        }

        var entries = visible.Select(
            site => new Dictionary<string, string>
            {
                ["website"] = site.Domain,
                ["php"] = "PHP 8.1",
                ["package"] = site.Package,
                ["email"] = "owner@example.test",
            });
        return Json(
            HttpStatusCode.OK,
            new() { ["fetchStatus"] = 1, ["error_message"] = "None", ["data"] = JsonSerializer.Serialize(entries) });
    }

    /// <summary>Answers the user lookup.</summary>
    /// <param name="username">The user name.</param>
    /// <returns>The answer.</returns>
    private HttpResponseMessage UserInfo(string username)
    {
        if (!_users.TryGetValue(username, out var user))
        {
            return Json(HttpStatusCode.OK, Failure("getUserInfo", "User does not exists."));
        }

        return Json(
            HttpStatusCode.OK,
            new()
            {
                ["status"] = 1,
                ["firstName"] = "Sample",
                ["email"] = "owner@example.test",
                ["adminStatus"] = user.IsAdministrator ? 1 : 0,
                ["error_message"] = "None",
            });
    }

    /// <summary>Answers a create the way the panel does: it takes the work and finishes it in the background.</summary>
    /// <param name="body">The members of the request.</param>
    /// <returns>The answer.</returns>
    private HttpResponseMessage CreateWebsite(Dictionary<string, string> body)
    {
        var owner = body["websiteOwner"];
        _users.TryAdd(owner, new FakeUser { Password = body["ownerPassword"] });
        if (FindSite(body["domainName"]) is null)
        {
            _sites.Add(
                new FakeSite
                {
                    Domain = body["domainName"],
                    Owner = owner,
                    Package = body["packageName"],
                    ListingsBeforeVisible = ListingsBeforeANewWebsiteAppears,
                });
        }

        return Json(
            HttpStatusCode.OK,
            new()
            {
                ["status"] = 1,
                ["createWebSiteStatus"] = 1,
                ["error_message"] = "None",
                ["tempStatusPath"] = "/home/cyberpanel/1234",
            });
    }

    /// <summary>Answers the suspension command.</summary>
    /// <param name="domain">The domain.</param>
    /// <param name="state">The wanted state, <c>Suspend</c> or <c>Un-Suspend</c>.</param>
    /// <returns>The answer.</returns>
    private HttpResponseMessage SetStatus(string domain, string state)
    {
        if (FindSite(domain) is not { } site)
        {
            return Json(HttpStatusCode.OK, Failure("submitWebsiteStatus", "Websites matching query does not exist."));
        }

        site.Suspended = state == "Suspend";
        return Json(HttpStatusCode.OK, new() { ["websiteStatus"] = 1, ["error_message"] = "None" });
    }

    /// <summary>Answers the website deletion.</summary>
    /// <param name="domain">The domain.</param>
    /// <returns>The answer.</returns>
    private HttpResponseMessage DeleteWebsite(string domain)
    {
        if (FindSite(domain) is not { } site)
        {
            return Json(HttpStatusCode.OK, Failure("deleteWebsite", "Websites matching query does not exist."));
        }

        if (PendingWebsiteDeletionAnswers > 0)
        {
            PendingWebsiteDeletionAnswers--;
            return Json(
                HttpStatusCode.OK,
                new()
                {
                    ["status"] = 1,
                    ["websiteDeleteStatus"] = 2,
                    ["state"] = "pending",
                    ["error_message"] = "Deletion is still running.",
                });
        }

        _sites.Remove(site);
        if (WebsiteDeletionRemovesTheOwner)
        {
            _users.Remove(site.Owner);
        }

        return Json(
            HttpStatusCode.OK,
            new()
            {
                ["status"] = 1,
                ["websiteDeleteStatus"] = 1,
                ["state"] = "completed",
                ["error_message"] = "None",
            });
    }

    /// <summary>Answers the user deletion.</summary>
    /// <param name="username">The user name.</param>
    /// <returns>The answer.</returns>
    private HttpResponseMessage DeleteUser(string username)
    {
        if (!_users.Remove(username))
        {
            return Json(HttpStatusCode.OK, Failure("submitUserDeletion", AdministratorMissingSentence));
        }

        return Json(HttpStatusCode.OK, new() { ["status"] = 1, ["deleteStatus"] = 1, ["error_message"] = "None" });
    }

    /// <summary>Answers the package change.</summary>
    /// <param name="domain">The domain.</param>
    /// <param name="package">The package.</param>
    /// <returns>The answer.</returns>
    private HttpResponseMessage ChangePackage(string domain, string package)
    {
        if (FindSite(domain) is not { } site)
        {
            return Json(HttpStatusCode.OK, Failure("changePackageAPI", "Websites matching query does not exist."));
        }

        if (!Packages.Contains(package))
        {
            return Json(HttpStatusCode.OK, Failure("changePackageAPI", "Package matching query does not exist."));
        }

        site.Package = package;
        return Json(HttpStatusCode.OK, new() { ["changePackage"] = 1, ["error_message"] = "None" });
    }

    /// <summary>Answers the password change.</summary>
    /// <param name="username">The user name.</param>
    /// <param name="password">The new password.</param>
    /// <returns>The answer.</returns>
    private HttpResponseMessage ChangePassword(string username, string password)
    {
        if (!_users.TryGetValue(username, out var user))
        {
            return Json(HttpStatusCode.OK, Failure("changeUserPassAPI", AdministratorMissingSentence));
        }

        user.Password = password;
        return Json(HttpStatusCode.OK, new() { ["changeStatus"] = 1, ["error_message"] = "None" });
    }
}
