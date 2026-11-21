using Hostpanel.Sdk.Plugins.Enums;
using Innovayse.Hostpanel.Plugins.CyberPanel.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.CyberPanel.Domain;

/// <summary>
/// How CyberPanel answered a command that returns nothing: it did it, it refused for a reason, or it started the
/// work and has not finished it. <see cref="Outcome"/> says which; the reason exists only for a refusal.
/// </summary>
internal sealed class CyberPanelResult
{
    /// <summary>The reason of a refusal, or <see langword="null"/> for any other state.</summary>
    private readonly PanelRefusalReason? _refusal;

    /// <summary>Initializes the result.</summary>
    /// <param name="outcome">The state of the answer.</param>
    /// <param name="refusal">The reason, or <see langword="null"/> when the answer is not a refusal.</param>
    private CyberPanelResult(CyberPanelOutcome outcome, PanelRefusalReason? refusal)
    {
        Outcome = outcome;
        _refusal = refusal;
    }

    /// <summary>Gets the state of the answer.</summary>
    public CyberPanelOutcome Outcome { get; }

    /// <summary>Gets why the panel refused.</summary>
    /// <exception cref="InvalidOperationException">The answer is not a refusal and has no reason.</exception>
    public PanelRefusalReason Refusal =>
        _refusal ?? throw new InvalidOperationException("An answer that is not refused has no reason.");

    /// <summary>Builds the answer for an accepted command.</summary>
    /// <returns>An accepted result.</returns>
    public static CyberPanelResult Accept()
    {
        return new CyberPanelResult(CyberPanelOutcome.Accepted, null);
    }

    /// <summary>Builds the answer for a refused command.</summary>
    /// <param name="reason">Why the panel refused.</param>
    /// <returns>A refused result carrying the reason.</returns>
    public static CyberPanelResult Refuse(PanelRefusalReason reason)
    {
        return new CyberPanelResult(CyberPanelOutcome.Refused, reason);
    }

    /// <summary>Builds the answer for a command whose work was started and is still running.</summary>
    /// <returns>A running result.</returns>
    public static CyberPanelResult Run()
    {
        return new CyberPanelResult(CyberPanelOutcome.Running, null);
    }
}
