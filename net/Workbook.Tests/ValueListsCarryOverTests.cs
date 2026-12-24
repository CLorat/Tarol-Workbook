using System.Reflection;
using Tarol.Changes;
using Tarol.Kernel;
using Tarol.Options;
using Tarol.Primitives;
using Tarol.StronglyTypedId;
using Tarol.Validations;
using Workbook.Hosting;

namespace Workbook.Tests;

/// <summary>
/// Value lists saved before they were the tenant's one aggregate (W-33) are carried over at start: a database of that time
/// holds them in a stream with an id of its own, begun by <c>ListsCreated</c>.
/// </summary>
public sealed class ValueListsCarryOverTests
{
    private static readonly System.Text.Json.JsonSerializerOptions Json = ValueObjectJson.Options(WorkbookJson.Default);
    private static readonly DateTimeOffset Then = new(2026, 12, 24, 9, 0, 0, TimeSpan.Zero);
    private const string Carriers = "# Carriers\nDHL\nDB Schenker\n";

    private static ChangeTest Test() => ChangeTest.At(Then.AddHours(3), Json).InTenant(Id<ITenant>.New());

    // Nothing raises ListsCreated any more, so the test raises it as the removed CreateValueLists did (and a later save).
    private static ValueLists Earlier(string source, DateTimeOffset savedAt, string? savedLater = null)
    {
        var lists = (ValueLists)Activator.CreateInstance(typeof(ValueLists), BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, null, [Id<ValueLists>.New()], null)!;
        var raise = typeof(AggregateRoot<ValueLists>).GetMethod("Raise", BindingFlags.Instance | BindingFlags.NonPublic, [typeof(AggregateRoot<ValueLists>.Event)])!;
        raise.Invoke(lists, [new ValueLists.ListsCreated(ValueListsSource.Create(source).GetValueOrThrow(), "Carriers", 1, 2, savedAt, "ada")]);
        if (savedLater is not null)
            raise.Invoke(lists, [new ValueLists.ListsSaved(ValueListsSource.Create(savedLater).GetValueOrThrow(), "Carriers", 1, 1, savedAt.AddHours(1), "ada")]);
        return lists;
    }

    private static Task<bool> CarryOver(ChangeTest test) =>
        WorkbookValueLists.CarryOver(test.Store, test.Pipeline, test.Context(Actor.System(WorkbookValueLists.Actor)), TestContext.Current.CancellationToken);

    private static async Task<Id<Checklist>> Published(ChangeTest test)
    {
        var created = await test.When(new CreateChecklist(ChecklistTitle.Create("Outbound").GetValueOrThrow(), Option.None, Option.None), Actor.User("ada"));
        var checklist = (Id<Checklist>)created.Result.GetValueOrThrow().StreamId;
        Assert.True((await test.When(new SaveDraft(checklist, ChecklistSource.Create("Carrier: text, from Carriers\n").GetValueOrThrow()), Actor.User("ada"))).Result.IsSuccess);
        Assert.True((await test.When(new PublishChecklist(checklist), Actor.User("ada"))).Result.IsSuccess);
        return checklist;
    }

    [Fact]
    public async Task ListsSavedBeforeAreTheTenantsListsAfterTheStart()
    {
        var test = Test();
        test.Given(Earlier(Carriers, Then, savedLater: "# Carriers\nUPS\n"));
        var checklist = await Published(test);
        // as a database of that time answers without the carry-over: no run starts
        var before = await test.When(new StartRun(checklist, Reference.Create("TO-1").GetValueOrThrow(), PersonName.Create("Kim").GetValueOrThrow()), Actor.User("kim"));
        Assert.True(before.Result.IsFailure);

        Assert.True(await CarryOver(test));

        var lists = test.Load(TenantAggregates.IdOf<ValueLists>(test.Context()));
        Assert.Equal("# Carriers\nUPS\n", lists.Source.Value);
        Assert.Equal(("Carriers", 1, 1), (lists.Names, lists.ListCount, lists.ValueCount));
        var started = await test.When(new StartRun(checklist, Reference.Create("TO-1").GetValueOrThrow(), PersonName.Create("Kim").GetValueOrThrow()), Actor.User("kim"));
        Assert.True(started.Result.IsSuccess, $"{started.Result}");
    }

    [Fact]
    public async Task OfSeveralEarlierListsTheOnesSavedLastAreCarriedOver()
    {
        var test = Test();
        test.Given(Earlier("# Carriers\nHermes\n", Then.AddHours(2)));
        test.Given(Earlier(Carriers, Then));

        Assert.True(await CarryOver(test));

        Assert.Equal("# Carriers\nHermes\n", test.Load(TenantAggregates.IdOf<ValueLists>(test.Context())).Source.Value);
    }

    [Fact]
    public async Task ListsTheTenantSavedSinceAreLeftAsTheyAre()
    {
        var test = Test();
        test.Given(Earlier(Carriers, Then));
        Assert.True((await test.When(new SaveValueLists(ValueListsSource.Create("# Docks\nDock 1\n").GetValueOrThrow()), Actor.User("ada"))).Result.IsSuccess);

        Assert.False(await CarryOver(test));
        // and a second start carries nothing over again
        Assert.False(await CarryOver(test));

        Assert.Equal("# Docks\nDock 1\n", test.Load(TenantAggregates.IdOf<ValueLists>(test.Context())).Source.Value);
    }

    [Fact]
    public async Task WithoutEarlierListsNothingIsStarted()
    {
        var test = Test();

        Assert.False(await CarryOver(test));

        Assert.Empty(test.Store.Recorded);
    }

    [Fact]
    public async Task AnotherTenantsEarlierListsAreNotCarriedOver()
    {
        var test = Test();
        test.Given(Earlier(Carriers, Then));
        test.InTenant(Id<ITenant>.New());

        Assert.False(await CarryOver(test));
    }
}
