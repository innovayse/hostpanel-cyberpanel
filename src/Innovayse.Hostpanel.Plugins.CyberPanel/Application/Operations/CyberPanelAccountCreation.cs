using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Provisioning;
using Innovayse.Hostpanel.Plugins.CyberPanel.Application.Interfaces;
using Innovayse.Hostpanel.Plugins.CyberPanel.Domain;
using Innovayse.Hostpanel.Plugins.CyberPanel.Domain.Enums;
using Microsoft.Extensions.Logging;

namespace Innovayse.Hostpanel.Plugins.CyberPanel.Application.Operations;

/// <summary>
/// Creates the account of a service: a CyberPanel user with one website. It asks the panel before it acts, so a
/// repeat of a create that already worked, or one whose job is still running, ends in the same state. The panel
/// finishes a website in the background and its API reports no job, so an accepted create answers pending until the
/// website is listed, and a repeat while the owner exists without its website answers pending without a second
/// create.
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

    /// <summary>Checks the level, user name, password, domain and package of a create before any request.</summary>
    /// <param name="context">The create.</param>
    /// <returns>
    /// The reason to refuse with, each input against the reason that fits it, or <see langword="null"/> when every
    /// input can be sent.
    /// </returns>
    public static PanelRefusalReason? InputRefusal(PanelCreateAccountContext context)
    {
        // The panel's API offers no verified call that creates a reseller, and creating a user account in its place
        // would hand the customer less than the service sold.
        if (context.Level == PanelAccountLevel.Reseller)
        {
            return PanelRefusalReason.Other;
        }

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
    /// <returns>Pending while the website is being created, already exists, or a refusal.</returns>
    /// <remarks>
    /// <para>
    /// An existing user without a listed website is taken as a create whose background job is still running, and the
    /// answer is pending again without a second create, so a repeat never starts two jobs at once. The create is sent
    /// only when there is no trace of an earlier attempt, that is, no user. The panel offers no way to tell that user
    /// from one of another customer, so the host must never give one user name to two customers.
    /// </para>
    /// <para>
    /// No call reads the state of the background job, so a create the panel could not finish stays pending until the
    /// host stops repeating it. The sign in address is not part of a pending answer.
    /// </para>
    /// </remarks>
    public async Task<PanelCreateResult> RunAsync(
        ICyberPanelApi api,
        PanelCreateAccountContext context,
        string email,
        CancellationToken ct)
    {
        var reference = new CyberPanelAccountRef(context.Username, context.DomainName);
        var found = await CyberPanelAccountReader.ReadAsync(api, reference, ct);
        if (found.Outcome == CyberPanelOutcome.Refused)
        {
            return PanelCreateResult.Refused(found.Refusal);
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

        // A user without a listed website is the trace of a create the panel is still finishing in the background, and
        // the API reports no job. Sending the create again would start a second job beside the first, so the repeat
        // only answers pending until the website is listed.
        if (account.User is not null)
        {
            return PanelCreateResult.Pending(reference.Text);
        }

        var packages = await api.ListPackagesAsync(ct);
        if (packages.Outcome == CyberPanelOutcome.Refused)
        {
            return PanelCreateResult.Refused(packages.Refusal);
        }

        if (!packages.Value.Contains(context.Package.Name, StringComparer.Ordinal))
        {
            return PanelCreateResult.Refused(PanelRefusalReason.PackageUnknown);
        }

        var created = await api.CreateWebsiteAsync(
            new CyberPanelNewSite(context.Username, context.Password, email, context.DomainName, context.Package.Name),
            ct);
        if (created.Outcome != CyberPanelOutcome.Refused)
        {
            _logger.LogInformation(
                "CyberPanel account creation accepted for service {ServiceId} on server {ServerId}.",
                context.Service.ServiceId,
                context.Server.ServerId);
            return PanelCreateResult.Pending(reference.Text);
        }

        // The answer of an earlier attempt may have been lost, or a concurrent attempt may have won: a refusal is only
        // final when the account is still not there.
        var after = await CyberPanelAccountReader.ReadAsync(api, reference, ct);
        if (after.Outcome == CyberPanelOutcome.Accepted && after.Value is { User: not null, Website: { } won })
        {
            return PanelCreateResult.AlreadyExists(reference.Text, won.Domain, api.ControlPanelUrl);
        }

        _logger.LogWarning(
            "CyberPanel refused to create the account of service {ServiceId} ({Reason}).",
            context.Service.ServiceId,
            created.Refusal);
        return PanelCreateResult.Refused(created.Refusal);
    }
}
