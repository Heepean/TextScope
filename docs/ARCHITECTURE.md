# Архитектура TextScope 1.0.0

## Слои и направление зависимостей

```text
TextScope.App (WPF, MVVM, CLI)
   ├── TextScope.Application   — сценарии (сервисы)
   ├── TextScope.Core          — модели, контракты, правила
   └── TextScope.Infrastructure— P/Invoke, файлы, JSON, экспорт, ресурсы
          └── TextScope.Core / TextScope.Application (только абстракции)

TextScope.Infrastructure --P/Invoke--> TextScope.Native.dll (C++20 + ICU)
TextScope.Native не знает о C#, WPF и ViewModel.
```

Правила:

- `Core` не ссылается на WPF, Infrastructure и нативную библиотеку.
- `Application` знает только `Core` (плюс собственные ресурсы сообщений об ошибках).
- `Infrastructure` реализует интерфейсы `Core`/`Application`; интерфейсы живут в `Core`.
- `App` — единственная точка композиции (DI), здесь же темы, локализация и диалоги.

## Проекты

| Проект | TFM | Роль |
|---|---|---|
| `TextScope.App` | `net10.0-windows` | WPF, MVVM, темы Fluent, локализация, CLI (`--selftest`, `--analyze`) |
| `TextScope.Application` | `net10.0` | `TextAnalysisService`, `DocumentService`, `HistoryService`, `SettingsService`, `ReportService`, `WordSearchService` |
| `TextScope.Core` | `net10.0` | модели, `AnalysisRules`, `AppCulture`, исключения, абстракции |
| `TextScope.Infrastructure` | `net10.0` | `NativeTextAnalyzer`, `TextFileService`, JSON-хранилища, экспортёры, стоп-слова, журнал |
| `TextScope.Native` | C++20 x64 | DLL с C ABI, ICU, nlohmann/json |

## Потоки данных анализа

```text
AnalysisViewModel
  → TextAnalysisService (валидация, лимит 50 MiB, стоп-слова, защита от параллельного запуска)
      → NativeTextAnalyzer (UTF-8 байты + JSON опций)
          → ts_analyze_utf8 → ICU: BreakIterator (word/sentence), Normalizer2, case folding
          ← JSON UTF-8 (alloc в DLL) → Marshal.Copy → разбор System.Text.Json → ts_free_buffer
      ← TextAnalysisResult (статистика, Top N, engine info, длительность)
  → HistoryService (запись 100 записей) → JsonHistoryRepository (атомарная запись)
  → UI: карточки статистики, таблица, пометка «результаты устарели»
```

Нативный вызов CPU-bound и выполняется в `Task.Run`, поэтому UI остаётся отзывчивым.
Отмена (`CancellationToken`) действует до вызова DLL; синхронный нативный вызов не прерывается —
UI показывает корректный статус, а не «отменено».

## Ключевые проектные решения

1. **P/Invoke + C ABI**, а не C++/CLI: `cdecl`, только `int32_t/uint32_t/uint64_t`, UTF-8
   буферы с явной длиной, никаких STL-типов на границе, `noexcept` + `catch(...)`.
2. **Владение памятью**: выходной буфер выделяет DLL и освобождает только `ts_free_buffer`;
   реестр живых аллокаций (+ `ts_debug_outstanding_allocations`) делает двойное
   освобождение безопасным no-op и проверяется тестами.
3. **JSON на границе** вместо структур с padding.
4. **Один экземпляр анализа**: `SemaphoreSlim(1)` в `TextAnalysisService`, повторный запуск
   отклоняется понятной ошибкой.
5. **Атомарная запись** любых файлов: временный файл рядом с целевым + `File.Move(overwrite)`.
6. **Повреждённый JSON** не роняет приложение: файл уходит в `backups\`, применяются значения
   по умолчанию, пользователь получает локализованное уведомление.
7. **Локализация**: все строки в `.resx`; доступ идёт через `AppCulture.Ui`, а не через
   `CultureInfo.CurrentUICulture`, потому что WPF меняет культуру потока при разборе BAML
   (иначе часть окна оставалась бы на другом языке). Добавление языка — см. `LOCALIZATION.md`.
8. **Адаптивный интерфейс**: окно подстраивается под рабочий стол (92 %, с ограничением),
   позиция/размер/максимизация сохраняются; при ширине страницы < 980 DIP панели
   «редактор» и «результаты» складываются вертикально, результаты получают прокрутку.
9. **Темы**: две словарные палитры, `DynamicResource` во всех контролах, `DwmSetWindowAttribute`
   для тёмного заголовка и скруглённых углов (best effort).

## Обработка ошибок

- Один тип исключения `TextScopeException(AppErrorCode, tech, inner, args)`.
- Пользователь видит локализованный текст из `ErrorMessages.resx`; технические детали и
  stack trace — только в `logs\app.log` (без содержимого документа, с очисткой `%USERPROFILE%`).
- Обработаны: нет файла, нет доступа, файл занят, неизвестная кодировка (диалог выбора),
  слишком большой документ, отсутствующая/несовместимая DLL, статусы ABI, повреждённый JSON,
  сбой записи истории/настроек, нехватка памяти, отмена диалога, закрытие окна во время работы.
- Необработанные исключения UI перехватываются `DispatcherUnhandledException`: показывается
  сообщение, приложение не падает.

## Производительность

- 2 млн байт текста: ~110–125 мс на Release-сборке нативного движка (см. `TEST_PLAN.md`).
- Частоты — `unordered_map` c ключом `basic_string<UChar>`, ASCII-путь без нормализации.
- Входной лимит 50 MiB проверяется до конвертации; ответ ограничен 64 MiB.
- Таблица частот виртуализирована (`DataGrid` + `EnableRowVirtualization`).
