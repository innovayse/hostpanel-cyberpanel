using System.Diagnostics.CodeAnalysis;
using Hostpanel.Sdk.Base;
using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Http;
using Hostpanel.Sdk.Plugins.Provisioning;
using Innovayse.Hostpanel.Plugins.CyberPanel.Application.Interfaces;
using Innovayse.Hostpanel.Plugins.CyberPanel.Domain;
using Innovayse.Hostpanel.Plugins.CyberPanel.Domain.Enums;
using Innovayse.Hostpanel.Plugins.CyberPanel.Domain.Exceptions;
using Innovayse.Hostpanel.Plugins.CyberPanel.Infrastructure;
using Innovayse.Hostpanel.Plugins.CyberPanel.Infrastructure.Configuration;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace Innovayse.Hostpanel.Plugins.CyberPanel.Application;

/// <summary>
/// The CyberPanel control panel as a Hostpanel provisioning plugin (<see cref="IProvisioningPanelPlugin"/>). One
/// instance serves every CyberPanel server: each call carries its server, and the plugin keeps no state between calls.
/// An account is a CyberPanel user with one website; its provisioning reference is <see cref="CyberPanelAccountRef"/>,
/// the user name and the domain, because CyberPanel keys some commands by the one and some by the other.
/// </summary>
/// <remarks>
/// <para>
/// The plugin signs in as the CyberPanel administrator whose user name and password the host saved with the server. It
/// asks the panel before it acts: whether the website is listed, whether the user exists, which package the website is
/// on. An operation acts on a website only when the reference's user exists and is not an administrator, the same guard
/// for all of them, because CyberPanel lists no owner for a website and a domain alone could belong to another
/// customer. That makes every operation safe to repeat. CyberPanel can neither report whether a website is suspended,
/// nor list the owner of a website, nor give usage figures or a sign in link through its API, so suspend answers the
/// same on a repeat, and usage, single sign on and the account listing are answered as not supported.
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

    /// <summary>The clock the clients' deadlines run on.</summary>
    private readonly TimeProvider _timeProvider;

    /// <summary>Initializes the provider; called by the plugin activator through its one public constructor.</summary>
    /// <param name="configuration">The configuration the host composed for this plugin; no server data in it.</param>
    /// <param name="logger">Structured logger.</param>
    /// <param name="transport">The host's transport, which creates the client every panel request is sent on.</param>
    public CyberPanelProvisioningProvider(
        IConfiguration configuration,
        ILogger<CyberPanelProvisioningProvider> logger,
        IPanelTransport transport)
        : this(configuration, logger, transport, TimeProvider.System)
    {
    }

    /// <summary>Initializes the provider with a clock the caller controls.</summary>
    /// <param name="configuration">The configuration the host composed for this plugin; no server data in it.</param>
    /// <param name="logger">Structured logger.</param>
    /// <param name="transport">The host's transport, which creates the client every panel request is sent on.</param>
    /// <param name="timeProvider">The clock the deadlines of every panel request run on.</param>
    internal CyberPanelProvisioningProvider(
        IConfiguration configuration,
        ILogger<CyberPanelProvisioningProvider> logger,
        IPanelTransport transport,
        TimeProvider timeProvider)
        : base(PluginId, configuration, logger)
    {
        _transport = transport;
        _timeProvider = timeProvider;
    }

    /// <inheritdoc/>
    /// <remarks>
    /// An existing user without a website is taken as a create that was started and not finished, and the website is
    /// created for it. The panel offers no way to tell that user from one of another customer, so the host must never
    /// give one user name to two customers.
    /// </remarks>
    public async Task<PanelCreateResult> CreateAccountAsync(PanelCreateAccountContext context, CancellationToken ct)
    {
        if (InputRefusal(context) is { } invalid)
        {
            Logger.LogWarning(
                "CyberPanel create for service {ServiceId} was refused before any request ({Reason}).",
                context.Service.ServiceId,
                invalid);
            return PanelCreateResult.Refused(invalid);
        }

        // CyberPanel needs a contact address and the plugin does not invent one: it would be registered with the
        // certificate authority.
        var email = context.Client.Email;
        if (!CyberPanelEmails.IsValid(email))
        {
            Logger.LogWarning(
                "CyberPanel create for service {ServiceId} was refused before any request: no usable e-mail address.",
                context.Service.ServiceId);
            return PanelCreateResult.Refused(PanelRefusalReason.Other);
        }

        using var api = ApiFor(context.Server);
        if (api is null)
        {
            return PanelCreateResult.Refused(PanelRefusalReason.Other);
        }

        var reference = new CyberPanelAccountRef(context.Username, context.DomainName);
        var found = await CyberPanelAccountReader.ReadAsync(api, reference, ct);
        if (found.Refusal is { } listing)
        {
            return PanelCreateResult.Refused(listing);
        }

        var account = found.Value;
        if (account.IsAdministrator)
        {
            return PanelCreateResult.Refused(PanelRefusalReason.UsernameInvalid);
        }

        // An account that exists is answered before the package is looked at: a repeat must stay a success when the
        // package has left the list since.
        if (account.Website is { } existing)
        {
            // A website with no user of this name is hosted under another account.
            return account.User is null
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

        // A user that exists without its website is a create that stopped half way, or one that has not registered its
        // website yet: the panel finishes a create in the background and the API cannot tell the two apart. The panel
        // takes the existing user and adds the website, and its worker stops when the website or its virtual host
        // directory is already there.
        var created = await api.CreateWebsiteAsync(
            new CyberPanelNewSite(context.Username, context.Password, email, context.DomainName, context.Package.Name),
            ct);
        if (created.Refusal is not { } refusal)
        {
            Logger.LogInformation(
                "CyberPanel account created for service {ServiceId} on server {ServerId}.",
                context.Service.ServiceId,
                context.Server.ServerId);
            return PanelCreateResult.Created(reference.Text, api.ControlPanelUrl);
        }

        // The answer of an earlier attempt may have been lost, or a concurrent attempt may have won: a refusal is only
        // final when the account is still not there.
        var after = await CyberPanelAccountReader.ReadAsync(api, reference, ct);
        if (after.Refusal is null && after.Value is { User: not null, Website: { } won })
        {
            return PanelCreateResult.AlreadyExists(reference.Text, won.Domain, api.ControlPanelUrl);
        }

        Logger.LogWarning(
            "CyberPanel refused to create the account of service {ServiceId} ({Reason}).",
            context.Service.ServiceId,
            refusal);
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

        using var api = ApiFor(context.Server);
        if (api is null)
        {
            return PanelActionResult.Refused(PanelRefusalReason.Other);
        }

        var found = await CyberPanelAccountReader.ReadAsync(api, reference, ct);
        if (found.Refusal is { } listing)
        {
            return PanelActionResult.Refused(listing);
        }

        // An administrator is never removed through a service's reference.
        var account = found.Value;
        if (account.IsAdministrator)
        {
            return PanelActionResult.Refused(PanelRefusalReason.Other);
        }

        // Without the user there is no account, and a website listed under the domain is hosted under another account:
        // it is not deleted.
        if (account.User is null)
        {
            return PanelActionResult.AlreadyDone();
        }

        var removed = false;
        if (account.Website is not null)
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

        using var api = ApiFor(context.Server);
        if (api is null)
        {
            return PanelActionResult.Refused(PanelRefusalReason.Other);
        }

        var found = await CyberPanelAccountReader.ReadAsync(api, reference, ct);
        if (found.Refusal is { } listing)
        {
            return PanelActionResult.Refused(listing);
        }

        if (Unfit(found.Value) is { } unfit)
        {
            return unfit;
        }

        // Answered before the package list is read: a website already on the package stays done when the list no longer
        // holds it.
        if (string.Equals(found.Value.Website?.PackageName, package, StringComparison.Ordinal))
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

        return CyberPanelAccountReader.FindWebsite(after.Value, reference.Domain) switch
        {
            null => PanelActionResult.NotFound(),
            { } moved when string.Equals(moved.PackageName, package, StringComparison.Ordinal)
                => PanelActionResult.AlreadyDone(),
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

        using var api = ApiFor(context.Server);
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
    /// <remarks>
    /// CyberPanel's only login call needs the account's own password and answers with a session, not a link, so no sign
    /// in link can be issued.
    /// </remarks>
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
    /// <remarks>
    /// The outcome of a failed test is decided by the kind of the failure only, never by catching what is not
    /// understood: a cancellation the host asked for, and a fault of the plugin itself, are not an answer about the
    /// panel and propagate.
    /// </remarks>
    public async Task<PanelConnectionTestResult> TestConnectionAsync(
        PanelTestConnectionContext context,
        CancellationToken ct)
    {
        using var api = ApiFor(context.Server);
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
                refusal == PanelRefusalReason.AccessDenied
                    ? PanelConnectionOutcome.AuthenticationFailed
                    : PanelConnectionOutcome.Unreachable);
        }
        catch (CyberPanelApiException ex)
        {
            // Finding out that the panel cannot be used is this operation's purpose, so it answers instead of throwing.
            // Only the kind is logged: the message and the fault behind it are never kept.
            Logger.LogWarning(
                "CyberPanel connection test failed for server {ServerId} ({Kind}).",
                context.Server.ServerId,
                ex.Kind);
            return PanelConnectionTestResult.Failed(OutcomeOf(ex.Kind));
        }
    }

    /// <inheritdoc/>
    /// <remarks>
    /// CyberPanel lists its websites without their owners and without their state, so no listed website can be given
    /// the reference this plugin hands out for an account (the owner and the domain), and no honest page can be built.
    /// </remarks>
    public Task<PanelAccountListResult> ListAccountsAsync(PanelListAccountsContext context, CancellationToken ct)
    {
        return Task.FromResult(PanelAccountListResult.NotSupported());
    }

    /// <summary>Checks the user name, password, domain and package of a create before any request.</summary>
    /// <param name="context">The create.</param>
    /// <returns>
    /// The reason to refuse with, each input against the reason that fits it, or <see langword="null"/> when every
    /// input can be sent.
    /// </returns>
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
    /// <returns>
    /// <see langword="true"/> when <paramref name="reference"/> is set; <see langword="false"/> when the service holds
    /// no reference the plugin could have handed out.
    /// </returns>
    private static bool TryReference(PanelService service, [NotNullWhen(true)] out CyberPanelAccountRef? reference)
    {
        reference = CyberPanelAccountRef.TryParse(service.ProvisioningRef);
        return reference is not null;
    }

    /// <summary>
    /// Decides whether an account may be acted on: its user must exist and not be an administrator, and its website
    /// must be listed. A website listed without the user is hosted under another account and is never touched.
    /// </summary>
    /// <param name="account">What the panel holds for the reference.</param>
    /// <returns>
    /// The result that ends the operation, or <see langword="null"/> when the account is the one the reference names.
    /// </returns>
    private static PanelActionResult? Unfit(CyberPanelAccountState account)
    {
        if (account.IsAdministrator)
        {
            return PanelActionResult.Refused(PanelRefusalReason.Other);
        }

        return account.IsHosted ? null : PanelActionResult.NotFound();
    }

    /// <summary>Maps the kind of a failed call to the outcome the connection test reports.</summary>
    /// <param name="kind">Why the call failed.</param>
    /// <returns>
    /// <see cref="PanelConnectionOutcome.AuthenticationFailed"/> for credentials the panel did not accept, otherwise
    /// <see cref="PanelConnectionOutcome.Unreachable"/>: the panel gave no usable answer.
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException">The kind is not one the plugin defines.</exception>
    private static PanelConnectionOutcome OutcomeOf(CyberPanelFailureKind kind)
    {
        return kind switch
        {
            CyberPanelFailureKind.CredentialsRejected => PanelConnectionOutcome.AuthenticationFailed,
            CyberPanelFailureKind.UnexpectedStatus
                or CyberPanelFailureKind.AccessDenied
                or CyberPanelFailureKind.ResponseTooLarge
                or CyberPanelFailureKind.TimedOut
                or CyberPanelFailureKind.MalformedAnswer
                or CyberPanelFailureKind.UnrecognisedRefusal
                or CyberPanelFailureKind.StillRunning
                or CyberPanelFailureKind.TransportFailed
                or CyberPanelFailureKind.UnexpectedHost => PanelConnectionOutcome.Unreachable,
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "The failure kind is not defined."),
        };
    }

    /// <summary>Tells whether the panel still lists a website, after a command to remove it was refused.</summary>
    /// <param name="api">The client of the server.</param>
    /// <param name="domain">The domain of the website.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// <see langword="false"/> only when the panel lists the websites and the domain is not among them; when the
    /// listing is refused the website is taken to be still there.
    /// </returns>
    private static async Task<bool> WebsiteStillExistsAsync(ICyberPanelApi api, string domain, CancellationToken ct)
    {
        var websites = await api.ListWebsitesAsync(ct);
        return websites.Refusal is not null || CyberPanelAccountReader.FindWebsite(websites.Value, domain) is not null;
    }

    /// <summary>Builds the client for a server.</summary>
    /// <param name="server">The server the host saved.</param>
    /// <returns>
    /// The client, which the caller disposes, or <see langword="null"/> when the saved server cannot be called (no
    /// user, no password, an unusable address).
    /// </returns>
    private CyberPanelApiClient? ApiFor(PanelServerConnection server)
    {
        var endpoint = CyberPanelEndpoint.TryCreate(server);
        if (endpoint is null)
        {
            return null;
        }

        // The server is passed so the operator's "accept a self signed certificate" setting applies to this panel.
        return new CyberPanelApiClient(
            _transport.CreateClient(server),
            endpoint,
            new PluginHttp(_timeProvider),
            Logger);
    }

    /// <summary>
    /// Moves a website to the suspended or the active state; the panel is told the wanted state, so a repeat changes
    /// nothing.
    /// </summary>
    /// <param name="server">The server the account lives on.</param>
    /// <param name="service">The service and its account reference.</param>
    /// <param name="suspended"><see langword="true"/> to suspend, <see langword="false"/> to activate.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns><c>Succeeded</c>, <c>NotFound</c> or a refusal.</returns>
    private async Task<PanelActionResult> SetSuspendedAsync(
        PanelServerConnection server,
        PanelService service,
        bool suspended,
        CancellationToken ct)
    {
        if (!TryReference(service, out var reference))
        {
            return PanelActionResult.NotFound();
        }

        using var api = ApiFor(server);
        if (api is null)
        {
            return PanelActionResult.Refused(PanelRefusalReason.Other);
        }

        var found = await CyberPanelAccountReader.ReadAsync(api, reference, ct);
        if (found.Refusal is { } listing)
        {
            return PanelActionResult.Refused(listing);
        }

        if (Unfit(found.Value) is { } unfit)
        {
            return unfit;
        }

        var changed = await api.SetWebsiteSuspendedAsync(reference.Domain, suspended, ct);
        if (changed.Refusal is not { } refusal)
        {
            return PanelActionResult.Done();
        }

        // The panel has no way to read the state back, so a refusal is final unless the website has vanished meanwhile.
        return await WebsiteStillExistsAsync(api, reference.Domain, ct)
            ? PanelActionResult.Refused(refusal)
            : PanelActionResult.NotFound();
    }
}
