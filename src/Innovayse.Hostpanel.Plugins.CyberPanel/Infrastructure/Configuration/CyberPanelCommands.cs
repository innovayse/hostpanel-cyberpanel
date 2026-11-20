namespace Innovayse.Hostpanel.Plugins.CyberPanel.Infrastructure.Configuration;

/// <summary>
/// The CyberPanel API commands the plugin calls. Each one is a POST of a JSON body to <c>/api/{command}</c>.
/// </summary>
internal static class CyberPanelCommands
{
    /// <summary>The path segment that holds every API command.</summary>
    public const string ApiPath = "api";

    /// <summary>Tests the credentials.</summary>
    public const string VerifyConnection = "verifyConn";

    /// <summary>Reads the version of the panel.</summary>
    public const string Version = "cyberPanelVersion";

    /// <summary>Lists every website of the panel with its package.</summary>
    public const string ListWebsites = "fetchAccountsFromRemoteServer";

    /// <summary>Lists the packages the API user may use.</summary>
    public const string ListPackages = "listPackage";

    /// <summary>Reads one panel user.</summary>
    public const string UserInfo = "getUserInfo";

    /// <summary>Creates a website and, if it does not exist, its owner.</summary>
    public const string CreateWebsite = "createWebsite";

    /// <summary>Suspends or activates a website.</summary>
    public const string WebsiteStatus = "submitWebsiteStatus";

    /// <summary>Deletes a website.</summary>
    public const string DeleteWebsite = "deleteWebsite";

    /// <summary>Deletes a panel user.</summary>
    public const string DeleteUser = "submitUserDeletion";

    /// <summary>Moves a website to another package.</summary>
    public const string ChangePackage = "changePackageAPI";

    /// <summary>Sets the password of a panel user.</summary>
    public const string ChangePassword = "changeUserPassAPI";
}
