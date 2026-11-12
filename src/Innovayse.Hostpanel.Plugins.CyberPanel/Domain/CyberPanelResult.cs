using Hostpanel.Sdk.Plugins.Enums;

namespace Innovayse.Hostpanel.Plugins.CyberPanel.Domain;

/// <summary>How CyberPanel answered a command that returns nothing: it did it, or it refused for a reason.</summary>
/// <param name="Refusal">Why the panel refused, or <see langword="null"/> when it accepted the command.</param>
internal sealed record CyberPanelResult(PanelRefusalReason? Refusal)
{
    /// <summary>Builds the answer for an accepted command.</summary>
    /// <returns>A result without a refusal.</returns>
    public static CyberPanelResult Accept()
    {
        return new CyberPanelResult((PanelRefusalReason?)null);
    }

    /// <summary>Builds the answer for a refused command.</summary>
    /// <param name="reason">Why the panel refused.</param>
    /// <returns>A result carrying the reason.</returns>
    public static CyberPanelResult Refuse(PanelRefusalReason reason)
    {
        return new CyberPanelResult(reason);
    }
}
