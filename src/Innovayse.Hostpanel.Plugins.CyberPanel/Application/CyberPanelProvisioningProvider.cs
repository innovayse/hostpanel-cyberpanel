using System.Diagnostics.CodeAnalysis;
using Hostpanel.Sdk.Base;
using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Provisioning;
using Innovayse.Hostpanel.Plugins.CyberPanel.Application.Interfaces;
using Innovayse.Hostpanel.Plugins.CyberPanel.Domain;
using Innovayse.Hostpanel.Plugins.CyberPanel.Domain.Exceptions;
using Innovayse.Hostpanel.Plugins.CyberPanel.Infrastructure;
using Innovayse.Hostpanel.Plugins.CyberPanel.Infrastructure.Configuration;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace Innovayse.Hostpanel.Plugins.CyberPanel.Application;

/// <summary>
/// The CyberPanel control panel as a Hostpanel provisioning plugin (<see cref="IProvisioningPanelPlugin"/>). One instance
/// serves every CyberPanel server: each call carries its server, and the plugin keeps no state between calls. An account
/// is a CyberPanel user with one website; its provisioning reference is <see cref="CyberPanelAccountRef"/>, the user name
/// and the domain, because CyberPanel keys some commands by the one and some by the other.
/// </summary>
/// <remarks>
/// <para>
/// The plugin signs in as the CyberPanel administrator whose user name and password the host saved with the server. It
/// asks the panel before it acts: whether the website is listed, whether the user exists, which package the website is
/// on. That makes every operation safe to repeat. CyberPanel can neither report whether a website is suspended, nor list
/// the owner of a website, nor give usage figures or a sign in link through its API, so suspend answers the same on a
/// repeat, and usage, single sign on and the account listing are answered as not supported.
/// </para>
/// <para>
/// A refusal is answered only when the panel's sentence is one the plugin knows. A failure it does not understand is
/// thrown, so the host retries. The panel's sentences are never returned or logged.
/// </para>
/// </remarks>
public sealed class CyberPanelProvisioningProvider : ProvisioningProviderBase, IProvisioningPanelPlugin
{
    /// <summary>The plugin id as declared in plugin.json.</summary>
    public const string PluginId = "cyberpanel";

    /// <summary>The host's transport, the only way the plugin reaches a panel.</summary>
    private readonly IPanelTransport _transport;

    /// <summary>Initializes the provider; called by the plugin activator through its one public constructor.</summary>
    /// <param name="configuration">The configuration the host composed for this plugin; it holds no server data.</param>
    /// <param name="logger">Structured logger.</param>
    /// <param name="transport">The host's transport, which creates the client every panel request is sent on.</param>
    public CyberPanelProvisioningProvider(
        IConfiguration configuration,
        ILogger<CyberPanelProvisioningProvider> logger,
        IPanelTransport transport)
        : base(PluginId, configuration, logger)
    {
        _transport = transport;
    }

    /// <inheritdoc/>
    public async Task<PanelCreateResult> CreateAccountAsync(PanelCreateAccountContext context, CancellationToken ct)
    {
        if (InputRefusal(context) is { } invalid)
        {
            Logger.LogWarning("CyberPanel create for service {ServiceId} was refused before any request ({Reason}).", context.Service.ServiceId, invalid);
            return PanelCreateResult.Refused(invalid);
        }

        // CyberPanel needs a contact address and the plugin does not invent one: it would be registered with the certificate authority.
        var email = context.Client.Email;
        if (!CyberPanelEmails.IsValid(email))
        {
            Logger.LogWarning("CyberPanel create for service {ServiceId} was refused before any request: the client has no usable e-mail address.", context.Service.ServiceId);
            return PanelCreateResult.Refused(PanelRefusalReason.Other);
        }

        var api = ApiFor(context.Server);
        if (api is null)
        {
            return PanelCreateResult.Refused(PanelRefusalReason.Other);
        }

        var reference = new CyberPanelAccountRef(context.Username, context.DomainName);
        var websites = await api.ListWebsitesAsync(ct);
        if (websites.Refusal is { } listing)
        {
            return PanelCreateResult.Refused(listing);
        }

        var user = await api.FindUserAsync(context.Username, ct);
        if (user is { IsAdministrator: true })
        {
            return PanelCreateResult.Refused(PanelRefusalReason.UsernameInvalid);
        }

        // An account that exists is answered before the package is looked at: a repeat must stay a success when the package has left the list since.
        if (FindWebsite(websites.Value, reference.Domain) is { } existing)
        {
            // A website with no user of this name is hosted under another account.
            return user is null
                ? PanelCreateResult.Refused(PanelRefusalReason.DomainInvalid)
                : PanelCreateResult.AlreadyExists(reference.Text, existing.Domain, api.ControlPanelUrl);
        }

        var packages = await api.ListPackagesAsync(ct);
        if (packages.Refusal is { } packaging)
        {
            return PanelCreateResult.Refused(packaging);
        }

        if (!packages.Value.Contains(context.Package.Name, StringComparer.Ordinal))
        {
            return PanelCreateResult.Refused(PanelRefusalReason.PackageUnknown);
        }

        // A user that exists without its website is a create that stopped half way; the panel takes the existing user and adds the website.
        var created = await api.CreateWebsiteAsync(
            new CyberPanelNewSite(context.Username, context.Password, email, context.DomainName, context.Package.Name),
            ct);
        if (created.Refusal is not { } refusal)
        {
            Logger.LogInformation("CyberPanel account created for service {ServiceId} on server {ServerId}.", context.Service.ServiceId, context.Server.ServerId);
            return PanelCreateResult.Created(reference.Text, api.ControlPanelUrl);
        }

        // The answer of an earlier attempt may have been lost, or a concurrent attempt may have won: a refusal is only final when the account is still not there.
        var after = await api.ListWebsitesAsync(ct);
        if (after.Refusal is null && FindWebsite(after.Value, reference.Domain) is { } won && await api.FindUserAsync(context.Username, ct) is not null)
        {
            return PanelCreateResult.AlreadyExists(reference.Text, won.Domain, api.ControlPanelUrl);
        }

        Logger.LogWarning("CyberPanel refused to create the account of service {ServiceId} ({Reason}).", context.Service.ServiceId, refusal);
        return PanelCreateResult.Refused(refusal);
    }

