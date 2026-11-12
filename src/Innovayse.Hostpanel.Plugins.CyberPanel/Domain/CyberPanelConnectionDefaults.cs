namespace Innovayse.Hostpanel.Plugins.CyberPanel.Domain;

/// <summary>The numbers a CyberPanel server address is built from when the host saved nothing more specific.</summary>
internal static class CyberPanelConnectionDefaults
{
    /// <summary>
    /// The port CyberPanel answers on, the web interface and the API alike, unless the administrator moved it; the host
    /// never guesses a port for a plugin.
    /// </summary>
    public const int Port = 8090;

    /// <summary>The lowest TCP port a server address may carry.</summary>
    public const int MinPort = 1;

    /// <summary>The highest TCP port a server address may carry.</summary>
    public const int MaxPort = 65535;
}
