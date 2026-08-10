using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ContainerRoulette.Audio;
using ContainerRoulette.Config;
using ContainerRoulette.Logging;
using ContainerRoulette.Persistence;
using ContainerRoulette.Runtime;
using MelonLoader;
using UnityEngine;
using UnityEngine.SceneManagement;

#if IL2CPP
using S1DevUtilities = Il2CppScheduleOne.DevUtilities;
using S1LoadManager = Il2CppScheduleOne.Persistence.LoadManager;
using S1LoadingScreen = Il2CppScheduleOne.UI.LoadingScreen;
using S1LandVehicle = Il2CppScheduleOne.Vehicles.LandVehicle;
using S1PlaceableStorageEntity = Il2CppScheduleOne.ObjectScripts.PlaceableStorageEntity;
using S1PlayerInventory = Il2CppScheduleOne.PlayerScripts.PlayerInventory;
using S1Registry = Il2CppScheduleOne.Registry;
using S1StorageEntity = Il2CppScheduleOne.Storage.StorageEntity;
using S1StorageMenu = Il2CppScheduleOne.UI.StorageMenu;
#else
using S1DevUtilities = ScheduleOne.DevUtilities;
using S1LoadManager = ScheduleOne.Persistence.LoadManager;
using S1LoadingScreen = ScheduleOne.UI.LoadingScreen;
using S1LandVehicle = ScheduleOne.Vehicles.LandVehicle;
using S1PlaceableStorageEntity = ScheduleOne.ObjectScripts.PlaceableStorageEntity;
using S1PlayerInventory = ScheduleOne.PlayerScripts.PlayerInventory;
using S1Registry = ScheduleOne.Registry;
using S1StorageEntity = ScheduleOne.Storage.StorageEntity;
using S1StorageMenu = ScheduleOne.UI.StorageMenu;
#endif

namespace ContainerRoulette;

internal sealed class RuntimeSmokeProbe
{
    private enum Phase
    {
        AwaitMenu,
        AwaitGameplay,
        AwaitStorage,
        VerifySpinner,
        VerifyFirstOpen,
        VerifySecondOpen,
    }

    private readonly string _outputDirectory;
    private readonly string _resultPath;
    private readonly bool _spinnerExpected;
    private readonly bool _debugLogsExpected;
    private Phase _phase;
    private float _phaseStarted;
    private float _totalElapsed;
    private bool _loadRequested;
    private bool _finished;
    private string _savePath = string.Empty;
    private S1StorageEntity? _storage;
    private string _storageKind = string.Empty;
    private string[] _before = Array.Empty<string>();
    private string[] _afterFirst = Array.Empty<string>();
    private string[] _playerInventoryBefore = Array.Empty<string>();
    private int _ledgerBefore;
    private bool _spinnerObserved;
    private bool _midSpinScreenshotRequested;
    private bool _staggeredScreenshotRequested;
    private bool _finalScreenshotRequested;
    private float _animationStartedAt;
    private float _observedAnimationSeconds;
    private bool _casinoAudioResolved;
    private bool _casinoSpinObserved;
    private int _expectedSettleSounds;
    private bool _staggeredSettleObserved;

    private RuntimeSmokeProbe(
        string outputDirectory,
        bool spinnerExpected,
        bool debugLogsExpected)
    {
        _outputDirectory = outputDirectory;
        _spinnerExpected = spinnerExpected;
        _debugLogsExpected = debugLogsExpected;
        Directory.CreateDirectory(outputDirectory);
        _resultPath = Path.Combine(outputDirectory, "result.txt");
        if (File.Exists(_resultPath))
            File.Delete(_resultPath);
        Enter(Phase.AwaitMenu);
    }

