namespace Innovayse.Hostpanel.Plugins.CyberPanel.Tests.Support;

/// <summary>One website held by the fake CyberPanel.</summary>
internal sealed class FakeSite
{
    /// <summary>Gets or sets the domain of the website.</summary>
    public string Domain { get; set; } = "example.test";

    /// <summary>Gets or sets the user that owns the website.</summary>
    public string Owner { get; set; } = string.Empty;

    /// <summary>Gets or sets the package the website is on.</summary>
    public string Package { get; set; } = "starter";

    /// <summary>Gets or sets a value telling whether the website is suspended.</summary>
    public bool Suspended { get; set; }
}
