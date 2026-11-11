namespace Innovayse.Hostpanel.Plugins.CyberPanel.Tests.Support;

/// <summary>One user held by the fake CyberPanel.</summary>
internal sealed class FakeUser
{
    /// <summary>Gets or sets the password last set for the user.</summary>
    public string Password { get; set; } = string.Empty;

    /// <summary>Gets or sets a value telling whether the user is an administrator of the panel.</summary>
    public bool IsAdministrator { get; set; }
}
