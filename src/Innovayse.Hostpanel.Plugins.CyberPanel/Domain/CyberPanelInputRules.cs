using System.Diagnostics.CodeAnalysis;

namespace Innovayse.Hostpanel.Plugins.CyberPanel.Domain;

/// <summary>
/// The policy for every text that is sent to the panel. All values travel inside a JSON body, and a value is sent only
/// when every character of it can be written there and read back unchanged. That rules out control characters, lone
/// surrogates and the two non-characters U+FFFE and U+FFFF. A JSON writer throws on a lone surrogate, and a request
/// that throws while it is built would be reported as an unreachable server and retried forever, so such a value is
/// refused before anything is built or sent. Beyond that the panel's own naming rules apply and the plugin does not
/// repeat them.
/// </summary>
internal static class CyberPanelInputRules
{
    /// <summary>The first non-character at the end of the Basic Multilingual Plane.</summary>
    private const char NonCharacterFffe = '\uFFFE';

    /// <summary>The second non-character at the end of the Basic Multilingual Plane.</summary>
    private const char NonCharacterFfff = '\uFFFF';

    /// <summary>Tells whether a value may be sent to the panel.</summary>
    /// <param name="value">The value, or <see langword="null"/>.</param>
    /// <returns>
    /// <see langword="false"/> for a missing or empty value, and for one that holds a control character, a lone
    /// surrogate, U+FFFE or U+FFFF.
    /// </returns>
    public static bool IsSendable([NotNullWhen(true)] string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return false;
        }

        for (var index = 0; index < value.Length; index++)
        {
            var character = value[index];
            if (char.IsControl(character) || character is NonCharacterFffe or NonCharacterFfff)
            {
                return false;
            }

            if (char.IsHighSurrogate(character))
            {
                // A high surrogate is valid only when a low one follows; the pair is then read as one character.
                if (index + 1 >= value.Length || !char.IsLowSurrogate(value[index + 1]))
                {
                    return false;
                }

                index++;
            }
            else if (char.IsLowSurrogate(character))
            {
                return false;
            }
        }

        return true;
    }
}
