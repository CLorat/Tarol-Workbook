using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace Workbook.Hosting;

/// <summary>Who a development request is (Workbook:Dev): a subject, roles and the tenant, as an identity provider would say.</summary>
public sealed class DevelopmentSignInOptions : AuthenticationSchemeOptions
{
    /// <summary>The tenant of development and of the seed when none is configured.</summary>
    public const string DefaultTenant = "0193f3c2-5a00-7000-8000-000000000001";

    /// <summary>The subject (<c>sub</c>).</summary>
    public string User { get; set; } = "dev";

    /// <summary>The roles, comma-separated: <c>admin</c>, <c>worker</c>, <c>it</c>.</summary>
    public string Roles { get; set; } = "admin,worker,it";

    /// <summary>The tenant claim (a Guid).</summary>
    public string Tenant { get; set; } = DefaultTenant;

    /// <summary>Whether the headers <c>X-Dev-Roles</c> and <c>X-Dev-User</c> may ask for other roles and another person: in Development only, never in Staging (set by
    /// <see cref="WorkbookSignIn" />, not by configuration).</summary>
    public bool RolesHeader { get; set; }
}

/// <summary>
/// Signs every request in as the configured user, so the app runs without an identity provider: in Development, where a request
/// may ask for other roles with the header <c>X-Dev-Roles</c> (a worker's screenshots use it) and be another person with
/// <c>X-Dev-User</c> (who tested a version can't release it, W-45), and in Staging as a fixed test
/// user without those headers (<see cref="WorkbookSignIn" />). Never registered in any other environment.
/// </summary>
public sealed class DevelopmentSignIn(IOptionsMonitor<DevelopmentSignInOptions> options, ILoggerFactory logger, UrlEncoder encoder)
    : AuthenticationHandler<DevelopmentSignInOptions>(options, logger, encoder)
{
    /// <summary>The scheme's name.</summary>
    public const string SchemeName = "Development";

    /// <inheritdoc />
    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var roles = Options.RolesHeader && Request.Headers["X-Dev-Roles"].ToString() is { Length: > 0 } asked ? asked : Options.Roles;
        var user = Options.RolesHeader && Request.Headers["X-Dev-User"].ToString() is { Length: > 0 } other ? other : Options.User;
        var claims = new List<Claim> { new("sub", user), new("tenant", Options.Tenant) };
        claims.AddRange(roles.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(r => new Claim("role", r)));
        var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, SchemeName, "sub", "role"));
        return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(principal, SchemeName)));
    }
}
