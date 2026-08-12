using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using ContainerRoulette.Audio;
using ContainerRoulette.Config;
using ContainerRoulette.Domain;
using ContainerRoulette.Logging;
using ContainerRoulette.Persistence;
using ContainerRoulette.UI;
using MelonLoader;
using S1API.Internal.Abstraction;

#if IL2CPP
using Il2CppInterop.Runtime;
using S1ClothingDefinition = Il2CppScheduleOne.Clothing.ClothingDefinition;
using S1ClothingInstance = Il2CppScheduleOne.Clothing.ClothingInstance;
using S1ClothingColor = Il2CppScheduleOne.Clothing.EClothingColor;
using S1ItemDefinition = Il2CppScheduleOne.ItemFramework.ItemDefinition;
using S1ItemInstance = Il2CppScheduleOne.ItemFramework.ItemInstance;
using S1Registry = Il2CppScheduleOne.Registry;
using S1StorageEntity = Il2CppScheduleOne.Storage.StorageEntity;
#else
using S1ClothingDefinition = ScheduleOne.Clothing.ClothingDefinition;
using S1ClothingInstance = ScheduleOne.Clothing.ClothingInstance;
using S1ClothingColor = ScheduleOne.Clothing.EClothingColor;
using S1ItemDefinition = ScheduleOne.ItemFramework.ItemDefinition;
using S1ItemInstance = ScheduleOne.ItemFramework.ItemInstance;
using S1Registry = ScheduleOne.Registry;
using S1StorageEntity = ScheduleOne.Storage.StorageEntity;
#endif

namespace ContainerRoulette.Runtime;

internal static class ContainerRandomizerRuntime
{
    private static readonly RandomizationPlanner Planner = new();
    private static readonly IRandomSource Random = new SystemRandomSource();
    private static readonly HashSet<string> SessionFallbackLedger =
        new(StringComparer.OrdinalIgnoreCase);
    private static readonly S1ClothingColor[] ClothingColors =
        Enum.GetValues(typeof(S1ClothingColor)).Cast<S1ClothingColor>().ToArray();
    private static StorageSpinnerAnimation? _activeAnimation;

    internal static bool IsAnimating => _activeAnimation != null;

#if CONTAINER_ROULETTE_SMOKE
    internal static bool SmokeSettledVisualsMatchPlan(out int settledCount)
    {
        var animation = _activeAnimation;
        if (animation == null)
        {
            settledCount = 0;
            return false;
        }

        return animation.SmokeSettledVisualsMatchPlan(out settledCount);
    }

    internal static bool SmokeRandomizedClothingUsesMultipleColors(
        out string itemId,
        out int distinctColorCount)
    {
        itemId = string.Empty;
        var observedColors = new HashSet<S1ClothingColor>();

        foreach (var definition in GetCandidateDefinitions().Values)
        {
            var clothingDefinition = AsClothingDefinition(definition);
            if (clothingDefinition == null || !clothingDefinition.Colorable)
                continue;

            itemId = definition.ID;
            for (var attempt = 0; attempt < ClothingColors.Length * 2; attempt++)
            {
                CreateRandomizedInstance(definition, 1, out var color);
                if (color.HasValue)
                    observedColors.Add(color.Value);
            }

            break;
        }

        distinctColorCount = observedColors.Count;
        return !string.IsNullOrWhiteSpace(itemId) && distinctColorCount > 1;
    }
#endif

