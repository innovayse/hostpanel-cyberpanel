using Innovayse.Hostpanel.Plugins.CyberPanel.Domain;
using Innovayse.Hostpanel.Plugins.CyberPanel.Domain.Exceptions;

namespace Innovayse.Hostpanel.Plugins.CyberPanel.Application.Interfaces;

/// <summary>
/// The calls the plugin makes to one CyberPanel server, in the plugin's own terms. A clear refusal of the panel comes
/// back as a refused result. A failure that leaves the outcome unknown (the panel could not be reached, answered too
/// slowly, answered from another host, answered a server error, answered something that is not its API, did not accept
/// the saved credentials, or refused with a sentence the plugin does not recognise) is a
/// <see cref="CyberPanelApiException"/> whose kind says which. Every method can throw it; the methods below name the
/// failures that are specific to them.
/// </summary>
internal interface ICyberPanelApi
{
    /// <summary>Gets the address of the panel's login page: a plain address that carries no session or token.</summary>
    string ControlPanelUrl { get; }

    /// <summary>Asks the panel whether it accepts the credentials, without changing anything.</summary>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A task that completes when the panel accepted the credentials.</returns>
    /// <exception cref="CyberPanelApiException">
    /// The panel did not accept the credentials, or the answer is not the connection test's, or the panel could not be
    /// reached.
    /// </exception>
    Task VerifyConnectionAsync(CancellationToken ct);

    /// <summary>Reads the version of the panel.</summary>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// The version as <c>release.build</c>, or <see langword="null"/> when the panel does not give one.
    /// </returns>
    /// <exception cref="CyberPanelApiException">
    /// The panel could not be reached, rejected the credentials or did not answer as its API does.
    /// </exception>
    Task<string?> ReadVersionAsync(CancellationToken ct);

    /// <summary>Lists every website the panel holds.</summary>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The websites, or a refusal.</returns>
    /// <exception cref="CyberPanelApiException">
    /// The panel accepted the command but the answer is not the list of websites, or the panel could not be reached.
    /// </exception>
    Task<CyberPanelResult<IReadOnlyList<CyberPanelWebsite>>> ListWebsitesAsync(CancellationToken ct);

    /// <summary>Lists the names of the packages the credentials may create websites on.</summary>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The package names, or a refusal.</returns>
    /// <exception cref="CyberPanelApiException">
    /// The panel refused with a sentence the plugin does not recognise, or could not be reached.
    /// </exception>
    Task<CyberPanelResult<IReadOnlyList<string>>> ListPackagesAsync(CancellationToken ct);

    /// <summary>Looks up one panel user.</summary>
    /// <param name="username">The user name.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The user, or <see langword="null"/> when the panel holds none under that name.</returns>
    /// <exception cref="CyberPanelApiException">
    /// The panel answered neither a user nor that the user is missing, or could not be reached.
    /// </exception>
    Task<CyberPanelUser?> FindUserAsync(string username, CancellationToken ct);

    /// <summary>
    /// Asks the panel to create a website and, when the owner does not exist yet, the owner. The panel finishes the
    /// website in the background, so an accepted answer means the work started, not that it is done.
    /// </summary>
    /// <param name="site">The website to create.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Accepted, or the reason the panel refused.</returns>
    /// <exception cref="CyberPanelApiException">
    /// The panel refused with a sentence the plugin does not recognise, or could not be reached.
    /// </exception>
    Task<CyberPanelResult> CreateWebsiteAsync(CyberPanelNewSite site, CancellationToken ct);

    /// <summary>
    /// Suspends or activates a website. The call states the wanted state, so a repeat changes nothing.
    /// </summary>
    /// <param name="domain">The domain of the website.</param>
    /// <param name="suspended">
    /// <see langword="true"/> to suspend the website, <see langword="false"/> to activate it.
    /// </param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Accepted, or the reason the panel refused.</returns>
    /// <exception cref="CyberPanelApiException">
    /// The panel refused with a sentence the plugin does not recognise, or could not be reached.
    /// </exception>
    Task<CyberPanelResult> SetWebsiteSuspendedAsync(string domain, bool suspended, CancellationToken ct);

    /// <summary>Deletes a website and its data.</summary>
    /// <param name="domain">The domain of the website.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Accepted, or the reason the panel refused.</returns>
    /// <exception cref="CyberPanelApiException">
    /// The deletion was started and is still running, or the panel refused with a sentence the plugin does not
    /// recognise, or could not be reached.
    /// </exception>
    Task<CyberPanelResult> DeleteWebsiteAsync(string domain, CancellationToken ct);

    /// <summary>Deletes a panel user.</summary>
    /// <param name="username">The user name.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Accepted, or the reason the panel refused.</returns>
    /// <exception cref="CyberPanelApiException">
    /// The panel refused with a sentence the plugin does not recognise, or could not be reached.
    /// </exception>
    Task<CyberPanelResult> DeleteUserAsync(string username, CancellationToken ct);

    /// <summary>Moves a website to another package.</summary>
    /// <param name="domain">The domain of the website.</param>
    /// <param name="packageName">The package to move to, as the panel names it.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Accepted, or the reason the panel refused.</returns>
    /// <exception cref="CyberPanelApiException">
    /// The panel refused with a sentence the plugin does not recognise, or could not be reached.
    /// </exception>
    Task<CyberPanelResult> ChangePackageAsync(string domain, string packageName, CancellationToken ct);

    /// <summary>Sets the password of a panel user.</summary>
    /// <param name="username">The user name.</param>
    /// <param name="password">The new password. Secret.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>Accepted, or the reason the panel refused.</returns>
    /// <exception cref="CyberPanelApiException">
    /// The panel refused with a sentence the plugin does not recognise, or could not be reached.
    /// </exception>
    Task<CyberPanelResult> ChangePasswordAsync(string username, string password, CancellationToken ct);
}
