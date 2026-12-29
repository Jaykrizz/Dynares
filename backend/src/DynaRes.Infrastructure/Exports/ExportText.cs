using System.Text;
using DynaRes.Application.Templates;

namespace DynaRes.Infrastructure.Exports;

internal static class ExportText
{
    public const string ContactSeparator = "  |  ";

    /// <summary>Removes control characters that documents cannot hold.</summary>
    public static string Clean(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return "";
        }

        var builder = new StringBuilder(value.Length);
        foreach (var rune in value.EnumerateRunes())
        {
            if (rune.Value is '\t' or '\n' or '\r')
            {
                builder.Append(' ');
            }
            else if (rune.Value >= 0x20 && rune.Value is not (0x7F or 0xFFFE or 0xFFFF))
            {
                builder.Append(rune.ToString());
            }
        }

        return builder.ToString();
    }

    public static Uri? WebLink(string value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps) ? uri : null;

    public static bool IsHeader(DocumentBlock block) => block.Kind is BlockKinds.Name or BlockKinds.Headline or BlockKinds.Contact;

    public static string Heading(ResumeDocument doc, DocumentBlock block) =>
        doc.Layout.HeadingCase == "upper" ? Clean(block.Text).ToUpperInvariant() : Clean(block.Text);

    public static string HeadingColor(ResumeDocument doc) =>
        doc.Layout.AccentHeadings ? doc.Style.AccentColor : TemplateCatalog.Data.TextColor;
}
