using Tarol.Persistence;
using Tarol.Persistence.Npgsql;
using Tarol.Queries;
using Tarol.Queries.Npgsql;

namespace Workbook.Hosting;

/// <summary>
/// Where Workbook keeps its data: in PostgreSQL when the connection string <c>ConnectionStrings:Workbook</c> is set (the event
/// store and the read models in the schema <c>tarol</c>, created or upgraded at start), else in memory, as in development and
/// the end-to-end tests, where every start begins empty.
/// </summary>
public static class WorkbookStorage
{
    /// <summary>The name of the connection string (<c>ConnectionStrings:Workbook</c>, or <c>ConnectionStrings__Workbook</c>).</summary>
    public const string ConnectionName = "Workbook";

    /// <summary>The store and the read models: PostgreSQL with <paramref name="connectionString"/>, else in memory.</summary>
    /// <param name="tarol">The Tarol builder.</param>
    /// <param name="connectionString">The PostgreSQL connection string, or <see langword="null"/>.</param>
    /// <returns>The builder.</returns>
    public static TarolBuilder UseWorkbookStore(this TarolBuilder tarol, string? connectionString)
        => string.IsNullOrEmpty(connectionString)
            ? tarol.UseInMemoryStore().UseInMemoryReadModels()
            // the feed notifies the read models, and they push their checkpoints, so a list reads its own write at once
            : tarol.UseNpgsqlStore(connectionString, new NpgsqlStoreOptions { NotifyFeed = true })
                .UseNpgsqlReadModels(new NpgsqlReadModelOptions { PushCheckpoints = true });
}