    internal static RuntimeSmokeProbe? TryCreate()
    {
        var args = Environment.GetCommandLineArgs();
        var enabled = false;
        var spinnerExpected = true;
        var debugLogsExpected = false;
        var output = Path.Combine(Path.GetTempPath(), "ContainerRoulette.Smoke");

        for (var index = 0; index < args.Length; index++)
        {
            if (string.Equals(
                    args[index],
                    "--container-roulette-smoke",
                    StringComparison.OrdinalIgnoreCase))
            {
                enabled = true;
            }
            else if (string.Equals(
                         args[index],
                         "--container-roulette-smoke-dir",
                         StringComparison.OrdinalIgnoreCase) &&
                     index + 1 < args.Length)
            {
                output = args[++index];
            }
            else if (string.Equals(
                         args[index],
                         "--container-roulette-smoke-spinner",
                         StringComparison.OrdinalIgnoreCase) &&
                     index + 1 < args.Length)
            {
                spinnerExpected = !string.Equals(
                    args[++index],
                    "off",
                    StringComparison.OrdinalIgnoreCase);
            }
            else if (string.Equals(
                         args[index],
                         "--container-roulette-smoke-debug-logs",
                         StringComparison.OrdinalIgnoreCase) &&
                     index + 1 < args.Length)
            {
                debugLogsExpected = string.Equals(
                    args[++index],
                    "on",
                    StringComparison.OrdinalIgnoreCase);
            }
        }

        if (!enabled)
            return null;

        ModPreferences.SetSmokeOverride(spinnerExpected);
        ModPreferences.SetSmokeDebugLogsOverride(debugLogsExpected);
        MelonLogger.Msg(
            $"[ContainerRouletteSmoke] ENABLED|Output={output}|Spinner={spinnerExpected}|" +
            $"DebugLogs={debugLogsExpected}");
        return new RuntimeSmokeProbe(output, spinnerExpected, debugLogsExpected);
    }

    internal void Update()
    {
        if (_finished)
            return;

        _totalElapsed += Time.unscaledDeltaTime;
        if (_totalElapsed > 120f)
        {
            Finish(false, $"Timeout|Phase={_phase}|Scene={SceneManager.GetActiveScene().name}");
            return;
        }

        try
        {
            switch (_phase)
            {
                case Phase.AwaitMenu:
                    UpdateAwaitMenu();
                    break;
                case Phase.AwaitGameplay:
                    UpdateAwaitGameplay();
                    break;
                case Phase.AwaitStorage:
                    UpdateAwaitStorage();
                    break;
                case Phase.VerifySpinner:
                    UpdateVerifySpinner();
                    break;
                case Phase.VerifyFirstOpen:
                    UpdateVerifyFirstOpen();
                    break;
                case Phase.VerifySecondOpen:
                    UpdateVerifySecondOpen();
                    break;
            }
        }
        catch (Exception ex)
        {
            MelonLogger.Error($"[ContainerRouletteSmoke] EXCEPTION|Phase={_phase}|{ex}");
            Finish(false, $"Exception|Phase={_phase}|Type={ex.GetType().Name}|Message={ex.Message}");
        }
    }

    private void UpdateAwaitMenu()
    {
        var loadManager = S1LoadManager.Instance;
        if (loadManager == null || loadManager.IsLoading || _loadRequested)
            return;

        var save = DisposableSmokeSave.Create(_outputDirectory, out _savePath);
        DisposableSmokeSave.EnableDebugMode(loadManager);
        _loadRequested = true;
        loadManager.StartGame(save, false, false);
        MelonLogger.Msg("[ContainerRouletteSmoke] STATE|LoadRequested");
        Enter(Phase.AwaitGameplay);
    }

    private void UpdateAwaitGameplay()
    {
        var loadManager = S1LoadManager.Instance;
        var loadingScreenOpen =
            S1DevUtilities.Singleton<S1LoadingScreen>.InstanceExists &&
            S1DevUtilities.Singleton<S1LoadingScreen>.Instance.IsOpen;
        if (SceneManager.GetActiveScene().name != "Main" ||
            loadManager == null ||
            loadManager.IsLoading ||
            !loadManager.IsGameLoaded ||
            !loadManager.IsInGameScene ||
            loadingScreenOpen)
        {
            return;
        }

        Enter(Phase.AwaitStorage);
    }

    private void UpdateAwaitStorage()
    {
        if (PhaseElapsed < 1f)
            return;

        var candidates = Resources.FindObjectsOfTypeAll<S1StorageEntity>()
            .Where(storage =>
                storage != null &&
                storage.gameObject.scene.IsValid() &&
                storage.IsServerInitialized &&
                storage.ItemSlots.Count > 0)
            .ToArray();

        _storage = candidates.FirstOrDefault(IsVehicleStorage)
                   ?? candidates.FirstOrDefault(IsPlaceableStorage)
                   ?? candidates.FirstOrDefault();
        if (_storage == null)
            return;

        _storageKind = DescribeStorageKind(_storage);
        EnsureOccupied(_storage);
        _before = Snapshot(_storage);
        _playerInventoryBefore = SnapshotPlayerInventory();
        _ledgerBefore = ContainerRouletteSave.Instance?.RandomizedContainerCount ?? -1;

        var storageMenu = S1StorageMenu.Instance
                          ?? throw new InvalidOperationException("StorageMenu is unavailable.");
        _animationStartedAt = Time.unscaledTime;
        storageMenu.Open(_storage);
        MelonLogger.Msg(
            $"[ContainerRouletteSmoke] STATE|FirstOpen|Kind={_storageKind}|" +
            $"Key={ContainerIdentity.Resolve(_storage)}|" +
            $"Before={string.Join(",", _before)}");
        Enter(_spinnerExpected ? Phase.VerifySpinner : Phase.VerifyFirstOpen);
    }

