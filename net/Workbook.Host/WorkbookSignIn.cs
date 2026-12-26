using System.Text.Json.Nodes;
using Microsoft.Extensions.Options;
using Tarol.Persistence;
using Tarol.Security.EntraId;

namespace Workbook.Hosting;

/// <summary>
/// How the host signs people in. With <c>Workbook:EntraId</c> configured, Microsoft Entra ID is the identity provider in every
/// environment (W-41, as in Tarol Atlas): a user is <c>Actor.User(oid)</c>, the roles are the app registration's app roles
/// (<c>admin</c>, <c>worker</c>, <c>it</c>). Without it, by environment:
/// <list type="bullet">
/// <item><b>Development</b>: every request is <c>Workbook:Dev</c> (default <c>dev</c> with <c>admin,worker,it</c>); the header
/// <c>X-Dev-Roles</c> asks for other roles, <c>X-Dev-User</c> for another person.</item>
/// <item><b>Staging</b> (the locked test site, deploy/README.md): every request is the fixed test user of
/// <c>Workbook:TestUser</c>, and both headers are ignored. The section is required: without it the host does not start.
/// Only for a host that is reachable solely through a proxy that asks for a password.</item>
/// <item>Every other environment: no scheme, every call is refused.</item>
/// </list>
/// Who filled in a checklist is the name the worker types when starting it (<c>performedBy</c>), since everybody shares the
/// test user; with Entra ID the app fills in the signed-in person's name.
/// </summary>
public static class WorkbookSignIn
{
    /// <summary>The configuration section of Development's user.</summary>
    public const string DevelopmentSection = "Workbook:Dev";

    /// <summary>The configuration section of Staging's fixed test user.</summary>
    public const string TestUserSection = "Workbook:TestUser";

    /// <summary>The configuration section of Microsoft Entra ID: <c>TenantId</c> and <c>ClientId</c> at least.</summary>
    public const string EntraIdSection = "Workbook:EntraId";

    /// <summary>Whether Entra ID is configured: its section names a client id.</summary>
    /// <param name="configuration">The configuration.</param>
    /// <returns>Whether it is.</returns>
    public static bool UsesEntraId(IConfiguration configuration) =>
        !string.IsNullOrWhiteSpace(configuration.GetSection(EntraIdSection)["ClientId"]);

    /// <summary>Registers sign-in: Entra ID when <c>Workbook:EntraId</c> is configured, else by environment.</summary>
    /// <param name="tarol">The host's Tarol, after <c>AddEndpoints</c>: Entra ID sets the HTTP entries' actor rule.</param>
    /// <param name="environment">The environment.</param>
    /// <param name="configuration">The configuration.</param>
    /// <returns>The builder.</returns>
    /// <exception cref="InvalidOperationException">Entra ID without a directory (tenant) id that is a Guid.</exception>
    public static TarolBuilder AddWorkbookSignIn(this TarolBuilder tarol, IHostEnvironment environment, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(tarol);
        if (!UsesEntraId(configuration))
        {
            tarol.Services.AddWorkbookSignIn(environment, configuration);
            return tarol;
        }
        var section = configuration.GetSection(EntraIdSection);
        // Workbook has one tenant, the seed's: one directory, never "organizations"
        if (!Guid.TryParse(section["TenantId"], out _))
            throw new InvalidOperationException($"Entra ID signs in one directory: set {EntraIdSection}:TenantId to its tenant id.");
        return tarol.AddEntraId(o => section.Bind(o));
    }

