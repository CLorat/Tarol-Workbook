using Workbook;
using Workbook.Hosting;
using Workbook.Hosting.Mcp;
using Workbook.Language;
using Tarol.Changes;
using Tarol.Changes.AspNetCore;
using Tarol.Kernel;
using Tarol.Operations;
using Tarol.Queries;
using Tarol.Sagas;
using Tarol.Security;
using Tarol.StronglyTypedId;

// Workbook's host (hand-written). With ConnectionStrings:Workbook the data is kept in PostgreSQL; without it in memory in
// Development, and elsewhere the host doesn't start unless Workbook:InMemory allows it (WorkbookStorage, W-34); the seed
// (seed/checklists.json, through the generated WorkbookSeed) is loaded when Workbook:Seed names a file and the store is still
// empty. Development signs every request in as Workbook:Dev and Staging as the fixed test user Workbook:TestUser
// (WorkbookSignIn); other environments refuse every call. With Workbook:Ai (ChecklistAi, WorkbookAi), the editor can have an
// AI write a checklist. The built app, when it is in wwwroot (the container image), is served from the same origin.
var builder = WebApplication.CreateSlimBuilder(args);
var tarol = builder.Services.AddTarol(Workbook.GeneratedModule.Module.With(new SecurityModule(WorkbookSecurity.Map)))
    // a photo is noted on its run by a reaction (RunPhoto.PhotoAdded -> NotePhoto): the store writes the outbox, the worker runs it
    .WithReactions(Workbook.GeneratedReactions.Set)
    // writing the OpenAPI document keeps no data: that run needs no database and no permission
    .UseWorkbookStore(builder.Configuration, builder.Environment, allowInMemory: args is ["openapi", _])
    .UseWorkbookFiles(builder.Configuration)
    .AddReactionWorker()
    .AddProjections(p => p.AddModules())
    // who changed a checklist, when, and whether through an assistant (W-47)
    .AddWorkbookHistory()
    .AddSecurity(roles => { })
    // a checklist holds 100,000 characters (ChecklistSource): 6 bytes each at worst in JSON (a control character as \u0001),
    // so 1 MiB carries the longest; Tarol's default of 64 KiB refused a long checklist's draft with 413 (e2e/limits.spec.ts)
    .AddEndpoints(o =>
    {
        o.MaxBody = WorkbookLimits.MaxBody;
        // the application recorded with every change (W-47)
        o.Client = WorkbookHistory.ClientOf;
    })
    // /health/live, /health/ready and /health/tarol (MapTarolHealth), after the store and the other parts, as it reads them
    .AddOperations()
    // Entra ID where Workbook:EntraId is configured (W-41), else by environment; after AddEndpoints, whose actor rule it sets
    .AddWorkbookSignIn(builder.Environment, builder.Configuration);
builder.Services.AddWorkbookMcp(builder.Environment, builder.Configuration);
builder.Services.AddAuthorization();
builder.Services.AddChecklistAi(builder.Configuration);
// the operations' PDF: QuestPDF stays in the host (W-30)
builder.Services.AddSingleton<IRunReport, RunPdf>();
builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.TypeInfoResolverChain.Add(ChecklistJson.Default));
// the OpenAPI document asks for the type inside Option<DateOnly> (FieldValue.Date, W-49), which the model's own JSON context leaves out (WS-43)
builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.TypeInfoResolverChain.Add(AssetJson.Default));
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
// the names of the people in the history, as their tokens say them (W-47)
app.UseTarolUserNames();
app.MapOpenApi();
app.MapModules();
app.MapTarolMe("/api/me");
// anonymous: how the app signs in, read before anyone has (W-42)
app.MapWorkbookSignIn();
// anonymous whatever the sign-in, so the image's health check passes in Production too (W-34); the host listens only once
// the seed is in
app.MapTarolHealth();
// the preview, the language, the AI draft and the PDF are operations, mapped by MapModules (model/operations.tarol)
app.MapRunsElsewhere();
app.MapWorkbookHistory();
// /mcp for Claude and Microsoft Copilot, when Workbook:Mcp:Enabled says so (W-41)
app.MapWorkbookMcp();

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
    // before the host listens, so /health/ready (and /api/me) answering means the data is in; into an empty store only, so a restart or a new
    // image keeps what was entered
    if (!await WorkbookSeed.RunIfEmpty(app.Services, seed, (Id<ITenant>)WorkbookSignIn.SeedTenant(app.Services), app.Lifetime.ApplicationStopping))
        app.Logger.LogInformation("The store holds data; the seed {Seed} is not loaded", seed);
}
// a database from before W-33 kept the value lists under an id of their own: the tenant's lists start with that text
if (await WorkbookValueLists.CarryOver(app.Services, (Id<ITenant>)WorkbookSignIn.SeedTenant(app.Services), app.Lifetime.ApplicationStopping))
    app.Logger.LogInformation("The value lists saved before they were the tenant's one are carried over");

app.Run();
