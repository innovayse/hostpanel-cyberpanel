namespace Innovayse.Hostpanel.Plugins.CyberPanel.Infrastructure.Configuration;

/// <summary>The member names and fixed values of CyberPanel's JSON bodies, written once.</summary>
internal static class CyberPanelFields
{
    /// <summary>The request member that holds the API user, for most commands.</summary>
    public const string AdminUser = "adminUser";

    /// <summary>The request member that holds the API user's password, for most commands.</summary>
    public const string AdminPassword = "adminPass";

    /// <summary>The request member that holds the API user, for the version and website list commands.</summary>
    public const string LoginUser = UsernameMember;

    /// <summary>The request member that holds the API user's password, for the version and website list commands.</summary>
    public const string LoginPassword = "password";

    /// <summary>The request member that names the user to read.</summary>
    public const string Username = UsernameMember;

    /// <summary>The request member that holds the domain of a website to create or delete.</summary>
    public const string DomainName = "domainName";

    /// <summary>The request member that holds the contact address of a new website.</summary>
    public const string OwnerEmail = "ownerEmail";

    /// <summary>The request member that holds a package name.</summary>
    public const string PackageName = "packageName";

    /// <summary>The request member that holds the owner of a website, a panel user.</summary>
    public const string WebsiteOwner = "websiteOwner";

    /// <summary>The request member that holds the password of the owner.</summary>
    public const string OwnerPassword = "ownerPassword";

    /// <summary>The request member that holds the domain of a website to suspend or move.</summary>
    public const string WebsiteName = "websiteName";

    /// <summary>The request member that holds the wanted state of a website.</summary>
    public const string State = "state";

    /// <summary>The request member that holds the user to delete.</summary>
    public const string AccountUsername = "accountUsername";

    /// <summary>The state value that suspends a website.</summary>
    public const string StateSuspend = "Suspend";

    /// <summary>The state value that activates a suspended website.</summary>
    public const string StateActivate = "Un-Suspend";

    /// <summary>The reply member that holds the panel's sentence for a failure.</summary>
    public const string ErrorMessage = "error_message";

    /// <summary>The reply member of the connection test.</summary>
    public const string VerifyConnectionStatus = "verifyConn";

    /// <summary>The reply member of the version command: 1 when the version is given.</summary>
    public const string VersionStatus = "getVersion";

    /// <summary>The reply member of the version command that holds the release, for example <c>2.3</c>.</summary>
    public const string CurrentVersion = "currentVersion";

    /// <summary>The reply member of the version command that holds the build, for example <c>5</c>.</summary>
    public const string Build = "build";

    /// <summary>The reply member of the website list command.</summary>
    public const string ListWebsitesStatus = "fetchStatus";

    /// <summary>
    /// The reply member of the website list command that holds the websites, as a text that is itself JSON.
    /// </summary>
    public const string Data = "data";

    /// <summary>The general status member, which the user lookup and the user deletion answer with.</summary>
    public const string Status = "status";

    /// <summary>The reply member of the create command.</summary>
    public const string CreateWebsiteStatus = "createWebSiteStatus";

    /// <summary>The reply member of the suspend command.</summary>
    public const string WebsiteStatus = "websiteStatus";

    /// <summary>The reply member of the website deletion command.</summary>
    public const string WebsiteDeleteStatus = "websiteDeleteStatus";

    /// <summary>The reply member of the user deletion command.</summary>
    public const string UserDeleteStatus = "deleteStatus";

    /// <summary>The reply member of the package change command.</summary>
    public const string ChangePackageStatus = "changePackage";

    /// <summary>The reply member of the password change command.</summary>
    public const string ChangePasswordStatus = "changeStatus";

    /// <summary>The reply member of the user lookup that tells whether the user is an administrator.</summary>
    public const string AdminStatus = "adminStatus";

    /// <summary>The status value of a command the panel carried out.</summary>
    public const int Done = 1;

    /// <summary>The status value of a website deletion that was started and is still running.</summary>
    public const int Pending = 2;

    /// <summary>The sentence with which the user lookup says that no such user exists.</summary>
    public const string UserMissing = "User does not exists.";

    /// <summary>
    /// The member name <c>username</c>, written once: the version and website list commands read the API user from it, and the user
    /// lookup reads the user to look up from it. The two public constants above give each use its own name.
    /// </summary>
    private const string UsernameMember = "username";
}
