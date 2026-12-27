# Vairas MCP Server

Private Model Context Protocol server (ASP.NET Core 10, stateless HTTP transport at `/mcp`) that lets the Chat
Backend read school data on behalf of one signed-in user through exact-recipient delegated tokens, and — only with
the confirmed-lesson-actions profile — carry out one exact, user-confirmed lesson write. It is not exposed through the
public Gateway catalogue and rejects browser origins. It owns no database.

## Projects

| Project | Responsibility |
|---|---|
| `Vairas.McpServer` | HTTP host: the pipeline in `Program.cs`, `Configuration/` (registrations and validated options), `Middleware/` (the request boundary), `Tools/` (tool list and tool call handlers), `Integrations/` (clients of the owning services), `Security/` (delegation policy, token lifetime) |
| `Vairas.McpServer.Business` | Tool catalogue, argument rules and the tool executor (`Services/`), the owner port (`Interfaces/`), refusals and their reasons (`Exceptions/`, `Constants/`), the confirmed-action contract (`Security/ConfirmedActions/`), frozen output schemas (`Contracts/`) |
| `Vairas.McpServer.Business.Tests` | NUnit unit tests of the business logic |
| `Vairas.McpServer.Tests` | NUnit tests of the host: unit tests laid out as the host is, and integration tests through the MCP SDK over HTTP (`Api/`) |

The layout follows `Documentation/Backend/CONVENTIONS.md`.

`security/` holds the canonical copies of the shared delegation/action policy files that `scripts/sync-policy.py`
distributes to the other services. Every service keeps them in `Security/Delegation` and `Security/ConfirmedActions`
under the namespace of that folder; a copy is never edited by hand.

## Dependencies

Authentication (token authority, JWKS), User Management, School Management, Scheduling, Vehicle, Learning (owner
reads). Local origin `https://localhost:7900`.

## Essential configuration

Options are bound and validated at startup (`Configuration/OptionsConfiguration.cs`). Use `__` in environment variables.

| Section | Notes |
|---|---|
| `Mcp` | HTTPS `Authority` and exact `Resource`; `ToolSeconds` 1-20; `ConfirmedLessonActionsEnabled` |
| `Dependencies` | exactly five private HTTPS `Resources`; HTTPS `AuthBaseUrl`, `SchoolBaseUrl`, `BusinessApiBaseUrl`; `ClientId` `mcp-server`; `ClientSecret` required outside Testing |

## Run locally

```powershell
dotnet run --project Vairas.McpServer --launch-profile https
```

The complete local stack is started from `../local/Start.ps1`.

## Tests

```powershell
dotnet test Vairas.McpServer.slnx
./scripts/verify.ps1 -SkipIntegration           # own tests with the coverage gate, without the neighbouring services
```

API exports: `api/`. Extended notes, validation reports and evidence: `../../Documentation/Microservices architecture/IMPLEMENTED-ARCHITECTURE.md`.

## Tests and coverage

Requirements: .NET SDK 10. The server owns no database, so the tests need no container.

```powershell
dotnet test Vairas.McpServer.slnx                  # unit + integration tests
dotnet test Vairas.McpServer.slnx --collect:"XPlat Code Coverage" --settings coverage.runsettings --results-directory TestResults   # measure coverage
```

**Coverage report:** [docs/coverage/README.md](docs/coverage/README.md) (summary, per-assembly table, least covered files); machine-readable `docs/coverage/coverage-summary.json` and `docs/coverage/index.html` (per-file table). The raw cobertura XML of a local run is written to `TestResults/`.