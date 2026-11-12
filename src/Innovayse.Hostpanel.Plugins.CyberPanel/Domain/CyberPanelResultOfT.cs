using Hostpanel.Sdk.Plugins.Enums;

namespace Innovayse.Hostpanel.Plugins.CyberPanel.Domain;

/// <summary>How CyberPanel answered a command that returns a value: the value, or a refusal with its reason.</summary>
/// <typeparam name="T">The kind of value a successful answer carries.</typeparam>
internal sealed class CyberPanelResult<T>
    where T : class
{
    /// <summary>The value of an accepted answer, or <see langword="null"/> for a refusal.</summary>
    private readonly T? _value;

    /// <summary>Initializes the result.</summary>
    /// <param name="value">The value, or <see langword="null"/> for a refusal.</param>
    /// <param name="refusal">The reason, or <see langword="null"/> for an accepted answer.</param>
    private CyberPanelResult(T? value, PanelRefusalReason? refusal)
    {
        _value = value;
        Refusal = refusal;
    }

    /// <summary>Gets why the panel refused, or <see langword="null"/> when it answered with a value.</summary>
    public PanelRefusalReason? Refusal { get; }

    /// <summary>Gets the value of an accepted answer.</summary>
    /// <exception cref="InvalidOperationException">The answer is a refusal and has no value.</exception>
    public T Value => _value ?? throw new InvalidOperationException("A refused answer has no value.");

    /// <summary>Builds the answer for a value the panel gave.</summary>
    /// <param name="value">The value.</param>
    /// <returns>An accepted result.</returns>
    public static CyberPanelResult<T> Ok(T value)
    {
        return new CyberPanelResult<T>(value, null);
    }

    /// <summary>Builds the answer for a refusal.</summary>
    /// <param name="reason">Why the panel refused.</param>
    /// <returns>A refused result.</returns>
    public static CyberPanelResult<T> Refuse(PanelRefusalReason reason)
    {
        return new CyberPanelResult<T>(null, reason);
    }
}
