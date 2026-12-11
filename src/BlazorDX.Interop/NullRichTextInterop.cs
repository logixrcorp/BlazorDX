using Microsoft.Extensions.Logging;

namespace BlazorDX.Interop;

/// <summary>
/// Off-browser rich-text bridge (static SSR, prerendering, Interactive Server), where
/// there is no DOM to format or read: reads return empty strings. With a logger, the
/// first skipped call logs a warning.
/// </summary>
public sealed class NullRichTextInterop : IRichTextInterop
{
    private const string Edit =
        "rich-text editing in DxRichTextEditor (formatting, links, images, find, and reading or setting its HTML)";

    private readonly SkippedFeatureLog log;

    /// <summary>A bridge that skips without logging.</summary>
    public NullRichTextInterop() => log = new(null);

    /// <summary>A bridge that logs one warning per feature it skips (dependency injection picks this one).</summary>
    public NullRichTextInterop(ILogger<NullRichTextInterop> logger) => log = new(logger);

    public ValueTask EnsureLoadedAsync() => ValueTask.CompletedTask;

    public ValueTask ExecAsync(string command, string value) => log.Skip(Edit);

    public ValueTask CreateLinkAsync() => log.Skip(Edit);

    public ValueTask<string> PromptLinkAsync() => log.Skip(Edit, string.Empty);

    public ValueTask ApplyColorAsync(string command, string color) => log.Skip(Edit);

    public ValueTask<int> FindInEditorAsync(string elementId, string query, bool forward, bool caseSensitive) =>
        log.Skip(Edit, 0);

    public ValueTask<string> GetTableCellAsync(string elementId) => log.Skip(Edit, string.Empty);

    public ValueTask<string> GetSelectionRangeAsync(string elementId) => log.Skip(Edit, string.Empty);

    public ValueTask SetSelectionRangeAsync(string elementId, int containerIndex, int start, int end) =>
        log.Skip(Edit);

    public ValueTask<string> PickImageAsync() => log.Skip(Edit, string.Empty);

    public ValueTask<string> GetHtmlAsync(string elementId) => log.Skip(Edit, string.Empty);

    public ValueTask SetHtmlAsync(string elementId, string html) => log.Skip(Edit);

    public ValueTask FocusAsync(string elementId) => log.Skip(Edit);

    public ValueTask SubscribeShortcutsAsync(string elementId, Action<string> onShortcut) => log.Skip(Edit);

    public ValueTask<string> GetFormatStateAsync() => log.Skip(Edit, string.Empty);

    public ValueTask SubscribeSelectionAsync(string elementId, Action<string> onSelectionChange) => log.Skip(Edit);
}
