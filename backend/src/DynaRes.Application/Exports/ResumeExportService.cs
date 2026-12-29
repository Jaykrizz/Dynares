using System.Text;
using DynaRes.Application.Resumes;
using DynaRes.Application.Templates;

namespace DynaRes.Application.Exports;

public enum ExportFormat
{
    Docx,
    Pdf,
}

public interface IResumeExporter
{
    ExportFormat Format { get; }

    byte[] Export(ResumeDocument document, string title);
}

public sealed record ExportedFile(byte[] Content, string ContentType, string FileName);

public sealed class ResumeExportService(ResumeService resumes, IEnumerable<IResumeExporter> exporters)
{
    public const string DocxContentType = "application/vnd.openxmlformats-officedocument.wordprocessingml.document";
    public const string PdfContentType = "application/pdf";

    public static bool TryParseFormat(string? value, out ExportFormat format)
    {
        switch (value?.ToLowerInvariant())
        {
            case "docx":
                format = ExportFormat.Docx;
                return true;
            case "pdf":
                format = ExportFormat.Pdf;
                return true;
            default:
                format = default;
                return false;
        }
    }

    public async Task<ResumeResult<ExportedFile>> ExportAsync(Guid userId, Guid id, string? formatName, CancellationToken ct = default)
    {
        var found = await resumes.GetAsync(userId, id, ct);
        if (!found.Succeeded)
        {
            return ResumeResult<ExportedFile>.NotFound();
        }

        if (!TryParseFormat(formatName, out var format))
        {
            var v = new ResumeValidator();
            v.Add("format", "Choose docx or pdf.");
            return ResumeResult<ExportedFile>.Invalid(v);
        }

        var resume = found.Value!;
        var document = ResumeDocumentBuilder.Build(resume.Content, resume.TemplateKey);
        var bytes = exporters.Single(e => e.Format == format).Export(document, resume.Title);
        var (type, extension) = format == ExportFormat.Docx ? (DocxContentType, "docx") : (PdfContentType, "pdf");
        return ResumeResult<ExportedFile>.Ok(new ExportedFile(bytes, type, $"{SafeFileName(resume.Title)}.{extension}"));
    }

    public static string SafeFileName(string title)
    {
        var builder = new StringBuilder();
        foreach (var ch in title.Normalize(NormalizationForm.FormC))
        {
            if (char.IsLetterOrDigit(ch))
            {
                builder.Append(ch);
            }
            else if (builder.Length > 0 && builder[^1] != '-')
            {
                builder.Append('-');
            }
        }

        var name = builder.ToString().Trim('-');
        if (name.Length > 80)
        {
            name = name[..80].TrimEnd('-');
        }

        return name.Length == 0 ? "resume" : name;
    }
}
