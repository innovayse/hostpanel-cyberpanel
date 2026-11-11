using System.Text.Json.Serialization;

namespace Innovayse.Hostpanel.Plugins.CyberPanel.Infrastructure.Dtos;

/// <summary>One entry of the website list as CyberPanel writes it.</summary>
/// <param name="Website">The domain of the website.</param>
/// <param name="Package">The package the website is on.</param>
internal sealed record CyberPanelWebsiteWire(
    [property: JsonPropertyName("website")] string? Website,
    [property: JsonPropertyName("package")] string? Package);
