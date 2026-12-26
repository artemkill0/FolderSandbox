# FolderSandbox — Contracts (MVP)

This file is the integration contract for parallel work. Keep it stable.

## Solution layout

- `src/FolderSandbox.Core` — all business logic (no UI, no CLI parsing)
- `src/FolderSandbox.Cli` — CLI only, uses Core
- `src/FolderSandbox.Gui` — WPF only, uses Core
- `tests/FolderSandbox.Tests` — xUnit tests, references Core (and may run CLI exe for smoke tests)

## Storage

- Config: `%APPDATA%\FolderSandbox\config.json`
- Presets: `%APPDATA%\FolderSandbox\presets.json`
- Sandboxes: `%LOCALAPPDATA%\FolderSandbox\sandboxes\<session-id>\`
  - `meta.json` — session metadata
  - `manifest.json` — source snapshot (path, size, mtime utc, xxHash64)
  - `workspace\` — working copy
  - `report.json` — last diff/apply report
- Logs: `%LOCALAPPDATA%\FolderSandbox\logs\`

## Core models (source of truth)

`FolderSandbox.Core.Models`:
- `SessionMeta` (SessionId, SourcePath, SandboxPath, CreatedAt, FinishedAt, Mode, Command, ExitCode, Status, ChangeCount, ConflictCount)
- `Manifest` / `ManifestEntry` (RelativePath, Size, LastWriteTimeUtc, Hash, IsDirectory)
- `DiffReport` / `DiffEntry` (RelativePath, Kind, SizeBefore/After, ModifiedBefore/AfterUtc, HashBefore/After, IsBinary, IsText)
- `ApplyResult` / `ConflictInfo`
- `AppConfig` / `Preset` / `PresetStore`

## CLI (MVP)

Commands:
- `fsb run <folder> [--mode fast|full] [--preset <name>] [--json] -- <command...>`
- `fsb shell <folder> [--mode fast|full] [--json]`
- `fsb diff <session-id> [--json]`
- `fsb apply <session-id> [--all | --path <relative-path>] [--conflict overwrite|skip|keep-both] [--json]`
- `fsb discard <session-id> [--json]`
- `fsb list [--json]`
- `fsb clean [--older-than-days <n>] [--json]`

Exit codes: `0` success, `1` error, `2` conflicts/decision required.

## Behavior rules

- Source folder MUST NOT change before `apply`.
- Fast copy: hardlink where possible, fallback to copy. Full: copy.
- Diff: compare by size+mtime, then hash when needed.
- Apply is atomic per file (temp + replace). Conflicts must not lose data.
- Default excludes: `.git`, `node_modules`, `__pycache__`, `*.tmp`; support `.fsbignore` (gitignore-like, simplified).
- No network calls. No self-executing source files.
- Handle Unicode/long paths/OneDrive paths.

## GUI (MVP+)

Single WPF window: pick folder, create sandbox, run command, diff table, apply selected/all, discard, conflict display.
GUI uses Core services directly (no CLI parsing).
