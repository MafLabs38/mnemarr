using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Mnemarr.Core.Accounts;

namespace Mnemarr.Api.V1.SystemInfo;

[ApiController]
[Route("api/v1/system/health")]
[Authorize(Policy = Permissions.SystemRead)]
public sealed class SystemHealthController : ControllerBase
{
    private readonly HealthCheckService _health;

    public SystemHealthController(HealthCheckService health)
    {
        _health = health;
    }

    /// <summary>The readiness checks, one by one, with the reason of each that is not healthy (F-HLT-01). Every registered check; each of them carries the tag that <c>/health/ready</c> keeps, so it is the same list.</summary>
    [HttpGet]
    [ProducesResponseType<SystemHealthResource>(StatusCodes.Status200OK)]
    public async Task<SystemHealthResource> Get(CancellationToken cancellationToken) =>
        SystemHealthResource.From(await _health.CheckHealthAsync(cancellationToken));
}
