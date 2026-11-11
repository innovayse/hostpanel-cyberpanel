using System.Net;
using Hostpanel.Sdk.Plugins.Enums;
using Innovayse.Hostpanel.Plugins.CyberPanel.Domain;
using Innovayse.Hostpanel.Plugins.CyberPanel.Domain.Exceptions;
using Innovayse.Hostpanel.Plugins.CyberPanel.Infrastructure;
using Innovayse.Hostpanel.Plugins.CyberPanel.Infrastructure.Configuration;
using Innovayse.Hostpanel.Plugins.CyberPanel.Infrastructure.Exceptions;
using Innovayse.Hostpanel.Plugins.CyberPanel.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.CyberPanel.Tests.Infrastructure;

/// <summary>The client against the fake panel: what it sends, how it reads the answers, and what a failure reveals.</summary>
public sealed class CyberPanelApiClientTests
{
    /// <summary>The fake panel the client talks to.</summary>
    private readonly FakeCyberPanel _panel = new();

    /// <summary>Builds a client for the fake panel.</summary>
    /// <param name="secret">The password to sign with; the fake accepts <see cref="FakeCyberPanel.AdminSecret"/>.</param>
    /// <returns>The client.</returns>
    private CyberPanelApiClient Client(string secret = FakeCyberPanel.AdminSecret)
    {
        var endpoint = CyberPanelEndpoint.TryCreate(ProviderHarness.Server(secret))
            ?? throw new InvalidOperationException("The sample server must give an endpoint.");
        return new CyberPanelApiClient(new HttpClient(_panel, disposeHandler: false), endpoint, new RecordingLogger<CyberPanelApiClient>());
    }

    /// <summary>Every command is a POST of a JSON body to <c>/api/{command}</c> with the credentials in the body and nowhere else.</summary>
    [Fact]
    public async Task Command_IsAPostWithTheCredentialsInTheBodyOnly()
    {
        await Client().VerifyConnectionAsync(CancellationToken.None);
        await Client().ListPackagesAsync(CancellationToken.None);
        await Client().ListWebsitesAsync(CancellationToken.None);

        Assert.Equal(3, _panel.Requests.Count);
        Assert.All(_panel.Requests, request =>
        {
            Assert.Equal(HttpMethod.Post, request.Method);
            Assert.Equal("https", request.Scheme);
            Assert.Equal("cp.example.test", request.Host);
            Assert.Equal(8090, request.Port);
            Assert.Equal("https://cp.example.test:8090/api/" + request.Command, request.Address);
            Assert.DoesNotContain(FakeCyberPanel.AdminSecret, request.Address, StringComparison.Ordinal);
            Assert.False(request.HasAuthorizationHeader);
        });
        Assert.Equal(FakeCyberPanel.AdminSecret, _panel.Requests[0].Body["adminPass"]);
        Assert.Equal("admin", _panel.Requests[0].Body["adminUser"]);
    }

    /// <summary>The website list command is signed with the member names that command reads.</summary>
    [Fact]
    public async Task ListWebsites_SignsWithTheLoginMembers()
    {
        await Client().ListWebsitesAsync(CancellationToken.None);

        var body = Assert.Single(_panel.Requests).Body;
        Assert.Equal("admin", body["username"]);
        Assert.Equal(FakeCyberPanel.AdminSecret, body["password"]);
        Assert.DoesNotContain("adminUser", body.Keys);
    }

    /// <summary>The connection test passes for the right credentials.</summary>
    [Fact]
    public async Task VerifyConnection_RightCredentials_Completes()
    {
        await Client().VerifyConnectionAsync(CancellationToken.None);

        Assert.Equal(1, _panel.CountOf("verifyConn"));
    }

