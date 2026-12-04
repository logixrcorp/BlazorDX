using Microsoft.AspNetCore.Components.Rendering;

namespace BlazorDX.Components;

// The icons that no text glyph covers, as outlines on a 24-unit grid in the text's own colour and size. An emoji is
// a picture that differs per system and ignores the theme (DX-37).
internal static class Icon
{
    internal const string Calendar = "M4 6h16v14H4ZM4 11h16M8 3v5M16 3v5";
    internal const string Eye = "M2 12s4-7 10-7 10 7 10 7-4 7-10 7S2 12 2 12ZM9 12a3 3 0 1 0 6 0 3 3 0 1 0-6 0";
    internal const string EyeOff = Eye + "M4 21 20 3";
    internal const string File = "M6 3h8l5 5v13H6ZM14 3v5h5";
    internal const string Folder = "M3 20V5h6l2 3h10v12Z";
    internal const string Link = "M9 15l6-6M11 7l2-2a4 4 0 0 1 6 6l-2 2M13 17l-2 2a4 4 0 0 1-6-6l2-2";

    // Hidden from screen readers, or an image with the name label.
    internal static void Add(RenderTreeBuilder builder, int sequence, string path, string? label = null)
    {
        builder.OpenRegion(sequence);
        builder.OpenElement(0, "svg");
        builder.AddAttribute(1, "viewBox", "0 0 24 24");
        builder.AddAttribute(2, "width", "1.1em");
        builder.AddAttribute(3, "height", "1.1em");
        builder.AddAttribute(4, "fill", "none");
        builder.AddAttribute(5, "stroke", "currentColor");
        builder.AddAttribute(6, "stroke-width", "2");
        builder.AddAttribute(7, "stroke-linejoin", "round");
        builder.AddAttribute(8, "aria-hidden", label is null ? "true" : null);
        builder.AddAttribute(9, "role", label is null ? null : "img");
        builder.AddAttribute(10, "aria-label", label);
        builder.OpenElement(11, "path");
        builder.AddAttribute(12, "d", path);
        builder.CloseElement();
        builder.CloseElement();
        builder.CloseRegion();
    }
}
