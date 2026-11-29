using System.Collections.Concurrent;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using TextScope.Core.Enums;
using TextScope.Core.Models;
using TextScope.Core.Abstractions;
using TextScope.Core;

namespace TextScope.Infrastructure.Resources;

/// <summary>
/// Loads the bundled stop word lists from embedded JSON resources. No network access, no
/// language detection: the user picks the language explicitly. Languages without a bundled
/// list simply analyse without stop words.
/// </summary>
public sealed class StopWordProvider : IStopWordProvider
{
    private static readonly IReadOnlyDictionary<StopWordLanguage, string> Codes =
        new Dictionary<StopWordLanguage, string>
        {
            [StopWordLanguage.English] = "en",
            [StopWordLanguage.Ukrainian] = "uk",
            [StopWordLanguage.Russian] = "ru",
            [StopWordLanguage.German] = "de",
            [StopWordLanguage.French] = "fr",
            [StopWordLanguage.Spanish] = "es"
        };

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private readonly Assembly _assembly = typeof(StopWordProvider).Assembly;
    private readonly ConcurrentDictionary<StopWordLanguage, IReadOnlyList<string>> _cache = new();

    public IReadOnlyList<StopWordLanguage> AvailableLanguages { get; } = Codes.Keys.ToArray();

    public Task<IReadOnlyList<string>> GetStopWordsAsync(StopWordLanguage language,
        CancellationToken cancellationToken = default)
    {
        if (language == StopWordLanguage.None)
        {
            return Task.FromResult<IReadOnlyList<string>>(Array.Empty<string>());
        }

        if (_cache.TryGetValue(language, out var cached))
        {
            return Task.FromResult(cached);
        }

        return Task.Run(() => LoadResource(language), cancellationToken);
    }

    /// <summary>Reads and caches a language pack. Exposed for tests.</summary>
    internal IReadOnlyList<string> LoadResource(StopWordLanguage language)
    {
        if (_cache.TryGetValue(language, out var cached))
        {
            return cached;
        }

        if (!Codes.TryGetValue(language, out var code))
        {
            throw new TextScopeException(AppErrorCode.StopWordsLoadFailed,
                $"No stop word language pack exists for {language}.", null, language.ToString());
        }

        var resourceName = _assembly.GetManifestResourceNames()
            .FirstOrDefault(name => name.EndsWith($".StopWords.{code}.json", StringComparison.Ordinal));
        if (resourceName is null)
        {
            throw new TextScopeException(AppErrorCode.StopWordsLoadFailed,
                $"The embedded stop word resource for '{code}' is missing.", null, code);
        }

        try
        {
            using var stream = _assembly.GetManifestResourceStream(resourceName)
                               ?? throw new TextScopeException(AppErrorCode.StopWordsLoadFailed,
                                   $"The embedded stop word resource for '{code}' could not be opened.", null, code);
            using var reader = new StreamReader(stream);
            var json = reader.ReadToEnd();
            var file = JsonSerializer.Deserialize<StopWordFile>(json, JsonOptions);

            if (file?.Words is null)
            {
                throw new TextScopeException(AppErrorCode.StopWordsLoadFailed,
                    $"The stop word resource for '{code}' contains no words.", null, code);
            }

            if (!string.IsNullOrEmpty(file.Language) &&
                !string.Equals(file.Language, code, StringComparison.OrdinalIgnoreCase))
            {
                throw new TextScopeException(AppErrorCode.StopWordsLoadFailed,
                    $"The stop word resource for '{code}' declares language '{file.Language}'.", null, code);
            }

            var words = file.Words
                .Where(word => !string.IsNullOrWhiteSpace(word))
                .Select(word => word.Trim())
                .Distinct(StringComparer.Ordinal)
                .ToArray();

            _cache[language] = words;
            return words;
        }
        catch (JsonException exception)
        {
            throw new TextScopeException(AppErrorCode.StopWordsLoadFailed,
                $"The stop word resource for '{code}' is not valid JSON.", exception, code);
        }
    }

    internal sealed class StopWordFile
    {
        [JsonPropertyName("language")]
        public string? Language { get; set; }

        [JsonPropertyName("name")]
        public string? Name { get; set; }

        [JsonPropertyName("source")]
        public string? Source { get; set; }

        [JsonPropertyName("license")]
        public string? License { get; set; }

        [JsonPropertyName("words")]
        public List<string>? Words { get; set; }
    }
}
