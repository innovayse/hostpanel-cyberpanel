using Innovayse.Hostpanel.Plugins.CyberPanel.Domain;

namespace Innovayse.Hostpanel.Plugins.CyberPanel.Tests.Domain;

/// <summary>The rule for what may be sent to the panel at all.</summary>
public sealed class CyberPanelInputRulesTests
{
    /// <summary>Plain text, accented letters and a well formed surrogate pair can be sent.</summary>
    /// <param name="value">The value.</param>
    [Theory]
    [InlineData("Sample-pass-9154")]
    [InlineData("with space and $ | ; `")]
    [InlineData("pässwörd")]
    public void IsSendable_OrdinaryText_IsTrue(string value)
    {
        Assert.True(CyberPanelInputRules.IsSendable(value));
    }

    /// <summary>A character outside the Basic Multilingual Plane, written as a surrogate pair, can be sent.</summary>
    [Fact]
    public void IsSendable_WellFormedSurrogatePair_IsTrue()
    {
        Assert.True(CyberPanelInputRules.IsSendable("a" + char.ConvertFromUtf32(0x1F600) + "b"));
    }

    /// <summary>A missing or empty value cannot be sent.</summary>
    /// <param name="value">The value.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void IsSendable_MissingOrEmpty_IsFalse(string? value)
    {
        Assert.False(CyberPanelInputRules.IsSendable(value));
    }

    /// <summary>
    /// A control character, a lone surrogate or a non-character anywhere in the value makes it unsendable.
    /// </summary>
    /// <param name="codePoint">The UTF-16 code unit put in the middle of the value.</param>
    [Theory]
    [InlineData(0x00)]
    [InlineData(0x09)]
    [InlineData(0x0A)]
    [InlineData(0x0D)]
    [InlineData(0x1F)]
    [InlineData(0x7F)]
    [InlineData(0x85)]
    [InlineData(0xD800)]
    [InlineData(0xDBFF)]
    [InlineData(0xDC00)]
    [InlineData(0xDFFF)]
    [InlineData(0xFFFE)]
    [InlineData(0xFFFF)]
    public void IsSendable_ForbiddenCharacter_IsFalse(int codePoint)
    {
        Assert.False(CyberPanelInputRules.IsSendable("a" + (char)codePoint + "b"));
    }

    /// <summary>A high surrogate at the end, or followed by something other than a low surrogate, is lone.</summary>
    [Fact]
    public void IsSendable_HighSurrogateWithoutItsPair_IsFalse()
    {
        var high = ((char)0xD83D).ToString();

        Assert.False(CyberPanelInputRules.IsSendable("a" + high));
        Assert.False(CyberPanelInputRules.IsSendable(high + "b"));
    }
}
