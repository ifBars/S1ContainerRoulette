using System;
using System.Linq;
using System.Reflection;
using ContainerRoulette.Runtime;
using HarmonyLib;
using MelonLoader;

#if IL2CPP
using Il2CppInterop.Runtime;
using S1ItemSlotOwner = Il2CppScheduleOne.ItemFramework.IItemSlotOwner;
using S1StorageEntity = Il2CppScheduleOne.Storage.StorageEntity;
using S1StorageMenu = Il2CppScheduleOne.UI.StorageMenu;
#else
using S1ItemSlotOwner = ScheduleOne.ItemFramework.IItemSlotOwner;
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
                return parameters.Length == 4 &&
                       parameters[0].ParameterType == typeof(string) &&
                       parameters[1].ParameterType == typeof(string) &&
                       parameters[2].ParameterType == typeof(S1ItemSlotOwner);
            })
        ?? throw new MissingMethodException(
            typeof(S1StorageMenu).FullName,
            nameof(S1StorageMenu.Open));

    [HarmonyPostfix]
    private static void Postfix(S1ItemSlotOwner owner)
    {
        try
        {
            var storage = AsStorageEntity(owner);
            if (storage != null)
                ContainerRandomizerRuntime.TryRandomize(storage);
        }
        catch (Exception ex)
        {
            MelonLogger.Error(
                $"{Constants.LogTag} Storage UI interception failed safely: {ex}");
        }
    }

    private static S1StorageEntity? AsStorageEntity(S1ItemSlotOwner? owner)
    {
#if IL2CPP
        return owner?.TryCast<S1StorageEntity>();
#else
        return owner as S1StorageEntity;
#endif
    }
}
