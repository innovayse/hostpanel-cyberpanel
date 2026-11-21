namespace Innovayse.Hostpanel.Plugins.CyberPanel.Domain;

/// <summary>The number a CyberPanel server address is built from when the host saved nothing more specific.</summary>
internal static class CyberPanelConnectionDefaults
{
    /// <summary>
    /// The port CyberPanel answers on, the web interface and the API alike, unless the administrator moved it; the host
    /// never guesses a port for a plugin.
    /// </summary>
    public const int Port = 8090;
}
