using System.Globalization;
using System.Text.Json;
using DynaRes.Domain.Resumes;

namespace DynaRes.Application.Templates;

/// <summary>
/// A resume turned into an ordered list of layout blocks. The preview builds the same blocks
/// (frontend/src/app/features/templates/resume-document.ts), and exports will render from them.
/// </summary>
public sealed record ResumeDocument(string TemplateKey, int TemplateVersion, TemplateLayout Layout, ResolvedStyle Style, IReadOnlyList<DocumentBlock> Blocks);

public sealed record DocumentBlock(string Kind)
{
    public string? SectionId { get; init; }
    public string Text { get; init; } = "";
    public string? Secondary { get; init; }
    public string? Meta { get; init; }
    public string? Url { get; init; }
    public IReadOnlyList<string>? Items { get; init; }
}

public static class BlockKinds
{
    public const string Name = "name";
    public const string Headline = "headline";
    public const string Contact = "contact";
    public const string Heading = "heading";
    public const string Paragraph = "paragraph";
    public const string Entry = "entry";
    public const string Bullet = "bullet";
    public const string Tags = "tags";
    public const string Field = "field";
}

public static class ResumeDocumentBuilder
{
    private static readonly string[] Months = ["Jan", "Feb", "Mar", "Apr", "May", "Jun", "Jul", "Aug", "Sep", "Oct", "Nov", "Dec"];

    public static ResumeDocument Build(ResumeContent content, string? templateKey)
    {
        var template = TemplateCatalog.FindOrDefault(templateKey);
        var blocks = new List<DocumentBlock>();
        var c = content.Contact;

        if (Has(c.FullName))
        {
            blocks.Add(new(BlockKinds.Name) { Text = c.FullName.Trim() });
        }

        if (Has(c.Headline))
        {
            blocks.Add(new(BlockKinds.Headline) { Text = c.Headline.Trim() });
        }

        var contact = new List<string>();
        contact.AddRange(new[] { c.Email, c.Phone, c.Location }.Where(Has).Select(v => v.Trim()));
        foreach (var link in c.Links)
        {
            var text = Join(": ", link.Label, link.Url);
            if (text.Length > 0)
            {
                contact.Add(text);
            }
        }

        foreach (var field in c.CustomFields)
        {
            var value = FormatValue(field.Value);
            if (value.Length > 0)
            {
                contact.Add(Join(": ", field.Label, value));
            }
        }

        if (contact.Count > 0)
        {
            blocks.Add(new(BlockKinds.Contact) { Items = contact });
        }

        foreach (var section in content.Sections.Where(s => s.Visible))
        {
            var body = new List<DocumentBlock>();
            Paragraphs(body, section.Id, section.Text);
            Fields(body, section.Id, section.CustomFields);
            foreach (var entry in section.Entries)
            {
                Entry(body, section.Id, entry);
            }

            if (body.Count == 0)
            {
                continue;
            }

            blocks.Add(new(BlockKinds.Heading) { SectionId = section.Id, Text = section.Title.Trim() });
            blocks.AddRange(body);
        }

        return new ResumeDocument(template.Key, template.Version, template.Layout, TemplateCatalog.Resolve(template, content.Style), blocks);
    }

    private static void Entry(List<DocumentBlock> blocks, string sectionId, ResumeEntry e)
    {
        var title = e.Title.Trim();
        var subtitle = e.Subtitle.Trim();
        var meta = Join(" · ", e.Location, DateRange(e));
        var url = e.Url.Trim();
        if (title.Length + subtitle.Length + meta.Length + url.Length > 0)
        {
            blocks.Add(new(BlockKinds.Entry)
            {
                SectionId = sectionId,
                Text = title,
                Secondary = NullIfEmpty(subtitle),
                Meta = NullIfEmpty(meta),
                Url = NullIfEmpty(url),
            });
        }

        Paragraphs(blocks, sectionId, e.Description);
        foreach (var bullet in e.Bullets.Where(Has))
        {
            blocks.Add(new(BlockKinds.Bullet) { SectionId = sectionId, Text = bullet.Trim() });
        }

        var tags = e.Tags.Where(Has).Select(t => t.Trim()).ToList();
        if (tags.Count > 0)
        {
            blocks.Add(new(BlockKinds.Tags) { SectionId = sectionId, Items = tags });
        }

        Fields(blocks, sectionId, e.CustomFields);
    }

    private static void Paragraphs(List<DocumentBlock> blocks, string sectionId, string text)
    {
        foreach (var line in text.Split('\n'))
        {
            if (Has(line))
            {
                blocks.Add(new(BlockKinds.Paragraph) { SectionId = sectionId, Text = line.Trim() });
            }
        }
    }

    private static void Fields(List<DocumentBlock> blocks, string sectionId, IReadOnlyList<CustomField> fields)
    {
        foreach (var field in fields)
        {
            var value = FormatValue(field.Value);
            if (value.Length > 0)
            {
                blocks.Add(new(BlockKinds.Field) { SectionId = sectionId, Text = value, Secondary = NullIfEmpty(field.Label.Trim()) });
            }
        }
    }

    public static string FormatValue(JsonElement? value)
    {
        if (value is not { } v)
        {
            return "";
        }

        return v.ValueKind switch
        {
            JsonValueKind.String => v.GetString()!.Trim(),
            JsonValueKind.Number => v.GetDouble().ToString(CultureInfo.InvariantCulture),
            JsonValueKind.True => "Yes",
            JsonValueKind.False => "No",
            JsonValueKind.Array => string.Join(", ", v.EnumerateArray().Select(i => FormatValue(i)).Where(s => s.Length > 0)),
            _ => "",
        };
    }

    private static string DateRange(ResumeEntry e)
    {
        var start = FormatDate(e.StartDate);
        var end = e.IsCurrent ? "Present" : FormatDate(e.EndDate);
        return Join(" – ", start, end);
    }

    private static string FormatDate(string? date)
    {
        if (string.IsNullOrEmpty(date))
        {
            return "";
        }

        var parts = date.Split('-');
        return parts.Length == 2 && int.TryParse(parts[1], out var month) && month is >= 1 and <= 12
            ? $"{Months[month - 1]} {parts[0]}"
            : date;
    }

    private static bool Has(string? value) => !string.IsNullOrWhiteSpace(value);

    private static string? NullIfEmpty(string value) => value.Length == 0 ? null : value;

    private static string Join(string separator, params string[] values) =>
        string.Join(separator, values.Where(Has).Select(v => v.Trim()));
}
