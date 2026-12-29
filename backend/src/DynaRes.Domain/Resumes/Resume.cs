using DynaRes.Domain.Common;

namespace DynaRes.Domain.Resumes;

public sealed class Resume : Entity
{
    public const int TitleMaxLength = 120;
    public const int TemplateKeyMaxLength = 64;
    public const string DefaultTemplateKey = "classic";

    private Resume()
    {
    }

    public Guid UserId { get; private set; }

    public string Title { get; private set; } = "";

    public string TemplateKey { get; private set; } = DefaultTemplateKey;

    /// <summary>The resume's sections and entries, stored as one JSON document.</summary>
    public string ContentJson { get; private set; } = "{}";

    public int ContentSchemaVersion { get; private set; }

    /// <summary>Increases on every change. Writers must send the version they last read.</summary>
    public int Version { get; private set; }

    public static Resume Create(Guid userId, string title, string templateKey, string contentJson, int schemaVersion, DateTime nowUtc) =>
        new()
        {
            UserId = userId,
            Title = title.Trim(),
            TemplateKey = templateKey,
            ContentJson = contentJson,
            ContentSchemaVersion = schemaVersion,
            Version = 1,
            CreatedAtUtc = nowUtc,
            UpdatedAtUtc = nowUtc,
        };

    public Resume Duplicate(string title, DateTime nowUtc) =>
        Create(UserId, title, TemplateKey, ContentJson, ContentSchemaVersion, nowUtc);

    public void Update(string title, string templateKey, string contentJson, int schemaVersion, DateTime nowUtc)
    {
        Title = title.Trim();
        TemplateKey = templateKey;
        ContentJson = contentJson;
        ContentSchemaVersion = schemaVersion;
        Touch(nowUtc);
    }

    public void Rename(string title, DateTime nowUtc)
    {
        Title = title.Trim();
        Touch(nowUtc);
    }

    private void Touch(DateTime nowUtc)
    {
        UpdatedAtUtc = nowUtc;
        Version++;
    }
}
