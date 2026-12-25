using Tarol.Changes;
using Tarol.Kernel;
using Tarol.Persistence;
using Tarol.StronglyTypedId;

namespace Workbook.Hosting;

/// <summary>
/// Carries the value lists over that were saved before they became the tenant's one aggregate (W-33). Until then they were a
/// stream with an id of its own, which nothing reads any more; a database from that time would start no run
/// (<c>ValueLists.NotFound</c>) and show an admin an empty page. At start, a tenant whose lists have not started gets the
/// text of the lists saved last under the earlier id, through <see cref="SaveValueLists"/>. The earlier stream stays as it is.
/// </summary>
public static class WorkbookValueLists
{
    /// <summary>The actor of the carried-over save, as the lists' <c>savedBy</c> shows it.</summary>
    public const string Actor = "Upgrade";

    /// <summary>Carries the tenant's earlier lists over in a scope of the host's services, at the host's time.</summary>
    /// <param name="services">The host's services.</param>
    /// <param name="tenant">The tenant.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>Whether lists were carried over.</returns>
    public static async Task<bool> CarryOver(IServiceProvider services, Id<ITenant> tenant, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(services);
        // a new database has no tables yet, and without a seed nothing has made them: IsEmpty does, and an empty store has no lists
        if (await TarolStore.IsEmpty(services, cancellationToken))
            return false;
        using var scope = services.CreateScope();
        var clock = scope.ServiceProvider.GetService<TimeProvider>() ?? TimeProvider.System;
        return await CarryOver(
            scope.ServiceProvider.GetRequiredService<IAggregateStore>(),
            scope.ServiceProvider.GetRequiredService<ChangePipeline>(),
            OperationContext.Start(Tarol.Kernel.Actor.System(Actor), tenant, clock),
            cancellationToken);
    }

    /// <summary>Carries the earlier lists of <paramref name="context"/>'s tenant over, unless its lists have started.</summary>
    /// <param name="store">The store.</param>
    /// <param name="pipeline">The change pipeline.</param>
    /// <param name="context">Who saves, in which tenant.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>Whether lists were carried over: <see langword="false"/> when the tenant's lists exist or it has no earlier ones.</returns>
    /// <exception cref="InvalidOperationException">The context has no tenant, or the save was refused.</exception>
    public static async Task<bool> CarryOver(IAggregateStore store, ChangePipeline pipeline, OperationContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(pipeline);
        ArgumentNullException.ThrowIfNull(context);
        var own = TenantAggregates.IdOf<ValueLists>(context);
        if ((await store.Load(own, context, cancellationToken)).IsSome || store is not IStreamIds streams)
            return false;
        ValueLists? last = null;
        foreach (var id in await streams.StreamIds(ValueLists.StreamType, cancellationToken))
        {
            // every tenant's ids are listed; another tenant's stream does not load in this one
            if (id == own.Value || !(await store.Load(Id<ValueLists>.From(id), context, cancellationToken)).TryGetValue(out ValueLists? earlier))
                continue;
            if (last is null || earlier.SavedAt.GetValueOrDefault(DateTimeOffset.MinValue) > last.SavedAt.GetValueOrDefault(DateTimeOffset.MinValue))
                last = earlier;
        }
        if (last is null)
            return false;
        var saved = await pipeline.Run(new SaveValueLists(last.Source), context, cancellationToken: cancellationToken);
        if (saved.TryGetValue(out Tarol.Results.Violation? refused))
            throw new InvalidOperationException($"The value lists saved before W-33 ({last.Id}) were not carried over: {refused}.");
        return true;
    }
}
