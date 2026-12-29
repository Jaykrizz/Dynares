using System.Text.Json;

namespace DynaRes.Domain.Resumes;

/// <summary>The structured body of a resume. Section and entry order follows list order.</summary>
public sealed record ResumeContent
{
    public const int CurrentSchemaVersion = 1;

    public int SchemaVersion { get; init; } = CurrentSchemaVersion;

    public ContactInfo Contact { get; init; } = new();

    public IReadOnlyList<ResumeSection> Sections { get; init; } = [];

    /// <summary>Presentation choices. Missing values use the template's defaults.</summary>
    public ResumeStyle? Style { get; init; }

    public static ResumeContent CreateDefault() => new()
    {
        Sections = SectionTypes.Standard
            .Select(type => new ResumeSection { Id = type, Type = type, Title = SectionTypes.DefaultTitle(type) })
            .ToList(),
    };
}

public static class SectionTypes
{
    public const string Summary = "summary";
    public const string Experience = "experience";
    public const string Education = "education";
    public const string Skills = "skills";
    public const string Projects = "projects";
    public const string Certifications = "certifications";
    public const string Languages = "languages";
    public const string Achievements = "achievements";
    public const string Custom = "custom";

    public static readonly IReadOnlyList<string> Standard =
        [Summary, Experience, Education, Skills, Projects, Certifications, Languages, Achievements];

    public static bool IsKnown(string? type) => type == Custom || (type is not null && Standard.Contains(type));

    public static string DefaultTitle(string type) => char.ToUpperInvariant(type[0]) + type[1..];
}

public sealed record ContactInfo
{
    public string FullName { get; init; } = "";
    public string Headline { get; init; } = "";
    public string Email { get; init; } = "";
    public string Phone { get; init; } = "";
    public string Location { get; init; } = "";
    public IReadOnlyList<ContactLink> Links { get; init; } = [];
    public IReadOnlyList<CustomField> CustomFields { get; init; } = [];
}

public sealed record ContactLink
{
    public string Id { get; init; } = "";
    public string Label { get; init; } = "";
    public string Url { get; init; } = "";
}

public sealed record ResumeSection
{
    public string Id { get; init; } = "";

    /// <summary>One of <see cref="SectionTypes"/>.</summary>
    public string Type { get; init; } = SectionTypes.Custom;

    public string Title { get; init; } = "";

    public bool Visible { get; init; } = true;

    /// <summary>Free text for the section, such as the summary.</summary>
    public string Text { get; init; } = "";

    public IReadOnlyList<ResumeEntry> Entries { get; init; } = [];

    public IReadOnlyList<CustomField> CustomFields { get; init; } = [];
}

/// <summary>
/// One repeated item in a section. Title and Subtitle fit each section: job title and company,
/// degree and school, skill group and level, project name and role, and so on.
/// </summary>
public sealed record ResumeEntry
{
    public string Id { get; init; } = "";
    public string Title { get; init; } = "";
    public string Subtitle { get; init; } = "";
    public string Location { get; init; } = "";

    /// <summary>YYYY or YYYY-MM.</summary>
    public string? StartDate { get; init; }

    /// <summary>YYYY or YYYY-MM.</summary>
    public string? EndDate { get; init; }

    public bool IsCurrent { get; init; }
    public string Url { get; init; } = "";
    public string Description { get; init; } = "";
    public IReadOnlyList<string> Bullets { get; init; } = [];
    public IReadOnlyList<string> Tags { get; init; } = [];
    public IReadOnlyList<CustomField> CustomFields { get; init; } = [];
}

/// <summary>
/// A user-defined field. Type is an open label such as "text", "number", "date", or "list",
/// so new field types need no database change.
/// </summary>
public sealed record CustomField
{
    public string Id { get; init; } = "";
    public string Label { get; init; } = "";
    public string Type { get; init; } = "text";

    /// <summary>A string, number, boolean, null, or a list of those.</summary>
    public JsonElement? Value { get; init; }
}

public sealed record ResumeStyle
{
    public string? Font { get; init; }

    /// <summary>Body text size in points.</summary>
    public double? FontSize { get; init; }

    public double? LineHeight { get; init; }

    /// <summary>Space between sections in points.</summary>
    public double? SectionSpacing { get; init; }

    public double? MarginMm { get; init; }

    public string? AccentColor { get; init; }

    public string? PageSize { get; init; }
}
