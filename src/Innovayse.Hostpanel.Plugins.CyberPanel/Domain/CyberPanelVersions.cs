namespace Innovayse.Hostpanel.Plugins.CyberPanel.Domain;

/// <summary>Writes the version of a panel the way the host shows it.</summary>
internal static class CyberPanelVersions
{
    /// <summary>Joins the release and the build the panel reports into one version text.</summary>
    /// <param name="release">The release the panel reports, for example <c>2.3</c>, or <see langword="null"/> when it sent none.</param>
    /// <param name="build">The build the panel reports, for example <c>5</c>, or <see langword="null"/> when it sent none.</param>
    /// <returns>
    /// <c>release.build</c>, the release alone when there is no build, or <see langword="null"/> when there is no release:
    /// a build without its release says nothing about the version.
    /// </returns>
    public static string? Format(string? release, string? build)
    {
        if (string.IsNullOrWhiteSpace(release))
        {
            return null;
        }

        return string.IsNullOrWhiteSpace(build) ? release.Trim() : $"{release.Trim()}.{build.Trim()}";
    }
}
