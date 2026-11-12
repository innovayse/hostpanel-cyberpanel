using System.Globalization;
using System.Text;

namespace Innovayse.Hostpanel.Plugins.CyberPanel.Infrastructure.Dtos;

/// <summary>
/// One JSON answer of CyberPanel, flattened: its scalar members as text, or its list of names when the answer is a
/// list. CyberPanel writes the same number as a number in one command and as a string in another, so every scalar is
/// read as text. The answer of the connection test carries a session token, so the generated <c>ToString</c> prints no
/// member.
/// </summary>
/// <param name="HttpStatus">The HTTP status of the answer, for a failure message.</param>
/// <param name="Fields">Every scalar member of an answer that is an object, by name.</param>
/// <param name="Names">
/// The entries of an answer that is a list, or <see langword="null"/> when the answer is an object.
/// </param>
internal sealed record CyberPanelReplyWire(
    int HttpStatus,
    IReadOnlyDictionary<string, string> Fields,
    IReadOnlyList<string>? Names)
{
    /// <summary>Reads one scalar member.</summary>
    /// <param name="name">The member name.</param>
    /// <returns>The value as text, or <see langword="null"/> when the answer has no such member.</returns>
    public string? Field(string name)
    {
        return Fields.TryGetValue(name, out var value) ? value : null;
    }

    /// <summary>Reads one scalar member as a whole number.</summary>
    /// <param name="name">The member name.</param>
    /// <returns>
    /// The number, or <see langword="null"/> when the answer has no such member or it is not a whole number.
    /// </returns>
    public int? Number(string name)
    {
        var parsed = int.TryParse(Field(name), NumberStyles.Integer, CultureInfo.InvariantCulture, out var number);
        return parsed ? number : null;
    }

    /// <summary>Prints the record without its members, so the generated <c>ToString</c> reveals no token.</summary>
    /// <param name="builder">The builder the generated <c>ToString</c> is assembling.</param>
    /// <returns>Always <see langword="true"/>: members are written.</returns>
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append("HttpStatus = ").Append(HttpStatus);
        builder.Append(", Fields = ").Append(Fields.Count);
        builder.Append(", Names = ").Append(Names?.Count ?? 0);
        return true;
    }
}
