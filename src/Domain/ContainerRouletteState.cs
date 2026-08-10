using System;
using System.Collections.Generic;

namespace ContainerRoulette.Domain;

[Serializable]
public sealed class ContainerRouletteState
{
    public List<string> RandomizedContainerKeys = new();
}

public sealed class RandomizedContainerLedger
{
    private readonly ContainerRouletteState _state;
    private readonly HashSet<string> _keys;

    public RandomizedContainerLedger(ContainerRouletteState state)
    {
        _state = state ?? throw new ArgumentNullException(nameof(state));
        _state.RandomizedContainerKeys ??= new List<string>();
        _keys = new HashSet<string>(
            _state.RandomizedContainerKeys,
            StringComparer.OrdinalIgnoreCase);
        NormalizePersistedKeys();
    }

    public int Count => _keys.Count;

    public bool TryReserve(string containerKey)
    {
        if (string.IsNullOrWhiteSpace(containerKey))
            return false;

        var normalized = containerKey.Trim();
        if (!_keys.Add(normalized))
            return false;

        _state.RandomizedContainerKeys.Add(normalized);
        return true;
    }

    public bool Contains(string containerKey) =>
        !string.IsNullOrWhiteSpace(containerKey) && _keys.Contains(containerKey.Trim());

    private void NormalizePersistedKeys()
    {
        _state.RandomizedContainerKeys.Clear();
        _state.RandomizedContainerKeys.AddRange(_keys);
    }
}
