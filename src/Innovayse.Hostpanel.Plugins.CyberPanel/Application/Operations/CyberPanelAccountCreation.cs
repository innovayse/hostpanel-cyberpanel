using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Provisioning;
using Innovayse.Hostpanel.Plugins.CyberPanel.Application.Interfaces;
using Innovayse.Hostpanel.Plugins.CyberPanel.Domain;
using Microsoft.Extensions.Logging;

namespace Innovayse.Hostpanel.Plugins.CyberPanel.Application.Operations;

/// <summary>
/// Creates the account of a service: a CyberPanel user with one website. It asks the panel before it acts, so a repeat of
/// a create that already worked, or one that stopped half way, ends in the same state and answers a success.
/// </summary>
internal sealed class CyberPanelAccountCreation
{
    /// <summary>Structured logger; it never receives a credential, a name or a panel sentence.</summary>
    private readonly ILogger _logger;

    /// <summary>Initializes a new instance of the <see cref="CyberPanelAccountCreation"/> class.</summary>
    /// <param name="logger">Structured logger.</param>
    public CyberPanelAccountCreation(ILogger logger)
    {
        _logger = logger;
    }

    /// <summary>Checks the user name, password, domain and package of a create before any request.</summary>
    /// <param name="context">The create.</param>
    /// <returns>
    /// The reason to refuse with, each input against the reason that fits it, or <see langword="null"/> when every
    /// input can be sent.
    /// </returns>
    public static PanelRefusalReason? InputRefusal(PanelCreateAccountContext context)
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

    /// <summary>Creates the account on a server whose inputs were checked.</summary>
    /// <param name="api">The client of the server.</param>
    /// <param name="context">The create.</param>
    /// <param name="email">The client's address, which passed <see cref="CyberPanelEmails.IsValid"/>.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Created, already exists, or a refusal.</returns>
    /// <remarks>
    /// An existing user without a website is taken as a create that was started and not finished, and the website is
    /// created for it. The panel offers no way to tell that user from one of another customer, so the host must never
    /// give one user name to two customers.
    /// </remarks>
    public async Task<PanelCreateResult> RunAsync(
        ICyberPanelApi api,
        PanelCreateAccountContext context,
        string email,
        CancellationToken ct)
    {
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
            _logger.LogInformation(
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

        _logger.LogWarning(
            "CyberPanel refused to create the account of service {ServiceId} ({Reason}).",
            context.Service.ServiceId,
            refusal);
        return PanelCreateResult.Refused(refusal);
    }
}
