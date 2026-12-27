# Vairas.McpServer — code coverage

**Line coverage 96.83 %** (1893/1955 executable lines), branch coverage 88.01 % — threshold 70 % **met**. Generated 2026-12-27.

| Assembly | Line % | Lines | Branch % |
|---|---:|---:|---:|
| Vairas.McpServer | 95.85 | 1246/1300 | 87.5 |
| Vairas.McpServer.Business | 98.78 | 647/655 | 89.01 |

## How it was measured

- Tool: coverlet (`XPlat Code Coverage`) driven by `Backend/local/coverage.py`; settings `Vairas.McpServer/coverage.runsettings` (migrations and test assemblies excluded).
- Test projects: `Vairas.McpServer.Business.Tests`, `Vairas.McpServer.Tests`; line hits of all test projects of the service are merged (maximum per line), so shared code is never counted twice.
- Filter: `TestCategory!=Broker`. Broker tests need the Service Bus emulator and are executed (and passed) separately by `local/test_all.py`.
- The numbers are measured line coverage, not a statement about functional completeness; acceptance status is tracked in `Verification/ba-traceability.md` of the project workspace.

## Reproduce

```powershell
cd Backend
py -3 local/coverage.py --services Vairas.McpServer --filter "TestCategory!=Broker" --threshold 70
```

## Files

`coverage-summary.json` (machine-readable, per file) and `index.html` (per-file table, lowest coverage first) are in this folder.

## Least covered files

| File | Line % | Lines |
|---|---:|---:|
| `Tools/ToolListHandler.cs` | 54.55 | 6/11 |
| `Configuration/KestrelConfiguration.cs` | 57.14 | 4/7 |
| `Configuration/TelemetryConfiguration.cs` | 73.91 | 17/23 |
| `Configuration/AuthenticationConfiguration.cs` | 82.86 | 87/105 |
| `Configuration/HealthChecksConfiguration.cs` | 85.71 | 6/7 |
| `Tools/ToolCallHandler.cs` | 86.79 | 46/53 |
| `Vairas.McpServer.Business/Security/ConfirmedActions/LessonActions.cs` | 91.8 | 56/61 |
| `Security/Delegation/ReadPreviewDelegation.cs` | 93.98 | 78/83 |
