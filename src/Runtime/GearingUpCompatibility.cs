using System;
using System.Collections.Generic;
using System.Linq;
using ContainerRoulette.Domain;
using ContainerRoulette.Logging;
using ContainerRoulette.Persistence;
using UnityEngine;

#if IL2CPP
using S1DeadDrop = Il2CppScheduleOne.Economy.DeadDrop;
using S1DeaddropQuest = Il2CppScheduleOne.Quests.DeaddropQuest;
using S1QuestGearingUp = Il2CppScheduleOne.Quests.Quest_GearingUp;
using S1QuestState = Il2CppScheduleOne.Quests.EQuestState;
using S1StorageEntity = Il2CppScheduleOne.Storage.StorageEntity;
#else
using S1DeadDrop = ScheduleOne.Economy.DeadDrop;
using S1DeaddropQuest = ScheduleOne.Quests.DeaddropQuest;
using S1QuestGearingUp = ScheduleOne.Quests.Quest_GearingUp;
using S1QuestState = ScheduleOne.Quests.EQuestState;
using S1StorageEntity = ScheduleOne.Storage.StorageEntity;
#endif

namespace ContainerRoulette.Runtime;

internal static class GearingUpCompatibility
{
    private const string RequiredSeedItemId = "ogkushseed";
    private static readonly HashSet<string> RandomizedSeedDrops =
        new(StringComparer.OrdinalIgnoreCase);
    private static float _nextRecoveryCheck;

    internal static void Track(S1StorageEntity storage, IReadOnlyList<PlannedReplacement> plan)
    {
        if (!plan.Any(replacement =>
                string.Equals(
                    replacement.SourceItemId,
                    RequiredSeedItemId,
                    StringComparison.OrdinalIgnoreCase)))
        {
            return;
        }

        var gearingUp = FindActiveGearingUpQuest();
        if (gearingUp?.CollectDropEntry.State != S1QuestState.Active)
            return;

        var containerKey = ContainerIdentity.Resolve(storage);
        RandomizedSeedDrops.Add(containerKey);
        ModLog.Debug(
            $"{Constants.LogTag} GEARING_UP_TRACKED|Key={containerKey}|" +
            $"Source={RequiredSeedItemId}");
    }

    internal static void CompleteCollectEntry(S1DeaddropQuest? quest, S1QuestState state)
    {
        if (quest?.Drop?.Storage == null || state != S1QuestState.Completed)
            return;

        var containerKey = ContainerIdentity.Resolve(quest.Drop.Storage);
        if (!RandomizedSeedDrops.Remove(containerKey))
            return;

        var gearingUp = FindActiveGearingUpQuest();
        if (gearingUp?.CollectDropEntry.State != S1QuestState.Active)
            return;

        gearingUp.CollectDropEntry.Complete();
        ModLog.Debug(
            $"{Constants.LogTag} GEARING_UP_COMPLETED|Key={containerKey}|" +
            $"Entry={gearingUp.CollectDropEntry.Title}");
    }

    internal static void Update()
    {
        if (Time.unscaledTime < _nextRecoveryCheck)
            return;

        _nextRecoveryCheck = Time.unscaledTime + 1f;
        var gearingUp = FindActiveGearingUpQuest();
        var collectEntry = gearingUp?.CollectDropEntry;
        if (collectEntry?.State != S1QuestState.Active || collectEntry.PoILocation == null)
            return;

        var drops = S1DeadDrop.DeadDrops;
        for (var index = 0; index < drops.Count; index++)
        {
            var drop = drops[index];
            if (drop?.Storage == null || drop.Storage.ItemCount != 0)
                continue;

            if (Vector3.Distance(collectEntry.PoILocation.position, drop.transform.position) > 0.5f)
                continue;

            var containerKey = ContainerIdentity.Resolve(drop.Storage);
            if (ContainerRouletteSave.Instance?.WasRandomized(containerKey) != true)
                continue;

            RandomizedSeedDrops.Remove(containerKey);
            collectEntry.Complete();
            ModLog.Debug(
                $"{Constants.LogTag} GEARING_UP_RECOVERED|Key={containerKey}|" +
                $"Entry={collectEntry.Title}");
            return;
        }
    }

    internal static void Shutdown()
    {
        RandomizedSeedDrops.Clear();
        _nextRecoveryCheck = 0f;
    }

    private static S1QuestGearingUp? FindActiveGearingUpQuest() =>
        Resources.FindObjectsOfTypeAll<S1QuestGearingUp>()
            .FirstOrDefault(quest =>
                quest != null &&
                quest.gameObject.scene.IsValid() &&
                quest.State == S1QuestState.Active);
}
