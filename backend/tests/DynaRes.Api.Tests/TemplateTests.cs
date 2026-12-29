using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using DynaRes.Api.Controllers;
using DynaRes.Application.Resumes;
using DynaRes.Application.Templates;
using DynaRes.Domain.Resumes;

namespace DynaRes.Api.Tests;

[Collection(nameof(DatabaseCollection))]
public sealed class TemplateTests(AuthApiFactory factory)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private static string FixturePath(string name)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "shared", "templates")))
        {
            dir = dir.Parent;
        }

        return Path.Combine(dir!.FullName, "shared", "templates", "fixtures", name);
    }

    private static (string Key, ResumeContent Content) Sample()
    {
        var node = JsonNode.Parse(File.ReadAllText(FixturePath("sample.json")))!;
        return (node["templateKey"]!.GetValue<string>(), node["content"].Deserialize<ResumeContent>(Json)!);
    }

    [Fact]
    public void Document_matches_the_shared_fixture()
    {
        var (key, content) = Sample();
        var actual = JsonSerializer.SerializeToNode(ResumeDocumentBuilder.Build(content, key), Json);
        var expected = JsonNode.Parse(File.ReadAllText(FixturePath("sample.document.json")));
        Assert.True(JsonNode.DeepEquals(expected, actual), actual!.ToJsonString());
    }

    [Fact]
    public void Every_template_renders_the_same_content()
    {
        var (_, content) = Sample();
        var reference = JsonSerializer.Serialize(ResumeDocumentBuilder.Build(content, "classic").Blocks, Json);
        foreach (var template in TemplateCatalog.Data.Templates)
        {
            var doc = ResumeDocumentBuilder.Build(content, template.Key);
            Assert.Equal(template.Key, doc.TemplateKey);
            Assert.Equal(reference, JsonSerializer.Serialize(doc.Blocks, Json));
        }
    }

    [Fact]
    public void Template_defaults_are_within_their_limits()
    {
        Assert.InRange(TemplateCatalog.Data.Templates.Count, 2, 3);
        Assert.Contains(TemplateCatalog.Data.Templates, t => t.AtsFriendly);
        foreach (var t in TemplateCatalog.Data.Templates)
        {
            var d = t.Defaults;
            var v = new ResumeValidator();
            v.Style(t.Key, new ResumeStyle
            {
                Font = d.Font, FontSize = d.FontSize, LineHeight = d.LineHeight, SectionSpacing = d.SectionSpacing,
                MarginMm = d.MarginMm, AccentColor = d.AccentColor, PageSize = d.PageSize,
            });
            Assert.True(v.IsValid, t.Key);
        }
    }

    [Fact]
    public async Task Api_saves_valid_styles_and_rejects_unsafe_ones()
    {
        var client = factory.CreateApiClient();
        var email = $"tpl-{Guid.NewGuid():N}@example.com";
        const string password = "Str0ngPassw0rd";
        await client.PostAsJsonAsync("/api/auth/register", new { email, password, displayName = "T" });
        var (userId, token) = factory.Emails.LastLink(email);
        await client.PostAsJsonAsync("/api/auth/verify-email", new { userId, token });
        var session = await (await client.PostAsJsonAsync("/api/auth/login", new { email, password })).Content.ReadFromJsonAsync<SessionResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session!.AccessToken);

        var catalog = await client.GetFromJsonAsync<TemplateCatalogData>("/api/templates");
        Assert.Equal(TemplateCatalog.Data.Templates.Count, catalog!.Templates.Count);

        var (_, content) = Sample();
        var created = await client.PostAsJsonAsync("/api/resumes", new CreateResumeCommand("Styled", "modern", content));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var resume = (await created.Content.ReadFromJsonAsync<ResumeDetail>())!;
        Assert.Equal(11.5, resume.Content.Style!.FontSize);

        var path = $"/api/resumes/{resume.Id}";
        var unsafeStyle = content with { Style = new ResumeStyle { FontSize = 40, MarginMm = 1, AccentColor = "#FFFF00" } };
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsJsonAsync(path, new UpdateResumeCommand("Styled", "modern", unsafeStyle, 1))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsJsonAsync(path, new UpdateResumeCommand("Styled", "nope", content, 1))).StatusCode);
    }
}
