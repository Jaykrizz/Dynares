using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using DynaRes.Application.Templates;
using DynaRes.Domain.Resumes;

namespace DynaRes.Application.Resumes;

public static class ResumeLimits
{
    public const int MaxResumesPerUser = 100;
    public const int MaxContentBytes = 256 * 1024;
    public const int MaxSections = 30;
    public const int MaxEntriesPerSection = 50;
    public const int MaxCustomFields = 30;
    public const int MaxBullets = 30;
    public const int MaxTags = 50;
    public const int MaxLinks = 10;
    public const int ShortText = 200;
    public const int LongText = 5000;
    public const int BulletText = 1000;
    public const int UrlText = 2048;
}

public sealed partial class ResumeValidator
{
    private readonly Dictionary<string, List<string>> _errors = [];

    public bool IsValid => _errors.Count == 0;

    public IReadOnlyDictionary<string, string[]> Errors => _errors.ToDictionary(e => e.Key, e => e.Value.ToArray());

    public void Add(string path, string message)
    {
        if (!_errors.TryGetValue(path, out var list))
        {
            _errors[path] = list = [];
        }

        list.Add(message);
    }

    public void Title(string? title, string path = "title")
    {
        if (string.IsNullOrWhiteSpace(title))
        {
            Add(path, "Enter a title.");
        }
        else if (title.Trim().Length > Resume.TitleMaxLength)
        {
            Add(path, $"Use at most {Resume.TitleMaxLength} characters.");
        }
        else if (title.Any(char.IsControl))
        {
            Add(path, "Remove control characters.");
        }
    }

    public void TemplateKey(string? key, string path = "templateKey")
    {
        if (TemplateCatalog.Find(key) is null)
        {
            Add(path, "Choose one of the available templates.");
        }
    }

    public void Style(string? templateKey, ResumeStyle? style, string path = "content.style")
    {
        var template = TemplateCatalog.Find(templateKey);
        if (style is null || template is null)
        {
            return;
        }

        var l = template.Limits;
        if (style.Font is not null && !l.Fonts.Contains(style.Font))
        {
            Add($"{path}.font", "This font is not available for this template.");
        }

        Range(style.FontSize, l.FontSize, $"{path}.fontSize");
        Range(style.LineHeight, l.LineHeight, $"{path}.lineHeight");
        Range(style.SectionSpacing, l.SectionSpacing, $"{path}.sectionSpacing");
        Range(style.MarginMm, l.MarginMm, $"{path}.marginMm");

        if (style.AccentColor is not null && !TemplateCatalog.Data.AccentColors.Contains(style.AccentColor))
        {
            Add($"{path}.accentColor", "Choose one of the available colors.");
        }

        if (style.PageSize is not null && !TemplateCatalog.Data.PageSizes.ContainsKey(style.PageSize))
        {
            Add($"{path}.pageSize", "Choose one of the available page sizes.");
        }
    }

    private void Range(double? value, IReadOnlyList<double> range, string path)
    {
        if (value is { } v && (!double.IsFinite(v) || v < range[0] || v > range[1]))
        {
            Add(path, $"Use a value from {range[0].ToString(CultureInfo.InvariantCulture)} to {range[1].ToString(CultureInfo.InvariantCulture)}.");
        }
    }

    public void Content(ResumeContent? content, string path = "content")
    {
        if (content is null)
        {
            Add(path, "Content is required.");
            return;
        }

        if (content.SchemaVersion != ResumeContent.CurrentSchemaVersion)
        {
            Add($"{path}.schemaVersion", $"Supported schema version is {ResumeContent.CurrentSchemaVersion}.");
        }

        Contact(content.Contact, $"{path}.contact");

        var sections = List(content.Sections, $"{path}.sections", ResumeLimits.MaxSections);
        UniqueIds(sections.Select(s => s.Id), $"{path}.sections");
        var seenStandard = new HashSet<string>();
        for (var i = 0; i < sections.Count; i++)
        {
            var section = sections[i];
            var p = $"{path}.sections[{i}]";
            Id(section.Id, $"{p}.id");
            if (!SectionTypes.IsKnown(section.Type))
            {
                Add($"{p}.type", "Unknown section type.");
            }
            else if (section.Type != SectionTypes.Custom && !seenStandard.Add(section.Type))
            {
                Add($"{p}.type", $"Only one '{section.Type}' section is allowed.");
            }

            Required(section.Title, $"{p}.title", ResumeLimits.ShortText);
            Text(section.Text, $"{p}.text", ResumeLimits.LongText);
            CustomFields(section.CustomFields, $"{p}.customFields");

            var entries = List(section.Entries, $"{p}.entries", ResumeLimits.MaxEntriesPerSection);
            UniqueIds(entries.Select(e => e.Id), $"{p}.entries");
            for (var j = 0; j < entries.Count; j++)
            {
                Entry(entries[j], $"{p}.entries[{j}]");
            }
        }
    }

    private void Contact(ContactInfo? contact, string p)
    {
        if (contact is null)
        {
            Add(p, "Contact is required.");
            return;
        }

        Text(contact.FullName, $"{p}.fullName");
        Text(contact.Headline, $"{p}.headline");
        Text(contact.Email, $"{p}.email", 256);
        Text(contact.Phone, $"{p}.phone", 50);
        Text(contact.Location, $"{p}.location");
        CustomFields(contact.CustomFields, $"{p}.customFields");

        var links = List(contact.Links, $"{p}.links", ResumeLimits.MaxLinks);
        UniqueIds(links.Select(l => l.Id), $"{p}.links");
        for (var i = 0; i < links.Count; i++)
        {
            var lp = $"{p}.links[{i}]";
            Id(links[i].Id, $"{lp}.id");
            Text(links[i].Label, $"{lp}.label");
            Url(links[i].Url, $"{lp}.url");
        }
    }