    /// <summary>Registers authentication for the environment.</summary>
    /// <param name="services">The host's services.</param>
    /// <param name="environment">The environment.</param>
    /// <param name="configuration">The configuration.</param>
    /// <returns>The services.</returns>
    /// <exception cref="InvalidOperationException">Staging without <c>Workbook:TestUser:User</c>.</exception>
    public static IServiceCollection AddWorkbookSignIn(this IServiceCollection services, IHostEnvironment environment, IConfiguration configuration)
    {
        if (environment.IsDevelopment())
        {
            services.AddOptions<DevelopmentSignInOptions>(DevelopmentSignIn.SchemeName)
                .Bind(configuration.GetSection(DevelopmentSection))
                .PostConfigure(o => o.RolesHeader = true);
            services.AddAuthentication(DevelopmentSignIn.SchemeName)
                .AddScheme<DevelopmentSignInOptions, DevelopmentSignIn>(DevelopmentSignIn.SchemeName, _ => { });
        }
        else if (environment.IsStaging())
        {
            var section = configuration.GetSection(TestUserSection);
            if (string.IsNullOrWhiteSpace(section["User"]))
            {
                throw new InvalidOperationException(
                    $"Staging signs every request in as a fixed test user: set {TestUserSection}:User (and :Roles, :Tenant), " +
                    "and run the host only behind a proxy that asks for a password.");
            }
            services.AddOptions<DevelopmentSignInOptions>(DevelopmentSignIn.SchemeName)
                .Bind(section)
                .PostConfigure(o => o.RolesHeader = false);
            services.AddAuthentication(DevelopmentSignIn.SchemeName)
                .AddScheme<DevelopmentSignInOptions, DevelopmentSignIn>(DevelopmentSignIn.SchemeName, _ => { });
        }
        else
        {
            services.AddAuthentication();
        }
        return services;
    }

    /// <summary>Where the app reads how to sign in (<see cref="MapWorkbookSignIn"/>).</summary>
    public const string BrowserSettingsPath = "/api/sign-in";

    /// <summary>
    /// What the app needs to sign in, as JSON: <c>{"entraId":null}</c> without Entra ID (the app then calls the API as
    /// today), else the directory, the app registration and the API's scope (<c>Workbook:EntraId:ApiScope</c>, default
    /// <c>api://&lt;client id&gt;/access_as_user</c>). Ids only, no secret: the browser login is a public client with PKCE.
    /// Read at run time, so one image serves a site with and without Entra ID.
    /// </summary>
    /// <param name="configuration">The configuration.</param>
    /// <returns>The JSON document.</returns>
    public static string BrowserSettings(IConfiguration configuration)
    {
        JsonObject? entraId = null;
        if (UsesEntraId(configuration))
        {
            var section = configuration.GetSection(EntraIdSection);
            var clientId = section["ClientId"]!;
            entraId = new JsonObject
            {
                ["tenantId"] = section["TenantId"],
                ["clientId"] = clientId,
                ["apiScope"] = section["ApiScope"] is { Length: > 0 } scope ? scope : $"api://{clientId}/access_as_user",
            };
            if (section["Instance"] is { Length: > 0 } instance)
                entraId["instance"] = instance;
        }
        return new JsonObject { ["entraId"] = entraId }.ToJsonString();
    }

    /// <summary>
    /// Maps <see cref="BrowserSettingsPath"/>: anonymous (the app reads it before anyone has signed in) and not in the
    /// OpenAPI document (the app reads it before its typed client exists).
    /// </summary>
    /// <param name="endpoints">The host's endpoints.</param>
    /// <returns>The endpoint.</returns>
    public static IEndpointConventionBuilder MapWorkbookSignIn(this IEndpointRouteBuilder endpoints) =>
        endpoints.MapGet(BrowserSettingsPath, (IConfiguration configuration) =>
                Results.Text(BrowserSettings(configuration), "application/json"))
            .AllowAnonymous()
            .ExcludeFromDescription();

    /// <summary>The tenant the seed fills: the signed-in user's, or <see cref="DevelopmentSignInOptions.DefaultTenant" />.</summary>
    /// <param name="services">The built host's services.</param>
    /// <returns>The tenant.</returns>
    public static Guid SeedTenant(IServiceProvider services)
    {
        // with Entra ID, the directory is the tenant (Tarol's EntraIdTenants.Of)
        if (services.GetService<IConfiguration>() is { } configuration && UsesEntraId(configuration))
            return EntraIdTenants.Of(configuration.GetSection(EntraIdSection)["TenantId"]!).Value;
        var options = services.GetService<IOptionsMonitor<DevelopmentSignInOptions>>()?.Get(DevelopmentSignIn.SchemeName);
        return Guid.Parse(options?.Tenant ?? DevelopmentSignInOptions.DefaultTenant);
    }
}
