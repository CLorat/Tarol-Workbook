using System.Globalization;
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

    /// <summary>
    /// How the user signed in (<c>amr</c>), comma-separated; default <c>mfa</c>, as a release asks for a second factor (W-47) and nobody really
    /// signs in here. Empty: only a code by e-mail helps.
    /// </summary>
    public string Factors { get; set; } = "mfa";

    /// <summary>The user's name (<c>name</c>); none: people see the id.</summary>
    public string? Name { get; set; }

    /// <summary>The user's e-mail address (<c>email</c>), where a code goes; none: no code can be sent.</summary>
    public string? Email { get; set; }

    /// <summary>Whether the headers <c>X-Dev-*</c> (<see cref="DevelopmentSignIn" />) may ask for other roles and another person: in Development only, never in Staging (set by
    /// <see cref="WorkbookSignIn" />, not by configuration).</summary>
    public bool RolesHeader { get; set; }
}

/// <summary>
/// Signs every request in as the configured user, so the app runs without an identity provider: in Development, where a request
/// may ask for other roles with the header <c>X-Dev-Roles</c> (a worker's screenshots use it) and be another person with
/// <c>X-Dev-User</c> (who tested a version can't release it, W-45), with <c>X-Dev-Name</c>, <c>X-Dev-Email</c> and <c>X-Dev-Factors</c>
/// (<c>none</c>: without a second factor); and in Staging as a fixed test user without those headers (<see cref="WorkbookSignIn" />). Never registered in any other environment.
/// </summary>
public sealed class DevelopmentSignIn(IOptionsMonitor<DevelopmentSignInOptions> options, ILoggerFactory logger, UrlEncoder encoder)
    : AuthenticationHandler<DevelopmentSignInOptions>(options, logger, encoder)
{
    /// <summary>The scheme's name.</summary>
    public const string SchemeName = "Development";

    /// <inheritdoc />
    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var roles = Asked("X-Dev-Roles") ?? Options.Roles;
        var factors = Asked("X-Dev-Factors") ?? Options.Factors;
        var claims = new List<Claim>
        {
            new("sub", Asked("X-Dev-User") ?? Options.User),
            new("tenant", Options.Tenant),
            // every request is a sign-in of its own
            new("auth_time", TimeProvider.GetUtcNow().ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture)),
        };
        claims.AddRange(Parts(factors).Where(f => f != "none").Select(f => new Claim("amr", f)));
        if ((Asked("X-Dev-Name") ?? Options.Name) is { Length: > 0 } name)
            claims.Add(new("name", name));
        if ((Asked("X-Dev-Email") ?? Options.Email) is { Length: > 0 } email)
            claims.Add(new("email", email));
        claims.AddRange(Parts(roles).Select(r => new Claim("role", r)));
        var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, SchemeName, "sub", "role"));
        return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(principal, SchemeName)));
    }

    private string? Asked(string header) => Options.RolesHeader && Request.Headers[header].ToString() is { Length: > 0 } asked ? asked : null;

    private static string[] Parts(string list) => list.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}
