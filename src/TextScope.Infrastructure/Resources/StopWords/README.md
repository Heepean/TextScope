# Bundled stop word lists

Each `*.json` file is one language pack. Format:

```json
{
  "language": "en",
  "name": "English",
  "source": "…",
  "license": "…",
  "words": ["the", "a", "and"]
}
```

Rules:

- `language` must match the file name and `StopWordLanguages.ToCode`.
- `source` and `license` are mandatory metadata: the lists shipped here were authored for
  TextScope (hand-curated common function words) and are released under the project MIT
  licence. No third party list was copied.
- Adding a language = adding `<code>.json` plus extending `StopWordLanguages` and the native
  `IsSupportedStopWordLanguage` allow list. No network access is ever required.

Supported in 1.0.0: `en`, `uk`, `ru`, `de`, `fr`, `es`.