    /// <inheritdoc/>
    public Task<PanelActionResult> SuspendAccountAsync(PanelSuspendContext context, CancellationToken ct)
    {
        return SetSuspendedAsync(context.Server, context.Service, true, ct);
    }

    /// <inheritdoc/>
    public Task<PanelActionResult> UnsuspendAccountAsync(PanelAccountContext context, CancellationToken ct)
    {
        return SetSuspendedAsync(context.Server, context.Service, false, ct);
    }

    /// <inheritdoc/>
    public async Task<PanelActionResult> TerminateAccountAsync(PanelTerminateContext context, CancellationToken ct)
    {
        // A reference the plugin never handed out names no account, and an account that is not there is already gone.
        if (!TryReference(context.Service, out var reference))
        {
            return PanelActionResult.AlreadyDone();
        }

        var api = ApiFor(context.Server);
        if (api is null)
        {
            return PanelActionResult.Refused(PanelRefusalReason.Other);
        }

        // The user is read first so that an administrator is never removed through a service's reference.
        var owner = await api.FindUserAsync(reference.Username, ct);
        if (owner is { IsAdministrator: true })
        {
            return PanelActionResult.Refused(PanelRefusalReason.Other);
        }

        var websites = await api.ListWebsitesAsync(ct);
        if (websites.Refusal is { } listing)
        {
            return PanelActionResult.Refused(listing);
        }

        var removed = false;
        if (FindWebsite(websites.Value, reference.Domain) is not null)
        {
            var deleted = await api.DeleteWebsiteAsync(reference.Domain, ct);
            if (deleted.Refusal is { } refusal && await WebsiteStillExistsAsync(api, reference.Domain, ct))
            {
                return PanelActionResult.Refused(refusal);
            }

            removed = true;
        }

        // The panel may remove the owner together with its last website, so the owner is looked up again.
        if (await api.FindUserAsync(reference.Username, ct) is not null)
        {
            var deleted = await api.DeleteUserAsync(reference.Username, ct);
            if (deleted.Refusal is { } refusal && await api.FindUserAsync(reference.Username, ct) is not null)
            {
                return PanelActionResult.Refused(refusal);
            }

            removed = true;
        }

        if (removed)
        {
            Logger.LogInformation("CyberPanel account of service {ServiceId} terminated.", context.Service.ServiceId);
        }

        return removed ? PanelActionResult.Done() : PanelActionResult.AlreadyDone();
    }

