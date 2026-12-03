# Changelog

All notable changes to this plugin are documented here. The format follows
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and the plugin follows
[Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

## [1.4.0] - 2026-12-02

### Changed

- Built on Hostpanel.Sdk 3.19.0; `minHostVersion` is now 0.12.0, and `plugin.json` names the SDK in `sdkPackageVersion`.
- Docs: the account listing stays `NotSupported`; the README and the provider now cite CyberPanel's
  `fetchAccountsFromRemoteServer` source, which lists no website owner, as the vendor limit behind it.

## [1.3.0] - 2026-11-21

### Added

- Login details: the plugin implements `IProvisioningPanelLoginPlugin`, so the host can show a client how to sign in.
  CyberPanel has no sign in link, so the details carry the user name of the account, its domain, the server address and
  the panel's own page (the panel root on the saved port, 8090 by default). The password is never given, because the
  panel never reveals it. An administrator is refused and an account the panel does not hold is not found. Single sign on
  stays not supported.
- Package listing: the plugin implements `IProvisioningPanelPackagesPlugin`, so the admin can pick a package from the
  server. The panel's package list carries names only, so every limit is left empty.
- A create that asks for a reseller account is refused before any request, because no verified panel call creates a
  reseller and a plain user account would give the customer less than the service sold.
- The manifest lists the capabilities `provisioningPanelLogin` and `provisioningPanelPackages`.

### Changed

- A create answers pending instead of succeeded once the panel accepted it, because the panel finishes the website in the
  background and its API reports no job. The repeat answers pending until the website is listed, then already applied,
  and it does not send the create again while the owner exists without its website, so two background jobs never run at
  once. The create is sent only when there is no owner. A pending answer carries no panel address, which the login details
  give instead.
- A terminate answers pending while the panel reports that it is still deleting the website, instead of throwing, and the
  repeat removes the owner once the website is gone. Other commands, and the deletion of the owner, still throw when the
  panel reports a running job, because only the website deletion is known to do so.

## [1.2.0] - 2026-11-21

### Changed

- The plugin is built on Hostpanel.Sdk 3.11.0.
- The address of a server (the scheme from the saved HTTPS setting, the host, the port, and the brackets around an IPv6
  literal) is built by the SDK's `PanelServerAddress` and no longer by a copy in the endpoint, so the plugin and the host
  spell it the same way. The default port stays 8090. A host name that carries a path, a query, credentials, a percent sign
  or white space is refused before any request, as before for the first three and now for the rest. The unused port range
  constants are removed, and a test pins the brackets of an IPv6 literal.
- `minHostVersion` is now 0.9.0, the first host release that ships Hostpanel.Sdk 3.11.0 (host 0.8.0 ships 3.10.0, and a host refuses a plugin built on a newer SDK than its own). The plugin calls `PanelServerAddress`, which is new in 3.11.0, and an older host does not have it, so the call would fail there with a missing type error.

## [1.1.0] - 2026-11-20

### Added

- The connection test reports the panel version from `cyberPanelVersion`, as the release and the build joined with a dot. A panel that does not give its version is still connected.

### Changed

- The entry point `CyberPanelProvisioningProvider` hands each operation to its own class under `Application/Operations/` (create, terminate, suspend, package change, password change and connection test), and the shared guards moved to `CyberPanelAccountReader`.
- The HTTP exchange moved from `CyberPanelApiClient` to the new `CyberPanelChannel`; the client keeps the commands and the reading of their answers.
- The README and `rules/plugin.md` describe the real package layout, where `plugin.json` and `assets/icon.svg` live in the project folder, and say why the plugin declares no settings. The README now says which SDK version the note about the missing password member refers to.

## [1.0.1] - 2026-11-12

### Changed

- Built on `Hostpanel.Sdk` 3.7.0, pinned to `[3.7.0]`.
- Panel requests and answers go through `PluginHttp`: the deadline of the headers and of the body, the size limit and
  the final host check are the SDK's, and a refused or dropped connection, a timeout, an oversized answer or an answer
  from another host is mapped to `CyberPanelApiException` in one place. The log names the kind of fault instead of the
  exception type.
- The client is created with `IPanelTransport.CreateClient(server)`, so the operator's "accept a self signed
  certificate" setting works for CyberPanel servers.
- The masked password of a new website prints with `SecretMask.Text` instead of a private copy of the mask.
- The domain types of the plugin (account state, refusals, results and the like) are internal: nothing outside the
  plugin uses them.

### Added

- Tests with the SDK contract checks `PluginHttpContract.AssertRedirectIsNotFollowedAsync` and
  `PanelTransportContract.AssertSelfSignedIsRefusedByDefaultAsync` and
  `AssertSelfSignedIsAcceptedForTheServerOnlyAsync`.
- Tests of the connection test for a website list refused for a reason other than access denied, and for an unrecognised
  or still running listing.

### Documentation

- The README says that the host transport must not follow redirects, and that the host must never give one user name to
  two customers.
- Dead references to other projects are removed from `.editorconfig`.

## [1.0.0] - 2026-11-12

### Added

- First release: the CyberPanel panel plugin for Hostpanel, built on `Hostpanel.Sdk` 3.5.0. It creates, suspends, unsuspends and terminates accounts, changes the package and the password, and tests the connection.
- Single sign on, usage and the account listing are answered as not supported, because CyberPanel's API has no call for them that fits (see the README).
- The icon, cover and screenshots use the official CyberPanel logo, unchanged.
