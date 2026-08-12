using ContainerRoulette.Domain;
using S1API.Internal.Abstraction;
using S1API.Saveables;

namespace ContainerRoulette.Persistence;

public sealed class ContainerRouletteSave : Saveable
{
    [SaveableField(Constants.SaveKey)]
    private ContainerRouletteState _state = new();

    private RandomizedContainerLedger _ledger;

    public ContainerRouletteSave()
    {
        Instance = this;
        _ledger = new RandomizedContainerLedger(_state);
    }

    internal static ContainerRouletteSave? Instance { get; private set; }

    internal int RandomizedContainerCount => _ledger.Count;

    internal bool TryReserve(string containerKey) =>
        _ledger.TryReserve(containerKey);

    internal bool WasRandomized(string containerKey) =>
        _ledger.Contains(containerKey);

    protected override void OnCreated()
    {
        _state = new ContainerRouletteState();
        ResetLedger();
    }

    protected override void OnLoaded()
    {
        _state ??= new ContainerRouletteState();
        ResetLedger();
    }

    private void ResetLedger()
    {
        Instance = this;
        _ledger = new RandomizedContainerLedger(_state);
    }
}
