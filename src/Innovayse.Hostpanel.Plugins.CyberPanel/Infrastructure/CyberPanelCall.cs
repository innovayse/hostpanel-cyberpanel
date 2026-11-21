using Innovayse.Hostpanel.Plugins.CyberPanel.Infrastructure.Configuration;

namespace Innovayse.Hostpanel.Plugins.CyberPanel.Infrastructure;

/// <summary>One command to send to CyberPanel.</summary>
/// <param name="Command">The command name, such as <c>createWebsite</c>.</param>
/// <param name="StatusField">
/// The member of the reply that says whether the command was carried out (<see cref="CyberPanelFields.Done"/>).
/// </param>
/// <param name="Arguments">The members of the body besides the credentials.</param>
/// <param name="CallerInputs">
/// The values among the arguments that come from the caller (user name, domain, package, e-mail address, password), as
/// opposed to fixed protocol words; they are removed from a refusal sentence before it is classified.
/// </param>
/// <param name="UserField">The member of the body that holds the API user.</param>
/// <param name="PasswordField">The member of the body that holds the API user's password.</param>
/// <param name="ReportsRunningJob">
/// Whether the panel answers the command with <see cref="CyberPanelFields.Pending"/> while the work it started is
/// running; for any other command that status is an unknown outcome.
/// </param>
internal sealed record CyberPanelCall(
    string Command,
    string StatusField,
    IReadOnlyList<KeyValuePair<string, string>> Arguments,
    IReadOnlyList<string> CallerInputs,
    string UserField = CyberPanelFields.AdminUser,
    string PasswordField = CyberPanelFields.AdminPassword,
    bool ReportsRunningJob = false);
