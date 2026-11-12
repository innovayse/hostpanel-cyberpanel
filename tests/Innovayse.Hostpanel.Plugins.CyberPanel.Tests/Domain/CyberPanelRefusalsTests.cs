using Hostpanel.Sdk.Plugins.Enums;
using Innovayse.Hostpanel.Plugins.CyberPanel.Domain;

namespace Innovayse.Hostpanel.Plugins.CyberPanel.Tests.Domain;

/// <summary>How the panel's sentences become refusal reasons, and what is never guessed.</summary>
public sealed class CyberPanelRefusalsTests
{
    /// <summary>The sentences of the panel's source map to their reasons.</summary>
    /// <param name="sentence">The sentence.</param>
    /// <param name="expected">The reason.</param>
    [Theory]
    [InlineData("You are not authorized to access this resource.", PanelRefusalReason.AccessDenied)]
    [InlineData("Not authorized to modify this account.", PanelRefusalReason.AccessDenied)]
    [InlineData("Not enough privileges.", PanelRefusalReason.AccessDenied)]
    [InlineData("You've reached maximum websites limit as a reseller.", PanelRefusalReason.LimitReached)]
    [InlineData("Package matching query does not exist.", PanelRefusalReason.PackageUnknown)]
    [InlineData("Invalid domain.", PanelRefusalReason.DomainInvalid)]
    [InlineData("Blacklisted domain.", PanelRefusalReason.DomainInvalid)]
    [InlineData("Invalid email.", PanelRefusalReason.Other)]
    public void Classify_KnownSentence_GivesItsReason(string sentence, PanelRefusalReason expected)
    {
        Assert.Equal(expected, CyberPanelRefusals.Classify(sentence, []));
    }

    /// <summary>
    /// A sentence the plugin does not know is not classified, so the caller throws instead of guessing.
    /// </summary>
    /// <param name="sentence">The sentence.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Internal server error: something broke")]
    [InlineData("Websites matching query does not exist.")]
    public void Classify_UnknownSentence_IsNull(string? sentence)
    {
        Assert.Null(CyberPanelRefusals.Classify(sentence, []));
    }

    /// <summary>A word the caller sent is removed first, so a domain or package name cannot steer the reason.</summary>
    [Fact]
    public void Classify_WordsTheCallerSent_AreIgnored()
    {
        string[] inputs = ["invalid domain", "blacklisted domain"];

        Assert.Null(CyberPanelRefusals.Classify("Some failure: invalid domain", inputs));
        Assert.Equal(
            PanelRefusalReason.LimitReached,
            CyberPanelRefusals.Classify("Blacklisted domain maximum websites limit", ["Blacklisted domain"]));
    }

    /// <summary>A short caller value is not removed, because it would cut other words apart.</summary>
    [Fact]
    public void Classify_ShortCallerValue_IsNotMasked()
    {
        Assert.Equal(PanelRefusalReason.DomainInvalid, CyberPanelRefusals.Classify("Invalid domain.", ["do", "a"]));
    }

    /// <summary>The panel's credential sentences are recognised, and a caller value cannot fake or hide one.</summary>
    [Fact]
    public void IsCredentialRejection_RecognisesTheSentencesOfThePanel()
    {
        Assert.True(CyberPanelRefusals.IsCredentialRejection("Could not authorize access to API.", []));
        Assert.True(CyberPanelRefusals.IsCredentialRejection("Could not authorize access to API", []));
        Assert.True(CyberPanelRefusals.IsCredentialRejection("Missing API username.", []));
        Assert.True(CyberPanelRefusals.IsCredentialRejection("Two-factor authentication required.", []));
        Assert.False(CyberPanelRefusals.IsCredentialRejection("Not authorized to modify this account.", []));
        Assert.False(CyberPanelRefusals.IsCredentialRejection(null, []));
        Assert.False(
            CyberPanelRefusals.IsCredentialRejection(
                "Could not authorize access to API.",
                ["Could not authorize access to API."]));
    }
}
