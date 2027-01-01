using Tarol.Options;
using Tarol.Queries;
using Workbook.Hosting;
using Workbook.Language;

namespace Workbook.Tests;

/// <summary>unique across runs: the language, and finding the other runs that gave an answer (W-26).</summary>
public sealed class RunsElsewhereTests
{
    private static readonly Guid Outbound = Guid.CreateVersion7();
    private static readonly Guid Inbound = Guid.CreateVersion7();
    private static readonly DateTimeOffset At = new(2026, 12, 20, 8, 0, 0, TimeSpan.Zero);

    private const string Source = "Pallets: count 1..\nFor each pallet:\n  SSCC: text, unique across runs\nSeal: text\n";

    [Theory]
    [InlineData("SSCC: text, unique across runs", false)]
    [InlineData("Pallets: count 1..\nFor each pallet:\n  SSCC: scan, unique across runs", true)]
    [InlineData("Delivery note: text, unique across runs, optional", false)]
    public void UniqueAcrossRunsIsReadAndPrintedBack(string source, bool uniqueInTheRun)
    {
        var definition = ChecklistParser.Parse(source).Definition!;
        var item = definition.AllItems().Single(i => i.AcrossRuns);

        // in a For each, the pallets of one run differ too
        Assert.Equal(uniqueInTheRun, item.Unique);
        Assert.Equal(source + "\n", ChecklistPrinter.Print(definition));
    }

    [Theory]
    [InlineData("Pallets: count 1..\nFor each pallet:\n  SSCC: text, unique, unique across runs", "says unique already")]
    [InlineData("Seal intact: yes / no, unique across runs", "Only a text, a scan")]
    public void AMistakeInUniqueAcrossRunsSaysWhatToWrite(string source, string message)
    {
        Assert.Contains(ChecklistParser.Parse(source).Diagnostics, d => d.Message.Contains(message, StringComparison.Ordinal));
    }

    private static RunsRow Row(Guid id, Guid checklist, string reference, RunState state, params (string Item, string Value)[] answers) =>
        new(id, "Outbound", false, null, checklist, 1, reference, null, null, "Kim", At.AddDays(reference.Length), null,
            answers.Select(a => new Answer(ItemKey.Create(a.Item).GetValueOrThrow(), AnswerValue.Create(a.Value).GetValueOrThrow(), Option.None, false, At, "kim")).ToList(),
            state);

    private static async Task<InMemoryReadModelStore<RunsRow>> Store(params RunsRow[] rows)
    {
        var store = new InMemoryReadModelStore<RunsRow>();
        await store.Prepare(TestContext.Current.CancellationToken);
        await store.Replace(rows.Select(r => new Versioned<RunsRow>(new RowKey(Guid.Empty, r.Id), 1, r)).ToList(), TestContext.Current.CancellationToken);
        return store;
    }

    [Fact]
    public async Task AnotherRunOfTheChecklistWithTheSameAnswerIsFound()
    {
        var me = Guid.CreateVersion7();
        var store = await Store(
            Row(me, Outbound, "TO-3", RunState.InProgress, ("pallet.1.sscc", "340123450000000017")),
            Row(Guid.CreateVersion7(), Outbound, "TO-1", RunState.Completed, ("pallet.2.sscc", " 340123450000000017 ")),
            Row(Guid.CreateVersion7(), Outbound, "TO-22", RunState.Cancelled, ("pallet.1.sscc", "340123450000000017")),
            Row(Guid.CreateVersion7(), Inbound, "LS-1", RunState.Completed, ("pallet.1.sscc", "340123450000000017")),
            Row(Guid.CreateVersion7(), Outbound, "TO-333", RunState.Completed, ("pallet.1.sscc", "340123450000000024"), ("seal", "340123450000000017")));
        var definition = ChecklistParser.Parse(Source).Definition!;

        var others = await RunsElsewhere.Find(store, Guid.Empty, me, Outbound, definition, "pallet.1.sscc", "340123450000000017", false, TestContext.Current.CancellationToken);

        // not itself, not a cancelled run, not another checklist, not another question
        var other = Assert.Single(others);
        Assert.Equal(("TO-1", "pallet.2.sscc", "Kim"), (other.Reference, other.Key, other.PerformedBy));
    }

    [Fact]
    public async Task AQuestionThatIsNotUniqueAcrossRunsLooksNowhere()
    {
        var store = await Store(Row(Guid.CreateVersion7(), Outbound, "TO-1", RunState.Completed, ("seal", "S-1")));
        var definition = ChecklistParser.Parse(Source).Definition!;

        Assert.Empty(await RunsElsewhere.Find(store, Guid.Empty, Guid.CreateVersion7(), Outbound, definition, "seal", "S-1", false, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task EveryPageOfRunsIsSearched()
    {
        // more runs than one page holds, all with the answer: every one is found
        var rows = Enumerable.Range(1, 450).Select(n => Row(Guid.CreateVersion7(), Outbound, $"TO-{n}", RunState.Completed, ("pallet.1.sscc", "S-1"))).ToArray();
        var store = await Store(rows);
        var definition = ChecklistParser.Parse(Source).Definition!;

        var others = await RunsElsewhere.Find(store, Guid.Empty, Guid.CreateVersion7(), Outbound, definition, "pallet.1.sscc", "s-1", false, TestContext.Current.CancellationToken);

        Assert.Equal(450, others.Count);
    }

    // a test run with a real pallet's code must not make that pallet's real run a deviation, nor the other way round (W-45)
    [Fact]
    public async Task ATestRunAndARealRunAreNeverCompared()
    {
        var test = Row(Guid.CreateVersion7(), Outbound, "T-1", RunState.Completed, ("seal", "S-1")) with { Test = true };
        var real = Row(Guid.CreateVersion7(), Outbound, "TO-1", RunState.Completed, ("seal", "S-1"));
        var store = await Store(test, real);
        var definition = ChecklistParser.Parse("Seal: text, unique across runs").Definition!;

        var forReal = await RunsElsewhere.Find(store, Guid.Empty, Guid.CreateVersion7(), Outbound, definition, "seal", "S-1", false, TestContext.Current.CancellationToken);
        var forTest = await RunsElsewhere.Find(store, Guid.Empty, Guid.CreateVersion7(), Outbound, definition, "seal", "S-1", true, TestContext.Current.CancellationToken);

        Assert.Equal("TO-1", Assert.Single(forReal).Reference);
        Assert.Equal("T-1", Assert.Single(forTest).Reference);
    }
}
