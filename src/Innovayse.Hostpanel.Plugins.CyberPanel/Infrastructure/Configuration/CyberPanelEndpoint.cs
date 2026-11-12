using Hostpanel.Sdk.Plugins.Provisioning;
using Innovayse.Hostpanel.Plugins.CyberPanel.Domain;

namespace Innovayse.Hostpanel.Plugins.CyberPanel.Infrastructure.Configuration;

/// <summary>
/// Where one CyberPanel server answers and the credentials the plugin signs its commands with. The user name is a
/// CyberPanel administrator that may use the API, and the secret is that user's password; both travel in the JSON body
/// of every command. The secret never appears in <see cref="ToString"/>.
/// </summary>
internal sealed class CyberPanelEndpoint
{
    /// <summary>The scheme of an address on a server whose saved setting is HTTPS.</summary>
    private const string SecureScheme = "https";

    /// <summary>The scheme of an address on a server whose saved setting is plain HTTP.</summary>
    private const string PlainScheme = "http";

    /// <summary>
    /// The CyberPanel user the commands are made as, kept private so only <see cref="Credentials"/> reads it.
    /// </summary>
    private readonly string _username;

    /// <summary>The credentials' secret, kept private so only <see cref="Credentials"/> can read it.</summary>
    private readonly string _secret;

    /// <summary>Initializes the endpoint.</summary>
    /// <param name="baseAddress">The address of the panel, ending at its root.</param>
    /// <param name="username">The CyberPanel user the commands are made as.</param>
    /// <param name="secret">The password of that user.</param>
    private CyberPanelEndpoint(Uri baseAddress, string username, string secret)
    {
        BaseAddress = baseAddress;
        _username = username;
        _secret = secret;
    }

    /// <summary>Gets the address of the panel, ending at its root.</summary>
    public Uri BaseAddress { get; }

    /// <summary>Builds the endpoint of a server the host saved.</summary>
    /// <param name="server">
    /// The server: host name, optional port, the HTTPS setting, the user and the API token that holds the user's
    /// password.
    /// </param>
    /// <returns>
    /// The endpoint, or <see langword="null"/> when the host name, the port, the user or the token cannot be used.
    /// </returns>
    public static CyberPanelEndpoint? TryCreate(PanelServerConnection server)
    {
        if (!CyberPanelInputRules.IsSendable(server.Username) || !CyberPanelInputRules.IsSendable(server.ApiToken))
        {
            return null;
        }

        if (string.IsNullOrWhiteSpace(server.Hostname) || Uri.CheckHostName(server.Hostname) == UriHostNameType.Unknown)
        {
            return null;
        }

        var port = server.Port ?? CyberPanelConnectionDefaults.Port;
        if (port is < CyberPanelConnectionDefaults.MinPort or > CyberPanelConnectionDefaults.MaxPort)
        {
            return null;
        }

        var scheme = server.UseSsl ? SecureScheme : PlainScheme;
        var baseAddress = new UriBuilder(scheme, server.Hostname, port).Uri;
        return new CyberPanelEndpoint(baseAddress, server.Username, server.ApiToken);
    }

    /// <summary>Builds the address of a command.</summary>
    /// <param name="command">The command name, such as <c>verifyConn</c>.</param>
    /// <returns>The absolute address, <c>/api/{command}</c> on the panel; it carries no argument.</returns>
    public Uri CommandUri(string command)
    {
        return new UriBuilder(BaseAddress) { Path = CyberPanelCommands.ApiPath + "/" + command }.Uri;
    }

    /// <summary>Gives the credentials as the two members a command's body must carry.</summary>
    /// <param name="userField">The name of the member that holds the user.</param>
    /// <param name="passwordField">The name of the member that holds the password.</param>
    /// <returns>The two members; the second value is a secret.</returns>
    public IEnumerable<KeyValuePair<string, string>> Credentials(string userField, string passwordField)
    {
        yield return new KeyValuePair<string, string>(userField, _username);
        yield return new KeyValuePair<string, string>(passwordField, _secret);
    }

    /// <summary>Describes the endpoint without its secret, so a log line or an assertion cannot leak it.</summary>
    /// <returns>The description.</returns>
    public override string ToString()
    {
        return $"CyberPanelEndpoint {{ BaseAddress = {BaseAddress}, Username = {_username}, Secret = *** }}";
    }
}
