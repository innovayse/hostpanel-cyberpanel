# Changelog

All notable changes to this plugin are documented here. The format follows
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and the plugin follows
[Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

### Changed

- The domain types of the plugin (account state, refusals, results and the like) are internal: nothing outside the
  plugin uses them.

### Added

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