    private void UpdateVerifySpinner()
    {
        if (_storage == null)
            return;

        if (!_spinnerObserved && PhaseElapsed >= 0.2f)
        {
            if (!ContainerRandomizerRuntime.IsAnimating)
                throw new InvalidOperationException("The spinner did not remain active after opening storage.");

            if (!_before.SequenceEqual(Snapshot(_storage), StringComparer.OrdinalIgnoreCase))
                throw new InvalidOperationException("The spinner mutated real inventory before settling.");

            if (!HasLockedOccupiedSlot(_storage))
                throw new InvalidOperationException("No occupied storage slot was locked during the spinner.");

            if (!CasinoSlotAudio.SmokeResolved)
                throw new InvalidOperationException("Casino slot audio templates were not resolved.");

            if (!CasinoSlotAudio.SmokeSpinIsPlaying)
                throw new InvalidOperationException("Casino spin loop was not playing during the spinner.");

            _casinoAudioResolved = true;
            _casinoSpinObserved = true;
            _expectedSettleSounds = CountLockedOccupiedSlots(_storage);

            _spinnerObserved = true;
        }

        if (!_midSpinScreenshotRequested && PhaseElapsed >= 0.4f)
        {
            ScreenCapture.CaptureScreenshot(Path.Combine(_outputDirectory, "spinner-mid.png"));
            _midSpinScreenshotRequested = true;
        }

        if (_expectedSettleSounds >= 2 && PhaseElapsed >= 1.4f &&
            ContainerRandomizerRuntime.IsAnimating)
        {
            if (!ContainerRandomizerRuntime.SmokeSettledVisualsMatchPlan(out var settledCount))
            {
                throw new InvalidOperationException(
                    "A settled slot displayed a preview icon instead of its planned result.");
            }

            if (settledCount <= 0 || settledCount >= _expectedSettleSounds)
            {
                throw new InvalidOperationException(
                    $"The staggered settle window was not observed: settled={settledCount}, " +
                    $"expected={_expectedSettleSounds}.");
            }

            _staggeredSettleObserved = true;
            if (!_staggeredScreenshotRequested)
            {
                ScreenCapture.CaptureScreenshot(
                    Path.Combine(_outputDirectory, "spinner-staggered.png"));
                _staggeredScreenshotRequested = true;
            }
        }

        if (ContainerRandomizerRuntime.IsAnimating)
        {
            if (PhaseElapsed > 2.1f)
                throw new InvalidOperationException("The spinner exceeded the two-second animation budget.");

            return;
        }

        _observedAnimationSeconds = Time.unscaledTime - _animationStartedAt;
        if (_observedAnimationSeconds < 1f || _observedAnimationSeconds > 2f)
        {
            throw new InvalidOperationException(
                $"Spinner duration was outside 1-2 seconds: {_observedAnimationSeconds:F2}s.");
        }

        if (CasinoSlotAudio.SmokeSpinIsPlaying)
            throw new InvalidOperationException("Casino spin loop kept playing after the spinner settled.");

        if (CasinoSlotAudio.SmokeSettleSoundCount != _expectedSettleSounds)
        {
            throw new InvalidOperationException(
                $"Casino settle sound count was wrong: expected={_expectedSettleSounds}, " +
                $"actual={CasinoSlotAudio.SmokeSettleSoundCount}.");
        }

        if (_expectedSettleSounds >= 2 && !_staggeredSettleObserved)
        {
            throw new InvalidOperationException(
                "The spinner finished without verifying a staggered settled slot.");
        }

        var screenshotPath = Path.Combine(_outputDirectory, "spinner-mid.png");
        if (!File.Exists(screenshotPath) || new FileInfo(screenshotPath).Length == 0)
            return;

        Enter(Phase.VerifyFirstOpen);
    }

