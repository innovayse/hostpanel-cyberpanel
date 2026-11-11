namespace Innovayse.Hostpanel.Plugins.CyberPanel.Infrastructure.Exceptions;

/// <summary>
/// A call to CyberPanel ended in a way that leaves the outcome unknown: the panel answered with a server error, with
/// something that is not its JSON API, or with a refusal the plugin does not recognise. The message names the command and
/// the HTTP status and nothing else: no response body, no address, no credential and no account name.
/// </summary>
public sealed class CyberPanelApiException : Exception
{
    /// <summary>Initializes the exception.</summary>
    /// <param name="command">The panel command that was called, for example <c>createWebsite</c>.</param>
    /// <param name="httpStatus">The HTTP status the panel answered.</param>
    /// <param name="problem">What was wrong with the answer, in words that carry no panel text.</param>
    public CyberPanelApiException(string command, int httpStatus, string problem)
        : base($"CyberPanel {command} failed with HTTP {httpStatus}: {problem}.")
    {
    }
}