    /// <inheritdoc/>
    public async Task<PanelActionResult> ChangePackageAsync(PanelChangePackageContext context, CancellationToken ct)
    {
        if (!TryReference(context.Service, out var reference))
        {
            return PanelActionResult.NotFound();
        }

        var package = context.Package.Name;
        if (!CyberPanelInputRules.IsSendable(package))
        {
            return PanelActionResult.Refused(PanelRefusalReason.PackageUnknown);
        }

        var api = ApiFor(context.Server);
        if (api is null)
        {
            return PanelActionResult.Refused(PanelRefusalReason.Other);
        }

        var websites = await api.ListWebsitesAsync(ct);
        if (websites.Refusal is { } listing)
        {
            return PanelActionResult.Refused(listing);
        }

        if (FindWebsite(websites.Value, reference.Domain) is not { } current)
        {
            return PanelActionResult.NotFound();
        }

        // Answered before the package list is read: a website already on the package stays done when the list no longer holds it.
        if (string.Equals(current.PackageName, package, StringComparison.Ordinal))
        {
            return PanelActionResult.AlreadyDone();
        }

        var packages = await api.ListPackagesAsync(ct);
        if (packages.Refusal is { } packaging)
        {
            return PanelActionResult.Refused(packaging);
        }

        if (!packages.Value.Contains(package, StringComparer.Ordinal))
        {
            return PanelActionResult.Refused(PanelRefusalReason.PackageUnknown);
        }

        var changed = await api.ChangePackageAsync(reference.Domain, package, ct);
        if (changed.Refusal is not { } refusal)
        {
            return PanelActionResult.Done();
        }

        // The answer may have been an error although the panel did it: read the website again before refusing.
        var after = await api.ListWebsitesAsync(ct);
        if (after.Refusal is not null)
        {
            return PanelActionResult.Refused(refusal);
        }

        return FindWebsite(after.Value, reference.Domain) switch
        {
            null => PanelActionResult.NotFound(),
            { } moved when string.Equals(moved.PackageName, package, StringComparison.Ordinal) => PanelActionResult.AlreadyDone(),
            _ => PanelActionResult.Refused(refusal),
        };
    }

    /// <inheritdoc/>
    public async Task<PanelActionResult> ChangePasswordAsync(PanelChangePasswordContext context, CancellationToken ct)
    {
        if (!TryReference(context.Service, out var reference))
        {
            return PanelActionResult.NotFound();
        }

        if (!CyberPanelInputRules.IsSendable(context.NewPassword))
        {
            return PanelActionResult.Refused(PanelRefusalReason.PasswordRejected);
        }

        var api = ApiFor(context.Server);
        if (api is null)
        {
            return PanelActionResult.Refused(PanelRefusalReason.Other);
        }

        var user = await api.FindUserAsync(reference.Username, ct);
        if (user is null)
        {
            return PanelActionResult.NotFound();
        }

        // The password of an administrator is never set through a service's reference.
        if (user.IsAdministrator)
        {
            return PanelActionResult.Refused(PanelRefusalReason.Other);
        }

        var changed = await api.ChangePasswordAsync(reference.Username, context.NewPassword, ct);
        return changed.Refusal is { } refusal ? PanelActionResult.Refused(refusal) : PanelActionResult.Done();
    }

    /// <inheritdoc/>
    /// <remarks>CyberPanel's only login call needs the account's own password and answers with a session, not a link, so no sign in link can be issued.</remarks>
    public Task<PanelSsoResult> CreateSsoLinkAsync(PanelSsoContext context, CancellationToken ct)
    {
        return Task.FromResult(PanelSsoResult.NotSupported());
    }

    /// <inheritdoc/>
    /// <remarks>CyberPanel's API reports no disk or traffic figures.</remarks>
    public Task<PanelUsageResult> GetUsageAsync(PanelAccountContext context, CancellationToken ct)
    {
        return Task.FromResult(PanelUsageResult.NotSupported());
    }

    /// <inheritdoc/>
    public async Task<PanelConnectionTestResult> TestConnectionAsync(PanelTestConnectionContext context, CancellationToken ct)
    {
        var api = ApiFor(context.Server);
        if (api is null)
        {
            return PanelConnectionTestResult.Failed(PanelConnectionOutcome.NotConfigured);
        }

        try
        {
            await api.VerifyConnectionAsync(ct);
            var websites = await api.ListWebsitesAsync(ct);
            if (websites.Refusal is not { } refusal)
            {
                return PanelConnectionTestResult.Connected(null, websites.Value.Count);
            }

            // Credentials the panel will not let list websites are an authentication failure; any other refusal means
            // the panel did not answer as a CyberPanel API does.
            return PanelConnectionTestResult.Failed(
                refusal == PanelRefusalReason.AccessDenied ? PanelConnectionOutcome.AuthenticationFailed : PanelConnectionOutcome.Unreachable);
        }
        catch (CyberPanelAccessRejectedException)
        {
            return PanelConnectionTestResult.Failed(PanelConnectionOutcome.AuthenticationFailed);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            // Finding out that the panel cannot be reached is this operation's purpose, so it answers instead of throwing.
            // Only the exception type is logged: its text could name the address that was refused.
            Logger.LogWarning("CyberPanel connection test failed for server {ServerId} ({ErrorType}).", context.Server.ServerId, ex.GetType().Name);
            return PanelConnectionTestResult.Failed(PanelConnectionOutcome.Unreachable);
        }
    }

