using Tarol.Changes.AspNetCore;
using Tarol.Jobs;
using Tarol.Operations;
using Tarol.Persistence;

namespace Workbook.Hosting;

/// <summary>
/// Who the people are and what IT sets for them (W-47), all of it Tarol's: the users directory names the ids in a run's trail,
/// kept current from the sign-in and forgotten a while after somebody's last request; a one-time code by e-mail confirms a
/// release where the sign-in has no second factor; the mail server and how long people are remembered are IT's to change in the
/// app. <c>Tarol:Mail</c> and <c>Tarol:Users:ForgetAfterDays</c> in the configuration are the defaults; a mail server named there
/// can't be changed in the app.
/// </summary>
public static class WorkbookPeople
{
    /// <summary>Who sees more of a person than the name (user name, e-mail address): admins and IT.</summary>
    public const string ProfilePolicy = "workbook-profiles";

    /// <summary>Who changes the technical settings and looks after what got stuck: IT.</summary>
    public const string OperatorPolicy = "workbook-operators";

    /// <summary>Tarol's admin entry, for the app's page for IT.</summary>
    public const string AdminPath = "/api/admin";

    /// <summary>Registers the users directory, the mail, the codes, the settings and the job host that forgets people.</summary>
    /// <param name="tarol">The host's Tarol, after the store, the key store and <c>AddEndpoints</c>.</param>
    /// <returns>The builder.</returns>
    public static TarolBuilder AddWorkbookPeople(this TarolBuilder tarol)
    {
        ArgumentNullException.ThrowIfNull(tarol);
        tarol.Services.AddAuthorizationBuilder()
            .AddPolicy(ProfilePolicy, p => p.RequireRole("admin", "it"))
            .AddPolicy(OperatorPolicy, p => p.RequireRole("it"));
        return tarol
            .AddUserNames(o => o.ProfilePolicy = ProfilePolicy)
            .AddSmtpMail()
            .AddSignInCodes()
            .AddAdminSettings()
            .AddJobs(_ => { });
    }

    /// <summary>Maps the names, the codes and the admin entry.</summary>
    /// <param name="app">The host.</param>
    /// <returns>The host.</returns>
    public static WebApplication MapWorkbookPeople(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);
        app.MapTarolUsers("/api/users");
        // tarol-svelte's form asks for a code at this path only (docs/upstream-suggestions.md, WS-43)
        app.MapTarolSignInCodes();
        app.MapTarolAdmin(AdminPath, OperatorPolicy);
        return app;
    }
}
