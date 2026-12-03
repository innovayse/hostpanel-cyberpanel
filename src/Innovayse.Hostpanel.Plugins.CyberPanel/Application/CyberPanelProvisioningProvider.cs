using Hostpanel.Sdk.Base;
using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Http;
using Hostpanel.Sdk.Plugins.Provisioning;
using Hostpanel.Sdk.Plugins.Results;
using Innovayse.Hostpanel.Plugins.CyberPanel.Application.Operations;
using Innovayse.Hostpanel.Plugins.CyberPanel.Domain;
using Innovayse.Hostpanel.Plugins.CyberPanel.Infrastructure;
using Innovayse.Hostpanel.Plugins.CyberPanel.Infrastructure.Configuration;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace Innovayse.Hostpanel.Plugins.CyberPanel.Application;

/// <summary>
/// The CyberPanel control panel as a Hostpanel provisioning plugin (<see cref="IProvisioningPanelPlugin"/>, with the
/// optional <see cref="IProvisioningPanelLoginPlugin"/> and <see cref="IProvisioningPanelPackagesPlugin"/>). One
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
/// same on a repeat, and usage, single sign on and the account listing are answered as not supported. A create and a
/// website deletion are finished by the panel in the background and answer pending until the repeat finds them done.
/// </para>
/// <para>
/// This class is the entry point: it builds the client of a server and hands each operation to the class that owns it,
/// in <c>Operations/</c>. A refusal is answered only when the panel's sentence is one the plugin knows. A failure it does
/// not understand is thrown, so the host retries. The panel's sentences are never returned or logged.
/// </para>
/// </remarks>
public sealed class CyberPanelProvisioningProvider : ProvisioningProviderBase,
    IProvisioningPanelPlugin,
    IProvisioningPanelLoginPlugin,
    IProvisioningPanelPackagesPlugin
{
    /// <summary>The plugin id as declared in plugin.json.</summary>
    public const string PluginId = "cyberpanel";

    /// <summary>The host's transport, the only way the plugin reaches a panel.</summary>
    private readonly IPanelTransport _transport;

    /// <summary>The clock the clients' deadlines run on.</summary>
    private readonly TimeProvider _timeProvider;

    /// <summary>Creates accounts.</summary>
    private readonly CyberPanelAccountCreation _creation;

    /// <summary>Removes accounts.</summary>
    private readonly CyberPanelAccountTermination _termination;

    /// <summary>Moves websites to another package.</summary>
    private readonly CyberPanelPackageChange _packageChange;

    /// <summary>Sets the password of an account's owner.</summary>
    private readonly CyberPanelPasswordChange _passwordChange;

    /// <summary>Suspends and activates websites.</summary>
    private readonly CyberPanelWebsiteSuspension _suspension;

    /// <summary>Tests the connection to a server.</summary>
    private readonly CyberPanelConnectionTest _connectionTest;

    /// <summary>Tells how the client of an account signs in.</summary>
    private readonly CyberPanelLoginDetails _loginDetails;

    /// <summary>Lists the packages of a server.</summary>
    private readonly CyberPanelPackageListing _packageListing;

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
        _creation = new CyberPanelAccountCreation(logger);
        _termination = new CyberPanelAccountTermination(logger);
        _packageChange = new CyberPanelPackageChange();
        _passwordChange = new CyberPanelPasswordChange();
        _suspension = new CyberPanelWebsiteSuspension();
        _connectionTest = new CyberPanelConnectionTest(logger);
        _loginDetails = new CyberPanelLoginDetails();
        _packageListing = new CyberPanelPackageListing();
    }

    /// <inheritdoc/>
    public async Task<PanelCreateResult> CreateAccountAsync(PanelCreateAccountContext context, CancellationToken ct)
    {
        if (CyberPanelAccountCreation.InputRefusal(context) is { } invalid)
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
        return api is null
            ? PanelCreateResult.Refused(PanelRefusalReason.Other)
            : await _creation.RunAsync(api, context, email, ct);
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
        if (CyberPanelAccountRef.TryParse(context.Service.ProvisioningRef) is not { } reference)
        {
            return PanelActionResult.AlreadyDone();
        }

        using var api = ApiFor(context.Server);
        return api is null
            ? PanelActionResult.Refused(PanelRefusalReason.Other)
            : await _termination.RunAsync(api, reference, context.Service, ct);
    }

    /// <inheritdoc/>
    public async Task<PanelActionResult> ChangePackageAsync(PanelChangePackageContext context, CancellationToken ct)
    {
        if (CyberPanelAccountRef.TryParse(context.Service.ProvisioningRef) is not { } reference)
        {
            return PanelActionResult.NotFound();
        }

        var package = context.Package.Name;
        if (!CyberPanelInputRules.IsSendable(package))
        {
            return PanelActionResult.Refused(PanelRefusalReason.PackageUnknown);
        }

        using var api = ApiFor(context.Server);
        return api is null
            ? PanelActionResult.Refused(PanelRefusalReason.Other)
            : await _packageChange.RunAsync(api, reference, package, ct);
    }

    /// <inheritdoc/>
    public async Task<PanelActionResult> ChangePasswordAsync(PanelChangePasswordContext context, CancellationToken ct)
    {
        if (CyberPanelAccountRef.TryParse(context.Service.ProvisioningRef) is not { } reference)
        {
            return PanelActionResult.NotFound();
        }

        if (!CyberPanelInputRules.IsSendable(context.NewPassword))
        {
            return PanelActionResult.Refused(PanelRefusalReason.PasswordRejected);
        }

        using var api = ApiFor(context.Server);
        return api is null
            ? PanelActionResult.Refused(PanelRefusalReason.Other)
            : await _passwordChange.RunAsync(api, reference, context.NewPassword, ct);
    }

    /// <inheritdoc/>
    /// <remarks>
    /// CyberPanel's only login call needs the account's own password and answers with a session, not a link, so no sign
    /// in link can be issued, and there is no deep link for <see cref="PanelSsoContext.TargetPath"/>. The client signs in
    /// on the panel's page, which <see cref="GetLoginDetailsAsync"/> describes.
    /// </remarks>
    public Task<PanelSsoResult> CreateSsoLinkAsync(PanelSsoContext context, CancellationToken ct)
    {
        return Task.FromResult(PanelSsoResult.NotSupported());
    }

    /// <inheritdoc/>
    public async Task<ValueResult<PanelLoginDetails, PanelRefusalReason>> GetLoginDetailsAsync(
        PanelAccountContext context,
        CancellationToken ct)
    {
        if (CyberPanelAccountRef.TryParse(context.Service.ProvisioningRef) is not { } reference)
        {
            return ValueResult<PanelLoginDetails, PanelRefusalReason>.NotFound();
        }

        using var api = ApiFor(context.Server);
        return api is null
            ? ValueResult<PanelLoginDetails, PanelRefusalReason>.Refused(PanelRefusalReason.Other)
            : await _loginDetails.RunAsync(api, context.Server, reference, ct);
    }

    /// <inheritdoc/>
    /// <remarks>CyberPanel's package list carries names only, so every limit of a package is left empty.</remarks>
    public async Task<ValueResult<IReadOnlyList<PanelPackageDetails>, PanelRefusalReason>> ListPackagesAsync(
        PanelListPackagesContext context,
        CancellationToken ct)
    {
        using var api = ApiFor(context.Server);
        return api is null
            ? ValueResult<IReadOnlyList<PanelPackageDetails>, PanelRefusalReason>.Refused(PanelRefusalReason.Other)
            : await _packageListing.RunAsync(api, ct);
    }

    /// <inheritdoc/>
    /// <remarks>CyberPanel's API reports no disk or traffic figures.</remarks>
    public Task<PanelUsageResult> GetUsageAsync(PanelAccountContext context, CancellationToken ct)
    {
        return Task.FromResult(PanelUsageResult.NotSupported());
    }

    /// <inheritdoc/>
    public async Task<PanelConnectionTestResult> TestConnectionAsync(
        PanelTestConnectionContext context,
        CancellationToken ct)
    {
        using var api = ApiFor(context.Server);
        return api is null
            ? PanelConnectionTestResult.Failed(PanelConnectionOutcome.NotConfigured)
            : await _connectionTest.RunAsync(api, context.Server.ServerId, ct);
    }

    /// <inheritdoc/>
    /// <remarks>
    /// CyberPanel lists its websites without their owners and without their state, so no listed website can be given
    /// the reference this plugin hands out for an account (the owner and the domain), and no honest page can be built.
    /// The only list command, <c>fetchAccountsFromRemoteServer</c>, answers the domain, PHP version, package and contact
    /// e-mail of each website, and the API has no command that lists users or a user's websites. The contact e-mail is
    /// not matched to a user's e-mail: it is free text that many users may share, so a match could name the wrong owner.
    /// </remarks>
    public Task<PanelAccountListResult> ListAccountsAsync(PanelListAccountsContext context, CancellationToken ct)
    {
        return Task.FromResult(PanelAccountListResult.NotSupported());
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
        if (CyberPanelAccountRef.TryParse(service.ProvisioningRef) is not { } reference)
        {
            return PanelActionResult.NotFound();
        }

        using var api = ApiFor(server);
        return api is null
            ? PanelActionResult.Refused(PanelRefusalReason.Other)
            : await _suspension.RunAsync(api, reference, suspended, ct);
    }
}
