namespace Innovayse.Hostpanel.Plugins.CyberPanel.Domain;

/// <summary>
/// The account the plugin hands to the host as its provisioning reference: the CyberPanel user that owns the website,
/// and the website's domain. CyberPanel keys some commands by the user (password, deletion) and others by the domain
/// (suspension, package, website deletion), and the host stores one text per service, so the reference holds both. The
/// text is the user name, an at sign and the domain; a user name never holds an at sign, so the text splits one way
/// only.
/// </summary>
/// <param name="Username">The CyberPanel user that owns the website; passes <see cref="CyberPanelUsernames"/>.</param>
/// <param name="Domain">The domain of the website; passes <see cref="CyberPanelDomains"/>.</param>
internal sealed record CyberPanelAccountRef(string Username, string Domain)
{
    /// <summary>The character between the user name and the domain in the text form.</summary>
    private const char Separator = '@';

    /// <summary>Gets the text the host stores: the user name, an at sign and the domain.</summary>
    public string Text => Username + Separator + Domain;

    /// <summary>Reads a reference the plugin handed out earlier.</summary>
    /// <param name="text">The text the host stored, or <see langword="null"/>.</param>
    /// <returns>
    /// The reference, or <see langword="null"/> when the text is not one: no at sign, or a user name or a domain the
    /// plugin would never have sent.
    /// </returns>
    public static CyberPanelAccountRef? TryParse(string? text)
    {
        var at = text?.IndexOf(Separator) ?? -1;
        if (text is null || at < 0)
        {
            return null;
        }

        var username = text[..at];
        var domain = text[(at + 1)..];
        return CyberPanelUsernames.IsValid(username) && CyberPanelDomains.IsValid(domain)
            ? new CyberPanelAccountRef(username, domain)
            : null;
    }
}
