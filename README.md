# FolderSandbox (fsb)

Лёгкая portable-утилита для Windows: безопасный прогон задач над копией папки с diff и выборочным применением обратно.

## MVP (в работе)

- CLI: `run`, `shell`, `diff`, `apply`, `discard`, `list`, `clean`
- Режимы копирования: `fast` (hardlink + fallback), `full`
- Diff: added/modified/deleted (size + mtime + xxHash64), текстовый diff для текстовых файлов
- Конфликт-проверка перед apply (overwrite / skip / keep both `.fsb-conflict`)
- Исключения по умолчанию + `.fsbignore`
- Вывод `--json`, коды выхода: `0` успех, `1` ошибка, `2` конфликты
- WPF GUI (выбор папки, запуск команды, таблица diff, apply/discard)
- GitHub Actions (build/test/release), portable single-file `.exe`

## Структура

- `src/FolderSandbox.Core` — ядро (сессии, manifest, copy/diff/apply)
- `src/FolderSandbox.Cli` — CLI (`fsb`)
- `src/FolderSandbox.Gui` — WPF GUI
- `tests/FolderSandbox.Tests` — тесты

## Сборка (локально)

Требуется .NET SDK 8+ (Windows).

```powershell
dotnet restore
dotnet build -c Release
dotnet test -c Release
```

Portable exe (win-x64):

```powershell
dotnet publish src/FolderSandbox.Cli/FolderSandbox.Cli.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o artifacts/cli
dotnet publish src/FolderSandbox.Gui/FolderSandbox.Gui.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o artifacts/gui
```

## Данные

- `%APPDATA%\FolderSandbox\config.json`
- `%APPDATA%\FolderSandbox\presets.json`
- `%LOCALAPPDATA%\FolderSandbox\sandboxes\<session-id>\`
- `%LOCALAPPDATA%\FolderSandbox\logs\`

## Лицензия

TBD