    /// <summary>A wrong password is rejected, whether the panel says it with HTTP 401 or with a status member of 0.</summary>
    [Fact]
    public async Task VerifyConnection_WrongCredentials_AreRejected()
    {
        await Assert.ThrowsAsync<CyberPanelAccessRejectedException>(() => Client("wrong-password").VerifyConnectionAsync(CancellationToken.None));

        _panel.ForcedBody = """{"verifyConn":0,"error_message":"Administrator not found."}""";
        await Assert.ThrowsAsync<CyberPanelAccessRejectedException>(() => Client().VerifyConnectionAsync(CancellationToken.None));
    }

    /// <summary>An answer that is not the connection test of the panel is an unknown outcome, not a wrong password.</summary>
    [Fact]
    public async Task VerifyConnection_ForeignAnswer_Throws()
    {
        _panel.ForcedBody = """{"hello":"world"}""";

        await Assert.ThrowsAsync<CyberPanelApiException>(() => Client().VerifyConnectionAsync(CancellationToken.None));
    }

    /// <summary>The website list is read with the package of each website.</summary>
    [Fact]
    public async Task ListWebsites_ReadsTheDomainsAndPackages()
    {
        _panel.AddAccount("acme01", "example.test", "business");
        _panel.AddAccount("shop02", "shop.example.test");

        var result = await Client().ListWebsitesAsync(CancellationToken.None);

        Assert.Null(result.Refusal);
        Assert.Equal(
            new[] { new CyberPanelWebsite("example.test", "business"), new CyberPanelWebsite("shop.example.test", "starter") },
            result.Value.ToArray());
    }

    /// <summary>A list answer that holds no website list, or a website without a domain, is not the panel's list.</summary>
    /// <param name="body">The body the panel answers.</param>
    [Theory]
    [InlineData("""{"fetchStatus":1,"error_message":"None"}""")]
    [InlineData("""{"fetchStatus":1,"data":"[{\"package\":\"starter\"}]"}""")]
    [InlineData("""{"fetchStatus":1,"data":"not json"}""")]
    public async Task ListWebsites_MalformedList_Throws(string body)
    {
        _panel.ForcedBody = body;

        await Assert.ThrowsAsync<CyberPanelApiException>(() => Client().ListWebsitesAsync(CancellationToken.None));
    }

    /// <summary>The package list is the names the panel gives.</summary>
    [Fact]
    public async Task ListPackages_ReadsTheNames()
    {
        var result = await Client().ListPackagesAsync(CancellationToken.None);

        Assert.Null(result.Refusal);
        Assert.Equal(new[] { "starter", "business" }, result.Value.ToArray());
    }

    /// <summary>A refused package list is a classified refusal.</summary>
    [Fact]
    public async Task ListPackages_Refused_IsAClassifiedRefusal()
    {
        _panel.RefuseWith["listPackage"] = "You are not authorized to access this resource.";

        var result = await Client().ListPackagesAsync(CancellationToken.None);

        Assert.Equal(PanelRefusalReason.AccessDenied, result.Refusal);
    }

    /// <summary>A user that exists is read with its administrator flag, and one that does not is nothing.</summary>
    [Fact]
    public async Task FindUser_ReadsTheUserOrNothing()
    {
        _panel.AddUser("acme01");

        Assert.Equal(new CyberPanelUser(false), await Client().FindUserAsync("acme01", CancellationToken.None));
        Assert.Equal(new CyberPanelUser(true), await Client().FindUserAsync("admin", CancellationToken.None));
        Assert.Null(await Client().FindUserAsync("ghost01", CancellationToken.None));
    }

    /// <summary>A user lookup that answers neither a user nor "none", or does not say what the user is, leaves the outcome unknown.</summary>
    /// <param name="body">The body the panel answers.</param>
    [Theory]
    [InlineData("""{"status":0,"error_message":"Something else went wrong"}""")]
    [InlineData("""{"status":1,"error_message":"None"}""")]
    [InlineData("""{"hello":"world"}""")]
    public async Task FindUser_UnclearAnswer_Throws(string body)
    {
        _panel.ForcedBody = body;

        await Assert.ThrowsAsync<CyberPanelApiException>(() => Client().FindUserAsync("acme01", CancellationToken.None));
    }

