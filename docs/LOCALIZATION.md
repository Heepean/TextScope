# Локализация

Приложение поставляется на русском (нейтральные ресурсы) и украинском языках. Переключение —
«Настройки → Оформление → Язык интерфейса» (системный, русский, украинский); после сохранения
приложение предлагает перезапуск, потому что тексты читаются при создании представлений.

## Файлы

| Ресурс | Нейтральный (ru) | Украинский |
|---|---|---|
| Строки интерфейса | `src/TextScope.App/Localization/Strings.resx` | `Strings.uk.resx` |
| Сообщения об ошибках | `src/TextScope.Application/Localization/ErrorMessages.resx` | `ErrorMessages.uk.resx` |
| Подписи TXT-отчёта | `src/TextScope.Infrastructure/Localization/ReportStrings.resx` | `ReportStrings.uk.resx` |
| Переводы (источник) | — | `tools/i18n/uk.json`, `uk-errors.json`, `report-uk.json` |

`Strings.cs` генерируется из `Strings.resx` (`tools/generate-strings.ps1`) — XAML использует
`{x:Static loc:Strings.Key}`. `*.uk.resx` генерируются из JSON (`tools/i18n/sync-localization.ps1`),
который проверяет, что набор ключей совпадает с нейтральным файлом (лишние/недостающие ключи —
ошибка сборки локализации).

## Как добавить язык

1. Перевести `tools/i18n/uk.json` (например, в `en.json`) — те же ключи, значения на новом языке.
2. Дополнить массивы в `sync-localization.ps1` (пути к новому JSON и целевому `.xx.resx`).
3. Запустить `pwsh tools/i18n/sync-localization.ps1`.
4. Добавить язык в `UiLanguage` (`Core/Enums`), в `UiCulture.Apply`, в DTO настроек и в список
   `UiLanguages` в `SettingsViewModel`.
5. Проверить: `pwsh tools\build.ps1` → в `publish\win-v64\xx\` появится `TextScope.resources.dll`.

ViewModel и XAML не меняются: строки берутся только из ресурсов.

## Важная деталь

Ресурсы читаются через `TextScope.Core.Localization.AppCulture.Ui`, а не через
`CultureInfo.CurrentUICulture`. WPF подменяет культуру потока во время разбора BAML (по
`FrameworkElement.Language`), из-за чего часть окна могла остаться на нейтральном языке.
`AppCulture` задаётся один раз в `UiCulture.Apply` и одновременно обновляет
`FrameworkElement.LanguageProperty` для форматирования дат и чисел в XAML.

## Что не переводится

- Диагностические сообщения нативного движка (JSON `error.message`) — они только для журнала.
- Стабильные ключи схемы CSV (`characters`, `words`, …) — это часть документированного формата.
- Имена файлов данных (`settings.json`, `history.json`, `app.log`).
