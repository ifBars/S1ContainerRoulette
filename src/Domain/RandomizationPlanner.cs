using System;
using System.Collections.Generic;
using System.Linq;

namespace ContainerRoulette.Domain;

public sealed class ItemCandidate
{
    public ItemCandidate(string id, int stackLimit)
    {
        Id = id;
        StackLimit = stackLimit;
    }

    public string Id { get; }

    public int StackLimit { get; }
}

public sealed class OccupiedSlot
{
    public OccupiedSlot(int index, string itemId, int quantity)
    {
        Index = index;
        ItemId = itemId;
        Quantity = quantity;
    }

    public int Index { get; }

    public string ItemId { get; }

    public int Quantity { get; }
}

public sealed class PlannedReplacement
{
    public PlannedReplacement(
        int slotIndex,
        string sourceItemId,
        string targetItemId,
        int quantity)
    {
        SlotIndex = slotIndex;
        SourceItemId = sourceItemId;
        TargetItemId = targetItemId;
        Quantity = quantity;
    }

    public int SlotIndex { get; }

    public string SourceItemId { get; }

    public string TargetItemId { get; }

    public int Quantity { get; }
}

public interface IRandomSource
{
    int Next(int exclusiveMaximum);
}

public sealed class RandomizationPlanner
{
    public IReadOnlyList<PlannedReplacement> CreatePlan(
        IEnumerable<OccupiedSlot> slots,
        IEnumerable<ItemCandidate> candidates,
        IRandomSource random)
    {
        if (slots == null)
            throw new ArgumentNullException(nameof(slots));
        if (candidates == null)
            throw new ArgumentNullException(nameof(candidates));
        if (random == null)
            throw new ArgumentNullException(nameof(random));

        var candidateList = candidates
            .Where(candidate =>
                !string.IsNullOrWhiteSpace(candidate.Id) &&
                candidate.StackLimit > 0)
            .GroupBy(candidate => candidate.Id, StringComparer.OrdinalIgnoreCase)
            .Select(group => group.First())
            .ToArray();

        if (candidateList.Length == 0)
            return Array.Empty<PlannedReplacement>();

        var replacements = new List<PlannedReplacement>();

        foreach (var slot in slots)
        {
            if (slot.Index < 0 || slot.Quantity <= 0 || string.IsNullOrWhiteSpace(slot.ItemId))
                continue;

            var eligible = candidateList
                .Where(candidate =>
                    candidateList.Length == 1 ||
                    !string.Equals(candidate.Id, slot.ItemId, StringComparison.OrdinalIgnoreCase))
                .ToArray();
            if (eligible.Length == 0)
                continue;

            var target = eligible[random.Next(eligible.Length)];
            replacements.Add(new PlannedReplacement(
                slot.Index,
                slot.ItemId,
                target.Id,
                Math.Min(slot.Quantity, target.StackLimit)));
        }

        return replacements;
    }
}

internal sealed class SystemRandomSource : IRandomSource
{
    private readonly Random _random = new();

    public int Next(int exclusiveMaximum) =>
        _random.Next(exclusiveMaximum);
}
