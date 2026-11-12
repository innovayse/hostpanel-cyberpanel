using System.Text.Json;
using Innovayse.Hostpanel.Plugins.CyberPanel.Domain.Enums;
using Innovayse.Hostpanel.Plugins.CyberPanel.Domain.Exceptions;
using Innovayse.Hostpanel.Plugins.CyberPanel.Infrastructure.Dtos;

namespace Innovayse.Hostpanel.Plugins.CyberPanel.Infrastructure;

/// <summary>
/// Reads the JSON a CyberPanel command answers, in the one place the shape of those answers is known.
/// </summary>
internal static class CyberPanelReplyReader
{
    /// <summary>The words of a failure message for an answer that is not JSON.</summary>
    private const string NotJson = "the answer is not JSON";

    /// <summary>Reads one answer.</summary>
    /// <param name="command">The command that was called, for the failure message.</param>
    /// <param name="httpStatus">The HTTP status of the answer.</param>
    /// <param name="body">The answer body.</param>
    /// <returns>The flattened answer.</returns>
    /// <exception cref="CyberPanelApiException">
    /// The body is not JSON, or its top level is neither an object nor a list.
    /// </exception>
    public static CyberPanelReplyWire Read(string command, int httpStatus, string body)
    {
        using var document = Parse(command, httpStatus, body);
        return document.RootElement.ValueKind switch
        {
            JsonValueKind.Object => new CyberPanelReplyWire(httpStatus, ReadFields(document.RootElement), null),
            JsonValueKind.Array => new CyberPanelReplyWire(
                httpStatus,
                new Dictionary<string, string>(),
                ReadNames(document.RootElement)),
            _ => throw new CyberPanelApiException(
                command,
                CyberPanelFailureKind.MalformedAnswer,
                httpStatus,
                "the answer is neither an object nor a list"),
        };
    }

    /// <summary>Reads the website list that CyberPanel writes, as JSON text, into one member of its answer.</summary>
    /// <param name="command">The command that was called, for the failure message.</param>
    /// <param name="httpStatus">The HTTP status of the answer.</param>
    /// <param name="text">The text of the member.</param>
    /// <returns>The entries of the list.</returns>
    /// <exception cref="CyberPanelApiException">The text is not a JSON list of websites.</exception>
    public static IReadOnlyList<CyberPanelWebsiteWire> ReadWebsites(string command, int httpStatus, string text)
    {
        List<CyberPanelWebsiteWire?>? entries;
        try
        {
            entries = JsonSerializer.Deserialize<List<CyberPanelWebsiteWire?>>(text);
        }
        catch (JsonException)
        {
            throw NotAWebsiteList(command, httpStatus);
        }

        // A JSON null is not a list, and a null entry is not a website; neither may reach the caller as a null.
        var websites = entries?.OfType<CyberPanelWebsiteWire>().ToList();
        if (websites is null || websites.Count != entries?.Count)
        {
            throw NotAWebsiteList(command, httpStatus);
        }

        return websites;
    }

    /// <summary>Builds the failure for a website list that is not a list of websites.</summary>
    /// <param name="command">The command that was called, for the failure message.</param>
    /// <param name="httpStatus">The HTTP status of the answer.</param>
    /// <returns>The malformed-answer failure.</returns>
    private static CyberPanelApiException NotAWebsiteList(string command, int httpStatus)
    {
        return new CyberPanelApiException(
            command,
            CyberPanelFailureKind.MalformedAnswer,
            httpStatus,
            "the website list is not a JSON list of websites");
    }

    /// <summary>Parses the body.</summary>
    /// <param name="command">The command that was called, for the failure message.</param>
    /// <param name="httpStatus">The HTTP status of the answer.</param>
    /// <param name="body">The answer body.</param>
    /// <returns>The parsed document.</returns>
    /// <exception cref="CyberPanelApiException">The body is not JSON.</exception>
    private static JsonDocument Parse(string command, int httpStatus, string body)
    {
        try
        {
            return JsonDocument.Parse(body);
        }
        catch (JsonException)
        {
            throw new CyberPanelApiException(command, CyberPanelFailureKind.MalformedAnswer, httpStatus, NotJson);
        }
    }

    /// <summary>Flattens a JSON object.</summary>
    /// <param name="root">The object.</param>
    /// <returns>The scalar members by name.</returns>
    private static Dictionary<string, string> ReadFields(JsonElement root)
    {
        var fields = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var member in root.EnumerateObject())
        {
            var scalar = ScalarText(member.Value);
            if (scalar is not null)
            {
                fields[member.Name] = scalar;
            }
        }

        return fields;
    }

    /// <summary>Reads the scalar entries of a list as names.</summary>
    /// <param name="array">The list.</param>
    /// <returns>The entries as text, in order; entries that are not scalars are left out.</returns>
    private static List<string> ReadNames(JsonElement array)
    {
        var names = new List<string>();
        foreach (var item in array.EnumerateArray())
        {
            var scalar = ScalarText(item);
            if (scalar is not null)
            {
                names.Add(scalar);
            }
        }

        return names;
    }

    /// <summary>Reads a JSON scalar as text.</summary>
    /// <param name="value">The value.</param>
    /// <returns>The text of a string, number or boolean, or <see langword="null"/> for anything else.</returns>
    private static string? ScalarText(JsonElement value)
    {
        return value.ValueKind switch
        {
            JsonValueKind.String => value.GetString(),
            JsonValueKind.Number => value.GetRawText(),
            JsonValueKind.True => bool.TrueString.ToLowerInvariant(),
            JsonValueKind.False => bool.FalseString.ToLowerInvariant(),
            _ => null,
        };
    }
}
