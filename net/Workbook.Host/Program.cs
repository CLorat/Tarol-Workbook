using Workbook;
using Workbook.Hosting;
using Workbook.Language;
using Tarol.Changes;
using Tarol.Changes.AspNetCore;
using Tarol.Kernel;
using Tarol.Queries;
using Tarol.Sagas;
using Tarol.Security;
using Tarol.StronglyTypedId;

// Workbook's host (hand-written). With ConnectionStrings:Workbook the data is kept in PostgreSQL, else in memory
// (WorkbookStorage); the seed (seed/checklists.json, through the generated WorkbookSeed) is loaded when Workbook:Seed names a
// file and the store is still empty. Development signs every request in as Workbook:Dev and Staging as the fixed test user
// Workbook:TestUser (WorkbookSignIn); other environments refuse every call. With Workbook:Ai (ChecklistAi, WorkbookAi), the editor can
// have an AI write a checklist. The built app, when it is in wwwroot (the
// container image), is served from the same origin.
var builder = WebApplication.CreateSlimBuilder(args);
var database = builder.Configuration.GetConnectionString(WorkbookStorage.ConnectionName);
var tarol = builder.Services.AddTarol(Workbook.GeneratedModule.Module.With(new SecurityModule(WorkbookSecurity.Map)))
    // a photo is noted on its run by a reaction (RunPhoto.PhotoAdded -> NotePhoto): the store writes the outbox, the worker runs it
    .WithReactions(Workbook.GeneratedReactions.Set)
    .UseWorkbookStore(database)
    .UseWorkbookFiles(database, builder.Configuration)
    .AddReactionWorker()
    .AddProjections(p => p.AddModules())
    .AddSecurity(roles => { })
    // a checklist holds 100,000 characters (ChecklistSource): 6 bytes each at worst in JSON (a control character as \u0001),
    // so 1 MiB carries the longest; Tarol's default of 64 KiB refused a long checklist's draft with 413 (e2e/limits.spec.ts)
    .AddEndpoints(o => o.MaxBody = WorkbookLimits.MaxBody);
builder.Services.AddWorkbookSignIn(builder.Environment, builder.Configuration);
builder.Services.AddAuthorization();
builder.Services.AddChecklistAi(builder.Configuration);
// the operations' PDF: QuestPDF stays in the host (W-30)
builder.Services.AddSingleton<IRunReport, RunPdf>();
builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.TypeInfoResolverChain.Add(ChecklistJson.Default));
builder.Services.AddOpenApi(o => tarol.Modules.ConfigureOpenApi(o));

var app = builder.Build();
if (Directory.Exists(app.Environment.WebRootPath))
{
    // the app's routes are hash routes (#/runs) and its assets relative: index.html and the files are all it needs
    app.UseDefaultFiles();
    app.UseStaticFiles();
}
app.UseAuthentication();
app.UseAuthorization();
app.MapOpenApi();
app.MapModules();
app.MapTarolMe("/api/me");
// the preview, the language, the AI draft and the PDF are operations, mapped by MapModules (model/operations.tarol)
app.MapRunsElsewhere();

if (args is ["openapi", var file])
{
    app.Urls.Add("http://127.0.0.1:0");
    await app.StartAsync();
    using var http = new HttpClient { BaseAddress = new Uri(app.Urls.First()) };
    // the listening port is random: without the servers entry the document is the same on every run
    var document = System.Text.Json.Nodes.JsonNode.Parse(await http.GetStringAsync("/openapi/v1.json"))!.AsObject();
    document.Remove("servers");
    await File.WriteAllTextAsync(file, document.ToJsonString(new System.Text.Json.JsonSerializerOptions { WriteIndented = true }) + "\n");
    await app.StopAsync();
    return;
}

if (app.Configuration["Workbook:Seed"] is { Length: > 0 } seed)
{
    // before the host listens, so /api/me answering means the data is in; into an empty store only, so a restart or a new
    // image keeps what was entered
    if (!await WorkbookSeed.RunIfEmpty(app.Services, seed, (Id<ITenant>)WorkbookSignIn.SeedTenant(app.Services), app.Lifetime.ApplicationStopping))
        app.Logger.LogInformation("The store holds data; the seed {Seed} is not loaded", seed);
}
// a database from before W-33 kept the value lists under an id of their own: the tenant's lists start with that text
if (await WorkbookValueLists.CarryOver(app.Services, (Id<ITenant>)WorkbookSignIn.SeedTenant(app.Services), app.Lifetime.ApplicationStopping))
    app.Logger.LogInformation("The value lists saved before they were the tenant's one are carried over");

app.Run();
