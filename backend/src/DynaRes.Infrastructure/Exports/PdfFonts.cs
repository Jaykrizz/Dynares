using System.Collections.Concurrent;
using SkiaSharp;

namespace DynaRes.Infrastructure.Exports;

/// <summary>Bundled SIL Open Font License fonts, so PDFs look the same on every server.</summary>
internal static class PdfFonts
{
    private static readonly Dictionary<string, string> Families = new()
    {
        ["sans"] = "LiberationSans",
        ["modern"] = "Inter",
        ["serif"] = "NotoSerif",
        ["classic-serif"] = "LiberationSerif",
    };

    private static readonly ConcurrentDictionary<string, SKTypeface> Cache = new();

    public static SKTypeface Get(string fontKey, bool bold) =>
        Load($"{Families.GetValueOrDefault(fontKey, "LiberationSans")}-{(bold ? "Bold" : "Regular")}");

    public static SKTypeface Fallback(bool bold) => Load($"NotoSans-{(bold ? "Bold" : "Regular")}");

    private static SKTypeface Load(string name) => Cache.GetOrAdd(name, static n =>
    {
        using var stream = typeof(PdfFonts).Assembly.GetManifestResourceStream($"DynaRes.Fonts.{n}.ttf")
            ?? throw new InvalidOperationException($"Font {n} is missing.");
        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        return SKTypeface.FromData(SKData.CreateCopy(memory.ToArray()));
    });
}
