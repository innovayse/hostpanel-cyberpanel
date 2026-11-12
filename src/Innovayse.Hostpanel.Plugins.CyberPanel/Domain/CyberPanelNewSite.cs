using System.Text;

namespace Innovayse.Hostpanel.Plugins.CyberPanel.Domain;

/// <summary>
/// Everything CyberPanel needs to create a website and the user that owns it. The password is a secret and prints
/// masked.
/// </summary>
/// <param name="Username">The user that owns the website; already checked by <see cref="CyberPanelUsernames"/>.</param>
/// <param name="Password">The initial password of that user. Secret.</param>
/// <param name="Email">The contact address of the website; already checked by <see cref="CyberPanelEmails"/>.</param>
/// <param name="Domain">The domain of the website; already checked by <see cref="CyberPanelDomains"/>.</param>
/// <param name="PackageName">The package to create the website on, as CyberPanel names it.</param>
internal sealed record CyberPanelNewSite(
    string Username,
    string Password,
    string Email,
    string Domain,
    string PackageName)
{
    /// <summary>The text printed in place of the password.</summary>
    private const string Mask = "***";

    /// <summary>Prints the record without its password, so the generated <c>ToString</c> never reveals it.</summary>
    /// <param name="builder">The builder the generated <c>ToString</c> is assembling.</param>
    /// <returns>Always <see langword="true"/>: members are written.</returns>
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append("Username = ").Append(Username);
        builder.Append(", Password = ").Append(Mask);
        builder.Append(", Email = ").Append(Email);
        builder.Append(", Domain = ").Append(Domain);
        builder.Append(", PackageName = ").Append(PackageName);
        return true;
    }
}
