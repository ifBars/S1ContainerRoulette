using System;
using System.Collections.Generic;
using ContainerRoulette.Audio;
using ContainerRoulette.Domain;
using UnityEngine;

#if IL2CPP
using S1ItemDefinition = Il2CppScheduleOne.ItemFramework.ItemDefinition;
using S1StorageEntity = Il2CppScheduleOne.Storage.StorageEntity;
using S1StorageMenu = Il2CppScheduleOne.UI.StorageMenu;
#else
using S1ItemDefinition = ScheduleOne.ItemFramework.ItemDefinition;
using S1StorageEntity = ScheduleOne.Storage.StorageEntity;
using S1StorageMenu = ScheduleOne.UI.StorageMenu;
#endif

namespace ContainerRoulette.UI;

internal sealed class StorageSpinnerAnimation
{
    private const float SingleSlotDurationSeconds = 1.5f;
    private const float MinimumDurationSeconds = 1.25f;
    private const float MaximumDurationSeconds = 1.75f;
    private const string LockReason = "Container Roulette spinner";

    private readonly S1StorageEntity _storage;
    private readonly IReadOnlyList<PlannedReplacement> _plan;
    private readonly IReadOnlyDictionary<string, S1ItemDefinition> _definitionsById;
    private readonly IReadOnlyList<S1ItemDefinition> _candidates;
    private readonly List<SlotSpin> _spins = new();
    private readonly float _startedAt;

    internal StorageSpinnerAnimation(
        S1StorageEntity storage,
        IReadOnlyList<PlannedReplacement> plan,
        IReadOnlyDictionary<string, S1ItemDefinition> definitionsById,
        IReadOnlyList<S1ItemDefinition> candidates)
    {
        _storage = storage ?? throw new ArgumentNullException(nameof(storage));
        _plan = plan ?? throw new ArgumentNullException(nameof(plan));
        _definitionsById = definitionsById ?? throw new ArgumentNullException(nameof(definitionsById));
        _candidates = candidates ?? throw new ArgumentNullException(nameof(candidates));
        _startedAt = Time.unscaledTime;

        for (var index = 0; index < plan.Count; index++)
        {
            var replacement = plan[index];
            var slot = storage.ItemSlots[replacement.SlotIndex];
            if (slot.IsLocked)
                continue;

            slot.ApplyLock(null, LockReason, true);
            _spins.Add(new SlotSpin(
                replacement.SlotIndex,
                replacement.TargetItemId,
                GetDuration(index, plan.Count),
                _startedAt));
        }

        if (_spins.Count > 0)
            CasinoSlotAudio.StartSpin();
    }

    internal S1StorageEntity Storage => _storage;

    internal IReadOnlyList<PlannedReplacement> Plan => _plan;

    internal IReadOnlyDictionary<string, S1ItemDefinition> DefinitionsById =>
        _definitionsById;

    internal float ElapsedSeconds => Time.unscaledTime - _startedAt;

    internal bool Update()
    {
        var now = Time.unscaledTime;
        var allSettled = true;

        foreach (var spin in _spins)
        {
            var elapsed = now - _startedAt;
            if (elapsed >= spin.DurationSeconds)
            {
                if (!spin.IsSettled)
                {
                    ApplyPlannedResult(spin);
                    spin.IsSettled = true;
                    CasinoSlotAudio.PlaySettle();
                }

                continue;
            }

            allSettled = false;
            if (now < spin.NextFrameAt)
                continue;

            ApplyVisualFrame(spin);
            spin.FrameIndex++;

            var progress = Mathf.Clamp01(elapsed / spin.DurationSeconds);
            spin.NextFrameAt = now + Mathf.Lerp(0.045f, 0.14f, progress * progress);
        }

        return allSettled;
    }

    internal void ReleaseLocks()
    {
        CasinoSlotAudio.StopSpin();

        foreach (var spin in _spins)
        {
            var slot = _storage.ItemSlots[spin.SlotIndex];
            if (slot.IsLocked && string.Equals(
                    slot.ActiveLock?.LockReason,
                    LockReason,
                    StringComparison.Ordinal))
            {
                slot.RemoveLock(true);
            }
        }
    }

    private void ApplyVisualFrame(SlotSpin spin)
    {
        if (_candidates.Count == 0)
            return;

        var candidateIndex = (spin.FrameIndex + spin.SlotIndex * 7) % _candidates.Count;
        ApplyIcon(spin.SlotIndex, _candidates[candidateIndex].Icon);
    }

    private void ApplyPlannedResult(SlotSpin spin)
    {
        if (_definitionsById.TryGetValue(spin.TargetItemId, out var definition))
            ApplyIcon(spin.SlotIndex, definition.Icon);
    }

    private void ApplyIcon(int slotIndex, Sprite? icon)
    {
        if (icon == null)
            return;

        var menu = S1StorageMenu.Instance;
        if (menu == null || !menu.IsOpen || menu.OpenedStorageEntity != _storage)
            return;

        if (slotIndex < 0 || slotIndex >= menu.SlotsUIs.Length)
            return;

        var slotUi = menu.SlotsUIs[slotIndex];
        if (slotUi?.ItemUI?.IconImg == null)
            return;

        slotUi.ItemUI.IconImg.sprite = icon;
    }

#if CONTAINER_ROULETTE_SMOKE
    internal bool SmokeSettledVisualsMatchPlan(out int settledCount)
    {
        settledCount = 0;
        var menu = S1StorageMenu.Instance;
        if (menu == null || !menu.IsOpen || menu.OpenedStorageEntity != _storage)
            return false;

        foreach (var spin in _spins)
        {
            if (!spin.IsSettled)
                continue;

            settledCount++;
            if (!_definitionsById.TryGetValue(spin.TargetItemId, out var definition) ||
                definition.Icon == null ||
                spin.SlotIndex < 0 ||
                spin.SlotIndex >= menu.SlotsUIs.Length ||
                menu.SlotsUIs[spin.SlotIndex]?.ItemUI?.IconImg?.sprite != definition.Icon)
            {
                return false;
            }
        }

        return true;
    }
#endif

    private static float GetDuration(int index, int count)
    {
        if (count <= 1)
            return SingleSlotDurationSeconds;

        return Mathf.Lerp(
            MinimumDurationSeconds,
            MaximumDurationSeconds,
            index / (float)(count - 1));
    }

    private sealed class SlotSpin
    {
        internal SlotSpin(
            int slotIndex,
            string targetItemId,
            float durationSeconds,
            float startedAt)
        {
            SlotIndex = slotIndex;
            TargetItemId = targetItemId;
            DurationSeconds = durationSeconds;
            NextFrameAt = startedAt;
        }

        internal int SlotIndex { get; }

        internal string TargetItemId { get; }

        internal float DurationSeconds { get; }

        internal int FrameIndex { get; set; }

        internal float NextFrameAt { get; set; }

        internal bool IsSettled { get; set; }
    }
}
