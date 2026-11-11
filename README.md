# Hostpanel CyberPanel plugin

[Hostpanel](https://github.com/innovayse/hostpanel) |
[Documentation](https://hostpanel.innovayse.com/docs/)

A provisioning plugin for [Hostpanel](https://github.com/innovayse/hostpanel) that runs hosting accounts on a CyberPanel
(OpenLiteSpeed) server. It is owned and published by Innovayse. It is an external plugin: a separate .NET class library that
references only the published `Hostpanel.Sdk` package and implements `IProvisioningPanelPlugin`.

- Plugin id: `cyberpanel`, type `Provisioning`, capability `provisioningPanel`, server module `cyberpanel`, manifest version 2.
- SDK: `Hostpanel.Sdk` **3.5.0** from nuget.org, pinned in `Directory.Packages.props`.
- Target: `net8.0`.
- License: proprietary, all rights reserved by Innovayse (see `LICENSE`).

## What it does

One plugin instance serves every CyberPanel server. The host sends the server with each call, and the plugin keeps no state.

An account is a CyberPanel user that owns one website. CyberPanel keys some commands by the user (password, user deletion) and
others by the domain (suspension, package, website deletion), and the host stores one text per service, so the provisioning
reference is the user name, an at sign and the domain, for example `acme01@example.test`. A user name is lower case letters and
digits, starting with a letter, 32 at most. A reference that does not have this form is a missing account.

| Host operation | CyberPanel API command | Notes |
|---|---|---|
| Create account | `createWebsite` | The user name, password, domain, package and the client's e-mail address are checked first. The plugin reads the website list (`fetchAccountsFromRemoteServer`) and the user (`getUserInfo`) before it creates: an account that exists is `AlreadyApplied` with its domain, before the package is looked at; a domain hosted without a user of this name is refused as `DomainInvalid`; a user without its website (a create that stopped half way) is completed; a user that is an administrator is refused as `UsernameInvalid`. The package must be in `listPackage`. A client without a usable e-mail address is refused as `Other`: the address goes to the certificate authority and the plugin does not invent one. |
| Suspend, unsuspend | `submitWebsiteStatus` | The command states the wanted state (`Suspend`, `Un-Suspend`), so a repeat is harmless. A website that is not in the list is `NotFound`. |
| Terminate | `deleteWebsite`, `submitUserDeletion` | The website is deleted, then its owner. An account that is gone is `AlreadyApplied`. A refusal over something that is still there is `Refused`. A user that is an administrator is never deleted. |
| Change package | `changePackageAPI` | A website already on the package is `AlreadyApplied`, before the package list is read. Otherwise the package must be in `listPackage`. |
| Change password | `changeUserPassAPI` | Sets the password of the owner. A user that is an administrator is refused as `Other`. |
| Test connection | `verifyConn`, `fetchAccountsFromRemoteServer` | Never throws for a panel that cannot be reached. The count is the number of websites. The version is not reported. |
| Single sign on | none | `NotSupported`. |
| Usage | none | `NotSupported`. |
| List accounts | none | `NotSupported`. |

Every command is a POST of a JSON body to `/api/{command}`, with the API user and password in the body, so no secret is ever in an
address. All calls go through the host's `IPanelTransport`; the plugin never creates its own `HttpClient`. An answer is read with a
limit of 16 MiB.

Outcomes follow the SDK contract. A refusal is answered only when the panel's sentence is one of the sentences that CyberPanel's own
source writes (`CyberPanelRefusals`), after the values the caller sent are removed from it. Anything else the panel says, a server
error, a page that is not its API and a command that is still running throws, so the host retries. Credentials the panel does not
accept also throw (and are an `AuthenticationFailed` for the connection test): they say nothing about the account. The panel's
sentences are never returned or logged.

### What CyberPanel's API cannot do

- **State of a website.** There is no call that reads whether a website is suspended, so suspend and unsuspend answer `Succeeded`
  on every call, never `AlreadyApplied`.
- **Usage.** No call reports disk or traffic.
- **Single sign on.** The only login call (`loginAPI`) takes the account's own password and answers with a session cookie and a
  redirect, not with a link.
- **Listing accounts.** The website list gives the domain, the package and the contact address of each website, but not its
  owner and not its state, so a listed website cannot be given the reference this plugin hands out.
- **Background creation.** `createWebsite` starts the work in the background and answers at once. `Succeeded` for a create means
  the panel took the work. If the work then fails, or is still running when the host retries, the plugin sees no website in the
  list and sends the create again.

## Credentials

The host server record supplies the CyberPanel API user in its user name and that user's password in its **API token**. The user
must be an administrator that has API access enabled in CyberPanel (the user's API access switch), and must not use two-factor
authentication, which the API calls here do not carry. Leave the port empty for 8090, the port of the CyberPanel web interface
and API. CyberPanel is reached over HTTPS when the server's SSL setting is on.

## Settings

None. Everything the plugin needs arrives with the server.

## Assumptions to verify against a real CyberPanel

The tests run against a fake panel written from the source of CyberPanel (the `stable` branch of
https://github.com/usmannasir/cyberpanel, files `api/urls.py`, `api/views.py`, `websiteFunctions/website.py`,
`userManagment/views.py`, `plogical/acl.py` and `plogical/websiteSuspension.py`), not against a real server. Nothing here was run
against a live CyberPanel. Check these on a test server before the first release:

- Every command answers JSON with the status member this plugin reads: `verifyConn`, `fetchStatus`, `status` (user lookup and
  package list), `createWebSiteStatus`, `websiteStatus`, `websiteDeleteStatus`, `deleteStatus`, `changePackage` and
  `changeStatus`, each `1` when the command was carried out.
- `listPackage` answers a JSON list of package names, and a refusal as an object.
- `fetchAccountsFromRemoteServer` takes the API user in `username` and `password` (not `adminUser` and `adminPass`) and answers
  `data` as a text that is itself a JSON list of `{website, php, package, email}`. It lists every website of the panel, not only the
  ones of the API user.
- `getUserInfo` answers `adminStatus` as `1` for an administrator, and `User does not exists.` for a missing user.
- `createWebsite` creates the owner when it does not exist and keeps an existing owner, and `submitUserDeletion` without `force`
  removes the user. The user name is lower cased by the panel, which is why the plugin accepts lower case only.
- A wrong user or password is answered as HTTP 401 for `verifyConn` and as HTTP 200 with the sentence `Could not authorize access to
  API.` for the other commands; `Missing API username.` and `Two-factor authentication required.` are read the same way.
- The sentences in `CyberPanelRefusals`, which are English sentences of CyberPanel's source and may differ between versions.
- The domain rule (`CyberPanelDomains`) and the address rule (`CyberPanelEmails`) are stricter than what the panel documents: they
  follow what the panel's source passes to a command line, and refuse the rest before any request.
- `submitWebsiteStatus` accepts `Suspend` and `Un-Suspend` in `state`.

## Gaps in the host

The plugin is built to the SDK contract. As of the Hostpanel checkout this was written against, the host cannot yet run it:

- `PluginActivator.CapabilityContracts` does not know `provisioningPanel`, so a plugin that lists it is left out as
  `CapabilityNotImplemented`.
- The host has no `IPanelTransport` implementation registered.
- `ProvisioningProviderFactory` and `ServerConnectionTester` do not look for plugin panels, and `ServerModule` is a fixed enum with
  no CyberPanel value that is not mapped to the plugin's `serverModules` ids.
- `PanelServerConnection` has no password member, so the API user's password must be put in the API token field.

## Development

```bash
dotnet build -p:NuGetAudit=false
dotnet test --no-build
```

The marketplace pictures in `screenshots/` are rendered from the SVG sources in `design/`.

Read `rules/` before changing anything. Releases are described in `rules/plugin.md`.

## Brand assets

The CyberPanel name and logo belong to their owner and are used here only to identify the integration. The logo comes from the
brand folder of the official CyberPanel repository
(https://github.com/usmannasir/cyberpanel/tree/stable/baseTemplate/static/baseTemplate/brand).

- `design/cyberpanel-logo.svg` is `cyberpanel-logo-reverse.svg` of that folder, the logo for dark grounds, complete, with its
  paths and colours unchanged. Only a `<title>` was added (the file already has `role="img"`).
- `assets/icon.svg` is `cyberpanel-symbol.svg` of that folder, the mark alone, with its paths and colours unchanged. Only a
  `<title>` was added (the file already has `role="img"`).
- The cover and the screenshots show the logo on the dark ground it is made for (`#061711`), with clear space of at least half its
  height around it.
