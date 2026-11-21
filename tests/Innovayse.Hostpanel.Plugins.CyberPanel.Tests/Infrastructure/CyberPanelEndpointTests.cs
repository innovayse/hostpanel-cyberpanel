using Hostpanel.Sdk.Plugins.Provisioning;
using Innovayse.Hostpanel.Plugins.CyberPanel.Infrastructure.Configuration;
using Innovayse.Hostpanel.Plugins.CyberPanel.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.CyberPanel.Tests.Infrastructure;

/// <summary>Where the plugin sends its commands and what it signs them with.</summary>
public sealed class CyberPanelEndpointTests
{
    /// <summary>Builds a saved server with the given address parts.</summary>
    /// <param name="hostname">The host name.</param>
    /// <param name="port">The port, or <see langword="null"/> for the default.</param>
    /// <param name="useSsl">Whether the server is reached over HTTPS.</param>
    /// <param name="username">The user.</param>
    /// <param name="token">The API token.</param>
    /// <returns>The server.</returns>
    private static PanelServerConnection Server(
        string hostname = "cp.example.test",
        int? port = null,
        bool useSsl = true,
        string? username = "admin",
        string? token = "secret-value-1")
    {
        return new PanelServerConnection(7, "server-one", hostname, null, port, useSsl, username, null, token);
    }

    /// <summary>Without a saved port the address uses the panel's own port, over HTTPS.</summary>
    [Fact]
    public void TryCreate_NoPort_UsesTheDefaultPort()
    {
        var endpoint = CyberPanelEndpoint.TryCreate(Server());

        Assert.NotNull(endpoint);
        Assert.Equal("https://cp.example.test:8090/", endpoint.BaseAddress.ToString());
        Assert.Equal("https://cp.example.test:8090/api/createWebsite", endpoint.CommandUri("createWebsite").ToString());
    }

    /// <summary>A saved port and the plain HTTP setting are honoured.</summary>
    [Fact]
    public void TryCreate_PortAndPlainHttp_AreHonoured()
    {
        var endpoint = CyberPanelEndpoint.TryCreate(Server(port: 9443, useSsl: false));

        Assert.NotNull(endpoint);
        Assert.Equal("http://cp.example.test:9443/", endpoint.BaseAddress.ToString());
    }

    /// <summary>An IPv6 literal is written in brackets, the way the SDK builds the address of a server.</summary>
    [Fact]
    public void TryCreate_Ipv6Host_IsBracketed()
    {
        var endpoint = CyberPanelEndpoint.TryCreate(Server(hostname: "2001:db8::1"));

        Assert.NotNull(endpoint);
        Assert.Equal("https://[2001:db8::1]:8090/", endpoint.BaseAddress.ToString());
    }

    /// <summary>A server that cannot be called gives no endpoint, so nothing is sent.</summary>
    /// <param name="hostname">The host name.</param>
    /// <param name="port">The port.</param>
    /// <param name="username">The user.</param>
    /// <param name="token">The token.</param>
    [Theory]
    [InlineData("", null, "admin", "secret-value-1")]
    [InlineData("exa mple.test", null, "admin", "secret-value-1")]
    [InlineData("example.test/path", null, "admin", "secret-value-1")]
    [InlineData("cp.example.test%2e", null, "admin", "secret-value-1")]
    [InlineData("cp.example.test%20", null, "admin", "secret-value-1")]
    [InlineData("cp.example.test\t", null, "admin", "secret-value-1")]
    [InlineData("user@cp.example.test", null, "admin", "secret-value-1")]
    [InlineData("cp.example.test?x=1", null, "admin", "secret-value-1")]
    [InlineData("cp.example.test", 0, "admin", "secret-value-1")]
    [InlineData("cp.example.test", 65536, "admin", "secret-value-1")]
    [InlineData("cp.example.test", null, null, "secret-value-1")]
    [InlineData("cp.example.test", null, "", "secret-value-1")]
    [InlineData("cp.example.test", null, "admin", null)]
    [InlineData("cp.example.test", null, "admin", "")]
    [InlineData("cp.example.test", null, "adm\nin", "secret-value-1")]
    [InlineData("cp.example.test", null, "admin", "secret\tvalue")]
    public void TryCreate_UnusableServer_GivesNothing(string hostname, int? port, string? username, string? token)
    {
        Assert.Null(CyberPanelEndpoint.TryCreate(Server(hostname, port, true, username, token)));
    }

    /// <summary>
    /// A user or a token with a lone surrogate gives no endpoint, because the body could not be written.
    /// </summary>
    [Fact]
    public void TryCreate_LoneSurrogateInTheCredentials_GivesNothing()
    {
        var lone = ((char)0xD800).ToString();

        Assert.Null(CyberPanelEndpoint.TryCreate(Server(username: "ad" + lone)));
        Assert.Null(CyberPanelEndpoint.TryCreate(Server(token: "tok" + lone)));
    }

    /// <summary>
    /// The credentials come out as the two members the caller names, and the endpoint prints without the secret.
    /// </summary>
    [Fact]
    public void Credentials_GiveTheMembersAndThePrintedFormHidesTheSecret()
    {
        var endpoint = CyberPanelEndpoint.TryCreate(Server(token: FakeCyberPanel.AdminSecret));

        Assert.NotNull(endpoint);
        var members = endpoint.Credentials("adminUser", "adminPass").ToList();
        Assert.Equal(new KeyValuePair<string, string>("adminUser", "admin"), members[0]);
        Assert.Equal(new KeyValuePair<string, string>("adminPass", FakeCyberPanel.AdminSecret), members[1]);
        Assert.DoesNotContain(FakeCyberPanel.AdminSecret, endpoint.ToString(), StringComparison.Ordinal);
        ProvisioningContract.AssertHidesSecrets(endpoint, FakeCyberPanel.AdminSecret);
    }
}
