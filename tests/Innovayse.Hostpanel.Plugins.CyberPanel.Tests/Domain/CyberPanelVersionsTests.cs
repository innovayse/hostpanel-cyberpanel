using Innovayse.Hostpanel.Plugins.CyberPanel.Domain;

namespace Innovayse.Hostpanel.Plugins.CyberPanel.Tests.Domain;

/// <summary>How the release and the build the panel reports are written as one version.</summary>
public sealed class CyberPanelVersionsTests
{
    /// <summary>A release with a build is written as release dot build, trimmed.</summary>
    /// <param name="release">The release.</param>
    /// <param name="build">The build.</param>
    /// <param name="expected">The version.</param>
    [Theory]
    [InlineData("2.3", "5", "2.3.5")]
    [InlineData(" 2.3 ", " 5 ", "2.3.5")]
    public void Format_ReleaseAndBuild_AreJoined(string release, string build, string expected)
    {
        Assert.Equal(expected, CyberPanelVersions.Format(release, build));
    }

    /// <summary>A release without a build is the release alone.</summary>
    /// <param name="build">The missing build.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void Format_NoBuild_IsTheReleaseAlone(string? build)
    {
        Assert.Equal("2.3", CyberPanelVersions.Format("2.3", build));
    }

    /// <summary>A build without its release says nothing about the version.</summary>
    /// <param name="release">The missing release.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void Format_NoRelease_IsNull(string? release)
    {
        Assert.Null(CyberPanelVersions.Format(release, "5"));
    }
}
