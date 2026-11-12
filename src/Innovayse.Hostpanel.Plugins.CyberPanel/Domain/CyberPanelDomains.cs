namespace Innovayse.Hostpanel.Plugins.CyberPanel.Domain;

/// <summary>
/// The rule for the primary domain of an account, checked before any request so an unusable name never reaches the
/// panel. CyberPanel puts the domain on a command line when it creates the website, so only plain host names pass.
/// </summary>
internal static class CyberPanelDomains
{
    /// <summary>The most characters a domain name may have.</summary>
    public const int MaxLength = 253;

    /// <summary>The most characters one label of a domain name may have.</summary>
    public const int MaxLabelLength = 63;

    /// <summary>The fewest characters the last label, the top level domain, may have.</summary>
    public const int MinTopLevelLength = 2;

    /// <summary>The character that separates the labels of a domain name.</summary>
    private const char LabelSeparator = '.';

    /// <summary>
    /// Tells whether a name is a domain CyberPanel can host: dot separated labels of letters, digits and hyphens, at
    /// least two labels.
    /// </summary>
    /// <param name="domain">The name the host sent, or <see langword="null"/>.</param>
    /// <returns>
    /// <see langword="true"/> when the name is at most <see cref="MaxLength"/> characters, has at least one dot, every
    /// label is 1 to <see cref="MaxLabelLength"/> ASCII letters, digits or hyphens that does not start or end with a
    /// hyphen, and the last label has at least <see cref="MinTopLevelLength"/> characters and ends with a letter.
    /// </returns>
    public static bool IsValid(string? domain)
    {
        if (string.IsNullOrEmpty(domain) || domain.Length > MaxLength || !domain.Contains(LabelSeparator))
        {
            return false;
        }

        var labels = domain.Split(LabelSeparator);
        foreach (var label in labels)
        {
            if (!IsValidLabel(label))
            {
                return false;
            }
        }

        var topLevel = labels[^1];
        return topLevel.Length >= MinTopLevelLength && char.IsAsciiLetter(topLevel[^1]);
    }

    /// <summary>Tells whether one label is well formed.</summary>
    /// <param name="label">The text between two dots.</param>
    /// <returns>
    /// <see langword="true"/> for 1 to <see cref="MaxLabelLength"/> ASCII letters, digits or hyphens, not starting or
    /// ending with a hyphen.
    /// </returns>
    private static bool IsValidLabel(string label)
    {
        if (label.Length is 0 or > MaxLabelLength || label[0] == '-' || label[^1] == '-')
        {
            return false;
        }

        foreach (var character in label)
        {
            if (!char.IsAsciiLetterOrDigit(character) && character != '-')
            {
                return false;
            }
        }

        return true;
    }
}
