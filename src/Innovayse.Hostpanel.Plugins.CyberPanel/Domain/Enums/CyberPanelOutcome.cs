namespace Innovayse.Hostpanel.Plugins.CyberPanel.Domain.Enums;

/// <summary>
/// The state of a call to the panel that reached an answer the plugin can act on. The values are written down: they
/// never change.
/// </summary>
internal enum CyberPanelOutcome
{
    /// <summary>The panel carried the command out.</summary>
    Accepted = 1,

    /// <summary>The panel refused the command for a reason the plugin knows.</summary>
    Refused = 2,

    /// <summary>The panel started the work and has not finished it.</summary>
    Running = 3,
}
