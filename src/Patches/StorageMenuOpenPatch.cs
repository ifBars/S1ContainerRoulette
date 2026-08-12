using System;
using System.Linq;
using System.Reflection;
using ContainerRoulette.Runtime;
using HarmonyLib;
using MelonLoader;

#if IL2CPP
using S1StorageEntity = Il2CppScheduleOne.Storage.StorageEntity;
using S1StorageMenu = Il2CppScheduleOne.UI.StorageMenu;
#else
using S1StorageEntity = ScheduleOne.Storage.StorageEntity;
using S1StorageMenu = ScheduleOne.UI.StorageMenu;
#endif

namespace ContainerRoulette.Patches;

[HarmonyPatch]
internal static class StorageMenuOpenPatch
{
    private static MethodBase TargetMethod() =>
        AccessTools.GetDeclaredMethods(typeof(S1StorageMenu))
            .FirstOrDefault(method =>
            {
                if (method.Name != nameof(S1StorageMenu.Open))
                    return false;

                var parameters = method.GetParameters();
                return parameters.Length == 2 &&
                       parameters[0].ParameterType == typeof(S1StorageEntity);
            })
        ?? throw new MissingMethodException(
            typeof(S1StorageMenu).FullName,
            nameof(S1StorageMenu.Open));

    [HarmonyPostfix]
    private static void Postfix(S1StorageEntity entity)
    {
        try
        {
            ContainerRandomizerRuntime.TryRandomize(entity);
        }
        catch (Exception ex)
        {
            MelonLogger.Error(
                $"{Constants.LogTag} Storage UI interception failed safely: {ex}");
        }
    }
}
