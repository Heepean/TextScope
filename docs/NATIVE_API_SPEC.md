# Спецификация C ABI — TextScope.Native.dll (API v1)

Заголовок: `src/TextScope.Native/include/TextScopeApi.h` — единственный источник истины.
P/Invoke-декларации: `src/TextScope.Infrastructure/Native/NativeApi.cs` (подпись должна совпадать
побайтно: порядок аргументов, `cdecl`, размеры).

## Общие правила

- DLL: `TextScope.Native.dll`, x64, `cdecl`, экспорт `extern "C" __declspec(dllexport)`.
- Строки — только UTF-8 байты + явная длина; `wchar_t*`, `std::string`, `bool` и STL-типы на
  границе запрещены.
- Все функции `noexcept`; ни одно исключение не пересекает границу DLL.
- Входные буферы принадлежат C# и валидны только на время вызова; DLL не сохраняет адреса.
- Выходной буфер выделяет DLL; освобождать только через `ts_free_buffer`.
- API потокобезопасен: независимые вызовы не делят изменяемого состояния.

## Экспортируемые функции

```c
int32_t __cdecl ts_get_api_version(uint32_t* out_version) noexcept;
int32_t __cdecl ts_get_engine_info(uint8_t** out_json_utf8, uint64_t* out_length) noexcept;
int32_t __cdecl ts_analyze_utf8(const uint8_t* input_utf8, uint64_t input_length,
                                const uint8_t* options_json_utf8, uint64_t options_length,
                                uint8_t** out_json_utf8, uint64_t* out_length) noexcept;
void    __cdecl ts_free_buffer(void* buffer) noexcept;
uint64_t __cdecl ts_debug_outstanding_allocations(void) noexcept;  /* диагностика/тесты */
```

### Коды статуса

| Код | Имя | Значение |
|---|---|---|
| 0 | `TS_OK` | успех |
| 1 | `TS_INVALID_ARGUMENT` | нулевой указатель при ненулевой длине, нулевой выходной указатель |
| 2 | `TS_INVALID_UTF8` | вход не является корректным UTF-8 |
| 3 | `TS_INPUT_TOO_LARGE` | вход больше 50 MiB (`TS_MAX_INPUT_BYTES`) |
| 4 | `TS_INVALID_OPTIONS` | некорректный JSON опций, тип, диапазон, версия схемы |
| 5 | `TS_INTERNAL_ERROR` | внутренняя ошибка движка |
| 6 | `TS_OUT_OF_MEMORY` | не удалось выделить память |

Для ошибок 1–6, если память выделена, возвращается JSON-документ ошибки; если буфер
сформировать нельзя — статус без буфера. C# обрабатывает оба случая.

### Особые правила аргументов

- `input_utf8 == NULL && input_length == 0` → пустой документ, `TS_OK`.
- `input_utf8 == NULL && input_length > 0` → `TS_INVALID_ARGUMENT`.
- `options_json_utf8 == NULL && options_length == 0` → опции по умолчанию.
- `options_json_utf8 == NULL && options_length > 0` → `TS_INVALID_ARGUMENT`.
- UTF-8 BOM в начале входа пропускается и не учитывается в статистике.
- Лимит 50 MiB проверяется до декодирования.

## Вход: опции анализа

```json
{
  "schemaVersion": 1,
  "topCount": 20,
  "minimumFrequency": 1,
  "excludeStopWords": false,
  "stopWordLanguage": "none",
  "stopWords": ["the", "and"],
  "readingSpeedWordsPerMinute": 200,
  "locale": "und"
}
```

| Поле | Тип | Диапазон / значения | По умолчанию |
|---|---|---|---|
| `schemaVersion` | int | только `1` | 1 |
| `topCount` | int | 5…100 | 20 |
| `minimumFrequency` | int | 1…1 000 000 | 1 |
| `excludeStopWords` | bool | — | false |
| `stopWordLanguage` | string | `none`,`en`,`uk`,`ru`,`de`,`fr`,`es` | `none` |
| `stopWords` | array&lt;string&gt; | ≤ 20 000, ≤ 128 скаляров в слове | `[]` |
| `readingSpeedWordsPerMinute` | int | 50…1000 | 200 |
| `locale` | string | BCP-47 / ICU, ≤ 64 симв.; `und` = root | `und` |

Неизвестные ключи игнорируются (совместимость вперёд), неверные типы/диапазоны — `TS_INVALID_OPTIONS`.
Стоп-слова нормализуются тем же конвейером, что и токены (NFC → foldCase → NFC).

## Выход: результат

```json
{
  "schemaVersion": 1,
  "success": true,
  "statistics": {
    "characters": 0, "charactersWithoutWhitespace": 0, "words": 0,
    "lines": 0, "paragraphs": 0, "sentencesEstimate": 0,
    "averageWordLength": 0.0, "readingTimeMinutes": 0
  },
  "frequencyDenominator": 0,
  "topWords": [
    { "word": "example", "normalizedWord": "example", "count": 1, "percentage": 100.0, "rank": 1 }
  ],
  "engine": { "name": "TextScope.Native", "version": "1.0.0", "apiVersion": 1,
              "unicodeLibrary": "ICU", "unicodeVersion": "79.1" }
}
```

Ошибка:

```json
{ "schemaVersion": 1, "success": false,
  "error": { "code": "INVALID_UTF8", "message": "Input is not valid UTF-8." } }
```

## Правила расчёта (единые для движка, UI, отчётов и тестов)

- **Символы** — Unicode scalar values (суррогатная пара = 1, комбинируемые знаки считаются
  отдельно), пробелы и переводы строк включены.
- **Без пробелов** — исключаются все символы с Unicode `White_Space`.
- **Слова** — сегменты ICU word break iterator, содержащие букву (`Alphabetic`) или десятичную
  цифру. Пунктуация и пробелы словами не являются.
- **Строки** — CRLF/CR нормализуются в один перевод строки; пустая строка → 0; текст с
  завершающим переводом строки учитывает пустую логическую строку (`"a\n"` → 2).
- **Абзацы** — серии непустых строк; разделитель — одна или несколько пустых/whitespace-only строк.
- **Предложения (оценка)** — сегменты ICU sentence break iterator, содержащие букву/цифру.
- **Средняя длина слова** — сумма скаляров в словах / число слов (0 при 0 слов), 4 знака.
- **Время чтения** — `ceil(words / wpm)`, минимум 1 при `words > 0`, 0 при 0 слов.
- **Частота** — ключ = NFC → полный case folding → NFC (диакритика сохраняется: `cafe` ≠ `café`);
  показываемое слово — первое встреченное написание; сортировка: количество ↓, затем ключ ↑
  (порядок кодовых единиц UTF-16); `rank` = позиция 1..N; процент = count / denominator × 100,
  где denominator — все токены после фильтрации стоп-слов (0 → 0 %).
  `minimumFrequency` фильтрует таблицу, но не меняет denominator.
- Стоп-слова влияют только на таблицу частот и denominator, но не на общее число слов.

## Управление буфером

- Перед вызовом C# ставит `output = NULL`, `length = 0`.
- Буфер содержит 8-байтовый заголовок (magic + длина), указатель указывает за заголовок;
  `ts_free_buffer` проверяет реестр и magic: чужой/повторный указатель — безопасный no-op.
- C#: проверка статуса → проверка `length ≤ 64 MiB` → `Marshal.Copy` → строгое UTF-8
  декодирование → JSON → `ts_free_buffer` в `finally` (включая пути ошибок).
- Версия API проверяется при старте (`ts_get_api_version`); при несовместимости анализ не
  запускается и показывается локализованная ошибка.
