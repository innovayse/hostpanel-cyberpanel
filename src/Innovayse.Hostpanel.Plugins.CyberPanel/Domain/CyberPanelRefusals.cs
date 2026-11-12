using Hostpanel.Sdk.Plugins.Enums;

namespace Innovayse.Hostpanel.Plugins.CyberPanel.Domain;

/// <summary>
/// Turns the sentences CyberPanel gives for a refused command into a <see cref="PanelRefusalReason"/>. The sentences
/// are read here and nowhere else, and are never passed on: the host shows its own text for the reason. Only sentences
/// that CyberPanel's own source writes are known; any other sentence is not classified, so the caller does not guess a
/// reason for a failure it does not understand.
/// </summary>
internal static class CyberPanelRefusals
{
    /// <summary>
    /// The shortest caller value that is removed from a sentence. A shorter one (a package named <c>a</c>) would cut a
    /// marker apart far more often than it would hide anything.
    /// </summary>
    public const int MinMaskedLength = 4;

    /// <summary>
    /// The phrases that identify each reason, tested in this order, so the more specific cause wins. They are the
    /// sentences of CyberPanel's source (see the README); a sentence matching none is not classified.
    /// </summary>
    private static readonly (PanelRefusalReason Reason, string[] Markers)[] Rules =
    [
        (
            PanelRefusalReason.AccessDenied,
            new[]
            {
                "not authorized to access this resource",
                "not authorized to modify this account",
                "not enough privileges",
                "do not have permission",
            }
        ),
        (PanelRefusalReason.LimitReached, new[] { "maximum websites limit" }),
        (PanelRefusalReason.PackageUnknown, new[] { "package matching query does not exist" }),
        (PanelRefusalReason.DomainInvalid, new[] { "invalid domain", "blacklisted domain" }),
        (PanelRefusalReason.Other, new[] { "invalid email" }),
    ];

    /// <summary>
    /// The phrases with which CyberPanel says that the user name or the password of the API user is not accepted.
    /// </summary>
    private static readonly string[] CredentialMarkers =
    [
        "could not authorize access to api",
        "missing api username",
        "two-factor authentication required",
    ];

    /// <summary>Tells whether a sentence says that the credentials of the API user were not accepted.</summary>
    /// <param name="text">The panel's sentence, or <see langword="null"/>.</param>
    /// <param name="callerInputs">
    /// The values the caller sent in the command; values shorter than <see cref="MinMaskedLength"/> characters are
    /// ignored.
    /// </param>
    /// <returns>
    /// <see langword="true"/> when the sentence, with the caller's values removed, holds one of the credential phrases,
    /// ignoring case.
    /// </returns>
    public static bool IsCredentialRejection(string? text, IEnumerable<string> callerInputs)
    {
        return Contains(Mask(text, callerInputs), CredentialMarkers);
    }

    /// <summary>
    /// Picks the reason that fits the panel's sentence. The values the caller sent are removed from it first, because a
    /// domain or a package name can contain a word that means something else.
    /// </summary>
    /// <param name="text">The panel's sentence, or <see langword="null"/>.</param>
    /// <param name="callerInputs">
    /// The values the caller sent in the command (user name, domain, package, e-mail address, password); values shorter
    /// than <see cref="MinMaskedLength"/> characters are ignored.
    /// </param>
    /// <returns>
    /// The first reason whose phrase occurs in the sentence, ignoring case, or <see langword="null"/> when the sentence
    /// is not one the plugin knows.
    /// </returns>
    public static PanelRefusalReason? Classify(string? text, IEnumerable<string> callerInputs)
    {
        var masked = Mask(text, callerInputs);
        foreach (var (reason, markers) in Rules)
        {
            if (Contains(masked, markers))
            {
                return reason;
            }
        }

        return null;
    }

    /// <summary>Removes the caller's own values from a sentence.</summary>
    /// <param name="sentence">The panel's sentence, or <see langword="null"/>.</param>
    /// <param name="callerInputs">The values to remove; the short ones are skipped.</param>
    /// <returns>
    /// The sentence with every occurrence of every value replaced by a space, or an empty text.
    /// </returns>
    private static string Mask(string? sentence, IEnumerable<string> callerInputs)
    {
        var masked = sentence ?? string.Empty;
        foreach (var input in callerInputs.Where(value => value.Length >= MinMaskedLength))
        {
            masked = masked.Replace(input, " ", StringComparison.OrdinalIgnoreCase);
        }

        return masked;
    }

    /// <summary>Tells whether a sentence holds any of the phrases.</summary>
    /// <param name="sentence">The masked sentence.</param>
    /// <param name="markers">The phrases.</param>
    /// <returns><see langword="true"/> when one of the phrases occurs in the sentence, ignoring case.</returns>
    private static bool Contains(string sentence, IEnumerable<string> markers)
    {
        return markers.Any(marker => sentence.Contains(marker, StringComparison.OrdinalIgnoreCase));
    }
}
