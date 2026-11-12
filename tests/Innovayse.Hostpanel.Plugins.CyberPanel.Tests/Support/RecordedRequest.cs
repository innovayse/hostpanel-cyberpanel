namespace Innovayse.Hostpanel.Plugins.CyberPanel.Tests.Support;

/// <summary>One request the plugin sent to the fake CyberPanel, captured for assertions.</summary>
/// <param name="Method">The HTTP method.</param>
/// <param name="Scheme">The scheme of the address, <c>https</c> or <c>http</c>.</param>
/// <param name="Host">The host the request was addressed to.</param>
/// <param name="Port">The port the request was addressed to.</param>
/// <param name="Address">The whole address, path and query included.</param>
/// <param name="Command">The command name, the last segment of the path.</param>
/// <param name="Body">The members of the JSON body, names and values; empty when there was no body.</param>
/// <param name="HasAuthorizationHeader">
/// <see langword="true"/> when the request carried an <c>Authorization</c> header.
/// </param>
internal sealed record RecordedRequest(
    HttpMethod Method,
    string Scheme,
    string Host,
    int Port,
    string Address,
    string Command,
    IReadOnlyDictionary<string, string> Body,
    bool HasAuthorizationHeader);
