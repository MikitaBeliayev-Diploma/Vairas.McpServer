# Validating the MCP server

How the MCP server is checked before it is considered correct, and where each check lives. The server exposes seven tools
to the assistant (five reads and two previews, [`api/tools.json`](api/tools.json)) and two human-confirmed lesson actions
([`api/confirmed-lesson-tools.json`](api/confirmed-lesson-tools.json)); it forwards every call to the owning service
with a delegated token and holds no business data of its own.

## One command

[`scripts/verify.ps1`](scripts/verify.ps1) runs the checks below in order and writes the results to `evidence/runs/<time>/`
and `evidence/verification-summary.json`. With `-SkipIntegration` it leaves out the tests of the neighbouring services,
the only step that needs Docker. With `-IncludeServices` it also runs the service tests; with `-BuildImage` it
builds and smoke-tests the container image ([`scripts/verify-image.ps1`](scripts/verify-image.ps1)).

## What is checked

| Check | Where | What it proves |
|---|---|---|
| Artifacts | [`scripts/check-artifacts.py`](scripts/check-artifacts.py) | Tool catalogue and output schemas match the owners' frozen contracts; the delegation policy copies are identical; the Gateway publishes no MCP or internal route; links in this file and the README resolve |
| Contracts | [`scripts/import-contracts.py`](scripts/import-contracts.py) | Tool output schemas are imported from the owners' OpenAPI exports, not written by hand |
| Delegation policy | [`scripts/sync-policy.py`](scripts/sync-policy.py), [`security/`](security/) | The canonical policy in `security/` is the one compiled into every service that accepts delegated calls |
| Unit tests | [`Vairas.McpServer.Business.Tests`](Vairas.McpServer.Business.Tests/), [`Vairas.McpServer.Tests`](Vairas.McpServer.Tests/) (`Category=Unit`) | Tool arguments are closed and validated, scopes are bound to one school, write tools are refused with a read/preview token, confirmed lesson actions need an exact binding; at least 70 % line coverage of the business logic by its own unit tests |
| Integration tests | [`Vairas.McpServer.Tests`](Vairas.McpServer.Tests/) (`Category=Integration`) | The real MCP SDK pipeline over HTTP: protocol negotiation, authentication, tool listing and calls |
| Service tests | Chat service tests (`Vairas.ChatBackend.ServiceTests`) | Real Authentication, User Management, School, Scheduling, Learning and Gateway pipelines behind the assistant, including confirmed booking and lost-acknowledgement recovery |
| Coverage summary | [`scripts/summarize.py`](scripts/summarize.py) | Collects the coverage of the runs above into one report ([`docs/coverage`](docs/coverage/)) |

## What is not checked here

- Answers of a real language model: the assistant is evaluated with a model double; a run with a real model is part of
  the assistant evaluation, not of this server.
- Deployment: the server is checked locally and in its container image only.
