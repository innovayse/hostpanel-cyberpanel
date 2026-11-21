using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Provisioning;
using Innovayse.Hostpanel.Plugins.CyberPanel.Application.Interfaces;
using Innovayse.Hostpanel.Plugins.CyberPanel.Domain;
using Innovayse.Hostpanel.Plugins.CyberPanel.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.CyberPanel.Application;

/// <summary>
/// Reads what the panel holds for an account reference, in the one place the reads happen: the website list first, then
/// the user. Create, suspend, unsuspend, terminate and change package all decide from the same two facts, so the guard
/// that no operation acts on a website whose user does not exist is the same for all of them.
/// </summary>
internal static class CyberPanelAccountReader
{
    /// <summary>Reads the user and the website a reference names.</summary>
    /// <param name="api">The client of the server.</param>
    /// <param name="reference">The account reference.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The state of the account, or the refusal of the website list.</returns>
    public static async Task<CyberPanelResult<CyberPanelAccountState>> ReadAsync(
        ICyberPanelApi api,
        CyberPanelAccountRef reference,
        CancellationToken ct)
    {
        var websites = await api.ListWebsitesAsync(ct);
        if (websites.Outcome == CyberPanelOutcome.Refused)
        {
            return CyberPanelResult<CyberPanelAccountState>.Refuse(websites.Refusal);
        }

        var user = await api.FindUserAsync(reference.Username, ct);
        var state = new CyberPanelAccountState(user, FindWebsite(websites.Value, reference.Domain));
        return CyberPanelResult<CyberPanelAccountState>.Ok(state);
    }

    /// <summary>Finds a website in a list by its domain; domain names do not differ by case.</summary>
    /// <param name="websites">The websites the panel listed.</param>
    /// <param name="domain">The domain to look for.</param>
    /// <returns>The website, or <see langword="null"/> when the panel does not list it.</returns>
    public static CyberPanelWebsite? FindWebsite(IReadOnlyList<CyberPanelWebsite> websites, string domain)
    {
        return websites.FirstOrDefault(
            website => string.Equals(website.Domain, domain, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Decides whether an account may be acted on: its user must exist and not be an administrator, and its website
    /// must be listed. A website listed without the user is hosted under another account and is never touched.
    /// </summary>
    /// <param name="account">What the panel holds for the reference.</param>
    /// <returns>
    /// The result that ends the operation, or <see langword="null"/> when the account is the one the reference names.
    /// </returns>
    public static PanelActionResult? Unfit(CyberPanelAccountState account)
    {
        if (account.IsAdministrator)
        {
            return PanelActionResult.Refused(PanelRefusalReason.Other);
        }

        return account.IsHosted ? null : PanelActionResult.NotFound();
    }

    /// <summary>Tells whether the panel still lists a website, after a command to change or remove it was refused.</summary>
    /// <param name="api">The client of the server.</param>
    /// <param name="domain">The domain of the website.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// <see langword="false"/> only when the panel lists the websites and the domain is not among them; when the
    /// listing is refused the website is taken to be still there.
    /// </returns>
    public static async Task<bool> WebsiteStillExistsAsync(ICyberPanelApi api, string domain, CancellationToken ct)
    {
        var websites = await api.ListWebsitesAsync(ct);
        return websites.Outcome == CyberPanelOutcome.Refused || FindWebsite(websites.Value, domain) is not null;
    }
}
