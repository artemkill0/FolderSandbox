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
dotnet restore FolderSandbox.slnx
dotnet build FolderSandbox.slnx -c Release
dotnet test FolderSandbox.slnx -c Release
```

Или скриптом:

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\build.ps1
```

## Portable publish (win-x64)

Скрипт собирает self-contained single-file exe и кладёт артефакты в `artifacts/`:

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\publish-win-x64.ps1
```

Артефакты релиза:
- `artifacts/fsb.exe` — CLI
- `artifacts/FolderSandbox.exe` — WPF GUI
- `artifacts/SHA256SUMS.txt` — SHA256 для обоих exe

Эквивалентные команды вручную:

```powershell
dotnet publish src/FolderSandbox.Cli/FolderSandbox.Cli.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=none -p:DebugSymbols=false -o artifacts/publish/cli

dotnet publish src/FolderSandbox.Gui/FolderSandbox.Gui.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=none -p:DebugSymbols=false -o artifacts/publish/gui
```

Примечания по publish:
- `IncludeNativeLibrariesForSelfExtract=true` нужен для single-file (особенно для WPF/native зависимостей).
- `EnableCompressionInSingleFile=true` уменьшает размер bundle.
- WPF не поддерживает trimming (`PublishTrimmed` не включать). Single-file WPF работает, но при запуске распаковывает bundle во временную папку (self-extract), поэтому первый старт может быть чуть медленнее.

## CI / Release

- `.github/workflows/ci.yml` — `push`/`pull_request` в `main`: restore, build, test (`windows-latest`, .NET 8.x, NuGet cache).
- `.github/workflows/release.yml` — push тега `v*`: publish win-x64 single-file для CLI/GUI, генерация `SHA256SUMS.txt`, создание GitHub Release и загрузка артефактов.

Имена артефактов в GitHub Release:
- `fsb-portable-win-x64.exe`
- `FolderSandbox-portable-win-x64.exe`
- `FolderSandbox-Setup-v0.2.2-win-x64.exe`
- `SHA256SUMS.txt`

Команда релиза (только после подтверждения готовности):

```powershell
git tag vX.Y.Z
git push origin vX.Y.Z
```

## Данные

- `%APPDATA%\FolderSandbox\config.json`
- `%APPDATA%\FolderSandbox\presets.json`
- `%LOCALAPPDATA%\FolderSandbox\sandboxes\<session-id>\`
- `%LOCALAPPDATA%\FolderSandbox\logs\`

## License

GPL-3.0. See [LICENSE](LICENSE).

## Installer (Windows)

Inno Setup installer (`FolderSandbox-Setup-v0.2.2-win-x64.exe`) installs GUI + CLI to Program Files and can add `fsb` to PATH.

Build locally (requires Inno Setup 6):

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\build-installer.ps1
```

Installer source: `installer/FolderSandbox.iss`.
