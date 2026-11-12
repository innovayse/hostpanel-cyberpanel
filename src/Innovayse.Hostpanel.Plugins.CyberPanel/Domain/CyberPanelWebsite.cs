namespace Innovayse.Hostpanel.Plugins.CyberPanel.Domain;

/// <summary>One website the panel holds, as far as the plugin needs it.</summary>
/// <param name="Domain">The domain of the website.</param>
/// <param name="PackageName">
/// The package the website is on, or <see langword="null"/> when the panel does not say.
/// </param>
internal sealed record CyberPanelWebsite(string Domain, string? PackageName);
