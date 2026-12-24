using Tarol.Persistence;
using Tarol.Persistence.Npgsql;
using Tarol.Queries;
using Tarol.Queries.Npgsql;

namespace Workbook.Hosting;

/// <summary>
/// Where Workbook keeps its data: in PostgreSQL when the connection string <c>ConnectionStrings:Workbook</c> is set (the event
/// store and the read models in the schema <c>tarol</c>, created or upgraded at start). Without it the data is in memory, and
/// every start begins empty: in Development (the end-to-end tests) as it is, anywhere else only when <c>Workbook:InMemory</c>
/// says <c>true</c>. A deployment whose connection string is missing or misspelt doesn't start (W-34), since it would answer
/// as healthy and lose what was entered at the next restart.
/// </summary>
public static class WorkbookStorage
{
    /// <summary>The name of the connection string (<c>ConnectionStrings:Workbook</c>, or <c>ConnectionStrings__Workbook</c>).</summary>
    public const string ConnectionName = "Workbook";

    /// <summary>The setting that allows the in-memory store outside Development (<c>Workbook__InMemory=true</c>).</summary>
    public const string InMemory = "Workbook:InMemory";

    /// <summary>The store and the read models: PostgreSQL with the connection string, else in memory where that is allowed.</summary>
    /// <param name="tarol">The Tarol builder.</param>
    /// <param name="configuration">The configuration with the connection string and <see cref="InMemory"/>.</param>
    /// <param name="environment">The host's environment: in memory needs no permission in Development.</param>
    /// <param name="allowInMemory">The caller keeps no data (the run that only writes the OpenAPI document).</param>
    /// <returns>The builder.</returns>
    /// <exception cref="InvalidOperationException">No connection string outside Development, and in memory isn't allowed.</exception>
    public static TarolBuilder UseWorkbookStore(this TarolBuilder tarol, IConfiguration configuration, IHostEnvironment environment, bool allowInMemory = false)
    {
        ArgumentNullException.ThrowIfNull(tarol);
        ArgumentNullException.ThrowIfNull(configuration);
        // the feed notifies the read models, and they push their checkpoints, so a list reads its own write at once
        tarol.UseNpgsqlOrInMemoryStore(configuration.GetConnectionString(ConnectionName), environment, new NpgsqlStoreOptions { NotifyFeed = true },
            allowInMemory || string.Equals(configuration[InMemory], "true", StringComparison.OrdinalIgnoreCase),
            $"ConnectionStrings:{ConnectionName}; {InMemory}=true starts empty in memory");
        return tarol.UsesInMemoryStore
            ? tarol.UseInMemoryReadModels()
            : tarol.UseNpgsqlReadModels(new NpgsqlReadModelOptions { PushCheckpoints = true });
    }
}