    private void UpdateVerifyFirstOpen()
    {
        if (PhaseElapsed < 0.2f || _storage == null)
            return;

        if (!_spinnerExpected && ContainerRandomizerRuntime.IsAnimating)
            throw new InvalidOperationException("Spinner animation ran while its preference was disabled.");

        _afterFirst = Snapshot(_storage);
        if (_before.SequenceEqual(_afterFirst, StringComparer.OrdinalIgnoreCase))
            throw new InvalidOperationException("The first open did not change any occupied slot.");

        AssertPlayerInventoryUnchanged();

        if (_debugLogsExpected && ModLog.SmokeDebugMessageCount <= 0)
            throw new InvalidOperationException("DebugLogs was enabled but emitted no usage logs.");

        if (!_debugLogsExpected && ModLog.SmokeDebugMessageCount != 0)
        {
            throw new InvalidOperationException(
                $"DebugLogs was disabled but emitted {ModLog.SmokeDebugMessageCount} usage logs.");
        }

        if (!_finalScreenshotRequested && _spinnerExpected)
        {
            ScreenCapture.CaptureScreenshot(Path.Combine(_outputDirectory, "spinner-final.png"));
            _finalScreenshotRequested = true;
            return;
        }

        if (_spinnerExpected)
        {
            var finalScreenshotPath = Path.Combine(_outputDirectory, "spinner-final.png");
            if (!File.Exists(finalScreenshotPath) || new FileInfo(finalScreenshotPath).Length == 0)
                return;
        }

        var containerKey = ContainerIdentity.Resolve(_storage);
        var ledgerAfter = ContainerRouletteSave.Instance?.RandomizedContainerCount ?? -1;
        if (_ledgerBefore < 0 || ledgerAfter != _ledgerBefore + 1)
        {
            throw new InvalidOperationException(
                $"The persisted ledger count did not advance once: before={_ledgerBefore}, after={ledgerAfter}.");
        }

        var persistedStatePath = Path.Combine(
            _savePath,
            "Modded",
            "Saveables",
            nameof(ContainerRouletteSave),
            Constants.SaveKey + ".json");
        if (!File.Exists(persistedStatePath))
        {
            throw new InvalidOperationException(
                $"The save request did not create '{persistedStatePath}'.");
        }

        var persistedState = File.ReadAllText(persistedStatePath);
        if (persistedState.IndexOf(containerKey, StringComparison.OrdinalIgnoreCase) < 0)
        {
            throw new InvalidOperationException(
                $"The persisted ledger does not contain '{containerKey}'.");
        }

        var storageMenu = S1StorageMenu.Instance
                          ?? throw new InvalidOperationException("StorageMenu disappeared.");
        storageMenu.Close();
        storageMenu.Open(_storage);
        MelonLogger.Msg(
            $"[ContainerRouletteSmoke] STATE|SecondOpen|AfterFirst={string.Join(",", _afterFirst)}");
        Enter(Phase.VerifySecondOpen);
    }

    private void UpdateVerifySecondOpen()
    {
        if (PhaseElapsed < 0.5f || _storage == null)
            return;

        var afterSecond = Snapshot(_storage);
        if (!_afterFirst.SequenceEqual(afterSecond, StringComparer.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"The second open rerolled the container: first={string.Join(",", _afterFirst)}, " +
                $"second={string.Join(",", afterSecond)}.");
        }

        AssertPlayerInventoryUnchanged();

        S1StorageMenu.Instance?.Close();
        Finish(
            true,
            $"Runtime={RuntimeName}|Scene={SceneManager.GetActiveScene().name}|" +
            $"StorageKind={_storageKind}|" +
            $"Key={ContainerIdentity.Resolve(_storage)}|Slots={afterSecond.Length}|" +
            $"Ledger={ContainerRouletteSave.Instance?.RandomizedContainerCount ?? -1}|" +
            $"SpinnerExpected={_spinnerExpected}|SpinnerObserved={_spinnerObserved}|" +
            $"DebugLogsExpected={_debugLogsExpected}|" +
            $"DebugMessages={ModLog.SmokeDebugMessageCount}|" +
            $"CasinoAudioResolved={_casinoAudioResolved}|CasinoSpinObserved={_casinoSpinObserved}|" +
            $"CasinoSettleSounds={CasinoSlotAudio.SmokeSettleSoundCount}|" +
            $"StaggeredSettleObserved={_staggeredSettleObserved}|" +
            $"AnimationSeconds={_observedAnimationSeconds:F2}|FirstChanged=True|" +
            $"SecondStable=True|PlayerInventoryStable=True|SavePersisted=True");
    }

