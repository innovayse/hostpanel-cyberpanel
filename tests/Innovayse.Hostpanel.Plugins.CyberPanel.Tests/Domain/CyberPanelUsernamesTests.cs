using Innovayse.Hostpanel.Plugins.CyberPanel.Domain;

namespace Innovayse.Hostpanel.Plugins.CyberPanel.Tests.Domain;

/// <summary>The rule for the user name of an account.</summary>
public sealed class CyberPanelUsernamesTests
{
    /// <summary>Lower case letters and digits, starting with a letter, up to the limit, are valid.</summary>
    /// <param name="username">The name.</param>
    [Theory]
    [InlineData("a")]
    [InlineData("acme01")]
    [InlineData("a1b2c3")]
    public void IsValid_LowerCaseLettersAndDigits_IsTrue(string username)
    {
        Assert.True(CyberPanelUsernames.IsValid(username));
    }

    /// <summary>A name of exactly the longest length is valid and one more character is not.</summary>
    [Fact]
    public void IsValid_TheLengthLimit_IsInclusive()
    {
        Assert.True(CyberPanelUsernames.IsValid(new string('a', CyberPanelUsernames.MaxLength)));
        Assert.False(CyberPanelUsernames.IsValid(new string('a', CyberPanelUsernames.MaxLength + 1)));
    }

    /// <summary>
    /// Anything else is invalid: empty, a capital, a leading digit, a symbol, an at sign, a space, a control
    /// character.
    /// </summary>
    /// <param name="username">The name.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Acme01")]
    [InlineData("1acme")]
    [InlineData("acme-01")]
    [InlineData("acme_01")]
    [InlineData("acme@example")]
    [InlineData("acme 01")]
    [InlineData("acme\n")]
    public void IsValid_Otherwise_IsFalse(string? username)
    {
        Assert.False(CyberPanelUsernames.IsValid(username));
    }
}
