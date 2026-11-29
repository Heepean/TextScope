using System.Text;
using TextScope.Core;
using TextScope.Core.Enums;
using TextScope.Core.Models;
using TextScope.Infrastructure.Files;
using Xunit;

namespace TextScope.UnitTests;

public sealed class TextFileServiceTests
{
    private static TextFileService CreateService(FakeClock? clock = null) => new(clock ?? new FakeClock());

    [Fact]
    public async Task LoadAsync_DetectsUtf8WithoutBom()
    {
        using var workspace = new TempWorkspace();
        var path = workspace.File("utf8.txt");
        await File.WriteAllTextAsync(path, "Привет, мир", new UTF8Encoding(false));

        var result = await CreateService().LoadAsync(path);

        Assert.Equal(TextEncodingKind.Utf8NoBom, result.Encoding);
        Assert.Equal("Привет, мир", result.Text);
        Assert.Equal("utf8.txt", result.DisplayName);
    }

    [Fact]
    public async Task LoadAsync_DetectsUtf8Bom_AndStripsIt()
    {
        using var workspace = new TempWorkspace();
        var path = workspace.File("utf8bom.txt");
        await File.WriteAllTextAsync(path, "hello", new UTF8Encoding(true));

        var result = await CreateService().LoadAsync(path);

        Assert.Equal(TextEncodingKind.Utf8Bom, result.Encoding);
        Assert.Equal("hello", result.Text);
    }

    [Fact]
    public async Task LoadAsync_DetectsUtf16LeAndBe()
    {
        using var workspace = new TempWorkspace();
        var le = workspace.File("le.txt");
        var be = workspace.File("be.txt");
        await File.WriteAllTextAsync(le, "Тест LE", new UnicodeEncoding(false, true));
        await File.WriteAllTextAsync(be, "Тест BE", new UnicodeEncoding(true, true));

        var leResult = await CreateService().LoadAsync(le);
        var beResult = await CreateService().LoadAsync(be);

        Assert.Equal(TextEncodingKind.Utf16Le, leResult.Encoding);
        Assert.Equal("Тест LE", leResult.Text);
        Assert.Equal(TextEncodingKind.Utf16Be, beResult.Encoding);
        Assert.Equal("Тест BE", beResult.Text);
    }

    [Fact]
    public async Task LoadAsync_MissingFile_ThrowsFileNotFound()
    {
        using var workspace = new TempWorkspace();
        var exception = await Assert.ThrowsAsync<TextScopeException>(
            () => CreateService().LoadAsync(workspace.File("nope.txt")));
        Assert.Equal(AppErrorCode.FileNotFound, exception.Code);
        Assert.Equal("nope.txt", exception.MessageArguments[0]);
    }

    [Fact]
    public async Task LoadAsync_TooLargeFile_IsRejectedBeforeReading()
    {
        using var workspace = new TempWorkspace();
        var path = workspace.File("huge.txt");
        await using (var stream = File.Create(path))
        {
            stream.SetLength(AnalysisRules.MaxInputBytes + 1);
        }

        var exception = await Assert.ThrowsAsync<TextScopeException>(() => CreateService().LoadAsync(path));
        Assert.Equal(AppErrorCode.DocumentTooLarge, exception.Code);
    }

    [Fact]
    public async Task LoadAsync_EmptyFile_ReturnsEmptyText()
    {
        using var workspace = new TempWorkspace();
        var path = workspace.File("empty.txt");
        await File.WriteAllBytesAsync(path, Array.Empty<byte>());

        var result = await CreateService().LoadAsync(path);

        Assert.Equal(string.Empty, result.Text);
        Assert.Equal(0, result.ByteLength);
    }

    [Fact]
    public async Task LoadAsync_InvalidUtf8WithoutBom_RequiresEncodingChoice()
    {
        using var workspace = new TempWorkspace();
        var path = workspace.File("ansi.txt");
        /* "Привет" in Windows-1251: not valid UTF-8. */
        await File.WriteAllBytesAsync(path, new byte[] { 0xCF, 0xF0, 0xE8, 0xE2, 0xE5, 0xF2 });

        var exception = await Assert.ThrowsAsync<TextScopeException>(() => CreateService().LoadAsync(path));
        Assert.Equal(AppErrorCode.EncodingUndetectable, exception.Code);
        Assert.Equal("ansi.txt", exception.MessageArguments[0]);
    }

