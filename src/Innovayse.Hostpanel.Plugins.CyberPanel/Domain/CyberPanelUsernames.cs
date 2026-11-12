namespace Innovayse.Hostpanel.Plugins.CyberPanel.Domain;

/// <summary>
/// The rule for the user name of an account, checked before any request so an unusable name never reaches the panel.
/// </summary>
internal static class CyberPanelUsernames
{
    /// <summary>The most characters a user name may have.</summary>
    public const int MaxLength = 32;

    /// <summary>
    /// Tells whether a name is one the plugin sends: lower case letters and digits, starting with a letter. CyberPanel
    /// lower cases the owner name when it creates the website, so a name with a capital would name two different users.
    /// </summary>
    /// <param name="username">The name the host chose, or <see langword="null"/>.</param>
    /// <returns>
    /// <see langword="true"/> when the name is 1 to <see cref="MaxLength"/> characters and follows the pattern.
    /// </returns>
    public static bool IsValid(string? username)
    {
        if (string.IsNullOrEmpty(username) || username.Length > MaxLength)
        {
            return false;
        }

        if (username[0] is not (>= 'a' and <= 'z'))
        {
            return false;
        }

        foreach (var character in username)
        {
            if (character is not ((>= 'a' and <= 'z') or (>= '0' and <= '9')))
            {
                return false;
            }
        }

        return true;
    }
}
