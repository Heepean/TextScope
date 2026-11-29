using System.Text;
using TextScope.Core.Abstractions;
using TextScope.Core.Enums;
using TextScope.Core.Models;
using TextScope.Infrastructure.Export;
using Xunit;

namespace TextScope.UnitTests;

public sealed class ExportTests
{
    private static readonly string[] RecordTypes = { "RecordType", "Metadata", "Statistic", "Word" };

    private static ReportExportContext CreateContext(CsvDelimiter delimiter = CsvDelimiter.Comma)
        => new() { Result = SampleResults.Create(), CsvDelimiter = delimiter };

    [Fact]
    public void Csv_HasDocumentedHeaderAndRecords()
    {
        var csv = CsvReportExporter.BuildCsv(CreateContext(), CsvDelimiter.Comma);
        var lines = csv.Split("\r\n", StringSplitOptions.RemoveEmptyEntries);

        Assert.Equal("RecordType,Name,Value,Percentage,Rank", lines[0]);
        Assert.Contains("Metadata,application,TextScope,,", lines);
        Assert.Contains("Statistic,characters,18,,", lines);
        Assert.Contains("Word,Alpha,2,66.6667,1", lines);
        Assert.Contains("Word,beta,1,33.3333,2", lines);
    }

    [Fact]
    public void Csv_UsesTheRequestedDelimiter()
    {
        var csv = CsvReportExporter.BuildCsv(CreateContext(CsvDelimiter.Semicolon), CsvDelimiter.Semicolon);
        Assert.StartsWith("RecordType;Name;Value;Percentage;Rank", csv, StringComparison.Ordinal);
        Assert.Contains("Statistic;words;3;;", csv, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("plain", "plain")]
    [InlineData("with,comma", "\"with,comma\"")]
    [InlineData("with;semicolon", "with;semicolon")]
    [InlineData("with\"quote", "\"with\"\"quote\"")]
    [InlineData("with\nnewline", "\"with\nnewline\"")]
    public void Csv_EscapesValuesAccordingToRfc4180(string input, string expected)
    {
        Assert.Equal(expected, CsvReportExporter.Escape(input, ","));
    }

    [Fact]
    public void Csv_KeepsCyrillicAndNonLatinText()
    {
        var result = SampleResults.Create() with
        {
            TopWords = new[]
            {
                new WordFrequency { Word = "Привет", NormalizedWord = "привет", Count = 5, Percentage = 50, Rank = 1 },
                new WordFrequency { Word = "世界", NormalizedWord = "世界", Count = 3, Percentage = 30, Rank = 2 }
            }
        };
        var csv = CsvReportExporter.BuildCsv(new ReportExportContext { Result = result }, CsvDelimiter.Comma);

        Assert.Contains("Word,Привет,5,50.0000,1", csv, StringComparison.Ordinal);
        Assert.Contains("Word,世界,3,30.0000,2", csv, StringComparison.Ordinal);
    }

    [Fact]
    public async Task CsvFile_StartsWithUtf8Bom()
    {
        using var workspace = new TempWorkspace();
        var path = workspace.File("report.csv");
        var exporter = new CsvReportExporter();

        await exporter.ExportAsync(CreateContext(), path);

        var bytes = await File.ReadAllBytesAsync(path);
        Assert.True(bytes.Length > 3);
        Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF }, bytes.Take(3).ToArray());
    }

    [Fact]
    public void Txt_ContainsEveryRequiredSection()
    {
        var report = TxtReportExporter.BuildReport(CreateContext());

        Assert.Contains("TextScope 1.0.0", report, StringComparison.Ordinal);
        Assert.Contains("sample.txt", report, StringComparison.Ordinal);
        Assert.Contains("Параметры анализа", report, StringComparison.Ordinal);
        Assert.Contains("Общая статистика", report, StringComparison.Ordinal);
        Assert.Contains("Частота слов", report, StringComparison.Ordinal);
        Assert.Contains("Alpha", report, StringComparison.Ordinal);
        Assert.Contains("66.6667", report, StringComparison.Ordinal);
    }

    [Fact]
    public void Txt_EmptyFrequencyTableHasAnExplicitMessage()
    {
        var result = SampleResults.Create() with { TopWords = Array.Empty<WordFrequency>() };
        var report = TxtReportExporter.BuildReport(new ReportExportContext { Result = result });

        Assert.Contains("нет данных", report, StringComparison.Ordinal);
    }

    [Fact]
    public async Task BothExporters_WriteToTheRequestedPath()
    {
        using var workspace = new TempWorkspace();
        var txtPath = workspace.File("report.txt");
        var csvPath = workspace.File("report.csv");

        await new TxtReportExporter().ExportAsync(CreateContext(), txtPath);
        await new CsvReportExporter().ExportAsync(CreateContext(), csvPath);

        Assert.True(new FileInfo(txtPath).Length > 100);
        Assert.True(new FileInfo(csvPath).Length > 100);
    }

    [Fact]
    public void ReportService_SelectsTheExporterByFormat()
    {
        var service = new TextScope.Application.Services.ReportService(new IReportExporter[]
        {
            new TxtReportExporter(),
            new CsvReportExporter()
        });

        Assert.Equal(ExportFormat.Txt, service.GetExporter(ExportFormat.Txt).Format);
        Assert.Equal(".csv", service.GetExporter(ExportFormat.Csv).FileExtension);
        Assert.Equal(2, service.Exporters.Count);
    }

    [Fact]
    public void Csv_IsReadableWithTheDocumentedSchema()
    {
        var csv = CsvReportExporter.BuildCsv(CreateContext(), CsvDelimiter.Semicolon);
        var rows = csv.Split("\r\n", StringSplitOptions.RemoveEmptyEntries);

        foreach (var row in rows)
        {
            var columns = row.Split(';');
            Assert.Equal(5, columns.Length);
            Assert.Contains(columns[0], RecordTypes);
        }
    }
}
