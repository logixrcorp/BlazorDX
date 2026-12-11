using Microsoft.Extensions.Logging;

namespace BlazorDX.Interop;

/// <summary>
/// How the Null* bridges say what they skipped. They serve every component that is not running in
/// the browser: during prerendering no bridge call is made, but on Interactive Server every call is
/// a feature that does nothing. Each feature is logged once per bridge, so once per circuit, as a
/// warning that names it.
/// </summary>
internal sealed class SkippedFeatureLog(ILogger? logger)
{
    private readonly HashSet<string> logged = new(StringComparer.Ordinal);

    public ValueTask Skip(string feature)
    {
        Log(feature);
        return ValueTask.CompletedTask;
    }

    public ValueTask<T> Skip<T>(string feature, T result)
    {
        Log(feature);
        return ValueTask.FromResult(result);
    }

    private void Log(string feature)
    {
        if (logger is null)
        {
            return;
        }

        lock (logged)
        {
            if (!logged.Add(feature))
            {
                return;
            }
        }

        logger.LogWarning(
            "BlazorDX skipped {Feature}: that needs the browser, and this component is not running in it. BlazorDX components need Interactive WebAssembly (or Auto once it runs on WebAssembly); on Interactive Server their browser features do nothing.",
            feature);
    }
}
