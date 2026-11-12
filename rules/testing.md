# Testing

> **Required:** every member documented (tests included), every block braced, every change tested.
> [documentation.md](documentation.md) · [code-style.md](code-style.md)

A change is finished when its tests exist and pass. Tests are written with the code, in the same change.

## The test project

`tests/Innovayse.Hostpanel.Plugins.CyberPanel.Tests` mirrors `src/`: `Domain/`, `Application/`, `Infrastructure/`, plus
`Architecture/` and `Support/` (fakes and sample payloads). xUnit.

| Folder | Tests | Against |
|---|---|---|
| `Domain/` | every rule and value type: user names, domains, input rules, refusal classification | nothing, pure |
| `Application/` | the provider through its public surface, including the `ProvisioningContract` checks of the SDK | a fake panel behind a fake `IPanelTransport` |
| `Infrastructure/` | the API client and the reply reader: addresses, authentication, what a failure reveals | the same fake panel |
| `Architecture/` | the layer rules as assertions | the compiled assembly |
| root | manifest and release metadata tests | the manifest copied beside the test assembly |

Test names are `Method_Scenario_Expectation`. Every test class and method carries an XML summary.

## Rules

- **No network, ever.** The panel is a fake `HttpMessageHandler` that keeps the state of a few accounts and records requests.
- **No mocks of our own code.** Real classes run; only the outside (the HTTP handler, the transport, the clock) is replaced
  by a fake. A mocking library is not used.
- **Secrets never leak.** Tests assert that a credential, a password or a login link does not appear in a result, an
  exception message or a log line.
- **Fixtures are synthetic.** No real host name, key or account data.

## Running

Run the build and the tests with the repository's `.editorconfig` in the build; warnings are errors:

```bash
dotnet build -p:NuGetAudit=false
dotnet test --no-build
```
