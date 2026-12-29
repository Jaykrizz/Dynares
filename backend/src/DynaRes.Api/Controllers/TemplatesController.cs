using DynaRes.Application.Templates;
using Microsoft.AspNetCore.Mvc;

namespace DynaRes.Api.Controllers;

[ApiController]
[Route("api/templates")]
public sealed class TemplatesController : ControllerBase
{
    [HttpGet]
    public TemplateCatalogData List() => TemplateCatalog.Data;
}
