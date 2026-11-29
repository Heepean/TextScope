# Каталог классов

## TextScope.Core

| Тип | Обязанности |
|---|---|
| `AnalysisRules` | Единые константы и лимиты (Top N 5–100, скорость чтения 50–1000, вход 50 MiB, история 100, версии схем). |
| `AppCulture` | Культура приложения для ресурсов и форматирования (не зависит от культуры потока). |
| `TextDocument` | Идентификатор, имя, путь, текст, кодировка, флаг изменений; без файлового ввода-вывода. |
| `TextStatistics` | Неизменяемые числовые показатели статистики. |
| `WordFrequency` | Строка частотной таблицы (написание, нормализованный ключ, количество, процент, ранг). |
| `TextAnalysisResult` | Результат анализа: статистика, Top N, опции, движок, длительность, документ. |
| `AnalysisOptions` | Параметры запуска + `Clamp()`, `TryValidate()`, `ToPersistable()`. |
| `AnalysisHistoryEntry` | Запись истории без текста документа; `FromResult` ограничивает Top N. |
| `AppSettings` | Настройки: тема, шрифт, Top N, скорость, стоп-слова, CSV, язык, приватность, геометрия окна; `Sanitize()`. |
| `ReportExportContext` | Данные для экспортёров (без текста документа). |
| `WordSearchRequest/Result/Match` | Контракт поиска с семантикой подстроки/целого слова. |
| `TextScopeException` | Единое исключение с `AppErrorCode` и аргументами локализованного сообщения. |
| `ITextAnalyzer`, `IHistoryRepository`, `ISettingsRepository`, `ITextFileService`, `IReportExporter`, `IStopWordProvider`, `IClock`, `IAppLogger` | Контракты слоёв. |

## TextScope.Application

| Класс | Обязанности |
|---|---|
| `TextAnalysisService` | Валидация опций, лимит входа, разрешение стоп-слов, запуск движка, запись истории, защита от параллельного анализа. |
| `DocumentService` | Текущий документ, новый/открыть/сохранить/сохранить как, состояние несохранённых изменений. |
| `HistoryService` | Загрузка/добавление/удаление/очистка, лимит 100, ленивая загрузка (не перезаписать файл частичным списком). |
| `SettingsService` | Загрузка (идемпотентно), валидация, сохранение, событие изменения. |
| `ReportService` | Выбор экспортёра по формату, сборка контекста отчёта. |
| `WordSearchService` | Поиск подстроки/целого слова, учёт регистра, NFC/NFD-варианты запроса, навигация «далее/назад». |
| `ErrorMessages` | Локализованные сообщения по `AppErrorCode` (ru/uk). |

## TextScope.Infrastructure

| Класс | Обязанности |
|---|---|
| `NativeApi` | P/Invoke-декларации C ABI (`cdecl`, точные типы). |
| `NativeTextAnalyzer` | Проверка версии API, UTF-8/JSON, безопасная работа с буфером, маппинг статусов в исключения, `Task.Run`. |
| `TextFileService` | BOM-детект UTF-8/UTF-16, строгий UTF-8, эвристика «не UTF-16/бинарь», сохранение в выбранной кодировке, fallback-варианты для диалога. |
| `AtomicFile` | Временный файл рядом с целевым, `Flush(true)`, `File.Move(overwrite)`, BOM при необходимости. |
| `JsonSettingsRepository`, `JsonHistoryRepository` | JSON со схемой, бэкап повреждённых файлов, ограничения объёма. |
| `TxtReportExporter`, `CsvReportExporter` | Отчёты TXT и CSV (UTF-8 BOM, RFC 4180, схема колонок). |
| `StopWordProvider` | Встроенные JSON-списки стоп-слов (en/uk/ru/de/fr/es), кэш, метаданные лицензии. |
| `FileLogger`, `SystemClock` | Журнал с ротацией 1 MiB и очисткой путей; тестируемые часы. |
| `AppDataPaths` | Пути `%LocalAppData%\TextScope\` (с возможностью подмены корня в тестах). |
| `IoErrorMapper`, `CorruptedFileBackup`, `JsonStoreOptions` | Маппинг ошибок ФС, резервное копирование, общие настройки JSON. |
| `ReportStrings` | Локализованные подписи отчётов (ru/uk). |

## TextScope.App (Presentation)

| Класс | Обязанности |
|---|---|
| `MainViewModel` | Навигация, заголовок окна, статус, тема, загрузка настроек/истории, сохранение геометрии окна. |
| `AnalysisViewModel` | Текст, команды документа, анализ, карточки статистики, таблица, поиск, пометка устаревших результатов, подтверждения. |
| `HistoryViewModel` + `HistoryEntryViewModel` | Список записей, детали, удаление/очистка. |
| `SettingsViewModel` | Черновик настроек, немедленное применение темы/шрифта, сохранение, сброс, выбор языка (с перезапуском). |
| `AboutViewModel` | Версия, движок, Unicode, технологии, лицензии, папка данных. |
| `PageViewModel`, `NavigationItemViewModel`, `StatisticCardViewModel`, `SettingOption<T>` | Мелкие модели представления. |
| `ObservableObject`, `RelayCommand`, `AsyncRelayCommand` | MVVM-инфраструктура без сторонних фреймворков; уведомления маршалятся в Dispatcher. |
| `IDialogService` / `WpfDialogService` | Диалоги подтверждения/ошибки, выбор кодировки, системные Open/Save. |
| `ThemeService` | Переключение палитры, размер шрифта редактора, тёмный заголовок окна (`DwmSetWindowAttribute`). |
| `Strings` / `UiCulture` | Ресурсы ru/uk и применение культуры (включая `FrameworkElement.Language`). |
| `CliRunner` | Неинтерактивный режим `--selftest` / `--analyze` с кодами возврата. |
| `MainWindow`, `AnalysisView`, `HistoryView`, `SettingsView`, `AboutView`, `DialogWindow`, `EncodingDialogWindow` | Представления; адаптивная раскладка и навигация по совпадениям — в code-behind (только view-логика). |

## TextScope.Native (C++20)

| Класс | Обязанности |
|---|---|
| `AnalysisEngine` | Проверка входа/лимита/UTF-8, BOM, координация расчётов. |
| `UnicodeHelper` | Строгая валидация UTF-8, декодирование, NFC, case folding, свойства Unicode, подсчёт скаляров. |
| `TextTokenizer` | ICU word break iterator, критерий «слово», резолвинг локали. |
| `TextStatisticsCalculator` | Все показатели статистики в одном проходе + проход слов. |
| `WordFrequencyAnalyzer` | Частоты, стоп-слова, нормализация ключей, сортировка, Top N, проценты. |
| `SentenceAnalyzer` | ICU sentence break iterator. |
| `ParagraphAnalyzer` | Логические строки и абзацы (CRLF/CR/LF). |
| `JsonSerializer` | Разбор/валидация опций, сериализация результата и ошибок. |
| `TextScopeApi` | C ABI: статусы, буферы, реестр аллокаций, `noexcept`-обёртки. |
