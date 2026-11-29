using TextScope.Core;
using TextScope.Core.Abstractions;
using TextScope.Core.Enums;
using TextScope.Core.Models;

namespace TextScope.Application.Services;

/// <summary>
/// Owns the currently open document and turns file operations into document state changes.
/// Confirmation of unsaved changes is a presentation concern: the caller must ask the user
/// before calling <see cref="ReplaceWithNew"/> or <see cref="ReplaceWithFileAsync"/>.
/// </summary>
public sealed class DocumentService
{
    private readonly ITextFileService _fileService;
    private readonly IClock _clock;
    private readonly IAppLogger _logger;
    private int _untitledCounter;
    private TextDocument _current;

    public DocumentService(ITextFileService fileService, IClock clock, IAppLogger logger)
    {
        _fileService = fileService;
        _clock = clock;
        _logger = logger;
        /* The display name of an untitled document is produced by the presentation layer so it
           can be localised; the neutral name is only a fallback. */
        _current = new TextDocument();
        _current.Reset("TextScope");
        _untitledCounter = 0;
    }

    public TextDocument Current => _current;

    public bool HasUnsavedChanges => _current.IsModified;

    public event EventHandler<TextDocument>? DocumentReplaced;

    /// <summary>Allocates the next untitled document number (1, 2, 3 ...).</summary>
    public int AllocateUntitledNumber() => ++_untitledCounter;

    public TextDocument ReplaceWithNew(string displayName)
    {
        var document = new TextDocument();
        document.Reset(displayName);
        _current = document;
        DocumentReplaced?.Invoke(this, document);
        return document;
    }

    public async Task<DocumentLoadResult> ReplaceWithFileAsync(string path, TextEncodingChoice? forcedEncoding = null,
        CancellationToken cancellationToken = default)
    {
        var loaded = await _fileService.LoadAsync(path, forcedEncoding, cancellationToken)
            .ConfigureAwait(false);

        var document = new TextDocument();
        document.AttachFile(path, loaded.DisplayName ?? Path.GetFileName(path), loaded.Text, loaded.Encoding,
            loaded.LoadedAt);
        _current = document;
        _logger.LogInformation($"Document opened: {Path.GetFileName(path)}, encoding={loaded.Encoding}, bytes={loaded.ByteLength}");
        DocumentReplaced?.Invoke(this, document);
        return loaded;
    }

    public async Task SaveAsync(CancellationToken cancellationToken = default)
    {
        if (!_current.HasPath)
        {
            throw new TextScopeException(AppErrorCode.SaveFailed, "The document has no path; use Save As.");
        }

        await SaveAsAsync(_current.FilePath!, cancellationToken).ConfigureAwait(false);
    }

    public async Task SaveAsAsync(string path, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        await _fileService.SaveAsync(path, _current.Text, _current.Encoding, cancellationToken)
            .ConfigureAwait(false);
        _current.MarkSaved(path, _current.Encoding, _clock.UtcNow);
        _logger.LogInformation($"Document saved: {Path.GetFileName(path)}, encoding={_current.Encoding}");
    }

    /// <summary>
    /// Clears the editor content of the current document. The document is marked as modified
    /// so the file on disk is only touched when the user saves again.
    /// </summary>
    public void ResetEditorContent()
    {
        _current.Text = string.Empty;
    }
}
