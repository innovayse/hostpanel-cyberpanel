# Hostpanel CyberPanel plugin

[Hostpanel](https://github.com/innovayse/hostpanel) |
[Documentation](https://hostpanel.innovayse.com/docs/)

A provisioning plugin for [Hostpanel](https://github.com/innovayse/hostpanel) that runs hosting accounts on a CyberPanel
(OpenLiteSpeed) server. It is owned and published by Innovayse. It is an external plugin: a separate .NET class library that
references only the published `Hostpanel.Sdk` package and implements `IProvisioningPanelPlugin`, with the optional login details and package listing.

- Plugin id: `cyberpanel`, type `Provisioning`, capabilities `provisioningPanel`, `provisioningPanelLogin` and
  `provisioningPanelPackages`, server module `cyberpanel`, manifest version 2.
- SDK: `Hostpanel.Sdk` **3.19.0** from nuget.org, pinned in `Directory.Packages.props`.
- Host: Hostpanel 0.12.0 or later, the first release that ships Hostpanel.Sdk 3.19.0 (the SDK build stamps `sdkPackageVersion` in `plugin.json`).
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
| Create account | `createWebsite` | The user name, password, domain, package and the client's e-mail address are checked first. The plugin reads the website list (`fetchAccountsFromRemoteServer`) and the user (`getUserInfo`) before it creates: an account that exists is `AlreadyApplied` with its domain, before the package is looked at; a domain hosted without a user of this name is refused as `DomainInvalid`; a user without its website (the background job of an earlier create is still running) is answered `Pending` and `createWebsite` is not sent again; a user that is an administrator is refused as `UsernameInvalid`. The package must be in `listPackage`. The panel finishes the website in the background, so an accepted create is `Pending` and the repeat stays `Pending` until the website is listed, then `AlreadyApplied` (see "Background creation"). A create for a reseller account is refused as `Other` before any request. A client without a usable e-mail address is refused as `Other`: the address goes to the certificate authority and the plugin does not invent one. |
| Suspend, unsuspend | `submitWebsiteStatus` | The command states the wanted state (`Suspend`, `Un-Suspend`), so a repeat is harmless. It acts only on an account whose user exists and is not an administrator and whose website is listed (see "Which website an operation may touch"); otherwise it is `NotFound`, and an administrator is refused as `Other`. |
| Terminate | `deleteWebsite`, `submitUserDeletion` | The website is deleted, then its owner. While the panel reports that it is still deleting the website the answer is `Pending`, and the repeat removes the owner once the website is gone. An account whose user does not exist is `AlreadyApplied` and no website is deleted, even when the domain is listed. A refusal over something that is still there is `Refused`. A user that is an administrator is never deleted. |
| Change package | `changePackageAPI` | Acts only on an account whose user exists and is not an administrator and whose website is listed; otherwise `NotFound` (an administrator is refused as `Other`). A website already on the package is `AlreadyApplied`, before the package list is read. Otherwise the package must be in `listPackage`. |
| Change password | `changeUserPassAPI` | Sets the password of the owner. A user that does not exist is `NotFound`; a user that is an administrator is refused as `Other`. |
| Test connection | `verifyConn`, `cyberPanelVersion`, `fetchAccountsFromRemoteServer` | Answers for every failure instead of throwing, decided by the kind of the failure: credentials the panel did not accept are `AuthenticationFailed`, any other failure of the call (no connection, a timeout, an answer from another host, a status or a body that is not the panel's API) is `Unreachable`. A cancellation the host asked for is not an answer and passes through. The count is the number of websites. The version is the release and the build `cyberPanelVersion` reports, joined with a dot (for example `2.3.5`); a panel that does not give one is still connected and reports no version, while credentials it rejects on that call fail the test like on any other. |
| Login details | `fetchAccountsFromRemoteServer`, `getUserInfo` | Reads the account like the other operations (an administrator is refused as `Other`, a missing or foreign account is `NotFound`). The details are the user name of the account, its domain, the address of the server and the panel's own page, the panel root on the saved port (`https://host:8090/` by default). The password is never given, because the panel never reveals it. |
| Package listing | `listPackage` | The package names the panel lists, each once, with every limit empty, because the list carries names only. A refusal is answered with its reason. |
| Single sign on | none | `NotSupported`. There is no link to issue and no deep link for a target path; the client signs in with the login details. |
| Usage | none | `NotSupported`. |
| List accounts | none | `NotSupported`, a limit of CyberPanel's API. Its only website list, `fetchAccountsFromRemoteServer`, answers `website`, `php`, `package` and `email` for every website and no owner and no state ([api/views.py](https://github.com/usmannasir/cyberpanel/blob/14bd9ad34a20705a7e8fff4f8c4e6c4c05efc3d1/api/views.py#L528-L564)), and the `/api` has no command that lists users or the websites of a user. A listed website therefore cannot be given the reference the plugin hands out (owner and domain). Matching the website's contact e-mail to a user's e-mail is not done: the address is free text, many users may share it, and a wrong match would hand another customer's website to an import. |

Every command is a POST of a JSON body to `/api/{command}`, with the API user and password in the body, so no secret is ever in an
address. All calls go through the host's `IPanelTransport`; the plugin never creates its own `HttpClient`, and it disposes the
client it asked for when the operation ends. An answer is read with a limit of 16 MiB, refused before a byte is read when its
`Content-Length` is over the limit, and the body must arrive within 60 seconds of its headers.

Outcomes follow the SDK contract. A refusal is answered only when the panel's sentence is one of the sentences that CyberPanel's own
source writes (`CyberPanelRefusals`), after the values the caller sent are removed from it. Anything else the panel says, a server
error, a page that is not its API and a command that reports a running job but is not known to run in the background throws, so the host retries. Credentials the panel does not
accept also throw (and are an `AuthenticationFailed` for the connection test): they say nothing about the account. The panel's
sentences are never returned or logged.

### How a failure is reported

Every call that leaves the outcome unknown throws one exception type, `CyberPanelApiException`, whose `Kind` says why:
`TransportFailed` (no connection, or the connection broke; the framework's exception is dropped, not kept as an inner exception,
because its text can name the address), `TimedOut` (the headers or the body did not arrive in time; a wait that nobody cancelled
is a timeout, not a cancellation), `UnexpectedHost` (the answer did not come from the scheme, host and port of the server record,
as after a redirect; checked before the status and before the body is read), `ResponseTooLarge`, `CredentialsRejected`,
`AccessDenied`, `UnexpectedStatus` (a server error), `MalformedAnswer`, `UnrecognisedRefusal` and `StillRunning` (a command that is not
known to run in the background answered that it is still running). The message names the command and the HTTP status and nothing else. The connection test maps
the kind, and only the kind, to its answer.

### HTTP 401 and HTTP 403

This was decided from CyberPanel's source (`api/views.py`), not guessed. The panel answers a user or password it does not accept
as HTTP 401 on `verifyConn` (HTTP 404 for a user it does not know, HTTP 400 for input it refuses) and as HTTP 200 with the sentence
`Could not authorize access to API.` on every other command it is used with here (`get_api_admin` writes the 401 into the
body, `api_auth_response` turns it into a 200). So HTTP 401 is credentials rejected, and so is a status member of 0 or an
authentication sentence read from a 400 or 404 body. The panel never answers HTTP 403 for a credential. A 403 therefore comes from
something in front of the panel (a proxy, a firewall, a web application filter) and says nothing about the saved password: it is
`AccessDenied`, the call throws, and the connection test answers `Unreachable`, never `AuthenticationFailed`.

### The transport must not follow redirects

The plugin refuses an answer that did not come from the server it was sent to (`UnexpectedHost`), but it can only do so
after the transport has returned. A transport that follows a 307 or 308 redirect resends the POST body, which holds the
API user's password, to the other host before the plugin can look at the answer. The host's `IPanelTransport` must
therefore be set not to follow redirects, so that a redirect comes back as an answer and is rejected unread.

### Which website an operation may touch

CyberPanel lists no owner for a website, so the plugin cannot read who owns a domain. Every operation on an existing account
(create, suspend, unsuspend, terminate, change package) therefore reads the website list and the user of the reference and acts on
a domain only when the user exists, is not an administrator, and the domain is listed. A domain that is listed while the user does
not exist is hosted under another account: create refuses it as `DomainInvalid`, suspend, unsuspend and change package answer
`NotFound`, terminate answers `AlreadyApplied`, and nothing is sent that could change that website. What this cannot prove is that
an existing user owns this particular domain, because the panel offers no such fact; the host chooses user names, so it must not
give one user name to two customers (CyberPanel keeps an existing owner when a website is created for its name).

For the same reason a create for a user that exists but has no website is taken as a create that was started and not
finished, and the website is created for that user. The plugin cannot tell that user from one that belongs to another
customer, so the host must never give one user name to two customers.

### What CyberPanel's API cannot do

- **State of a website.** There is no call that reads whether a website is suspended (the routes of `api/urls.py` hold no status
  read, and no `fetchAccountStatus`), so suspend and unsuspend answer `Succeeded` on every call, never `AlreadyApplied`.
- **Usage.** No call reports disk or traffic.
- **Website deletion state.** `deleteWebsite` answers `websiteDeleteStatus` 2 with the state `pending` while the deletion is
  running, which the plugin answers as `Pending`. The user deletion answers 0 or 1 only, so a 2 from any other command is an
  unknown outcome and throws.
- **Single sign on.** The only login call (`loginAPI`) takes the account's own password and answers with a session cookie and a
  redirect, not with a link.
- **Listing accounts.** The website list gives the domain, the package and the contact address of each website, but not its
  owner and not its state, so a listed website cannot be given the reference this plugin hands out.
- **Background creation.** `createWebsite` creates the owner at once and starts the website in the background; it answers with a
  status file path (`tempStatusPath`) that only the panel's web interface can read, with a browser session. No API command with the
  API user's credentials reports whether the work is running, finished or failed. A create is therefore answered `Pending` once the
  panel took the work, and the plugin cannot tell a create that has not registered its website yet from one that stopped, so a
  create the panel could not finish stays `Pending` until the host stops repeating it (the host's limit and spacing for a pending
  create decide how long that takes). The repeat reads the website list: the website listed is `AlreadyApplied`. When the owner
  exists and the website is not listed yet, the first job is taken to be still running and the repeat answers `Pending` again
  without sending `createWebsite`, so two background jobs never run at once. `createWebsite` is sent only when there is no
  trace of an earlier attempt, that is, no owner. The plugin does not wait or poll, because nothing it could ask would answer.
  A create that really stopped after it made the owner is therefore not completed by the plugin: an operator removes the
  owner on the panel, and the next attempt creates the account again.

## Credentials

The host server record supplies the CyberPanel API user in its user name and that user's password in its **API token**. The user
must be an administrator that has API access enabled in CyberPanel (the user's API access switch), and must not use two-factor
authentication, which the API calls here do not carry. Leave the port empty for 8090, the port of the CyberPanel web interface
and API. CyberPanel is reached over HTTPS when the server's SSL setting is on.

## Settings

None, so `plugin.json` has no `settings` and no `locales`: there is nothing to show an operator in three languages. Everything the
plugin needs arrives with the server (address, port, SSL switch, API user and password).

## Assumptions to verify against a real CyberPanel

The tests run against a fake panel written from the source of CyberPanel (the `stable` branch of
https://github.com/usmannasir/cyberpanel, files `api/urls.py`, `api/views.py`, `websiteFunctions/website.py`,
`userManagment/views.py`, `plogical/acl.py` and `plogical/websiteSuspension.py`), not against a real server. Nothing here was run
against a live CyberPanel. Check these on a test server before the first release:

- Every command answers JSON with the status member this plugin reads: `verifyConn`, `fetchStatus`, `status` (user lookup and
  package list), `createWebSiteStatus`, `websiteStatus`, `websiteDeleteStatus`, `deleteStatus`, `changePackage` and
  `changeStatus`, each `1` when the command was carried out.
- `listPackage` answers a JSON list of package names, and a refusal as an object.
- `cyberPanelVersion` and `fetchAccountsFromRemoteServer` take the API user in `username` and `password` (not `adminUser` and `adminPass`; confirmed in `api/views.py`, where both read them through `get_api_admin`). The list command answers
  `data` as a text that is itself a JSON list of `{website, php, package, email}`. It lists every website of the panel, not only the
  ones of the API user.
- `getUserInfo` answers `adminStatus` as `1` for an administrator, and `User does not exists.` for a missing user.
- `createWebsite` creates the owner when it does not exist and keeps an existing owner, and `submitUserDeletion` without `force`
  removes the user. The user name is lower cased by the panel, which is why the plugin accepts lower case only.
- A wrong user or password is answered as HTTP 401 for `verifyConn` (HTTP 404 `Administrator not found.` for an unknown user,
  HTTP 400 for input it refuses) and as HTTP 200 with the sentence `Could not authorize access to API.` for the other commands;
  `Missing API username.` and `Two-factor authentication required.` are read the same way, and an HTTP 403 is never the panel's
  own answer for a credential (see "HTTP 401 and HTTP 403").
- The sentences in `CyberPanelRefusals`, which are English sentences of CyberPanel's source and may differ between versions.
- The domain rule (`CyberPanelDomains`) and the address rule (`CyberPanelEmails`) are stricter than what the panel documents: they
  follow what the panel's source passes to a command line, and refuse the rest before any request.
- `submitWebsiteStatus` accepts `Suspend` and `Un-Suspend` in `state`.
- `deleteWebsite` answers `websiteDeleteStatus` 2 while the deletion is running (checked in `websiteFunctions/website.py`).
- The root of the panel on its port is the sign in page of a user account, so the client can sign in there with the user name
  of the account.
- `listPackage` answers names only. If it carries the limits of a package, the listing can report them.

## Gaps in the host

The plugin is built to the SDK contract. The host knows every capability name since Hostpanel.Sdk 3.11.0 and registers the
`IPanelTransport` the plugin needs. The one gap left is that the host does not call the panel plugin interfaces yet
(hostpanel issue 1353), so the plugin is exercised only by its tests, which use a fake panel behind a fake transport.

A create answered `Pending` carries no control panel address. The host gets the address from the login details, which it
asks for only once it calls the panel plugin interfaces (#1353), so until then a `Pending` create returns no control panel
URL.

`PanelServerConnection` carries a password member, but this plugin reads the API user's password from the API token field, as every
server saved so far has it there. Revisit this once the host fills the password member for a plugin server.

## Development

```bash
dotnet build -p:NuGetAudit=false
dotnet test --no-build
```

The marketplace pictures in `screenshots/` are rendered from the SVG sources in `design/`.

Read `rules/` before changing anything. Releases and the package folder are described in `rules/plugin.md`.

The layout differs from some sibling plugins on purpose: `plugin.json` and `assets/icon.svg` sit in the project folder
`src/Innovayse.Hostpanel.Plugins.CyberPanel/`, next to the code that ships them, and `release.yml` stages the package from there.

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
