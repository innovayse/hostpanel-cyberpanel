namespace Innovayse.Hostpanel.Plugins.CyberPanel.Domain;

/// <summary>
/// What the panel holds for one account reference: the user it names and the website it names. CyberPanel reports no
/// owner for a listed website, so the only evidence that a website belongs to the account is that the user exists and
/// the website is listed; a website listed without the user is hosted under another account.
/// </summary>
/// <param name="User">The user of the reference, or <see langword="null"/> when the panel holds none.</param>
/// <param name="Website">The website of the reference, or <see langword="null"/> when the panel lists none.</param>
internal sealed record CyberPanelAccountState(CyberPanelUser? User, CyberPanelWebsite? Website)
{
    /// <summary>
    /// Gets a value indicating whether the user is an administrator of the panel, which no operation may change or
    /// remove through a service's reference.
    /// </summary>
    public bool IsAdministrator => User is { IsAdministrator: true };

    /// <summary>
    /// Gets a value indicating whether the account exists as the reference says: its user exists and is not an
    /// administrator, and its website is listed.
    /// </summary>
    public bool IsHosted => User is { IsAdministrator: false } && Website is not null;
}