    /// <inheritdoc/>
    /// <remarks>
    /// CyberPanel lists its websites without their owners and without their state, so no listed website can be given the
    /// reference this plugin hands out for an account (the owner and the domain), and no honest page can be built.
    /// </remarks>
    public Task<PanelAccountListResult> ListAccountsAsync(PanelListAccountsContext context, CancellationToken ct)
    {
        return Task.FromResult(PanelAccountListResult.NotSupported());
    }

    /// <summary>Finds a website in a list by its domain; domain names do not differ by case.</summary>
    /// <param name="websites">The websites the panel listed.</param>
    /// <param name="domain">The domain to look for.</param>
    /// <returns>The website, or <see langword="null"/> when the panel does not list it.</returns>
    private static CyberPanelWebsite? FindWebsite(IReadOnlyList<CyberPanelWebsite> websites, string domain)
    {
        return websites.FirstOrDefault(website => string.Equals(website.Domain, domain, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Checks the user name, password, domain and package of a create before any request, each against the reason that fits it.</summary>
    /// <param name="context">The create.</param>
    /// <returns>The reason to refuse with, or <see langword="null"/> when every input can be sent.</returns>
    private static PanelRefusalReason? InputRefusal(PanelCreateAccountContext context)
    {
        if (!CyberPanelUsernames.IsValid(context.Username))
        {
            return PanelRefusalReason.UsernameInvalid;
        }

        if (!CyberPanelInputRules.IsSendable(context.Password))
        {
            return PanelRefusalReason.PasswordRejected;
        }

        if (!CyberPanelDomains.IsValid(context.DomainName))
        {
            return PanelRefusalReason.DomainInvalid;
        }

        return CyberPanelInputRules.IsSendable(context.Package.Name) ? null : PanelRefusalReason.PackageUnknown;
    }

    /// <summary>Reads the reference of a service whose account exists.</summary>
    /// <param name="service">The service.</param>
    /// <param name="reference">The reference the create returned.</param>
    /// <returns><see langword="true"/> when <paramref name="reference"/> is set; <see langword="false"/> when the service holds no reference the plugin could have handed out.</returns>
    private static bool TryReference(PanelService service, [NotNullWhen(true)] out CyberPanelAccountRef? reference)
    {
        reference = CyberPanelAccountRef.TryParse(service.ProvisioningRef);
        return reference is not null;
    }

    /// <summary>Tells whether the panel still lists a website, after a command to remove it was refused.</summary>
    /// <param name="api">The client of the server.</param>
    /// <param name="domain">The domain of the website.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns><see langword="false"/> only when the panel lists the websites and the domain is not among them; when the listing is refused the website is taken to be still there.</returns>
    private static async Task<bool> WebsiteStillExistsAsync(ICyberPanelApi api, string domain, CancellationToken ct)
    {
        var websites = await api.ListWebsitesAsync(ct);
        return websites.Refusal is not null || FindWebsite(websites.Value, domain) is not null;
    }

    /// <summary>Builds the client for a server.</summary>
    /// <param name="server">The server the host saved.</param>
    /// <returns>The client, or <see langword="null"/> when the saved server cannot be called (no user, no password, an unusable address).</returns>
    private ICyberPanelApi? ApiFor(PanelServerConnection server)
    {
        var endpoint = CyberPanelEndpoint.TryCreate(server);
        return endpoint is null ? null : new CyberPanelApiClient(_transport.CreateClient(), endpoint, Logger);
    }

    /// <summary>Moves a website to the suspended or the active state; the panel is told the wanted state, so a repeat changes nothing.</summary>
    /// <param name="server">The server the account lives on.</param>
    /// <param name="service">The service and its account reference.</param>
    /// <param name="suspended"><see langword="true"/> to suspend, <see langword="false"/> to activate.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns><c>Succeeded</c>, <c>NotFound</c> or a refusal.</returns>
    private async Task<PanelActionResult> SetSuspendedAsync(PanelServerConnection server, PanelService service, bool suspended, CancellationToken ct)
    {
        if (!TryReference(service, out var reference))
        {
            return PanelActionResult.NotFound();
        }

        var api = ApiFor(server);
        if (api is null)
        {
            return PanelActionResult.Refused(PanelRefusalReason.Other);
        }

        var websites = await api.ListWebsitesAsync(ct);
        if (websites.Refusal is { } listing)
        {
            return PanelActionResult.Refused(listing);
        }

        if (FindWebsite(websites.Value, reference.Domain) is null)
        {
            return PanelActionResult.NotFound();
        }

        var changed = await api.SetWebsiteSuspendedAsync(reference.Domain, suspended, ct);
        if (changed.Refusal is not { } refusal)
        {
            return PanelActionResult.Done();
        }

        // The panel has no way to read the state back, so a refusal is final unless the website has vanished meanwhile.
        return await WebsiteStillExistsAsync(api, reference.Domain, ct) ? PanelActionResult.Refused(refusal) : PanelActionResult.NotFound();
    }
}
