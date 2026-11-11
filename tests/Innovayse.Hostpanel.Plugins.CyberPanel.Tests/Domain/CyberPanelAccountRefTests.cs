using Innovayse.Hostpanel.Plugins.CyberPanel.Domain;

namespace Innovayse.Hostpanel.Plugins.CyberPanel.Tests.Domain;

/// <summary>The reference the plugin hands to the host: the user name and the domain in one text.</summary>
public sealed class CyberPanelAccountRefTests
{
    /// <summary>The text is the user name, an at sign and the domain, and reads back to the same reference.</summary>
    [Fact]
    public void Text_RoundTrips()
    {
        var reference = new CyberPanelAccountRef("acme01", "shop.example.test");

        Assert.Equal("acme01@shop.example.test", reference.Text);
        Assert.Equal(reference, CyberPanelAccountRef.TryParse(reference.Text));
    }

    /// <summary>A text that is not a reference the plugin hands out reads as nothing.</summary>
    /// <param name="text">The text.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("acme01")]
    [InlineData("@example.test")]
    [InlineData("acme01@")]
    [InlineData("Acme01@example.test")]
    [InlineData("acme01@localhost")]
    [InlineData("acme01@exa mple.test")]
    [InlineData("ac@me01@example.test")]
    public void TryParse_NotAReference_IsNull(string? text)
    {
        Assert.Null(CyberPanelAccountRef.TryParse(text));
    }
}