    internal static void TryRandomize(S1StorageEntity? storage)
    {
        if (storage == null)
            return;

        var sceneName = storage.gameObject.scene.name;
        if (!ContainerEligibility.ShouldRandomizeScene(sceneName))
        {
            ModLog.Debug(
                $"{Constants.LogTag} Skipped '{storage.StorageEntityName}' because " +
                $"scene '{sceneName}' contains progression-critical tutorial storage.");
            return;
        }

        if (!storage.IsServerInitialized)
        {
            ModLog.Debug(
                $"{Constants.LogTag} Skipped '{storage.StorageEntityName}' because this peer is not the host. " +
                "Client-opened containers are outside the current prototype scope.");
            return;
        }

        var containerKey = ContainerIdentity.Resolve(storage);
        if (!TryReserve(containerKey))
        {
            ModLog.Debug(
                $"{Constants.LogTag} Already randomized '{storage.StorageEntityName}' ({containerKey}).");
            return;
        }

        try
        {
            var definitionsById = GetCandidateDefinitions();
            var slots = GetOccupiedSlots(storage);
            var plan = Planner.CreatePlan(
                slots,
                definitionsById.Values.Select(definition =>
                    new ItemCandidate(definition.ID, Math.Max(1, definition.StackLimit))),
                Random);

            GearingUpCompatibility.Track(storage, plan);

            if (ModPreferences.AnimationEnabled && plan.Count > 0)
            {
                CompleteActiveAnimation("Superseded");
                _activeAnimation = new StorageSpinnerAnimation(
                    storage,
                    plan,
                    definitionsById,
                    definitionsById.Values.OrderBy(definition => definition.ID).ToArray());
                ModLog.Debug(
                    $"{Constants.LogTag} SPIN_STARTED|Key={containerKey}|" +
                    $"Name={storage.StorageEntityName}|Slots={plan.Count}");
                MelonCoroutines.Start(RunAnimation(_activeAnimation));
                return;
            }

            CompleteRandomization(storage, plan, definitionsById, containerKey, 0f);
        }
        catch (Exception ex)
        {
            MelonLogger.Error(
                $"{Constants.LogTag} Failed while randomizing '{storage.StorageEntityName}' " +
                $"({containerKey}); it remains reserved to prevent rerolls: {ex}");
        }
    }

    private static IEnumerator RunAnimation(StorageSpinnerAnimation animation)
    {
        while (ReferenceEquals(_activeAnimation, animation))
        {
            try
            {
                if (!ModPreferences.AnimationEnabled || animation.Update())
                {
                    CompleteActiveAnimation("Settled");
                    yield break;
                }
            }
            catch (Exception ex)
            {
                MelonLogger.Error(
                    $"{Constants.LogTag} Spinner animation failed; settling immediately: {ex}");
                CompleteActiveAnimation("FailedSafely");
                yield break;
            }

            yield return null;
        }
    }

    internal static void Shutdown()
    {
        CompleteActiveAnimation("Shutdown");
        GearingUpCompatibility.Shutdown();
        CasinoSlotAudio.Shutdown();
    }

    private static bool TryReserve(string containerKey)
    {
        var save = ContainerRouletteSave.Instance;
        return save != null
            ? save.TryReserve(containerKey)
            : SessionFallbackLedger.Add(containerKey);
    }

    private static Dictionary<string, S1ItemDefinition> GetCandidateDefinitions()
    {
        var registry = S1Registry.Instance
                       ?? throw new InvalidOperationException("The item registry is not ready.");
        var result = new Dictionary<string, S1ItemDefinition>(StringComparer.OrdinalIgnoreCase);

        foreach (var definition in registry.GetAllItems())
        {
            if (definition == null || string.IsNullOrWhiteSpace(definition.ID))
                continue;

            result[definition.ID] = definition;
        }

        if (result.Count == 0)
            throw new InvalidOperationException("The item registry contains no randomization candidates.");

        return result;
    }

    private static List<OccupiedSlot> GetOccupiedSlots(S1StorageEntity storage)
    {
        var occupied = new List<OccupiedSlot>();

        for (var index = 0; index < storage.ItemSlots.Count; index++)
        {
            var slot = storage.ItemSlots[index];
            if (slot.IsLocked)
                continue;

            var item = slot.ItemInstance;
            if (item == null || item.Quantity <= 0 || string.IsNullOrWhiteSpace(item.ID))
                continue;

            occupied.Add(new OccupiedSlot(index, item.ID, item.Quantity));
        }

        return occupied;
    }

