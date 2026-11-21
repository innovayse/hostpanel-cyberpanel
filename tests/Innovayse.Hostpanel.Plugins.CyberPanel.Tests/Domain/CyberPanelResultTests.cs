using Hostpanel.Sdk.Plugins.Enums;
using Innovayse.Hostpanel.Plugins.CyberPanel.Domain;
using Innovayse.Hostpanel.Plugins.CyberPanel.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.CyberPanel.Tests.Domain;

/// <summary>The three states of an answer: accepted, refused and running.</summary>
public sealed class CyberPanelResultTests
{
    /// <summary>An accepted command is in the accepted state and has no refusal reason.</summary>
    [Fact]
    public void Accept_IsAcceptedAndHasNoReason()
    {
        var result = CyberPanelResult.Accept();

        Assert.Equal(CyberPanelOutcome.Accepted, result.Outcome);
        Assert.Throws<InvalidOperationException>(() => { _ = result.Refusal; });
    }

    /// <summary>A refused command is in the refused state and carries its reason.</summary>
    [Fact]
    public void Refuse_IsRefusedAndCarriesTheReason()
    {
        var result = CyberPanelResult.Refuse(PanelRefusalReason.LimitReached);

        Assert.Equal(CyberPanelOutcome.Refused, result.Outcome);
        Assert.Equal(PanelRefusalReason.LimitReached, result.Refusal);
    }

    /// <summary>A running command is in the running state and has no refusal reason.</summary>
    [Fact]
    public void Run_IsRunningAndHasNoReason()
    {
        var result = CyberPanelResult.Run();

        Assert.Equal(CyberPanelOutcome.Running, result.Outcome);
        Assert.Throws<InvalidOperationException>(() => { _ = result.Refusal; });
    }

    /// <summary>An accepted answer that carries a value gives it and has no reason.</summary>
    [Fact]
    public void OkOfT_IsAcceptedAndCarriesTheValue()
    {
        var result = CyberPanelResult<string>.Ok("value");

        Assert.Equal(CyberPanelOutcome.Accepted, result.Outcome);
        Assert.Equal("value", result.Value);
        Assert.Throws<InvalidOperationException>(() => { _ = result.Refusal; });
    }

    /// <summary>A refused answer that should carry a value has none, and asking for it fails.</summary>
    [Fact]
    public void RefuseOfT_IsRefusedAndHasNoValue()
    {
        var result = CyberPanelResult<string>.Refuse(PanelRefusalReason.AccessDenied);

        Assert.Equal(CyberPanelOutcome.Refused, result.Outcome);
        Assert.Equal(PanelRefusalReason.AccessDenied, result.Refusal);
        Assert.Throws<InvalidOperationException>(() => { _ = result.Value; });
    }

    /// <summary>A running answer that should carry a value has none, and asking for it fails.</summary>
    [Fact]
    public void RunOfT_IsRunningAndHasNoValue()
    {
        var result = CyberPanelResult<string>.Run();

        Assert.Equal(CyberPanelOutcome.Running, result.Outcome);
        Assert.Throws<InvalidOperationException>(() => { _ = result.Refusal; });
        Assert.Throws<InvalidOperationException>(() => { _ = result.Value; });
    }
}
