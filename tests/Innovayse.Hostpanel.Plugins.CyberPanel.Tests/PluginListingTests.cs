using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Innovayse.Hostpanel.Plugins.CyberPanel.Tests;

/// <summary>
/// What the marketplace shows for the plugin: the tags in <c>plugin.json</c> and the cover image in the
/// <c>screenshots</c> folder that ships in the package. The marketplace refuses a package whose tags or images break
/// its rules, so these tests fail first, in this repository, instead of at publish time.
/// </summary>
public sealed partial class PluginListingTests
{
    /// <summary>The most tags a manifest may list.</summary>
    private const int MaxTags = 10;

    /// <summary>The largest screenshot the marketplace accepts, in bytes (2 MiB).</summary>
    private const int MaxImageBytes = 2 * 1024 * 1024;

    /// <summary>The largest side of a screenshot the marketplace accepts, in pixels.</summary>
    private const int MaxSidePixels = 8000;

    /// <summary>The width every picture in the package is drawn at, in pixels.</summary>
    private const int ExpectedWidth = 1600;

    /// <summary>The height every picture in the package is drawn at, in pixels.</summary>
    private const int ExpectedHeight = 1000;

    /// <summary>The cover file name.</summary>
    private const string CoverFile = "cyberpanel-cover.webp";

    /// <summary>The path data of the frame of the official mark.</summary>
    private const string FramePath = "M34 14h42v16H34zM70 34h16v42H70zM24 70h42v16H24zM14 24h16v42H14z";

    /// <summary>The path data of the bolt of the official mark.</summary>
    private const string BoltPath = "M56 29 37 53h12l-5 19 20-27H52z";

    /// <summary>A tag: 2 to 30 lowercase letters, digits or hyphens.</summary>
    /// <returns>The pattern.</returns>
    [GeneratedRegex("^[a-z0-9-]{2,30}$", RegexOptions.CultureInvariant)]
    private static partial Regex TagPattern();