    private void Entry(ResumeEntry entry, string p)
    {
        Id(entry.Id, $"{p}.id");
        Text(entry.Title, $"{p}.title");
        Text(entry.Subtitle, $"{p}.subtitle");
        Text(entry.Location, $"{p}.location");
        Url(entry.Url, $"{p}.url");
        Text(entry.Description, $"{p}.description", ResumeLimits.LongText);

        var start = Date(entry.StartDate, $"{p}.startDate");
        var end = Date(entry.EndDate, $"{p}.endDate");
        if (entry.IsCurrent && !string.IsNullOrEmpty(entry.EndDate))
        {
            Add($"{p}.endDate", "A current entry cannot have an end date.");
        }
        else if (start is not null && end is not null && EndOf(entry.EndDate!, end.Value) < start.Value)
        {
            Add($"{p}.endDate", "The end date is before the start date.");
        }

        Strings(entry.Bullets, $"{p}.bullets", ResumeLimits.MaxBullets, ResumeLimits.BulletText);
        Strings(entry.Tags, $"{p}.tags", ResumeLimits.MaxTags, 100);
        CustomFields(entry.CustomFields, $"{p}.customFields");
    }

    private void CustomFields(IReadOnlyList<CustomField>? fields, string p)
    {
        var list = List(fields, p, ResumeLimits.MaxCustomFields);
        UniqueIds(list.Select(f => f.Id), p);
        for (var i = 0; i < list.Count; i++)
        {
            var field = list[i];
            var fp = $"{p}[{i}]";
            Id(field.Id, $"{fp}.id");
            Required(field.Label, $"{fp}.label", ResumeLimits.ShortText);
            if (field.Type is null || !KeyPattern().IsMatch(field.Type))
            {
                Add($"{fp}.type", "Use lowercase letters, numbers, and hyphens.");
            }

            if (field.Value is { } value)
            {
                CustomValue(value, $"{fp}.value");
            }
        }
    }

    private void CustomValue(JsonElement value, string p)
    {
        if (value.ValueKind == JsonValueKind.Array)
        {
            if (value.GetArrayLength() > ResumeLimits.MaxTags)
            {
                Add(p, $"Use at most {ResumeLimits.MaxTags} values.");
                return;
            }

            var i = 0;
            foreach (var item in value.EnumerateArray())
            {
                Scalar(item, $"{p}[{i++}]");
            }

            return;
        }

        Scalar(value, p);
    }

    private void Scalar(JsonElement value, string p)
    {
        switch (value.ValueKind)
        {
            case JsonValueKind.String:
                Text(value.GetString(), p, ResumeLimits.LongText);
                break;
            case JsonValueKind.Number or JsonValueKind.True or JsonValueKind.False or JsonValueKind.Null or JsonValueKind.Undefined:
                break;
            default:
                Add(p, "Use text, a number, true or false, or a list of those.");
                break;
        }
    }

    private IReadOnlyList<T> List<T>(IReadOnlyList<T>? items, string p, int max) where T : class
    {
        if (items is null)
        {
            Add(p, "Use an empty list instead of null.");
            return [];
        }

        if (items.Count > max)
        {
            Add(p, $"Use at most {max} items.");
            return [];
        }

        if (items.Any(i => i is null))
        {
            Add(p, "Items cannot be null.");
            return [];
        }

        return items;
    }

    private void Strings(IReadOnlyList<string>? items, string p, int max, int maxLength)
    {
        var list = List(items, p, max);
        for (var i = 0; i < list.Count; i++)
        {
            Text(list[i], $"{p}[{i}]", maxLength);
        }
    }

    private void UniqueIds(IEnumerable<string> ids, string p)
    {
        var seen = new HashSet<string>();
        if (ids.Any(id => id is not null && !seen.Add(id)))
        {
            Add(p, "Each item needs a unique id.");
        }
    }

    private void Id(string? id, string p)
    {
        if (id is null || !IdPattern().IsMatch(id))
        {
            Add(p, "Use an id of 1 to 64 letters, numbers, hyphens, or underscores.");
        }
    }

    private void Required(string? value, string p, int max)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            Add(p, "This field is required.");
            return;
        }

        Text(value, p, max);
    }

    private void Text(string? value, string p, int max = ResumeLimits.ShortText)
    {
        if (value is null)
        {
            Add(p, "Use an empty string instead of null.");
        }
        else if (value.Length > max)
        {
            Add(p, $"Use at most {max} characters.");
        }
        else if (value.Any(c => char.IsControl(c) && c is not ('\n' or '\r' or '\t')))
        {
            Add(p, "Remove control characters.");
        }
    }

    private void Url(string? value, string p)
    {
        Text(value, p, ResumeLimits.UrlText);
        if (string.IsNullOrEmpty(value))
        {
            return;
        }

        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            Add(p, "Use an http or https link.");
        }
    }

    private DateOnly? Date(string? value, string p)
    {
        if (string.IsNullOrEmpty(value))
        {
            return null;
        }

        if (DateOnly.TryParseExact(value, ["yyyy-MM", "yyyy"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
        {
            return date;
        }

        Add(p, "Use YYYY or YYYY-MM.");
        return null;
    }

    private static DateOnly EndOf(string raw, DateOnly date) => raw.Length == 4 ? new DateOnly(date.Year, 12, 31) : date;

    [GeneratedRegex("^[a-z0-9][a-z0-9-]{0,63}$")]
    private static partial Regex KeyPattern();

    [GeneratedRegex("^[A-Za-z0-9_-]{1,64}$")]
    private static partial Regex IdPattern();
}