    private static void EnsureOccupied(S1StorageEntity storage)
    {
        const int targetOccupiedSlots = 2;
        var occupiedCount = 0;
        for (var index = 0; index < storage.ItemSlots.Count; index++)
        {
            if (storage.ItemSlots[index]?.ItemInstance != null)
                occupiedCount++;
        }

        if (occupiedCount >= targetOccupiedSlots)
            return;

        var cash = S1Registry.GetItem("cash")
                   ?? throw new InvalidOperationException("The registry has no 'cash' definition.");
        for (var index = 0;
             index < storage.ItemSlots.Count && occupiedCount < targetOccupiedSlots;
             index++)
        {
            if (storage.ItemSlots[index].ItemInstance != null || storage.ItemSlots[index].IsLocked)
                continue;

            storage.ItemSlots[index].SetStoredItem(cash.GetDefaultInstance());
            occupiedCount++;
        }

        if (occupiedCount < targetOccupiedSlots)
        {
            throw new InvalidOperationException(
                $"Smoke storage needs {targetOccupiedSlots} available occupied slots, " +
                $"but only {occupiedCount} could be prepared.");
        }
    }

    private static string[] Snapshot(S1StorageEntity storage)
    {
        var snapshot = new List<string>();
        for (var index = 0; index < storage.ItemSlots.Count; index++)
        {
            var item = storage.ItemSlots[index].ItemInstance;
            if (item != null)
                snapshot.Add($"{index}:{item.ID}:{item.Quantity}");
        }

        return snapshot.ToArray();
    }

    private static bool HasLockedOccupiedSlot(S1StorageEntity storage)
    {
        for (var index = 0; index < storage.ItemSlots.Count; index++)
        {
            var slot = storage.ItemSlots[index];
            if (slot.ItemInstance != null && slot.IsLocked)
                return true;
        }

        return false;
    }

    private static int CountLockedOccupiedSlots(S1StorageEntity storage)
    {
        var count = 0;
        for (var index = 0; index < storage.ItemSlots.Count; index++)
        {
            var slot = storage.ItemSlots[index];
            if (slot.ItemInstance != null && slot.IsLocked)
                count++;
        }

        return count;
    }

    private static string[] SnapshotPlayerInventory()
    {
        var inventory = S1DevUtilities.PlayerSingleton<S1PlayerInventory>.Instance
                        ?? throw new InvalidOperationException("PlayerInventory is unavailable.");
        var slots = inventory.GetAllInventorySlots();
        var snapshot = new List<string>();

        for (var index = 0; index < slots.Count; index++)
        {
            var item = slots[index].ItemInstance;
            snapshot.Add(item == null
                ? $"{index}:empty"
                : $"{index}:{item.ID}:{item.Quantity}");
        }

        return snapshot.ToArray();
    }

    private void AssertPlayerInventoryUnchanged()
    {
        var current = SnapshotPlayerInventory();
        if (!_playerInventoryBefore.SequenceEqual(current, StringComparer.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"Opening storage changed the player inventory: " +
                $"before={string.Join(",", _playerInventoryBefore)}, " +
                $"after={string.Join(",", current)}.");
        }
    }

    private static bool IsVehicleStorage(S1StorageEntity storage) =>
        storage.GetComponentInParent<S1LandVehicle>() != null;

    private static bool IsPlaceableStorage(S1StorageEntity storage) =>
        storage.GetComponentInParent<S1PlaceableStorageEntity>() != null;

    private static string DescribeStorageKind(S1StorageEntity storage)
    {
        if (IsVehicleStorage(storage))
            return "Vehicle";

        if (IsPlaceableStorage(storage))
            return "Placeable";

        return storage.GetType().Name;
    }

    private float PhaseElapsed => Time.unscaledTime - _phaseStarted;

    private void Enter(Phase phase)
    {
        _phase = phase;
        _phaseStarted = Time.unscaledTime;
        MelonLogger.Msg($"[ContainerRouletteSmoke] STATE|Phase={phase}");
    }

    private void Finish(bool passed, string detail)
    {
        if (_finished)
            return;

        _finished = true;
        var result = $"{(passed ? "PASS" : "FAIL")}|{detail}";
        File.WriteAllText(_resultPath, result);
        MelonLogger.Msg($"[ContainerRouletteSmoke] {result}");
    }

    private static string RuntimeName
    {
        get
        {
#if IL2CPP
            return "Il2cpp";
#else
            return "Mono";
#endif
        }
    }
}
