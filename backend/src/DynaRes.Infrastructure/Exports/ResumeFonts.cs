using System.Collections.Concurrent;
using DynaRes.Application.Templates;
using SkiaSharp;

namespace DynaRes.Infrastructure.Exports;

/// <summary>Bundled SIL Open Font License fonts from shared/fonts, shared by the preview and both exports.</summary>
internal static class ResumeFonts
{
    private static readonly ConcurrentDictionary<string, SKTypeface> Cache = new();

    public static SKTypeface Get(string fontKey, bool bold) => Load(Name(fontKey, bold));

    public static SKTypeface Fallback(bool bold) => Load($"NotoSans-{(bold ? "Bold" : "Regular")}");

    public static byte[] Bytes(string fontKey, bool bold)
    {
        var name = Name(fontKey, bold);
        using var stream = typeof(ResumeFonts).Assembly.GetManifestResourceStream($"DynaRes.Fonts.{name}.ttf")
            ?? throw new InvalidOperationException($"Font {name} is missing.");
        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        return memory.ToArray();
    }

    private static string Name(string fontKey, bool bold)
    {
        var file = TemplateCatalog.Data.Fonts.TryGetValue(fontKey, out var font) ? font.File : "LiberationSans";
        return $"{file}-{(bold ? "Bold" : "Regular")}";
    }

    private static SKTypeface Load(string name) => Cache.GetOrAdd(name, static n =>
    {
        using var stream = typeof(ResumeFonts).Assembly.GetManifestResourceStream($"DynaRes.Fonts.{n}.ttf")
            ?? throw new InvalidOperationException($"Font {n} is missing.");
        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        return SKTypeface.FromData(SKData.CreateCopy(memory.ToArray()));
    });
}
