using System;
using ContainerRoulette.Runtime;
using HarmonyLib;
using MelonLoader;

#if IL2CPP
using S1DeaddropQuest = Il2CppScheduleOne.Quests.DeaddropQuest;
using S1QuestState = Il2CppScheduleOne.Quests.EQuestState;
#else
using S1DeaddropQuest = ScheduleOne.Quests.DeaddropQuest;
using S1QuestState = ScheduleOne.Quests.EQuestState;
#endif

namespace ContainerRoulette.Patches;

[HarmonyPatch(typeof(S1DeaddropQuest), nameof(S1DeaddropQuest.SetQuestState))]
internal static class DeaddropQuestStatePatch
{
    [HarmonyPostfix]
    private static void Postfix(S1DeaddropQuest __instance, S1QuestState state)
    {
        try
        {
            GearingUpCompatibility.CompleteCollectEntry(__instance, state);
        }
        catch (Exception ex)
        {
            MelonLogger.Error(
                $"{Constants.LogTag} Gearing Up compatibility failed safely: {ex}");
        }
    }
}
