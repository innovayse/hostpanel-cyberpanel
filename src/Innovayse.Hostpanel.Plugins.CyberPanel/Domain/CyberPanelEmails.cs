using System.Diagnostics.CodeAnalysis;

namespace Innovayse.Hostpanel.Plugins.CyberPanel.Domain;

/// <summary>
/// The rule for the contact address of an account, checked before any request. CyberPanel puts the address on a command
/// line when it creates the website, so only a plain address passes: it never reaches the panel in a form the panel
/// would misread.
/// </summary>
internal static class CyberPanelEmails
{
    /// <summary>The most characters an address may have.</summary>
    public const int MaxLength = 254;

    /// <summary>The character that separates the local part from the domain.</summary>
    private const char AtSign = '@';

    /// <summary>The characters, besides ASCII letters and digits, that the local part may hold.</summary>
    private const string LocalPartSymbols = "._%+-";

    /// <summary>The text CyberPanel refuses inside an address.</summary>
    private const string DoubleHyphen = "--";

    /// <summary>
    /// Tells whether an address is one the plugin sends: a local part of ASCII letters, digits and <c>._%+-</c>, one at
    /// sign and a domain that passes <see cref="CyberPanelDomains"/>.
    /// </summary>
    /// <param name="email">The address, or <see langword="null"/>.</param>
    /// <returns>
    /// <see langword="true"/> when the address is at most <see cref="MaxLength"/> characters, follows the pattern and
    /// holds no double hyphen.
    /// </returns>
    public static bool IsValid([NotNullWhen(true)] string? email)
    {
        if (string.IsNullOrEmpty(email)
            || email.Length > MaxLength
            || email.Contains(DoubleHyphen, StringComparison.Ordinal))
        {
            return false;
        }

        var parts = email.Split(AtSign);
        if (parts.Length != 2 || parts[0].Length == 0)
        {
            return false;
        }

        foreach (var character in parts[0])
        {
            if (!char.IsAsciiLetterOrDigit(character) && !LocalPartSymbols.Contains(character))
            {
                return false;
            }
        }

        return CyberPanelDomains.IsValid(parts[1]);
    }
}
