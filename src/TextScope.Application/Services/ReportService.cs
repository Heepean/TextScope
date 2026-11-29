using TextScope.Core.Abstractions;
using TextScope.Core.Enums;
using TextScope.Core.Models;

namespace TextScope.Application.Services;

/// <summary>Selects an exporter and builds the report context.</summary>
public sealed class ReportService
{
    private readonly IReportExporter[] _exporters;

    public ReportService(IEnumerable<IReportExporter> exporters)
    {
        ArgumentNullException.ThrowIfNull(exporters);
        _exporters = exporters.ToArray();
        if (_exporters.Length == 0)
        {
            throw new ArgumentException("At least one exporter is required.", nameof(exporters));
        }
    }

    public IReadOnlyList<IReportExporter> Exporters => _exporters;

    public IReportExporter GetExporter(ExportFormat format)
    {
        return _exporters.FirstOrDefault(exporter => exporter.Format == format)
               ?? throw new TextScopeException(AppErrorCode.ExportFailed,
                   $"No exporter is registered for {format}.");
    }

    public Task ExportAsync(TextAnalysisResult result, ExportFormat format, string targetPath,
        CsvDelimiter delimiter = CsvDelimiter.Comma, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentException.ThrowIfNullOrWhiteSpace(targetPath);

        var exporter = GetExporter(format);
        var context = new ReportExportContext
        {
            Result = result,
            CsvDelimiter = delimiter
        };
        return exporter.ExportAsync(context, targetPath, cancellationToken);
    }
}
