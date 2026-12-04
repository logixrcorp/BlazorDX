using System.Runtime.CompilerServices;
using Bunit;

namespace BlazorDX.Components.Tests;

internal static class WaitTimeout
{
    /// <summary>bUnit waits 1 s by default, and a busy CI runner can take longer to give a test a thread.</summary>
    [ModuleInitializer]
    internal static void Raise() => BunitContext.DefaultWaitTimeout = TimeSpan.FromSeconds(15);
}