    [Fact]
    public async Task LoadAsync_WithForcedAnsiEncoding_DecodesCyrillic()
    {
        using var workspace = new TempWorkspace();
        var path = workspace.File("ansi.txt");
        await File.WriteAllBytesAsync(path, new byte[] { 0xCF, 0xF0, 0xE8, 0xE2, 0xE5, 0xF2 });

        var result = await CreateService().LoadAsync(path, TextEncodingChoice.Ansi);

        Assert.Equal("Привет", result.Text);
    }

    [Fact]
    public async Task LoadAsync_Utf16WithoutBom_IsRefusedRatherThanCorrupted()
    {
        using var workspace = new TempWorkspace();
        var path = workspace.File("utf16nobom.txt");
        await File.WriteAllBytesAsync(path, new UnicodeEncoding(false, false).GetBytes("Нет BOM"));

        var exception = await Assert.ThrowsAsync<TextScopeException>(() => CreateService().LoadAsync(path));
        Assert.Equal(AppErrorCode.EncodingUndetectable, exception.Code);
    }

    [Fact]
    public async Task LoadAsync_WithForcedUtf16_DecodesWithoutBom()
    {
        using var workspace = new TempWorkspace();
        var path = workspace.File("utf16nobom.txt");
        await File.WriteAllBytesAsync(path, new UnicodeEncoding(false, false).GetBytes("Нет BOM"));

        var result = await CreateService().LoadAsync(path, TextEncodingChoice.Utf16Le);

        Assert.Equal("Нет BOM", result.Text);
        Assert.Equal(TextEncodingKind.Utf16Le, result.Encoding);
    }

    [Theory]
    [InlineData(TextEncodingKind.Utf8NoBom)]
    [InlineData(TextEncodingKind.Utf8Bom)]
    [InlineData(TextEncodingKind.Utf16Le)]
    [InlineData(TextEncodingKind.Utf16Be)]
    public async Task SaveAsync_RoundTripsEverySupportedEncoding(TextEncodingKind encoding)
    {
        using var workspace = new TempWorkspace();
        var path = workspace.File("saved.txt");
        const string text = "Line 1\r\nПривет, 世界, مرحبا 😀\r\nEnd";
        var service = CreateService();

        await service.SaveAsync(path, text, encoding);
        var loaded = await service.LoadAsync(path);

        Assert.Equal(text, loaded.Text);
    }

    [Fact]
    public async Task SaveAsync_IsAtomicAndLeavesNoTemporaryFiles()
    {
        using var workspace = new TempWorkspace();
        var path = workspace.File("atomic.txt");
        var service = CreateService();
        await service.SaveAsync(path, "first", TextEncodingKind.Utf8NoBom);

        await service.SaveAsync(path, "second", TextEncodingKind.Utf8NoBom);

        Assert.Equal("second", await File.ReadAllTextAsync(path));
        var leftovers = Directory.GetFiles(workspace.Root, "*.tmp-*");
        Assert.Empty(leftovers);
    }

    [Fact]
    public async Task SaveAsync_DefaultsToUtf8WithoutBom()
    {
        using var workspace = new TempWorkspace();
        var path = workspace.File("nobom.txt");
        await CreateService().SaveAsync(path, "abc", TextEncodingKind.Utf8NoBom);

        var bytes = await File.ReadAllBytesAsync(path);
        Assert.Equal(new byte[] { 0x61, 0x62, 0x63 }, bytes);
    }

    [Fact]
    public async Task SaveAsync_WritesBomWhenRequested()
    {
        using var workspace = new TempWorkspace();
        var path = workspace.File("bom.txt");
        await CreateService().SaveAsync(path, "a", TextEncodingKind.Utf8Bom);

        var bytes = await File.ReadAllBytesAsync(path);
        Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF, 0x61 }, bytes);
    }

    [Fact]
    public async Task ProbeFallbacks_ProvidesASampleForEveryChoice()
    {
        using var workspace = new TempWorkspace();
        var path = workspace.File("probe.txt");
        await File.WriteAllBytesAsync(path, new byte[] { 0xCF, 0xF0, 0xE8, 0xE2, 0xE5, 0xF2 });

        var fallbacks = await CreateService().ProbeFallbacksAsync(path);

        Assert.Equal(4, fallbacks.Count);
        Assert.Contains(fallbacks, fallback => fallback.Choice == TextEncodingChoice.Ansi &&
                                               fallback.Sample.Contains("Привет", StringComparison.Ordinal));
    }

    [Fact]
    public async Task SaveAsync_ToMissingDirectory_CreatesIt()
    {
        using var workspace = new TempWorkspace();
        var path = Path.Combine(workspace.Root, "nested", "deeper", "out.txt");
        await CreateService().SaveAsync(path, "ok", TextEncodingKind.Utf8NoBom);

        Assert.True(File.Exists(path));
    }
}
