using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;

#if IL2CPP
using Il2CppInterop.Runtime;
using S1PlaceableStorageEntity = Il2CppScheduleOne.ObjectScripts.PlaceableStorageEntity;
using S1StorageEntity = Il2CppScheduleOne.Storage.StorageEntity;
using S1WorldStorageEntity = Il2CppScheduleOne.Storage.WorldStorageEntity;
#else
using S1PlaceableStorageEntity = ScheduleOne.ObjectScripts.PlaceableStorageEntity;
using S1StorageEntity = ScheduleOne.Storage.StorageEntity;
using S1WorldStorageEntity = ScheduleOne.Storage.WorldStorageEntity;
#endif

namespace ContainerRoulette.Runtime;

internal static class ContainerIdentity
{
    private const string EmptyGuid = "00000000-0000-0000-0000-000000000000";

    internal static string Resolve(S1StorageEntity storage)
    {
        if (storage == null)
            throw new ArgumentNullException(nameof(storage));

        var worldStorage = CastWorldStorage(storage);
        var worldGuid = worldStorage?.GUID.ToString();
        if (IsUsableGuid(worldGuid))
            return $"world:{worldGuid}";

        var placeable = storage.GetComponentInParent<S1PlaceableStorageEntity>();
        var placeableGuid = placeable?.GUID.ToString();
        if (IsUsableGuid(placeableGuid))
            return $"placeable:{placeableGuid}";

        return $"scene:{SceneManager.GetActiveScene().name}:path:{BuildHierarchyPath(storage.transform)}";
    }

    private static bool IsUsableGuid(string? value) =>
        !string.IsNullOrWhiteSpace(value) &&
        !string.Equals(value, EmptyGuid, StringComparison.OrdinalIgnoreCase);

    private static string BuildHierarchyPath(Transform transform)
    {
        var segments = new Stack<string>();
        Transform? current = transform;

        while (current != null)
        {
            segments.Push($"{current.name}[{current.GetSiblingIndex()}]");
            current = current.parent;
        }

        return string.Join("/", segments.Select(Sanitize));
    }

    private static string Sanitize(string segment) =>
        segment.Replace(":", "_").Replace("/", "_");

    private static S1WorldStorageEntity? CastWorldStorage(S1StorageEntity storage)
    {
#if IL2CPP
        return storage.TryCast<S1WorldStorageEntity>();
#else
        return storage as S1WorldStorageEntity;
#endif
    }
}
