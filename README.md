# TextScope 1.0.0

**TextScope** — настольный анализатор текстовых документов для Windows 10/11 x64:
статистика текста, рейтинг частоты слов и поиск по документу. Анализ выполняет
собственный нативный движок на **C++20 + ICU4C**, интерфейс — **WPF / .NET 10** (MVVM).
Всё работает локально: без сети, телеметрии и серверов.

![TextScope](docs/screenshots/05-analysis-uk-light-1280x820.png)

## Возможности

| Функция | Реализация |
|---|---|
| Ввод, правка, открытие/сохранение TXT (UTF-8 без BOM/с BOM, UTF-16 LE/BE) | `TextFileService`, атомарная запись |
| Drag & drop, буфер обмена, Ctrl+N/O/S, F5, Ctrl+E | `MainWindow` + команды MVVM |
| Unicode-статистика (символы, слова, строки, абзацы, предложения, время чтения) | нативный движок, ICU word/sentence break iterator |
| Частота слов (Top 5–100, порог, нормализация NFC + полный case folding) | `WordFrequencyAnalyzer` (C++) |
| Поиск слова: регистр, целое слово/подстрока, переход по вхождениям | `WordSearchService` (C#) |
| Стоп-слова: en, uk, ru, de, fr, es | JSON-ресурсы + `StopWordProvider` |
| Экспорт TXT/CSV (UTF-8 BOM, разделитель `,`/`;`, схема `RecordType,Name,Value,Percentage,Rank`) | `TxtReportExporter`, `CsvReportExporter` |
| История (100 записей) и настройки в JSON, атомарная запись, восстановление после повреждения | `JsonHistoryRepository`, `JsonSettingsRepository` |
| Светлая и тёмная темы, DPI 100–200 %, адаптивная раскладка, RTL-текст | `Themes/*.xaml`, `ThemeService`, `AnalysisView` |
| Локализация: русский (нейтральные ресурсы) и полный украинский перевод | `Strings.resx` / `Strings.uk.resx` |

Движок реально вызывается через P/Invoke: `TextScope.Infrastructure` → `TextScope.Native.dll`
(`ts_analyze_utf8`, UTF-8 буферы + явные длины, `ts_free_buffer`).

## Быстрый старт

### Готовая сборка

| Путь | Что это |
|---|---|
| `publish\win-x64\TextScope.exe` | приложение (self-contained, .NET устанавливать не нужно) |
| `dist\TextScope-1.0.0-x64-Setup.exe` | установщик Inno Setup (без прав администратора) |
| `dist\TextScope_Windows_x64.zip` | архив готовой папки публикации + установщик |
| `dist\TextScope_Source.zip` | архив исходного кода |

Релиз с этими файлами: **<https://github.com/Heepean/TextScope/releases/tag/v1.0.0>**

```powershell
TextScope.exe --selftest   # проверка движка: TextScope.Native 1.0.0 (API 1), ICU 79.1
```

Приложение не требует прав администратора. Данные: `%LocalAppData%\TextScope\`
(`settings.json`, `history.json`, `logs\app.log`, `backups\`).

### Сборка из исходников

Требования: Windows 10/11 x64, Visual Studio 2022 (MSVC v143 + Windows SDK),
CMake не нужен, [.NET 10 SDK](https://dotnet.microsoft.com/download), интернет — только для
однократного восстановления зависимостей через vcpkg.

```powershell
# 1. Зависимости нативного движка (ICU 79.1 + nlohmann/json 3.12.0, baseline зафиксирован)
git clone --depth 1 https://github.com/microsoft/vcpkg C:\tools\vcpkg
C:\tools\vcpkg\bootstrap-vcpkg.bat
$env:VCPKG_ROOT = 'C:\tools\vcpkg'
C:\tools\vcpkg\vcpkg install --triplet x64-windows --x-manifest-root=src\TextScope.Native

# 2. Сборка (native + managed)
pwsh tools\build.ps1 -Configuration Release

# 3. Тесты (native 217 проверок, unit 86, integration 22, UI smoke 1)
pwsh tools\test.ps1 -Configuration Release

# 4. Публикация и установщик
pwsh tools\publish.ps1
pwsh tools\installer.ps1
```

`TextScope.sln` открывается в Visual Studio; скрипты вызывают те же MSBuild-цели
(подробности и особенности среды — в [docs/ENVIRONMENT_REPORT.md](docs/ENVIRONMENT_REPORT.md)).

## Командная строка

Приложение можно использовать без графического интерфейса (проверка сборки, скрипты):

```text
TextScope.exe --selftest
TextScope.exe --analyze samples\control-ru.txt --out-txt report.txt --out-csv report.csv ^
              --top 20 --min-freq 1 --stopwords ru --delimiter ; --encoding utf8
```

Коды возврата: `0` успех, `2` нативный движок недоступен, `3` неверные аргументы,
`4` ошибка операции.

## Структура решения

```text
TextScope.sln
src/TextScope.App             WPF, MVVM, темы, локализация, CLI          (net10.0-windows)
src/TextScope.Application     сервисы и сценарии                          (net10.0)
src/TextScope.Core            модели, контракты, правила, культура        (net10.0)
src/TextScope.Infrastructure  P/Invoke, файлы, JSON, экспорт, стоп-слова  (net10.0)
src/TextScope.Native          C++20 + ICU DLL и её vcpkg-манифест         (vcxproj, x64)
tests/TextScope.NativeTests   C++ тесты (ABI + движок)
tests/TextScope.UnitTests     xUnit (сервисы, файлы, JSON, экспорт, поиск)
tests/TextScope.IntegrationTests  xUnit через реальную DLL
tests/TextScope.UiSmokeTests  WPF smoke test (окно, навигация, анализ, темы)
tools/                        build/test/publish/installer/pack, иконка, локализация
docs/                         спецификация, архитектура, ABI, тесты, UML, скриншоты
```

## Документация

- [docs/MASTER_SPEC.md](docs/MASTER_SPEC.md) — нормализованная спецификация продукта
- [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) — слои, зависимости, потоки, ошибки
- [docs/NATIVE_API_SPEC.md](docs/NATIVE_API_SPEC.md) — контракт C ABI и JSON
- [docs/CLASS_CATALOG.md](docs/CLASS_CATALOG.md) — каталог классов и обязанностей
- [docs/TEST_PLAN.md](docs/TEST_PLAN.md) — тесты, ручной чек-лист, результаты
- [docs/IMPLEMENTATION_ROADMAP.md](docs/IMPLEMENTATION_ROADMAP.md) — этапы и статус
- [docs/ENVIRONMENT_REPORT.md](docs/ENVIRONMENT_REPORT.md) — аудит среды и отклонения
- [docs/LOCALIZATION.md](docs/LOCALIZATION.md) — как добавить язык
- [LICENSES-THIRD-PARTY.md](LICENSES-THIRD-PARTY.md) — сторонние компоненты

## Лицензия и приватность

Собственный код — MIT (см. `LICENSES-THIRD-PARTY.md` для компонентов ICU, nlohmann/json и др.).
Приложение не содержит сетевых вызовов, телеметрии и рекламы; текст документа никогда не
записывается в журнал и не сохраняется в истории.
