using System.Text.Json;
using DynaRes.Domain.Resumes;

namespace DynaRes.Application.Templates;

public sealed record TemplateCatalogData(
    int Version,
    string DefaultTemplate,
    IReadOnlyDictionary<string, PageSize> PageSizes,
    IReadOnlyDictionary<string, TemplateFont> Fonts,
    IReadOnlyList<string> AccentColors,
    string TextColor,
    string MutedColor,
    IReadOnlyList<ResumeTemplate> Templates);

public sealed record PageSize(string Label, double WidthMm, double HeightMm);

public sealed record TemplateFont(string Label, string Category, string File, string DocumentFont, bool EmbedInDocx, string Css);

public sealed record ResumeTemplate(
    string Key,
    int Version,
    string Name,
    string Description,
    bool AtsFriendly,
    TemplateLayout Layout,
    ResolvedStyle Defaults,
    TemplateLimits Limits);

public sealed record TemplateLayout(
    string HeaderAlign,
    bool HeaderRule,
    double NameScale,
    double HeadingScale,
    string HeadingCase,
    bool HeadingRule,
    string EntryLayout,
    string TagStyle,
    bool AccentHeadings);

public sealed record TemplateLimits(
    IReadOnlyList<string> Fonts,
    IReadOnlyList<double> FontSize,
    IReadOnlyList<double> LineHeight,
    IReadOnlyList<double> SectionSpacing,
    IReadOnlyList<double> MarginMm);

public sealed record ResolvedStyle(
    string Font,
    double FontSize,
    double LineHeight,
    double SectionSpacing,
    double MarginMm,
    string AccentColor,
    string PageSize);

/// <summary>Template definitions shared by the preview and exports, loaded from shared/templates/templates.json.</summary>
public static class TemplateCatalog
{
    public static TemplateCatalogData Data { get; } = Load();

    public static ResumeTemplate? Find(string? key) => Data.Templates.FirstOrDefault(t => t.Key == key);

    public static ResumeTemplate FindOrDefault(string? key) => Find(key) ?? Find(Data.DefaultTemplate)!;

    /// <summary>Fills in defaults and keeps every value inside the template's limits.</summary>
    public static ResolvedStyle Resolve(ResumeTemplate template, ResumeStyle? style)
    {
        var d = template.Defaults;
        var l = template.Limits;
        return new ResolvedStyle(
            style?.Font is { } font && l.Fonts.Contains(font) ? font : d.Font,
            Clamp(style?.FontSize, d.FontSize, l.FontSize),
            Clamp(style?.LineHeight, d.LineHeight, l.LineHeight),
            Clamp(style?.SectionSpacing, d.SectionSpacing, l.SectionSpacing),
            Clamp(style?.MarginMm, d.MarginMm, l.MarginMm),
            style?.AccentColor is { } color && Data.AccentColors.Contains(color) ? color : d.AccentColor,
            style?.PageSize is { } size && Data.PageSizes.ContainsKey(size) ? size : d.PageSize);
    }

    private static double Clamp(double? value, double fallback, IReadOnlyList<double> range) =>
        value is { } v && double.IsFinite(v) ? Math.Clamp(v, range[0], range[1]) : fallback;

    private static TemplateCatalogData Load()
    {
        using var stream = typeof(TemplateCatalog).Assembly.GetManifestResourceStream("DynaRes.Templates.json")
            ?? throw new InvalidOperationException("Template definitions are missing.");
        return JsonSerializer.Deserialize<TemplateCatalogData>(stream, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
    }
}
