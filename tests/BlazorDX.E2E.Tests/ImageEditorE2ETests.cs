using Microsoft.Playwright;
using Xunit;

namespace BlazorDX.E2E.Tests;

/// <summary>
/// Verifies the image editor in a real browser: that the canvas filter actually
/// rewrites pixels (not just applies a CSS class) — something bUnit, which has no
/// canvas, cannot check.
/// </summary>
[Collection("e2e")]
public sealed class ImageEditorE2ETests(PlaywrightFixture fx)
{
    [SkippableFact]
    public async Task Grayscale_rewrites_canvas_pixels()
    {
        Skip.IfNot(fx.Ready, fx.SkipReason);
        // The editor desaturates via the Canvas2D `ctx.filter = "grayscale(100%)"` API.
        // Playwright's WebKit build does not reliably apply canvas context filters, so the
        // pixels stay colored there. The behavior is verified on Chromium and Firefox.
        Skip.If(fx.BrowserName == "webkit",
            "Canvas2D ctx.filter (grayscale) is not reliably applied in Playwright's WebKit.");
        IPage page = await fx.NewPageAsync();
        await page.GotoInteractiveAsync($"{fx.BaseUrl}/imageeditor", "canvas.dx-imgedit-canvas");

        // Wait until the sample image has actually painted: a blank canvas reads transparent, and
        // its width is never 0 (DX-5). A click before the load finishes is undone:
        // the load resets every edit and repaints in colour.
        await page.WaitForFunctionAsync("""
            () => {
              const c = document.querySelector('canvas.dx-imgedit-canvas');
              return !!c && c.getContext('2d').getImageData(Math.floor(c.width / 2), Math.floor(c.height / 2), 1, 1).data[3] > 0;
            }
            """, null, new PageWaitForFunctionOptions { Timeout = 30_000 });

        // Colour before the click, grey after it: a blank or already-grey centre proves nothing.
        string why = await page.EvaluateAsync<string>("""
            async () => {
              const c = document.querySelector('canvas.dx-imgedit-canvas');
              const px = () => c.getContext('2d').getImageData(Math.floor(c.width / 2), Math.floor(c.height / 2), 1, 1).data;
              const gray = p => Math.abs(p[0] - p[1]) < 4 && Math.abs(p[1] - p[2]) < 4;   // R≈G≈B → grayscale
              if (gray(px())) return "The sample's centre pixel was already grey before Grayscale.";
              [...document.querySelectorAll('.dx-imgedit-btn')].find(b => b.textContent.trim() === 'Grayscale').click();
              for (let i = 0; i < 50 && !gray(px()); i++) await new Promise(r => setTimeout(r, 100));
              return gray(px()) ? "" : "Grayscale did not desaturate the canvas pixels.";
            }
            """);

        Assert.True(why.Length == 0, why);
    }
}
