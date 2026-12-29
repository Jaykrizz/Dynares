using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Validation;
using DocumentFormat.OpenXml.Wordprocessing;
using DynaRes.Api.Controllers;
using DynaRes.Application.Exports;
using DynaRes.Application.Resumes;
using DynaRes.Application.Templates;
using DynaRes.Domain.Resumes;
using DynaRes.Infrastructure.Exports;
using UglyToad.PdfPig;

namespace DynaRes.Api.Tests;

[Collection(nameof(DatabaseCollection))]
public sealed class ExportTests(AuthApiFactory factory)
{
    public static TheoryData<string> Templates() => new(TemplateCatalog.Data.Templates.Select(t => t.Key));

    private static ResumeContent Sample()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "shared", "templates")))
        {
            dir = dir.Parent;
        }

        var node = JsonNode.Parse(File.ReadAllText(Path.Combine(dir!.FullName, "shared", "templates", "fixtures", "sample.json")))!;
        return node["content"].Deserialize<ResumeContent>(new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
    }

    private static ResumeContent LongContent()
    {
        var url = "https://example.com/" + string.Concat(Enumerable.Repeat("averylongpathsegment", 20));
        return new ResumeContent
        {
            Contact = new ContactInfo
            {
                FullName = "Zoë Álvarez",
                Headline = "Platform Engineer",
                Email = "zoe@example.com",
                Links = [new ContactLink { Id = "l1", Label = "Portfolio", Url = url }],
            },
            Sections =
            [
                new ResumeSection
                {
                    Id = "summary",
                    Type = SectionTypes.Summary,
                    Title = "Summary",
                    Text = string.Join(" ", Enumerable.Repeat("A long summary sentence that keeps going across lines.", 90)) + " ENDSUMMARY",
                },
                new ResumeSection
                {
                    Id = "experience",
                    Type = SectionTypes.Experience,
                    Title = "Experience",
                    Entries = Enumerable.Range(1, 12).Select(i => new ResumeEntry
                    {
                        Id = $"e{i}",
                        Title = $"Role {i}",
                        Subtitle = "Company",
                        Location = "Remote",
                        StartDate = "2010-01",
                        EndDate = "2011-02",
                        Url = url,
                        Bullets = Enumerable.Range(1, 4).Select(b => $"Bullet {i}.{b} " + string.Concat(Enumerable.Repeat("delivered results ", 8))).ToList(),
                        Tags = ["C#", "Angular", new string('T', 150)],
                    }).ToList(),
                },
                new ResumeSection { Id = "last", Type = SectionTypes.Custom, Title = "Final Section", Text = "LASTLINE" },
            ],
        };
    }

    private static string Squash(string text) => new(text.Where(c => !char.IsWhiteSpace(c)).Select(char.ToUpperInvariant).ToArray());

    private static IEnumerable<string> ExpectedText(ResumeDocument doc)
    {
        foreach (var b in doc.Blocks)
        {
            foreach (var value in new[] { b.Text, b.Secondary, b.Meta, b.Url }.Concat(b.Items ?? []))
            {
                if (!string.IsNullOrEmpty(value))
                {
                    yield return value;
                }
            }
        }
    }

    private static void AssertContainsAll(ResumeDocument doc, string output)
    {
        var haystack = Squash(output);
        foreach (var value in ExpectedText(doc))
        {
            Assert.True(haystack.Contains(Squash(value), StringComparison.Ordinal), $"Missing: {value}");
        }
    }

    private static string PdfText(PdfDocument pdf) =>
        string.Concat(pdf.GetPages().SelectMany(p => p.Letters).Select(l => l.Value));

    private static void AssertInsideMargins(PdfDocument pdf, ResumeDocument doc)
    {
        var margin = doc.Style.MarginMm * 72 / 25.4;
        var size = TemplateCatalog.Data.PageSizes[doc.Style.PageSize];
        foreach (var page in pdf.GetPages())
        {
            Assert.Equal(size.WidthMm * 72 / 25.4, page.Width, 0);
            Assert.Equal(size.HeightMm * 72 / 25.4, page.Height, 0);
            foreach (var letter in page.Letters.Where(l => !string.IsNullOrWhiteSpace(l.Value)))
            {
                var box = letter.BoundingBox;
                Assert.True(box.Left >= margin - 1 && box.Right <= page.Width - margin + 1, $"'{letter.Value}' overflows horizontally at {box}");
                Assert.True(box.Bottom >= margin - 1 && box.Top <= page.Height - margin + 1, $"'{letter.Value}' overflows vertically at {box}");
            }
        }
    }

    private static string ValidateDocx(byte[] bytes)
    {
        using var package = WordprocessingDocument.Open(new MemoryStream(bytes), false);
        var errors = new OpenXmlValidator(FileFormatVersions.Office2019).Validate(package).Select(e => $"{e.Path?.XPath}: {e.Description}").ToList();
        Assert.True(errors.Count == 0, string.Join("\n", errors));
        return package.MainDocumentPart!.Document!.Body!.InnerText;
    }

    [Theory]
    [MemberData(nameof(Templates))]
    public void Docx_is_valid_and_holds_every_block(string template)
    {
        var doc = ResumeDocumentBuilder.Build(Sample(), template);
        var bytes = new DocxExporter().Export(doc, "Sample");
        var text = ValidateDocx(bytes);
        AssertContainsAll(doc, text);
        Assert.DoesNotContain("Hidden", text);

        using var package = WordprocessingDocument.Open(new MemoryStream(bytes), false);
        var main = package.MainDocumentPart!;
        Assert.Equal(2, main.Document!.Descendants<NumberingProperties>().Count());
        Assert.Equal(doc.Blocks.Count(b => b.Kind == BlockKinds.Heading), main.Document.Descendants<ParagraphStyleId>().Count(s => s.Val == "Heading1"));
        Assert.Single(main.HyperlinkRelationships);
        Assert.Equal(TemplateCatalog.Data.Fonts[doc.Style.Font].DocumentFont, main.StyleDefinitionsPart!.Styles!.Descendants<RunFonts>().First().Ascii!.Value);
    }

    [Theory]
    [MemberData(nameof(Templates))]
    public void Pdf_holds_every_block_inside_the_margins(string template)
    {
        var doc = ResumeDocumentBuilder.Build(Sample(), template);
        using var pdf = PdfDocument.Open(new PdfExporter().Export(doc, "Sample"));
        Assert.Equal(1, pdf.NumberOfPages);
        var text = PdfText(pdf);
        AssertContainsAll(doc, text);
        Assert.Contains("•", text);
        Assert.DoesNotContain("Hidden", text);
        AssertInsideMargins(pdf, doc);
        Assert.Equal("Sample", pdf.Information.Title);
        Assert.Contains(pdf.GetPage(1).GetAnnotations(), a => a.Type == UglyToad.PdfPig.Annotations.AnnotationType.Link);
    }

    [Theory]
    [MemberData(nameof(Templates))]
    public void Long_content_flows_across_pages(string template)
    {
        var doc = ResumeDocumentBuilder.Build(LongContent(), template);
        AssertContainsAll(doc, ValidateDocx(new DocxExporter().Export(doc, "Long")));

        using var pdf = PdfDocument.Open(new PdfExporter().Export(doc, "Long"));
        Assert.True(pdf.NumberOfPages >= 3, $"Only {pdf.NumberOfPages} pages");
        var text = PdfText(pdf);
        AssertContainsAll(doc, text);
        Assert.Contains("LASTLINE", string.Concat(pdf.GetPage(pdf.NumberOfPages).Letters.Select(l => l.Value)));
        AssertInsideMargins(pdf, doc);
    }

    [Fact]
    public void Headings_are_not_left_alone_at_the_bottom_of_a_page()
    {
        for (var filler = 30; filler < 60; filler += 2)
        {
            var content = new ResumeContent
            {
                Contact = new ContactInfo { FullName = "Name" },
                Sections =
                [
                    new ResumeSection { Id = "a", Title = "First", Text = string.Join("\n", Enumerable.Range(0, filler).Select(i => $"Line {i}")) },
                    new ResumeSection { Id = "b", Title = "Second", Entries = [new ResumeEntry { Id = "e", Title = "Entry", Bullets = ["Body text"] }] },
                ],
            };
            using var pdf = PdfDocument.Open(new PdfExporter().Export(ResumeDocumentBuilder.Build(content, "classic"), "T"));
            var page = pdf.GetPages().Single(p => string.Concat(p.Letters.Select(l => l.Value)).Contains("SECOND"));
            Assert.Contains("Body", string.Concat(page.Letters.Select(l => l.Value)));
        }
    }

    public static TheoryData<string> Fonts() => new(TemplateCatalog.Data.Fonts.Keys);

    [Theory]
    [MemberData(nameof(Fonts))]
    public void Every_font_and_size_is_used_in_pdf_and_docx(string font)
    {
        var info = TemplateCatalog.Data.Fonts[font];
        foreach (var template in TemplateCatalog.Data.Templates)
        {
            Assert.Contains(font, template.Limits.Fonts);
            foreach (var size in template.Limits.FontSize)
            {
                var content = Sample() with { Style = new ResumeStyle { Font = font, FontSize = size } };
                var doc = ResumeDocumentBuilder.Build(content, template.Key);
                Assert.Equal(font, doc.Style.Font);
                Assert.Equal(size, doc.Style.FontSize);

                using var pdf = PdfDocument.Open(new PdfExporter().Export(doc, "T"));
                var letters = pdf.GetPage(1).Letters;
                Assert.All(letters.Select(l => l.FontName ?? "").Distinct(), n => Assert.Contains(info.File, n));
                Assert.Contains(letters, l => Math.Abs(l.PointSize - size) < 0.01);
                AssertContainsAll(doc, PdfText(pdf));
                AssertInsideMargins(pdf, doc);

                var bytes = new DocxExporter().Export(doc, "T");
                AssertContainsAll(doc, ValidateDocx(bytes));
                using var package = WordprocessingDocument.Open(new MemoryStream(bytes), false);
                var main = package.MainDocumentPart!;
                var styles = main.StyleDefinitionsPart!.Styles!;
                Assert.Equal(info.DocumentFont, styles.Descendants<RunFonts>().First().Ascii!.Value);
                Assert.Equal(((int)Math.Round(size * 2)).ToString(), styles.Descendants<FontSize>().First().Val!.Value);

                var table = main.FontTablePart!;
                var entry = table.Fonts!.Elements<Font>().Single();
                Assert.Equal(info.DocumentFont, entry.Name!.Value);
                Assert.Equal(info.EmbedInDocx ? 2 : 0, table.FontParts.Count());
                if (info.EmbedInDocx)
                {
                    var embed = entry.GetFirstChild<EmbedRegularFont>()!;
                    using var stream = table.GetPartById(embed.Id!.Value!).GetStream();
                    var head = new byte[4];
                    stream.ReadExactly(head);
                    var key = Convert.FromHexString(embed.FontKey!.Value!.Trim('{', '}').Replace("-", "", StringComparison.Ordinal)).Reverse().ToArray();
                    Assert.Equal(new byte[] { 0, 1, 0, 0 }, head.Select((b, i) => (byte)(b ^ key[i])).ToArray());
                }
            }
        }
    }

    [Fact]
    public void Empty_and_unusual_content_still_exports()
    {
        var empty = ResumeDocumentBuilder.Build(new ResumeContent(), "modern");
        ValidateDocx(new DocxExporter().Export(empty, ""));
        using (var pdf = PdfDocument.Open(new PdfExporter().Export(empty, "")))
        {
            Assert.Equal(1, pdf.NumberOfPages);
        }

        var odd = ResumeDocumentBuilder.Build(new ResumeContent
        {
            Contact = new ContactInfo { FullName = "Αλέξης\u0001 Иванов" },
            Sections = [new ResumeSection { Id = "s", Title = "Notes", Entries = [new ResumeEntry { Id = "e", Location = "Only place" }] }],
        }, "modern");
        Assert.Contains("Αλέξης", ValidateDocx(new DocxExporter().Export(odd, "Odd")));
        using var oddPdf = PdfDocument.Open(new PdfExporter().Export(odd, "Odd"));
        Assert.Contains("Иванов", PdfText(oddPdf));
    }

    [Theory]
    [InlineData("My Resume 2026", "My-Resume-2026")]
    [InlineData("../../etc/passwd", "etc-passwd")]
    [InlineData("***", "resume")]
    public void File_names_are_safe(string title, string expected) =>
        Assert.Equal(expected, ResumeExportService.SafeFileName(title));

    private async Task<HttpClient> NewUser()
    {
        var client = factory.CreateApiClient();
        var email = $"export-{Guid.NewGuid():N}@example.com";
        const string password = "Str0ngPassw0rd";
        (await client.PostAsJsonAsync("/api/auth/register", new { email, password, displayName = "E" })).EnsureSuccessStatusCode();
        var (userId, token) = factory.Emails.LastLink(email);
        (await client.PostAsJsonAsync("/api/auth/verify-email", new { userId, token })).EnsureSuccessStatusCode();
        var session = await (await client.PostAsJsonAsync("/api/auth/login", new { email, password })).Content.ReadFromJsonAsync<SessionResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session!.AccessToken);
        return client;
    }

    [Fact]
    public async Task Api_downloads_both_formats_repeatedly_for_the_owner_only()
    {
        var client = await NewUser();
        var created = await client.PostAsJsonAsync("/api/resumes", new CreateResumeCommand("My Resume", "modern", Sample()));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var resume = (await created.Content.ReadFromJsonAsync<ResumeDetail>())!;
        var path = $"/api/resumes/{resume.Id}/export";
        var doc = ResumeDocumentBuilder.Build(resume.Content, resume.TemplateKey);

        for (var i = 0; i < 5; i++)
        {
            var docx = await client.GetAsync($"{path}/docx");
            Assert.Equal(HttpStatusCode.OK, docx.StatusCode);
            Assert.Equal(ResumeExportService.DocxContentType, docx.Content.Headers.ContentType!.MediaType);
            Assert.Equal("My-Resume.docx", docx.Content.Headers.ContentDisposition!.FileName);
            AssertContainsAll(doc, ValidateDocx(await docx.Content.ReadAsByteArrayAsync()));

            var pdfResponse = await client.GetAsync($"{path}/pdf");
            Assert.Equal(HttpStatusCode.OK, pdfResponse.StatusCode);
            Assert.Equal(ResumeExportService.PdfContentType, pdfResponse.Content.Headers.ContentType!.MediaType);
            Assert.Equal("My-Resume.pdf", pdfResponse.Content.Headers.ContentDisposition!.FileName);
            using var pdf = PdfDocument.Open(await pdfResponse.Content.ReadAsByteArrayAsync());
            AssertContainsAll(doc, PdfText(pdf));
        }

        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync($"{path}/txt")).StatusCode);
        var other = await NewUser();
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync($"{path}/pdf")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await factory.CreateApiClient().GetAsync($"{path}/pdf")).StatusCode);
    }
}
