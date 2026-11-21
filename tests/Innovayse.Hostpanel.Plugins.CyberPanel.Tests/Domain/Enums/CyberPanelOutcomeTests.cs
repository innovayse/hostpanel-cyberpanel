using Innovayse.Hostpanel.Plugins.CyberPanel.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.CyberPanel.Tests.Domain.Enums;

/// <summary>The states of an answer from the panel, whose numbers are written down and never change.</summary>
public sealed class CyberPanelOutcomeTests
{
    /// <summary>
    /// Every state keeps its number and no state is added without being written down here, so a renumbered, reordered
    /// or new declaration is caught.
    /// </summary>
    [Fact]
    public void Outcomes_KeepTheirWrittenDownNumbers()
    {
        var written = new Dictionary<CyberPanelOutcome, int>
        {
            [CyberPanelOutcome.Accepted] = 1,
            [CyberPanelOutcome.Refused] = 2,
            [CyberPanelOutcome.Running] = 3,
        };

        var declared = Enum.GetValues<CyberPanelOutcome>().ToDictionary(outcome => outcome, outcome => (int)outcome);

        Assert.Equal(written, declared);
    }
}