    /// <summary>The create command carries the owner, the password, the domain, the address and the package.</summary>
    [Fact]
    public async Task CreateWebsite_SendsTheMembersTheCommandReads()
    {
        var result = await Client().CreateWebsiteAsync(
            new CyberPanelNewSite("acme01", ProviderHarness.SamplePassword, "owner@example.test", "example.test", "starter"),
            CancellationToken.None);

        Assert.Null(result.Refusal);
        var body = Assert.Single(_panel.Requests).Body;
        Assert.Equal("acme01", body["websiteOwner"]);
        Assert.Equal(ProviderHarness.SamplePassword, body["ownerPassword"]);
        Assert.Equal("example.test", body["domainName"]);
        Assert.Equal("owner@example.test", body["ownerEmail"]);
        Assert.Equal("starter", body["packageName"]);
    }

    /// <summary>The suspension command states the wanted state in the words the panel reads.</summary>
    [Fact]
    public async Task SetWebsiteSuspended_SendsTheWantedState()
    {
        _panel.AddAccount("acme01");

        await Client().SetWebsiteSuspendedAsync("example.test", true, CancellationToken.None);
        Assert.Equal("Suspend", _panel.Requests[0].Body["state"]);
        Assert.True(_panel.FindSite("example.test")?.Suspended);

        await Client().SetWebsiteSuspendedAsync("example.test", false, CancellationToken.None);
        Assert.Equal("Un-Suspend", _panel.Requests[1].Body["state"]);
        Assert.False(_panel.FindSite("example.test")?.Suspended);
    }

    /// <summary>The refusals the plugin knows come back as their reasons, whatever the command.</summary>
    /// <param name="sentence">The sentence the panel answers.</param>
    /// <param name="expected">The reason the plugin gives.</param>
    [Theory]
    [InlineData("You've reached maximum websites limit as a reseller.", PanelRefusalReason.LimitReached)]
    [InlineData("Invalid domain.", PanelRefusalReason.DomainInvalid)]
    [InlineData("You are not authorized to access this resource.", PanelRefusalReason.AccessDenied)]
    [InlineData("Package matching query does not exist.", PanelRefusalReason.PackageUnknown)]
    public async Task Command_KnownRefusal_IsClassified(string sentence, PanelRefusalReason expected)
    {
        _panel.RefuseWith["createWebsite"] = sentence;

        var result = await Client().CreateWebsiteAsync(
            new CyberPanelNewSite("acme01", ProviderHarness.SamplePassword, "owner@example.test", "example.test", "starter"),
            CancellationToken.None);

        Assert.Equal(expected, result.Refusal);
    }

    /// <summary>A package name that is itself a known sentence cannot decide the reason when the panel echoes it, so the refusal is not recognised and throws.</summary>
    [Fact]
    public async Task Command_RefusalThatEchoesTheCaller_IsNotClassifiedByTheEcho()
    {
        _panel.AddAccount("acme01");
        _panel.RefuseWith["changePackageAPI"] = "Failed for package Invalid domain";

        await Assert.ThrowsAsync<CyberPanelApiException>(() => Client().ChangePackageAsync("example.test", "Invalid domain", CancellationToken.None));
    }

    /// <summary>A refusal the plugin does not recognise throws, so the host retries instead of acting on a guess.</summary>
    [Fact]
    public async Task Command_UnknownRefusal_Throws()
    {
        _panel.RefuseWith["changeUserPassAPI"] = "Internal server error: the disk is full";

        var failure = await Assert.ThrowsAsync<CyberPanelApiException>(() => Client().ChangePasswordAsync("acme01", "Fresh-pass-6071", CancellationToken.None));

        Assert.DoesNotContain("disk", failure.Message, StringComparison.Ordinal);
    }

