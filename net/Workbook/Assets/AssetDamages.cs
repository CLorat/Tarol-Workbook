namespace Workbook;

/// <summary>
/// How an asset's damages change (W-52). A damage keeps its number for good, also when it is repaired, so a checklist started earlier
/// still names the right one.
/// </summary>
public static class AssetDamages
{
    /// <summary>What a completed checklist found, laid over what is known. A damage that got worse is open, whatever it was meanwhile.</summary>
    /// <param name="damages">The damages.</param>
    /// <param name="found">What the checklist found.</param>
    /// <param name="at">When it was completed.</param>
    /// <param name="run">The checklist.</param>
    /// <param name="reference">Its reference.</param>
    /// <returns>The damages after it, and what it did.</returns>
    public static DamagesRead After(IReadOnlyList<Damage> damages, IReadOnlyList<DamageFound> found, DateTimeOffset at, Id<Run> run, Reference reference)
    {
        ArgumentNullException.ThrowIfNull(damages);
        ArgumentNullException.ThrowIfNull(found);
        var after = damages.ToList();
        var notes = new List<DamageNote>();
        foreach (var one in found)
        {
            var what = one.What.GetValueOrDefault("");
            if (one.Finding == DamageFinding.New)
            {
                var damage = new Damage(Next(after), what, at, run, reference, one.Photos, false);
                after.Add(damage);
                notes.Add(new DamageNote(AssetAction.DamageFound, damage.Number, what));
                continue;
            }
            var index = one.Damage.TryGetValue(out int number) ? after.FindIndex(d => d.Number == number) : -1;
            if (index < 0)
                continue;
            var known = after[index];
            if (one.Finding == DamageFinding.Worse)
            {
                // the next worker reads both: what it was, and how it got worse
                after[index] = known with { What = known.What + "; worse: " + what, Photos = [.. known.Photos, .. one.Photos], Repaired = false };
                notes.Add(new DamageNote(AssetAction.DamageWorse, known.Number, what));
            }
            else if (!known.Repaired)
            {
                after[index] = known with { Repaired = true };
                notes.Add(new DamageNote(AssetAction.DamageRepaired, known.Number, known.What));
            }
        }
        return new DamagesRead(after, notes);
    }

    /// <summary>The damages with one more, noted by an admin.</summary>
    /// <param name="damages">The damages.</param>
    /// <param name="what">What it is.</param>
    /// <param name="at">When.</param>
    /// <returns>The damages after it, and what it did.</returns>
    public static DamagesRead With(IReadOnlyList<Damage> damages, string what, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(damages);
        var damage = new Damage(Next(damages), what, at, Option.None, Option.None, [], false);
        return new DamagesRead([.. damages, damage], [new DamageNote(AssetAction.DamageFound, damage.Number, what)]);
    }

    /// <summary>The damages with one of them changed.</summary>
    /// <param name="damages">The damages.</param>
    /// <param name="number">Its number.</param>
    /// <param name="action">What the history says.</param>
    /// <param name="change">The change.</param>
    /// <returns>The damages after it, and what it did; no note when there is no such damage.</returns>
    public static DamagesRead Changed(IReadOnlyList<Damage> damages, int number, AssetAction action, Func<Damage, Damage> change)
    {
        ArgumentNullException.ThrowIfNull(damages);
        ArgumentNullException.ThrowIfNull(change);
        IReadOnlyList<Damage> after = [.. damages.Select(d => d.Number == number ? change(d) : d)];
        return new DamagesRead(after, [.. after.Where(d => d.Number == number).Select(d => new DamageNote(action, d.Number, d.What))]);
    }

    private static int Next(IReadOnlyList<Damage> damages) => damages.Count == 0 ? 1 : damages.Max(d => d.Number) + 1;
}