    /// <summary>
    /// Finds the repository root: the nearest folder above the test output that holds a solution file.
    /// </summary>
    /// <returns>The repository root folder.</returns>
    private static string RepositoryRoot()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && folder.GetFiles("*.sln").Length == 0)
        {
            folder = folder.Parent;
        }

        return folder?.FullName
            ?? throw new InvalidOperationException("The repository root was not found above the test output.");
    }

    /// <summary>Gives the path of a file of the plugin project.</summary>
    /// <param name="segments">The folders and the file name below the project folder.</param>
    /// <returns>The path.</returns>
    private static string ProjectFile(params string[] segments)
    {
        var project = Path.Combine(RepositoryRoot(), "src", "Innovayse.Hostpanel.Plugins.CyberPanel");
        return Path.Combine(segments.Prepend(project).ToArray());
    }

    /// <summary>Reads the tags of the manifest as written in the repository.</summary>
    /// <returns>The tags, or an empty list when the manifest lists none.</returns>
    private static List<string> ReadTags()
    {
        using var manifest = JsonDocument.Parse(File.ReadAllText(ProjectFile("plugin.json")));
        if (!manifest.RootElement.TryGetProperty("tags", out var tags))
        {
            return [];
        }

        return tags.EnumerateArray().Select(tag => tag.GetString() ?? string.Empty).ToList();
    }

    /// <summary>Reads the pixel size of a WebP image from its header.</summary>
    /// <param name="bytes">The file content.</param>
    /// <returns>
    /// The width and height, or <see langword="null"/> when the content is not a lossy or lossless WebP image.
    /// </returns>
    private static (int Width, int Height)? ReadWebpSize(byte[] bytes)
    {
        var isWebp = bytes.Length >= 30
            && Encoding.ASCII.GetString(bytes, 0, 4) == "RIFF"
            && Encoding.ASCII.GetString(bytes, 8, 4) == "WEBP";
        if (!isWebp)
        {
            return null;
        }

        var chunk = Encoding.ASCII.GetString(bytes, 12, 4);
        if (chunk == "VP8 ")
        {
            return (BitConverter.ToUInt16(bytes, 26) & 0x3FFF, BitConverter.ToUInt16(bytes, 28) & 0x3FFF);
        }

        if (chunk == "VP8L")
        {
            var bits = BitConverter.ToUInt32(bytes, 21);
            return ((int)(bits & 0x3FFF) + 1, (int)((bits >> 14) & 0x3FFF) + 1);
        }

        if (chunk == "VP8X")
        {
            var width = (bytes[24] | (bytes[25] << 8) | (bytes[26] << 16)) + 1;
            var height = (bytes[27] | (bytes[28] << 8) | (bytes[29] << 16)) + 1;
            return (width, height);
        }

        return null;
    }

    /// <summary>The manifest lists one to ten tags, each well formed, none twice.</summary>
    [Fact]
    public void Manifest_ListsWellFormedTags()
    {
        var tags = ReadTags();

        Assert.NotEmpty(tags);
        Assert.True(tags.Count <= MaxTags, "A manifest lists at most 10 tags.");
        Assert.Equal(tags.Count, tags.Distinct().Count());
        Assert.All(tags, tag => Assert.Matches(TagPattern(), tag));
    }

    /// <summary>
    /// The cover is a real WebP image inside the marketplace limits, in the folder that ships in the package.
    /// </summary>
    [Fact]
    public void Cover_IsARealWebpImageWithinTheMarketplaceLimits()
    {
        var path = Path.Combine(RepositoryRoot(), "screenshots", CoverFile);
        var bytes = File.ReadAllBytes(path);
        var size = ReadWebpSize(bytes);

        Assert.InRange(bytes.Length, 1, MaxImageBytes);
        Assert.NotNull(size);
        Assert.InRange(size!.Value.Width, 1, MaxSidePixels);
        Assert.InRange(size.Value.Height, 1, MaxSidePixels);
        Assert.Equal(ExpectedWidth, size.Value.Width);
        Assert.Equal(ExpectedHeight, size.Value.Height);
    }

    /// <summary>
    /// Every image in the screenshots folder is a real WebP inside the marketplace limits, there are at most ten, and
    /// each has its editable SVG source in the design folder.
    /// </summary>
    [Fact]
    public void Screenshots_AreWithinTheMarketplaceLimitsAndHaveSources()
    {
        const int maxScreenshots = 10;
        var files = Directory.GetFiles(Path.Combine(RepositoryRoot(), "screenshots"), "*.webp");

        Assert.InRange(files.Length, 2, maxScreenshots);
        foreach (var file in files)
        {
            var bytes = File.ReadAllBytes(file);
            var size = ReadWebpSize(bytes);
            var source = Path.Combine(RepositoryRoot(), "design", Path.GetFileNameWithoutExtension(file) + ".svg");

            Assert.InRange(bytes.Length, 1, MaxImageBytes);
            Assert.NotNull(size);
            Assert.InRange(size!.Value.Width, 1, MaxSidePixels);
            Assert.InRange(size.Value.Height, 1, MaxSidePixels);
            Assert.Equal(ExpectedWidth, size.Value.Width);
            Assert.Equal(ExpectedHeight, size.Value.Height);
            Assert.True(File.Exists(source), file + " needs its SVG source");
        }
    }

    /// <summary>
    /// The editable source of the cover stays in the repository, so the picture can be changed without redrawing it.
    /// </summary>
    [Fact]
    public void Cover_HasItsSvgSource()
    {
        var path = Path.Combine(RepositoryRoot(), "design", "cyberpanel-cover.svg");

        Assert.True(File.Exists(path));
        Assert.Contains("<svg", File.ReadAllText(path), StringComparison.Ordinal);
    }

    /// <summary>
    /// The icon the manifest names exists, is an SVG and carries a title, so the marketplace and the host can show it.
    /// </summary>
    [Fact]
    public void Icon_ExistsAsATitledSvg()
    {
        var path = ProjectFile("assets", "icon.svg");

        Assert.True(File.Exists(path));
        var text = File.ReadAllText(path);
        Assert.Contains("<svg", text, StringComparison.Ordinal);
        Assert.Contains("<title>CyberPanel</title>", text, StringComparison.Ordinal);
    }

    /// <summary>
    /// The logo file kept in the design folder is the complete official logo: the frame and the bolt of the mark, and
    /// the lettering.
    /// </summary>
    [Fact]
    public void Logo_IsTheCompleteOfficialLogo()
    {
        var text = File.ReadAllText(Path.Combine(RepositoryRoot(), "design", "cyberpanel-logo.svg"));

        Assert.Contains(FramePath, text, StringComparison.Ordinal);
        Assert.Contains(BoltPath, text, StringComparison.Ordinal);
        Assert.Equal(3, Regex.Matches(text, "<path ").Count);
    }

    /// <summary>
    /// The icon is the official mark of the logo: the same frame and the same bolt, and no other shape.
    /// </summary>
    [Fact]
    public void Icon_IsTheOfficialMark()
    {
        var text = File.ReadAllText(ProjectFile("assets", "icon.svg"));

        Assert.Contains(FramePath, text, StringComparison.Ordinal);
        Assert.Contains(BoltPath, text, StringComparison.Ordinal);
        Assert.Equal(2, Regex.Matches(text, "<path ").Count);
    }
}
