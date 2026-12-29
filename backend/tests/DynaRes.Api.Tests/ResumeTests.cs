using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using DynaRes.Api.Controllers;
using DynaRes.Application.Resumes;
using DynaRes.Domain.Resumes;
using Microsoft.Extensions.DependencyInjection;

namespace DynaRes.Api.Tests;

[Collection(nameof(DatabaseCollection))]
public sealed class ResumeTests(AuthApiFactory factory)
{
    private const string Password = "Str0ngPassw0rd";

    private async Task<(HttpClient Client, Guid UserId)> NewUser()
    {
        var client = factory.CreateApiClient();
        var email = $"resume-{Guid.NewGuid():N}@example.com";
        (await client.PostAsJsonAsync("/api/auth/register", new { email, password = Password, displayName = "Owner" })).EnsureSuccessStatusCode();
        var (userId, token) = factory.Emails.LastLink(email);
        (await client.PostAsJsonAsync("/api/auth/verify-email", new { userId, token })).EnsureSuccessStatusCode();
        var login = await client.PostAsJsonAsync("/api/auth/login", new { email, password = Password });
        var session = (await login.Content.ReadFromJsonAsync<SessionResponse>())!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.AccessToken);
        return (client, userId);
    }

    private static async Task<T> Read<T>(HttpResponseMessage response, HttpStatusCode expected = HttpStatusCode.OK)
    {
        Assert.True(response.StatusCode == expected, $"Expected {expected}, got {response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
        return (await response.Content.ReadFromJsonAsync<T>())!;
    }

    private static async Task<ResumeDetail> Create(HttpClient client, string title, ResumeContent? content = null) =>
        await Read<ResumeDetail>(await client.PostAsJsonAsync("/api/resumes", new CreateResumeCommand(title, null, content)), HttpStatusCode.Created);

    private static async Task<PagedResult<ResumeSummary>> List(HttpClient client, string query = "") =>
        await Read<PagedResult<ResumeSummary>>(await client.GetAsync($"/api/resumes{query}"));

    private static Task<HttpResponseMessage> Update(HttpClient client, ResumeDetail r, ResumeContent content, int? version = null) =>
        client.PutAsJsonAsync($"/api/resumes/{r.Id}", new UpdateResumeCommand(r.Title, r.TemplateKey, content, version ?? r.Version));

    private static JsonElement Value(object value) => JsonSerializer.SerializeToElement(value);

    private static ResumeContent FullContent() => new()
    {
        Contact = new ContactInfo
        {
            FullName = "Zoë Álvarez",
            Email = "zoe@example.com",
            Links = [new ContactLink { Id = "l1", Label = "Site", Url = "https://example.com" }],
            CustomFields = [new CustomField { Id = "c1", Label = "Pronouns", Value = Value("she/her") }],
        },
        Sections =
        [
            .. SectionTypes.Standard.Select(type => new ResumeSection
            {
                Id = type,
                Type = type,
                Title = SectionTypes.DefaultTitle(type),
                Text = type == SectionTypes.Summary ? "Engineer who ships." : "",
                Entries = type == SectionTypes.Summary ? [] :
                [
                    new ResumeEntry { Id = "e1", Title = $"{type} one", Subtitle = "Org", StartDate = "2020-01", EndDate = "2022", Bullets = ["Did a thing"], Tags = ["C#"] },
                    new ResumeEntry { Id = "e2", Title = $"{type} two", StartDate = "2023-02", IsCurrent = true },
                ],
            }),
            new ResumeSection
            {
                Id = "volunteering",
                Type = SectionTypes.Custom,
                Title = "Volunteering",
                Visible = false,
                CustomFields = [new CustomField { Id = "hours", Label = "Hours", Type = "number", Value = Value(120) }],
                Entries =
                [
                    new ResumeEntry
                    {
                        Id = "v1",
                        Title = "Food bank",
                        CustomFields =
                        [
                            new CustomField { Id = "remote", Label = "Remote", Type = "boolean", Value = Value(false) },
                            new CustomField { Id = "areas", Label = "Areas", Type = "list", Value = Value(new[] { "Logistics", "Outreach" }) },
                            new CustomField { Id = "rating", Label = "Rating", Type = "star-rating", Value = Value(4.5) },
                        ],
                    },
                ],
            },
        ],
    };

    [Fact]
    public async Task User_can_manage_several_resumes()
    {
        var (client, _) = await NewUser();
        var first = await Create(client, "Backend role");
        var second = await Create(client, "Frontend role");

        Assert.Equal(1, first.Version);
        Assert.Equal(SectionTypes.Standard, first.Content.Sections.Select(s => s.Type));
        Assert.Equal(2, (await List(client)).TotalCount);

        var updated = await Read<ResumeDetail>(await Update(client, first, FullContent()));
        Assert.Equal(2, updated.Version);

        var loaded = await Read<ResumeDetail>(await client.GetAsync($"/api/resumes/{first.Id}"));
        Assert.Equal("Zoë Álvarez", loaded.Content.Contact.FullName);
        Assert.Equal(9, loaded.Content.Sections.Count);
        var experience = loaded.Content.Sections.Single(s => s.Type == SectionTypes.Experience);
        Assert.Equal(["experience one", "experience two"], experience.Entries.Select(e => e.Title));
        var custom = loaded.Content.Sections.Single(s => s.Type == SectionTypes.Custom);
        Assert.False(custom.Visible);
        Assert.Equal(120, custom.CustomFields[0].Value!.Value.GetInt32());
        var fields = custom.Entries[0].CustomFields;
        Assert.False(fields[0].Value!.Value.GetBoolean());
        Assert.Equal("Outreach", fields[1].Value!.Value[1].GetString());
        Assert.Equal("star-rating", fields[2].Type);
        Assert.Equal(updated.UpdatedAtUtc, loaded.UpdatedAtUtc);

        var renamed = await Read<ResumeDetail>(await client.PatchAsJsonAsync($"/api/resumes/{first.Id}/title", new RenameResumeCommand("  Platform role ", 2)));
        Assert.Equal("Platform role", renamed.Title);
        Assert.Equal(3, renamed.Version);

        var copy = await Read<ResumeDetail>(await client.PostAsync($"/api/resumes/{first.Id}/duplicate", null), HttpStatusCode.Created);
        Assert.NotEqual(first.Id, copy.Id);
        Assert.Equal("Platform role (copy)", copy.Title);
        Assert.Equal(1, copy.Version);
        Assert.Equal("Zoë Álvarez", copy.Content.Contact.FullName);

        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"/api/resumes/{second.Id}?version=1")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/resumes/{second.Id}")).StatusCode);
        Assert.Equal(2, (await List(client)).TotalCount);
    }

    [Fact]
    public async Task Another_user_cannot_read_or_change_a_resume()
    {
        var (owner, _) = await NewUser();
        var (other, _) = await NewUser();
        var resume = await Create(owner, "Private", FullContent());
        var path = $"/api/resumes/{resume.Id}";

        Assert.Equal(0, (await List(other)).TotalCount);
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync(path)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Update(other, resume, ResumeContent.CreateDefault())).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.PatchAsJsonAsync($"{path}/title", new RenameResumeCommand("Mine", 1))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.PostAsync($"{path}/duplicate", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.DeleteAsync($"{path}?version=1")).StatusCode);

        var unchanged = await Read<ResumeDetail>(await owner.GetAsync(path));
        Assert.Equal("Private", unchanged.Title);
        Assert.Equal(1, unchanged.Version);
        Assert.Equal(0, (await List(other)).TotalCount);
    }

    [Fact]
    public async Task Anonymous_requests_are_rejected()
    {
        using var client = factory.CreateApiClient();
        var path = $"/api/resumes/{Guid.NewGuid()}";
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(path)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/resumes", new { title = "x" })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PutAsJsonAsync(path, new { })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PatchAsJsonAsync($"{path}/title", new { })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsync($"{path}/duplicate", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.DeleteAsync(path)).StatusCode);
    }

    [Fact]
    public async Task Stale_writes_are_rejected()
    {
        var (client, _) = await NewUser();
        var resume = await Create(client, "Draft");
        await Read<ResumeDetail>(await Update(client, resume, FullContent()));

        var stale = await Update(client, resume, ResumeContent.CreateDefault());
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        var problem = await stale.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(2, problem.GetProperty("currentVersion").GetInt32());

        Assert.Equal(HttpStatusCode.Conflict, (await client.PatchAsJsonAsync($"/api/resumes/{resume.Id}/title", new RenameResumeCommand("Old", 1))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await client.DeleteAsync($"/api/resumes/{resume.Id}?version=1")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.DeleteAsync($"/api/resumes/{resume.Id}")).StatusCode);

        var current = await Read<ResumeDetail>(await client.GetAsync($"/api/resumes/{resume.Id}"));
        Assert.Equal("Zoë Álvarez", current.Content.Contact.FullName);
    }

    [Fact]
    public async Task Database_rejects_a_write_that_raced_another()
    {
        var (client, userId) = await NewUser();
        var resume = await Create(client, "Race");

        using var scopeA = factory.Services.CreateScope();
        using var scopeB = factory.Services.CreateScope();
        var repoA = scopeA.ServiceProvider.GetRequiredService<IResumeRepository>();
        var repoB = scopeB.ServiceProvider.GetRequiredService<IResumeRepository>();
        var a = (await repoA.FindAsync(userId, resume.Id, default))!;
        var b = (await repoB.FindAsync(userId, resume.Id, default))!;

        a.Rename("A", DateTime.UtcNow);
        b.Rename("B", DateTime.UtcNow);
        Assert.True(await repoA.TrySaveAsync(default));
        Assert.False(await repoB.TrySaveAsync(default));
    }

    [Fact]
    public async Task Listing_is_paged_and_searchable()
    {
        var (client, _) = await NewUser();
        for (var i = 1; i <= 5; i++)
        {
            await Create(client, i % 2 == 0 ? $"Design {i}" : $"Engineering {i}");
        }

        var page1 = await List(client, "?page=1&pageSize=2");
        var page3 = await List(client, "?page=3&pageSize=2");
        Assert.Equal(5, page1.TotalCount);
        Assert.Equal(3, page1.TotalPages);
        Assert.Equal(2, page1.Items.Count);
        Assert.Single(page3.Items);
        Assert.Empty(page1.Items.Select(i => i.Id).Intersect(page3.Items.Select(i => i.Id)));

        Assert.Equal(2, (await List(client, "?search=Design")).TotalCount);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/api/resumes?page=0")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/api/resumes?pageSize=101")).StatusCode);
    }

    [Fact]
    public async Task Invalid_input_is_rejected()
    {
        var (client, _) = await NewUser();
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/resumes", new { title = " " })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/resumes", new { title = new string('x', 121) })).StatusCode);

        var resume = await Create(client, "Valid");
        var bad = new ResumeContent
        {
            Contact = new ContactInfo { Links = [new ContactLink { Id = "l1", Url = "javascript:alert(1)" }] },
            Sections =
            [
                new ResumeSection
                {
                    Id = "s1",
                    Type = SectionTypes.Experience,
                    Title = "Experience",
                    Entries =
                    [
                        new ResumeEntry { Id = "e1", StartDate = "2024-05", EndDate = "2023-01" },
                        new ResumeEntry { Id = "e1", StartDate = "May 2024" },
                    ],
                    CustomFields = [new CustomField { Id = "f1", Label = "Nested", Value = Value(new { a = 1 }) }],
                },
                new ResumeSection { Id = "s2", Type = "unknown", Title = "Mystery" },
            ],
        };

        var response = await Update(client, resume, bad);
        var errors = (await Read<JsonElement>(response, HttpStatusCode.BadRequest)).GetProperty("errors");
        foreach (var key in new[]
        {
            "content.contact.links[0].url",
            "content.sections[0].entries",
            "content.sections[0].entries[0].endDate",
            "content.sections[0].entries[1].startDate",
            "content.sections[0].customFields[0].value",
            "content.sections[1].type",
        })
        {
            Assert.True(errors.TryGetProperty(key, out _), $"Missing error for {key}: {errors}");
        }

        var nulls = await client.PutAsJsonAsync($"/api/resumes/{resume.Id}", new
        {
            title = "Valid",
            templateKey = "classic",
            version = 1,
            content = new { contact = (object?)null, sections = new object?[] { null } },
        });
        Assert.Equal(HttpStatusCode.BadRequest, nulls.StatusCode);
    }

    [Fact]
    public async Task Oversized_content_is_rejected()
    {
        var (client, _) = await NewUser();
        var big = new ResumeContent
        {
            Sections = Enumerable.Range(0, 30).Select(i => new ResumeSection
            {
                Id = $"s{i}",
                Title = "Big",
                Text = new string('a', 5000),
                Entries = [new ResumeEntry { Id = "e", Description = new string('b', 5000) }],
            }).ToList(),
        };

        var response = await client.PostAsJsonAsync("/api/resumes", new CreateResumeCommand("Big", null, big));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Deleting_an_account_removes_its_resumes()
    {
        var (client, userId) = await NewUser();
        await Create(client, "Gone soon");

        var request = new HttpRequestMessage(HttpMethod.Delete, "/api/account") { Content = JsonContent.Create(new { password = Password }) };
        Assert.Equal(HttpStatusCode.NoContent, (await client.SendAsync(request)).StatusCode);

        using var scope = factory.Services.CreateScope();
        Assert.Equal(0, await scope.ServiceProvider.GetRequiredService<IResumeRepository>().CountAsync(userId, default));
    }
}

[CollectionDefinition(nameof(DatabaseCollection))]
public sealed class DatabaseCollection : ICollectionFixture<AuthApiFactory>;
