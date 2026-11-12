using Innovayse.Hostpanel.Plugins.CyberPanel.Domain;

namespace Innovayse.Hostpanel.Plugins.CyberPanel.Tests.Domain;

/// <summary>The rule for the primary domain of an account.</summary>
public sealed class CyberPanelDomainsTests
{
    /// <summary>
    /// Dot separated labels of letters, digits and inner hyphens, with a top level of letters, are valid.
    /// </summary>
    /// <param name="domain">The domain.</param>
    [Theory]
    [InlineData("example.test")]
    [InlineData("shop.example.test")]
    [InlineData("a-b.c1.co")]
    [InlineData("Example.TEST")]
    [InlineData("xn--p1ai.xn--p1acf")]
    public void IsValid_WellFormedName_IsTrue(string domain)
    {
        Assert.True(CyberPanelDomains.IsValid(domain));
    }

    /// <summary>
    /// A name that is empty, has one label, an empty label, a hyphen at an edge or a character outside the set is
    /// invalid.
    /// </summary>
    /// <param name="domain">The domain.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("localhost")]
    [InlineData(".example.test")]
    [InlineData("example..test")]
    [InlineData("example.test.")]
    [InlineData("-example.test")]
    [InlineData("example-.test")]
    [InlineData("exa mple.test")]
    [InlineData("exa_mple.test")]
    [InlineData("example.test/path")]
    [InlineData("example.test;id")]
    [InlineData("example.t")]
    [InlineData("example.123")]
    [InlineData("192.0.2.10")]
    [InlineData("example.test\n")]
    public void IsValid_BadName_IsFalse(string? domain)
    {
        Assert.False(CyberPanelDomains.IsValid(domain));
    }

    /// <summary>The length limits of the whole name and of one label are inclusive.</summary>
    [Fact]
    public void IsValid_TheLengthLimits_AreInclusive()
    {
        var label = new string('a', CyberPanelDomains.MaxLabelLength);

        Assert.True(CyberPanelDomains.IsValid(label + ".test"));
        Assert.False(CyberPanelDomains.IsValid(label + "a.test"));
        Assert.False(CyberPanelDomains.IsValid(string.Join('.', Enumerable.Repeat(label, 5)) + ".test"));
    }

    /// <summary>A letter with a diacritic, which is not ASCII, is invalid.</summary>
    [Fact]
    public void IsValid_NonAsciiLetter_IsFalse()
    {
        Assert.False(CyberPanelDomains.IsValid("exämple.test"));
    }
}
