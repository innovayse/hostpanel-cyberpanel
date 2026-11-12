namespace Innovayse.Hostpanel.Plugins.CyberPanel.Domain;

/// <summary>One panel user, as far as the plugin needs it.</summary>
/// <param name="IsAdministrator">
/// <see langword="true"/> for an administrator of the panel, which is never a hosting account and which the plugin
/// never changes or removes.
/// </param>
internal sealed record CyberPanelUser(bool IsAdministrator);
