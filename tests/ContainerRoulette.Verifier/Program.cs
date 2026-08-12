using ContainerRoulette.Domain;

var tests = new (string Name, Action Run)[]
{
    ("empty container produces no replacements", EmptyContainerProducesNoReplacements),
    ("same item is excluded when alternatives exist", SameItemIsExcluded),
    ("quantity is clamped to target stack limit", QuantityIsClamped),
    ("invalid inputs are ignored", InvalidInputsAreIgnored),
    ("reserved storage prevents every reopen reroll", LedgerPreventsRerolls),
    ("ledger normalizes persisted duplicates", LedgerNormalizesPersistedDuplicates),
    ("tutorial scene is excluded from randomization", TutorialSceneIsExcluded),
    ("main scene remains eligible for randomization", MainSceneRemainsEligible),
};

var failures = 0;
foreach (var test in tests)
{
    try
    {
        test.Run();
        Console.WriteLine($"PASS|{test.Name}");
    }
    catch (Exception ex)
    {
        failures++;
        Console.Error.WriteLine($"FAIL|{test.Name}|{ex.Message}");
    }
}

Console.WriteLine($"RESULT|Passed={tests.Length - failures}|Failed={failures}");
return failures == 0 ? 0 : 1;

static void EmptyContainerProducesNoReplacements()
{
    var plan = new RandomizationPlanner().CreatePlan(
        Array.Empty<OccupiedSlot>(),
        new[] { new ItemCandidate("wateringcan", 1) },
        new SequenceRandomSource(0));

    Equal(0, plan.Count);
}

static void SameItemIsExcluded()
{
    var plan = new RandomizationPlanner().CreatePlan(
        new[] { new OccupiedSlot(2, "wateringcan", 1) },
        new[]
        {
            new ItemCandidate("wateringcan", 1),
            new ItemCandidate("cauldron", 1),
        },
        new SequenceRandomSource(0));

    Equal(1, plan.Count);
    Equal("cauldron", plan[0].TargetItemId);
}

static void QuantityIsClamped()
{
    var plan = new RandomizationPlanner().CreatePlan(
        new[] { new OccupiedSlot(0, "cash", 500) },
        new[] { new ItemCandidate("cauldron", 1) },
        new SequenceRandomSource(0));

    Equal(1, plan[0].Quantity);
}

static void InvalidInputsAreIgnored()
{
    var plan = new RandomizationPlanner().CreatePlan(
        new[]
        {
            new OccupiedSlot(-1, "cash", 1),
            new OccupiedSlot(0, string.Empty, 1),
            new OccupiedSlot(1, "cash", 0),
        },
        new[]
        {
            new ItemCandidate(string.Empty, 1),
            new ItemCandidate("cauldron", 0),
        },
        new SequenceRandomSource(0));

    Equal(0, plan.Count);
}

static void LedgerPreventsRerolls()
{
    var ledger = new RandomizedContainerLedger(new ContainerRouletteState());

    True(ledger.TryReserve("world:abc"));
    True(!ledger.TryReserve("WORLD:ABC"));
    Equal(1, ledger.Count);
}

static void LedgerNormalizesPersistedDuplicates()
{
    var state = new ContainerRouletteState
    {
        RandomizedContainerKeys = new List<string>
        {
            "world:abc",
            "WORLD:ABC",
            "placeable:def",
        },
    };

    var ledger = new RandomizedContainerLedger(state);

    Equal(2, ledger.Count);
    Equal(2, state.RandomizedContainerKeys.Count);
    True(ledger.Contains("world:abc"));
}

static void TutorialSceneIsExcluded()
{
    True(!ContainerEligibility.ShouldRandomizeScene("Tutorial"));
    True(!ContainerEligibility.ShouldRandomizeScene(" tutorial "));
}

static void MainSceneRemainsEligible()
{
    True(ContainerEligibility.ShouldRandomizeScene("Main"));
    True(ContainerEligibility.ShouldRandomizeScene(string.Empty));
}

static void Equal<T>(T expected, T actual)
{
    if (!EqualityComparer<T>.Default.Equals(expected, actual))
        throw new InvalidOperationException($"Expected '{expected}', got '{actual}'.");
}

static void True(bool condition)
{
    if (!condition)
        throw new InvalidOperationException("Expected condition to be true.");
}

sealed class SequenceRandomSource(params int[] values) : IRandomSource
{
    private int _index;

    public int Next(int exclusiveMaximum)
    {
        if (exclusiveMaximum <= 0)
            throw new ArgumentOutOfRangeException(nameof(exclusiveMaximum));

        var value = values.Length == 0 ? 0 : values[_index++ % values.Length];
        return Math.Abs(value) % exclusiveMaximum;
    }
}
