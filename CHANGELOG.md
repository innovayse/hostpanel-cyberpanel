# Changelog

All notable changes to this plugin are documented here. The format follows
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and the plugin follows
[Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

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
