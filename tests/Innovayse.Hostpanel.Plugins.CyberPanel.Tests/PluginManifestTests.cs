using System.Text.Json;
using System.Text.Json.Serialization;
using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Manifest;
using Hostpanel.Sdk.Plugins.Provisioning;
using Innovayse.Hostpanel.Plugins.CyberPanel.Application;

namespace Innovayse.Hostpanel.Plugins.CyberPanel.Tests;

/// <summary>The shipped <c>plugin.json</c>: it must read as the SDK's manifest and agree with the code.</summary>
public sealed class PluginManifestTests
{
    /// <summary>
    /// Reads the manifest the way the SDK types describe it: camelCase names, enum names in any case.
    /// </summary>
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    /// <summary>Loads the manifest copied next to the test assembly.</summary>
    /// <returns>The manifest.</returns>
    private static PluginManifest Load()
    {
        var text = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "plugin.json"));
        return JsonSerializer.Deserialize<PluginManifest>(text, Options)!;
    }

    /// <summary>
    /// The manifest declares version 2, a provisioning plugin owned by Innovayse, and the id the provider names.
    /// </summary>
    [Fact]
    public void Manifest_DeclaresAV2ProvisioningPlugin()
    {
        var manifest = Load();

        Assert.Equal(2, manifest.ManifestVersion);
        Assert.Equal(PluginType.Provisioning, manifest.Type);
        Assert.Equal(CyberPanelProvisioningProvider.PluginId, manifest.Id);
        Assert.Matches("^[a-z0-9-]{1,64}$", manifest.Id);
        Assert.Equal("Innovayse", manifest.Author);
        Assert.Equal("1.0", manifest.SdkVersion);
        Assert.True(manifest.ShowInIntegrations);
    }

    /// <summary>
    /// The manifest promises the panel capability and its two optional extensions, each one the provider implements,
    /// and lists a well formed server module, as the host requires.
    /// </summary>
    [Fact]
    public void Manifest_DeclaresThePanelCapabilitiesAndAServerModule()
    {
        var manifest = Load();

        Assert.Equal(
            new[]
            {
                PluginCapabilities.ProvisioningPanel,
                PluginCapabilities.ProvisioningPanelLogin,
                PluginCapabilities.ProvisioningPanelPackages,
            },
            manifest.Capabilities.ToArray());
        Assert.True(typeof(IProvisioningPanelLoginPlugin).IsAssignableFrom(typeof(CyberPanelProvisioningProvider)));
        Assert.True(typeof(IProvisioningPanelPackagesPlugin).IsAssignableFrom(typeof(CyberPanelProvisioningProvider)));
        Assert.Equal(new[] { "cyberpanel" }, manifest.ServerModules.ToArray());
        Assert.Empty(PluginServerModules.Validate(manifest.ServerModules));
    }

    /// <summary>The entry point names the provider class, and that class implements the panel contract.</summary>
    [Fact]
    public void Manifest_EntryPointIsThePanelProvider()
    {
        var type = typeof(CyberPanelProvisioningProvider).Assembly.GetType(Load().EntryPoint);

        Assert.Equal(typeof(CyberPanelProvisioningProvider), type);
        Assert.True(typeof(IProvisioningPanelPlugin).IsAssignableFrom(type));
    }

    /// <summary>
    /// The provider has the one public constructor the host activates, and it takes the configuration the host always
    /// hands over.
    /// </summary>
    [Fact]
    public void Provider_HasOnePublicConstructorThatTakesTheConfiguration()
    {
        var constructor = Assert.Single(typeof(CyberPanelProvisioningProvider).GetConstructors());

        Assert.Contains(constructor.GetParameters(), parameter => parameter.ParameterType.Name == "IConfiguration");
        Assert.Contains(constructor.GetParameters(), parameter => parameter.ParameterType == typeof(IPanelTransport));
    }

    /// <summary>
    /// The plugin declares no setting, because everything it needs arrives with the server; so none can be read and
    /// missing.
    /// </summary>
    [Fact]
    public void Manifest_DeclaresNoSettings()
    {
        Assert.Empty(Load().GetSettings());
    }

    /// <summary>The manifest version equals the assembly version, so a release cannot ship a stale manifest.</summary>
    [Fact]
    public void Manifest_VersionMatchesTheAssembly()
    {
        var assemblyVersion = typeof(CyberPanelProvisioningProvider).Assembly.GetName().Version!;

        var trimmed = new Version(assemblyVersion.Major, assemblyVersion.Minor, assemblyVersion.Build);

        Assert.Equal(Version.Parse(Load().Version), trimmed);
    }

    /// <summary>The plugin compiles against the SDK major the host requires.</summary>
    [Fact]
    public void Plugin_IsBuiltAgainstSdkThree()
    {
        var references = typeof(CyberPanelProvisioningProvider).Assembly.GetReferencedAssemblies();
        var sdk = references.Single(name => name.Name == "Hostpanel.Sdk");

        Assert.Equal(3, sdk.Version!.Major);
    }

    /// <summary>
    /// The plugin builds the server address with <c>PanelServerAddress</c> and implements the login and package listing
    /// interfaces (all SDK 3.11.0), so it needs a host that ships them. The plugin is built on SDK 3.19.0, so it asks for host 0.12.0, the first release that ships it, and names the SDK in <c>sdkPackageVersion</c>. On an
    /// older host the call fails with a missing type error.
    /// </summary>
    [Fact]
    public void Manifest_MinHostVersion_IsTheFirstHostThatShipsTheSdkMembersTheCodeCalls()
    {
        var manifest = Load();

        Assert.Equal("0.12.0", manifest.MinHostVersion);
        Assert.Equal("3.19.0", manifest.SdkPackageVersion);
    }
}