    private static void CompleteActiveAnimation(string reason)
    {
        var animation = _activeAnimation;
        if (animation == null)
            return;

        _activeAnimation = null;
        try
        {
            animation.ReleaseLocks();
            var containerKey = ContainerIdentity.Resolve(animation.Storage);
            CompleteRandomization(
                animation.Storage,
                animation.Plan,
                animation.DefinitionsById,
                containerKey,
                animation.ElapsedSeconds);
            ModLog.Debug(
                $"{Constants.LogTag} SPIN_FINISHED|Key={containerKey}|" +
                $"Reason={reason}|Elapsed={animation.ElapsedSeconds:F2}");
        }
        catch (Exception ex)
        {
            MelonLogger.Error(
                $"{Constants.LogTag} Failed while settling spinner animation; " +
                $"the container remains reserved: {ex}");
        }
    }

    private static void CompleteRandomization(
        S1StorageEntity storage,
        IReadOnlyList<PlannedReplacement> plan,
        IReadOnlyDictionary<string, S1ItemDefinition> definitionsById,
        string containerKey,
        float animationSeconds)
    {
        var changed = ApplyPlan(storage, plan, definitionsById);
        var saveRequested = Saveable.RequestGameSave();

        ModLog.Debug(
            $"{Constants.LogTag} RANDOMIZED|Key={containerKey}|" +
            $"Name={storage.StorageEntityName}|Planned={plan.Count}|Changed={changed}|" +
            $"AnimationSeconds={animationSeconds:F2}|SaveRequested={saveRequested}");
    }

    private static int ApplyPlan(
        S1StorageEntity storage,
        IReadOnlyList<PlannedReplacement> plan,
        IReadOnlyDictionary<string, S1ItemDefinition> definitionsById)
    {
        var changed = 0;

        foreach (var replacement in plan)
        {
            if (!definitionsById.TryGetValue(replacement.TargetItemId, out var definition))
                continue;

            try
            {
                var item = CreateRandomizedInstance(
                    definition,
                    replacement.Quantity,
                    out var clothingColor);
                storage.ItemSlots[replacement.SlotIndex].SetStoredItem(item);
                changed++;

                ModLog.Debug(
                    $"{Constants.LogTag} SLOT|Index={replacement.SlotIndex}|" +
                    $"From={replacement.SourceItemId}|To={replacement.TargetItemId}|" +
                    $"Quantity={replacement.Quantity}" +
                    (clothingColor.HasValue ? $"|Color={clothingColor.Value}" : string.Empty));
            }
            catch (Exception ex)
            {
                MelonLogger.Warning(
                    $"{Constants.LogTag} Could not replace slot {replacement.SlotIndex} " +
                    $"with '{replacement.TargetItemId}': {ex.Message}");
            }
        }

        return changed;
    }

    private static S1ItemInstance CreateRandomizedInstance(
        S1ItemDefinition definition,
        int quantity,
        out S1ClothingColor? clothingColor)
    {
        var item = definition.GetDefaultInstance(quantity);
        clothingColor = null;

        var clothingDefinition = AsClothingDefinition(definition);
        if (clothingDefinition == null || !clothingDefinition.Colorable)
            return item;

        var clothing = AsClothingInstance(item);
        if (clothing == null || ClothingColors.Length == 0)
            return item;

        clothingColor = ClothingColors[Random.Next(ClothingColors.Length)];
        clothing.Color = clothingColor.Value;
        return item;
    }

    private static S1ClothingDefinition? AsClothingDefinition(S1ItemDefinition definition)
    {
#if IL2CPP
        return definition.TryCast<S1ClothingDefinition>();
#else
        return definition as S1ClothingDefinition;
#endif
    }

    private static S1ClothingInstance? AsClothingInstance(S1ItemInstance item)
    {
#if IL2CPP
        return item.TryCast<S1ClothingInstance>();
#else
        return item as S1ClothingInstance;
#endif
    }
}
