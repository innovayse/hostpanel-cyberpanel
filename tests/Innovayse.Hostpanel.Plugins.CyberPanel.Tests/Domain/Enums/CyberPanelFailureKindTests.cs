using Innovayse.Hostpanel.Plugins.CyberPanel.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.CyberPanel.Tests.Domain.Enums;

/// <summary>The kinds of failure of a call to the panel, whose numbers are written down and never change.</summary>
public sealed class CyberPanelFailureKindTests
{
    /// <summary>
    /// Every kind keeps its number and no kind is added without being written down here, so a renumbered, reordered
    /// or new declaration is caught.
    /// </summary>
    [Fact]
    public void Kinds_KeepTheirWrittenDownNumbers()
    {
        var written = new Dictionary<CyberPanelFailureKind, int>
        {
            [CyberPanelFailureKind.UnexpectedStatus] = 1,
            [CyberPanelFailureKind.CredentialsRejected] = 2,
            [CyberPanelFailureKind.AccessDenied] = 3,
            [CyberPanelFailureKind.ResponseTooLarge] = 4,
            [CyberPanelFailureKind.TimedOut] = 5,
            [CyberPanelFailureKind.MalformedAnswer] = 6,
            [CyberPanelFailureKind.UnrecognisedRefusal] = 7,
            [CyberPanelFailureKind.StillRunning] = 8,
            [CyberPanelFailureKind.TransportFailed] = 9,
            [CyberPanelFailureKind.UnexpectedHost] = 10,
        };

        var declared = Enum.GetValues<CyberPanelFailureKind>().ToDictionary(kind => kind, kind => (int)kind);

        Assert.Equal(written, declared);
    }
}
