# Portable EXE smoke test (manual)

Automated check is not possible in this environment (no clean Windows 11 VM). Run this manually before release.

## Preconditions
- Clean Windows 11 VM/sandbox (no .NET SDK/runtime installed).
- Copy the published `fsb.exe` (and GUI exe if built) to the VM.
- A sample folder with a few files (include a Unicode name and a space), e.g. `C:\Users\Public\OneDrive - Test User\Проект 1\`.

## CLI smoke
PowerShell:

```powershell
# 1) Binary launches
.\fsb.exe --help
$LASTEXITCODE

# 2) List (empty state should not crash)
.\fsb.exe list --json
$LASTEXITCODE

# 3) Create sandbox and run a no-op command
.\fsb.exe run "C:\Users\Public\OneDrive - Test User\Проект 1" --mode full --json -- cmd /c echo hello
$LASTEXITCODE

# 4) Capture session id from output, then diff
.\fsb.exe diff <session-id> --json
$LASTEXITCODE

# 5) Discard (source must remain unchanged)
.\fsb.exe discard <session-id> --json
$LASTEXITCODE
```

Expected:
- No missing-DLL/runtime prompt on clean Windows 11.
- Exit codes follow contract: `0` success, `1` error, `2` conflicts/decision required.
- Source folder unchanged before apply and unchanged after discard.
- JSON output is valid UTF-8 and parseable.

## GUI smoke
- Launch `FolderSandbox.Gui.exe`.
- Pick a folder, create sandbox, run a command, review diff table.
- Apply selected / apply all / discard.
- Confirm source unchanged before apply; changes transferred after apply.

## Pass criteria
- Both binaries start on clean Windows 11 without installing .NET.
- Basic run/diff/discard/apply flow completes.
- No crash, no data loss on source.