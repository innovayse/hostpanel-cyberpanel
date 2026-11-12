using Innovayse.Hostpanel.Plugins.CyberPanel.Domain;

namespace Innovayse.Hostpanel.Plugins.CyberPanel.Tests.Domain;

/// <summary>The rule for the contact address of an account.</summary>
public sealed class CyberPanelEmailsTests
{
    /// <summary>A plain address is valid.</summary>
    /// <param name="email">The address.</param>
    [Theory]
    [InlineData("owner@example.test")]
    [InlineData("first.last+tag@shop.example.test")]
    [InlineData("a_b%c-d@example.co")]
    public void IsValid_PlainAddress_IsTrue(string email)
    {
        Assert.True(CyberPanelEmails.IsValid(email));
    }

    /// <summary>
    /// An address with a missing part, a second at sign, a double hyphen, a space, a shell character or a control
    /// character is invalid.
    /// </summary>
    /// <param name="email">The address.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("owner")]
    [InlineData("@example.test")]
    [InlineData("owner@")]
    [InlineData("owner@@example.test")]
    [InlineData("a@b@example.test")]
    [InlineData("ow--ner@example.test")]
    [InlineData("owner@exa--mple.test")]
    [InlineData("own er@example.test")]
    [InlineData("owner;id@example.test")]
    [InlineData("owner$(id)@example.test")]
    [InlineData("owner@example.test\n")]
    [InlineData("owner@localhost")]
    public void IsValid_BadAddress_IsFalse(string? email)
    {
        Assert.False(CyberPanelEmails.IsValid(email));
    }

    /// <summary>The length limit is inclusive.</summary>
    [Fact]
    public void IsValid_TheLengthLimit_IsInclusive()
    {
        var domain = "example.test";
        var fits = new string('a', CyberPanelEmails.MaxLength - domain.Length - 1) + "@" + domain;

        Assert.Equal(CyberPanelEmails.MaxLength, fits.Length);
        Assert.True(CyberPanelEmails.IsValid(fits));
        Assert.False(CyberPanelEmails.IsValid("a" + fits));
    }
}
