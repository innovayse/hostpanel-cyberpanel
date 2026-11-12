using Innovayse.Hostpanel.Plugins.CyberPanel.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.CyberPanel.Tests.Domain.Enums;

/// <summary>The kinds of failure of a call to the panel, whose numbers are written down and never change.</summary>
public sealed class CyberPanelFailureKindTests
{
    /// <summary>Each kind keeps its number, so a renumbered or reordered declaration is caught here.</summary>
    /// <param name="kind">The kind.</param>
    /// <param name="value">The number the kind has had since the first release.</param>
    [Theory]
    [InlineData(CyberPanelFailureKind.UnexpectedStatus, 1)]
    [InlineData(CyberPanelFailureKind.CredentialsRejected, 2)]
    [InlineData(CyberPanelFailureKind.AccessDenied, 3)]
    [InlineData(CyberPanelFailureKind.ResponseTooLarge, 4)]
    [InlineData(CyberPanelFailureKind.TimedOut, 5)]
    [InlineData(CyberPanelFailureKind.MalformedAnswer, 6)]
    [InlineData(CyberPanelFailureKind.UnrecognisedRefusal, 7)]
    [InlineData(CyberPanelFailureKind.StillRunning, 8)]
    [InlineData(CyberPanelFailureKind.TransportFailed, 9)]
    [InlineData(CyberPanelFailureKind.UnexpectedHost, 10)]
    public void Kind_KeepsItsWrittenDownNumber(CyberPanelFailureKind kind, int value)
    {
        Assert.Equal(value, (int)kind);
    }

    /// <summary>No kind is added without its number being written down in this test.</summary>
    [Fact]
    public void Kinds_AreExactlyTheTenWrittenDown()
    {
        Assert.Equal(10, Enum.GetValues<CyberPanelFailureKind>().Length);
    }
}