    /// <summary>A sentence that says the credentials are not accepted throws the access exception for any command.</summary>
    [Fact]
    public async Task Command_WrongCredentials_ThrowAccessRejected()
    {
        await Assert.ThrowsAsync<CyberPanelAccessRejectedException>(() => Client("wrong-password").ListWebsitesAsync(CancellationToken.None));
        await Assert.ThrowsAsync<CyberPanelAccessRejectedException>(() => Client("wrong-password").ListPackagesAsync(CancellationToken.None));
        await Assert.ThrowsAsync<CyberPanelAccessRejectedException>(() => Client("wrong-password").FindUserAsync("acme01", CancellationToken.None));
        await Assert.ThrowsAsync<CyberPanelAccessRejectedException>(() => Client("wrong-password").DeleteUserAsync("acme01", CancellationToken.None));
    }

    /// <summary>HTTP 401 and 403 mean the credentials are not accepted.</summary>
    /// <param name="status">The status the panel answers.</param>
    [Theory]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.Forbidden)]
    public async Task Command_Http401Or403_ThrowAccessRejected(HttpStatusCode status)
    {
        _panel.ForcedStatus = status;

        await Assert.ThrowsAsync<CyberPanelAccessRejectedException>(() => Client().ListWebsitesAsync(CancellationToken.None));
    }

    /// <summary>A deletion the panel reports as still running is an unknown outcome.</summary>
    [Fact]
    public async Task DeleteWebsite_StillRunning_Throws()
    {
        _panel.AddAccount("acme01");
        _panel.WebsiteDeletionIsPending = true;

        await Assert.ThrowsAsync<CyberPanelApiException>(() => Client().DeleteWebsiteAsync("example.test", CancellationToken.None));
    }

    /// <summary>A server error, a page that is not JSON and an answer that is too large throw a message that holds nothing of the exchange.</summary>
    /// <param name="status">The status the panel answers.</param>
    /// <param name="body">The body the panel answers.</param>
    [Theory]
    [InlineData(HttpStatusCode.InternalServerError, "trace acme01 panel-admin-pass-4821")]
    [InlineData(HttpStatusCode.BadGateway, "")]
    [InlineData(HttpStatusCode.OK, "<html>panel-admin-pass-4821 acme01</html>")]
    [InlineData(HttpStatusCode.NotFound, "<html>acme01</html>")]
    public async Task Command_ServerErrorOrForeignPage_ThrowsWithoutSecrets(HttpStatusCode status, string body)
    {
        _panel.ForcedStatus = status;
        _panel.ForcedBody = body;

        var failure = await Assert.ThrowsAsync<CyberPanelApiException>(() => Client().ChangePasswordAsync("acme01", "Fresh-pass-6071", CancellationToken.None));

        foreach (var forbidden in new[] { FakeCyberPanel.AdminSecret, "Fresh-pass-6071", "acme01", "cp.example.test", "trace" })
        {
            Assert.DoesNotContain(forbidden, failure.Message, StringComparison.Ordinal);
        }
    }

    /// <summary>An answer longer than the limit is refused, by its declared length, before it is held in memory.</summary>
    [Fact]
    public async Task Command_AnswerOverTheLimit_Throws()
    {
        _panel.OversizedBodyBytes = checked((int)CyberPanelApiClient.MaxResponseBytes + 1);

        await Assert.ThrowsAsync<CyberPanelApiException>(() => Client().ListWebsitesAsync(CancellationToken.None));
    }

    /// <summary>A cancelled token stops the call and passes the cancellation on.</summary>
    [Fact]
    public async Task Command_Cancelled_PassesTheCancellationOn()
    {
        using var source = new CancellationTokenSource();
        await source.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Client().ListWebsitesAsync(source.Token));
        Assert.Empty(_panel.Requests);
    }
}
