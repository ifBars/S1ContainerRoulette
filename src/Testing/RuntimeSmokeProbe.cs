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
using S1DeadDrop = Il2CppScheduleOne.Economy.DeadDrop;
using S1DeaddropQuest = Il2CppScheduleOne.Quests.DeaddropQuest;
using S1DevUtilities = Il2CppScheduleOne.DevUtilities;
using S1LoadManager = Il2CppScheduleOne.Persistence.LoadManager;
using S1LoadingScreen = Il2CppScheduleOne.UI.LoadingScreen;
using S1LandVehicle = Il2CppScheduleOne.Vehicles.LandVehicle;
using S1PlaceableStorageEntity = Il2CppScheduleOne.ObjectScripts.PlaceableStorageEntity;
using S1PlayerInventory = Il2CppScheduleOne.PlayerScripts.PlayerInventory;
using S1Player = Il2CppScheduleOne.PlayerScripts.Player;
using S1QuestEntry = Il2CppScheduleOne.Quests.QuestEntry;
using S1QuestGearingUp = Il2CppScheduleOne.Quests.Quest_GearingUp;
using S1QuestState = Il2CppScheduleOne.Quests.EQuestState;
using S1Registry = Il2CppScheduleOne.Registry;
using S1StorageEntity = Il2CppScheduleOne.Storage.StorageEntity;
using S1StorageMenu = Il2CppScheduleOne.UI.StorageMenu;
using S1CartEntry = Il2CppScheduleOne.UI.Phone.PhoneShopInterface.CartEntry;
using S1Listing = Il2CppScheduleOne.UI.Phone.PhoneShopInterface.Listing;
using S1Supplier = Il2CppScheduleOne.Economy.Supplier;
using Il2CppCartEntryList = Il2CppSystem.Collections.Generic.List<Il2CppScheduleOne.UI.Phone.PhoneShopInterface.CartEntry>;
#else
using S1DeadDrop = ScheduleOne.Economy.DeadDrop;
using S1DeaddropQuest = ScheduleOne.Quests.DeaddropQuest;
using S1DevUtilities = ScheduleOne.DevUtilities;
using S1LoadManager = ScheduleOne.Persistence.LoadManager;
using S1LoadingScreen = ScheduleOne.UI.LoadingScreen;
using S1LandVehicle = ScheduleOne.Vehicles.LandVehicle;
using S1PlaceableStorageEntity = ScheduleOne.ObjectScripts.PlaceableStorageEntity;
using S1PlayerInventory = ScheduleOne.PlayerScripts.PlayerInventory;
using S1Player = ScheduleOne.PlayerScripts.Player;
using S1QuestEntry = ScheduleOne.Quests.QuestEntry;
using S1QuestGearingUp = ScheduleOne.Quests.Quest_GearingUp;
using S1QuestState = ScheduleOne.Quests.EQuestState;
using S1Registry = ScheduleOne.Registry;
using S1StorageEntity = ScheduleOne.Storage.StorageEntity;
using S1StorageMenu = ScheduleOne.UI.StorageMenu;
using S1CartEntry = ScheduleOne.UI.Phone.PhoneShopInterface.CartEntry;
using S1Listing = ScheduleOne.UI.Phone.PhoneShopInterface.Listing;
using S1Supplier = ScheduleOne.Economy.Supplier;
#endif

namespace ContainerRoulette;

internal sealed class RuntimeSmokeProbe
{
    private enum Scenario
    {
        Storage,
        FirstSupplierDeadDrop,
    }

    private enum Phase
    {
        AwaitMenu,
        AwaitGameplay,
        AwaitStorage,
        VerifySpinner,
        VerifyFirstOpen,
        VerifySecondOpen,
        AwaitFirstSupplierQuest,
        AdvanceFirstSupplierQuest,
        ConfirmFirstSupplierOrder,
        CompleteFirstSupplierDelivery,
        AwaitFirstSupplierDrop,
        VerifyFirstSupplierOpen,
        AwaitFirstSupplierClose,
        VerifyFirstSupplierSecondOpen,
        CollectFirstSupplierDrop,
        VerifyFirstSupplierQuestProgress,
    }

    private readonly string _outputDirectory;
    private readonly string _resultPath;
    private readonly bool _spinnerExpected;
    private readonly bool _debugLogsExpected;
    private readonly Scenario _scenario;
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
    private string _clothingItemId = string.Empty;
    private int _clothingColorCount;
    private S1QuestGearingUp? _gearingUp;
    private S1DeaddropQuest? _deaddropQuest;
    private readonly List<string> _completedQuestEntries = new();
    private readonly HashSet<string> _initialDeaddropQuestGuids =
        new(StringComparer.OrdinalIgnoreCase);
    private string _supplierName = string.Empty;
    private string _orderedItemId = string.Empty;
    private string _dropName = string.Empty;
    private bool _firstSupplierOpenRequested;
    private bool _firstSupplierSecondOpenRequested;
    private bool _firstSupplierOrderInvoked;

    private RuntimeSmokeProbe(
        string outputDirectory,
        bool spinnerExpected,
        bool debugLogsExpected,
        Scenario scenario)
    {
        _outputDirectory = outputDirectory;
        _spinnerExpected = spinnerExpected;
        _debugLogsExpected = debugLogsExpected;
        _scenario = scenario;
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
        var scenario = Scenario.Storage;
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
                    "spinner-disabled",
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
                    "debug-enabled",
                    StringComparison.OrdinalIgnoreCase);
            }
            else if (string.Equals(
                         args[index],
                         "--container-roulette-smoke-scenario",
                         StringComparison.OrdinalIgnoreCase) &&
                     index + 1 < args.Length)
            {
                scenario = string.Equals(
                    args[++index],
                    "firstsupplierdeaddrop",
                    StringComparison.OrdinalIgnoreCase)
                    ? Scenario.FirstSupplierDeadDrop
                    : Scenario.Storage;
            }
        }

        if (!enabled)
            return null;

        ModPreferences.SetSmokeOverride(spinnerExpected);
        ModPreferences.SetSmokeDebugLogsOverride(debugLogsExpected);
        MelonLogger.Msg(
            $"[ContainerRouletteSmoke] ENABLED|Output={output}|Spinner={spinnerExpected}|" +
            $"DebugLogs={debugLogsExpected}|Scenario={scenario}");
        return new RuntimeSmokeProbe(output, spinnerExpected, debugLogsExpected, scenario);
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
                case Phase.AwaitFirstSupplierQuest:
                    UpdateAwaitFirstSupplierQuest();
                    break;
                case Phase.AdvanceFirstSupplierQuest:
                    UpdateAdvanceFirstSupplierQuest();
                    break;
                case Phase.ConfirmFirstSupplierOrder:
                    UpdateConfirmFirstSupplierOrder();
                    break;
                case Phase.CompleteFirstSupplierDelivery:
                    UpdateCompleteFirstSupplierDelivery();
                    break;
                case Phase.AwaitFirstSupplierDrop:
                    UpdateAwaitFirstSupplierDrop();
                    break;
                case Phase.VerifyFirstSupplierOpen:
                    UpdateVerifyFirstSupplierOpen();
                    break;
                case Phase.AwaitFirstSupplierClose:
                    UpdateAwaitFirstSupplierClose();
                    break;
                case Phase.VerifyFirstSupplierSecondOpen:
                    UpdateVerifyFirstSupplierSecondOpen();
                    break;
                case Phase.CollectFirstSupplierDrop:
                    UpdateCollectFirstSupplierDrop();
                    break;
                case Phase.VerifyFirstSupplierQuestProgress:
                    UpdateVerifyFirstSupplierQuestProgress();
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

        Enter(_scenario == Scenario.FirstSupplierDeadDrop
            ? Phase.AwaitFirstSupplierQuest
            : Phase.AwaitStorage);
    }

    private void UpdateAwaitStorage()
    {
        if (PhaseElapsed < 1f)
            return;

        if (!ContainerRandomizerRuntime.SmokeRandomizedClothingUsesMultipleColors(
                out _clothingItemId,
                out _clothingColorCount))
        {
            throw new InvalidOperationException(
                $"Colorable clothing did not produce multiple colors: " +
                $"item={_clothingItemId}, distinctColors={_clothingColorCount}.");
        }

        var candidates = Resources.FindObjectsOfTypeAll<S1StorageEntity>()
            .Where(storage =>
                storage != null &&
                storage.gameObject.scene.IsValid() &&
                storage.IsServerInitialized &&
                storage.ItemSlots.Count > 0)
            .ToArray();

        _storage = candidates.FirstOrDefault(IsDeadDrop)
                   ?? candidates.FirstOrDefault(IsVehicleStorage)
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

    private void UpdateAwaitFirstSupplierQuest()
    {
        if (PhaseElapsed < 1f)
            return;

        if (!ContainerRandomizerRuntime.SmokeRandomizedClothingUsesMultipleColors(
                out _clothingItemId,
                out _clothingColorCount))
        {
            throw new InvalidOperationException(
                $"Colorable clothing did not produce multiple colors: " +
                $"item={_clothingItemId}, distinctColors={_clothingColorCount}.");
        }

        _gearingUp = Resources.FindObjectsOfTypeAll<S1QuestGearingUp>()
            .FirstOrDefault(quest =>
                quest != null &&
                quest.gameObject.scene.IsValid() &&
                quest.Entries.Count > 0);
        if (_gearingUp == null)
            return;

        _supplierName = _gearingUp.Supplier?.FullName ?? string.Empty;
        if (_gearingUp.State == S1QuestState.Inactive)
            _gearingUp.Begin();

        MelonLogger.Msg(
            $"[ContainerRouletteSmoke] STATE|FirstSupplierQuestReady|" +
            $"Quest={_gearingUp.Title}|Supplier={_supplierName}|" +
            $"Entries={_gearingUp.Entries.Count}");
        Enter(Phase.AdvanceFirstSupplierQuest);
    }

    private void UpdateAdvanceFirstSupplierQuest()
    {
        if (PhaseElapsed < 0.15f || _gearingUp == null)
            return;

        var orderIndex = GetFirstSupplierOrderEntryIndex(_gearingUp);
        if (orderIndex < 0)
            throw new InvalidOperationException("The first-supplier order entry could not be resolved.");

        for (var index = 0; index < orderIndex; index++)
        {
            var entry = _gearingUp.Entries[index];
            if (entry.State != S1QuestState.Active)
                continue;

            CompleteQuestEntry(entry);
            Enter(Phase.AdvanceFirstSupplierQuest);
            return;
        }

        var orderEntry = _gearingUp.Entries[orderIndex];
        if (orderEntry.State == S1QuestState.Active)
        {
            MelonLogger.Msg(
                $"[ContainerRouletteSmoke] STATE|FirstSupplierOrderReady|" +
                $"Supplier={_supplierName}|Entry={orderEntry.Title}");
            Enter(Phase.ConfirmFirstSupplierOrder);
            return;
        }

        if (PhaseElapsed > 3f)
        {
            throw new InvalidOperationException(
                $"The early quest chain stopped before the supplier order: " +
                DescribeQuestEntries(_gearingUp));
        }
    }

    private void UpdateConfirmFirstSupplierOrder()
    {
        if (PhaseElapsed < 0.2f || _gearingUp == null)
            return;

        var supplier = _gearingUp.Supplier
                       ?? throw new InvalidOperationException("Gearing Up has no configured supplier.");
        var supplierData = supplier.SupplierData
                           ?? throw new InvalidOperationException("The first supplier has no supplier data.");
        if (supplierData.DeliveryShopListings == null ||
            supplierData.DeliveryShopListings.Length == 0)
        {
            throw new InvalidOperationException("The first supplier has no dead-drop listings.");
        }

        var listing = supplierData.DeliveryShopListings[0];
        if (listing == null || listing.Item == null)
            throw new InvalidOperationException("The first supplier's first listing is invalid.");

        if (!_firstSupplierOrderInvoked)
        {
            foreach (var quest in EnumerateDeaddropQuests())
                _initialDeaddropQuestGuids.Add(quest.GUID.ToString());

            _orderedItemId = listing.Item.ID;
            ConfirmFirstSupplierOrder(supplier, listing);
            _firstSupplierOrderInvoked = true;
            MelonLogger.Msg(
                $"[ContainerRouletteSmoke] STATE|FirstSupplierOrderInvoked|" +
                $"Supplier={_supplierName}|Item={_orderedItemId}");
        }

        var deadDropPreparing = supplier.sync___get_value__deadDropPreparing();
        if (!deadDropPreparing || supplier.MinsUntilDeaddropReady <= 0)
        {
            if (PhaseElapsed > 3f)
            {
                throw new InvalidOperationException(
                    $"The native supplier order was not accepted: " +
                    $"preparing={deadDropPreparing}, " +
                    $"minutes={supplier.MinsUntilDeaddropReady}.");
            }

            return;
        }

        var orderEntry = _gearingUp.Entries[GetFirstSupplierOrderEntryIndex(_gearingUp)];
        CompleteQuestEntry(orderEntry);
        MelonLogger.Msg(
            $"[ContainerRouletteSmoke] STATE|FirstSupplierOrderSubmitted|" +
            $"Supplier={_supplierName}|Item={_orderedItemId}|" +
            $"Minutes={supplier.MinsUntilDeaddropReady}");
        Enter(Phase.CompleteFirstSupplierDelivery);
    }

    private void UpdateCompleteFirstSupplierDelivery()
    {
        if (PhaseElapsed < 0.2f || _gearingUp == null)
            return;

        if (_gearingUp.WaitForDropEntry.State != S1QuestState.Active)
        {
            if (PhaseElapsed > 3f)
            {
                throw new InvalidOperationException(
                    $"The wait-for-drop entry did not activate: " +
                    DescribeQuestEntries(_gearingUp));
            }

            return;
        }

        CompleteFirstSupplierDelivery(_gearingUp.Supplier);
        MelonLogger.Msg(
            $"[ContainerRouletteSmoke] STATE|FirstSupplierDeliveryCompleted|" +
            $"Supplier={_supplierName}");
        Enter(Phase.AwaitFirstSupplierDrop);
    }

    private void UpdateAwaitFirstSupplierDrop()
    {
        if (PhaseElapsed < 0.2f || _gearingUp == null)
            return;

        _deaddropQuest = EnumerateDeaddropQuests()
            .FirstOrDefault(quest =>
                quest != null &&
                !_initialDeaddropQuestGuids.Contains(quest.GUID.ToString()) &&
                quest.Drop != null &&
                quest.Drop.Storage != null &&
                quest.Drop.Storage.ItemCount > 0);
        if (_deaddropQuest == null)
        {
            if (PhaseElapsed > 5f)
            {
                throw new InvalidOperationException(
                    $"The supplier completed delivery without creating an occupied dead-drop quest: " +
                    $"quests={string.Join(",", EnumerateDeaddropQuests().Select(q => q.GUID))}.");
            }

            return;
        }

        if (_gearingUp.WaitForDropEntry.State != S1QuestState.Completed ||
            _gearingUp.CollectDropEntry.State != S1QuestState.Active)
        {
            throw new InvalidOperationException(
                $"Gearing Up did not advance to collection after delivery: " +
                DescribeQuestEntries(_gearingUp));
        }

        var drop = _deaddropQuest.Drop;
        _storage = drop.Storage;
        _dropName = drop.DeadDropName;
        _storageKind = "FirstSupplierDeadDrop";
        _before = Snapshot(_storage);
        if (_before.Length == 0)
            throw new InvalidOperationException("The assigned supplier dead drop was empty before opening.");

        _playerInventoryBefore = SnapshotPlayerInventory();
        _ledgerBefore = ContainerRouletteSave.Instance?.RandomizedContainerCount ?? -1;

        var player = S1Player.Local
                     ?? throw new InvalidOperationException("The local player is unavailable.");
        player.transform.position = drop.transform.position;
        _storage.Open();
        _firstSupplierOpenRequested = true;
        MelonLogger.Msg(
            $"[ContainerRouletteSmoke] STATE|FirstSupplierDropOpened|" +
            $"Supplier={_supplierName}|Drop={_dropName}|" +
            $"DropGuid={drop.GUID}|QuestGuid={_deaddropQuest.GUID}|" +
            $"Before={string.Join(",", _before)}");
        Enter(Phase.VerifyFirstSupplierOpen);
    }

    private void UpdateVerifyFirstSupplierOpen()
    {
        if (PhaseElapsed < 0.2f || _storage == null || _deaddropQuest == null)
            return;

        if (ContainerRandomizerRuntime.IsAnimating)
        {
            if (!_spinnerExpected)
            {
                throw new InvalidOperationException(
                    "The first-supplier spinner ran while its preference was disabled.");
            }

            _spinnerObserved = true;
            if (PhaseElapsed > 2.2f)
                throw new InvalidOperationException("The first-supplier spinner did not settle.");

            return;
        }

        if (_spinnerExpected && !_spinnerObserved)
            throw new InvalidOperationException("The first-supplier spinner was never observed.");

        _afterFirst = Snapshot(_storage);
        if (_before.SequenceEqual(_afterFirst, StringComparer.OrdinalIgnoreCase))
            throw new InvalidOperationException("Opening the first supplier dead drop did not randomize it.");

        AssertPlayerInventoryUnchanged();
        var ledgerAfter = ContainerRouletteSave.Instance?.RandomizedContainerCount ?? -1;
        if (_ledgerBefore < 0 || ledgerAfter != _ledgerBefore + 1)
        {
            throw new InvalidOperationException(
                $"The first supplier dead drop was not persisted exactly once: " +
                $"before={_ledgerBefore}, after={ledgerAfter}.");
        }

        var menu = S1StorageMenu.Instance
                   ?? throw new InvalidOperationException("StorageMenu disappeared after opening the dead drop.");
        if (!menu.IsOpen || menu.OpenedStorageEntity != _storage)
            throw new InvalidOperationException("StorageEntity.Open did not open the assigned dead drop menu.");

        menu.Close();
        Enter(Phase.AwaitFirstSupplierClose);
    }

    private void UpdateAwaitFirstSupplierClose()
    {
        if (_storage == null)
            return;

        var menu = S1StorageMenu.Instance
                   ?? throw new InvalidOperationException("StorageMenu disappeared before the second open.");
        if (menu.IsOpen)
        {
            if (PhaseElapsed > 3f)
                throw new InvalidOperationException("The first supplier dead drop menu did not close.");

            return;
        }

        if (!_firstSupplierSecondOpenRequested)
        {
            _storage.Open();
            _firstSupplierSecondOpenRequested = true;
            MelonLogger.Msg(
                $"[ContainerRouletteSmoke] STATE|FirstSupplierDropReopened|Drop={_dropName}");
            Enter(Phase.VerifyFirstSupplierSecondOpen);
        }
    }

    private void UpdateVerifyFirstSupplierSecondOpen()
    {
        if (PhaseElapsed < 0.5f || _storage == null || _deaddropQuest == null)
            return;

        if (ContainerRandomizerRuntime.IsAnimating)
            throw new InvalidOperationException("The first supplier dead drop reran the spinner on second open.");

        var afterSecond = Snapshot(_storage);
        if (!_afterFirst.SequenceEqual(afterSecond, StringComparer.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"The first supplier dead drop rerolled: " +
                $"first={string.Join(",", _afterFirst)}, " +
                $"second={string.Join(",", afterSecond)}.");
        }

        AssertPlayerInventoryUnchanged();
        if (_debugLogsExpected && ModLog.SmokeDebugMessageCount <= 0)
            throw new InvalidOperationException("DebugLogs was enabled but emitted no usage logs.");

        if (!_debugLogsExpected && ModLog.SmokeDebugMessageCount != 0)
        {
            throw new InvalidOperationException(
                $"DebugLogs was disabled but emitted {ModLog.SmokeDebugMessageCount} usage logs.");
        }

        S1StorageMenu.Instance?.Close();
        Enter(Phase.CollectFirstSupplierDrop);
    }

    private void UpdateCollectFirstSupplierDrop()
    {
        if (PhaseElapsed < 0.2f || _storage == null || _deaddropQuest == null)
            return;

        foreach (var slot in _storage.ItemSlots)
        {
            if (slot.ItemInstance != null)
                slot.ClearStoredInstance();
        }

        if (_storage.ItemCount != 0)
            throw new InvalidOperationException("The randomized first-supplier drop could not be emptied.");

        _deaddropQuest.Complete(network: false);
        MelonLogger.Msg(
            $"[ContainerRouletteSmoke] STATE|FirstSupplierDropCollected|Drop={_dropName}");
        Enter(Phase.VerifyFirstSupplierQuestProgress);
    }

    private void UpdateVerifyFirstSupplierQuestProgress()
    {
        if (PhaseElapsed < 0.2f || _gearingUp == null || _deaddropQuest == null)
            return;

        if (_deaddropQuest.State != S1QuestState.Completed)
            throw new InvalidOperationException("The dynamic dead-drop quest did not complete.");

        if (_gearingUp.CollectDropEntry.State != S1QuestState.Completed)
        {
            throw new InvalidOperationException(
                $"Gearing Up remained stuck after collecting the randomized drop: " +
                DescribeQuestEntries(_gearingUp));
        }

        Finish(
            true,
            $"Scenario=FirstSupplierDeadDrop|Runtime={RuntimeName}|" +
            $"Scene={SceneManager.GetActiveScene().name}|Supplier={_supplierName}|" +
            $"OrderedItem={_orderedItemId}|Drop={_dropName}|" +
            $"DropGuid={_deaddropQuest.Drop.GUID}|QuestGuid={_deaddropQuest.GUID}|" +
            $"QuestEntries={string.Join(">", _completedQuestEntries)}|" +
            $"FirstOpenRequested={_firstSupplierOpenRequested}|FirstChanged=True|" +
            $"SpinnerExpected={_spinnerExpected}|SpinnerObserved={_spinnerObserved}|" +
            $"SecondOpenRequested={_firstSupplierSecondOpenRequested}|SecondStable=True|" +
            $"DropCollected=True|GearingUpCollectCompleted=True|" +
            $"Ledger={ContainerRouletteSave.Instance?.RandomizedContainerCount ?? -1}|" +
            $"PlayerInventoryStable=True|DebugMessages={ModLog.SmokeDebugMessageCount}|" +
            $"ClothingItem={_clothingItemId}|" +
            $"ClothingColors={_clothingColorCount}");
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
            $"ClothingItem={_clothingItemId}|ClothingColors={_clothingColorCount}|" +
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

    private void CompleteQuestEntry(S1QuestEntry entry)
    {
        var title = entry.Title;
        entry.Complete();
        _completedQuestEntries.Add(title);
        MelonLogger.Msg(
            $"[ContainerRouletteSmoke] STATE|QuestEntryCompleted|" +
            $"Index={_completedQuestEntries.Count}|Title={title}");
    }

    private static int GetFirstSupplierOrderEntryIndex(S1QuestGearingUp quest)
    {
        for (var index = 0; index < quest.Entries.Count; index++)
        {
            if (quest.Entries[index] == quest.WaitForDropEntry)
                return index - 1;
        }

        return -1;
    }

    private static string DescribeQuestEntries(S1QuestGearingUp quest)
    {
        var entries = new List<string>();
        for (var index = 0; index < quest.Entries.Count; index++)
            entries.Add($"{index}:{quest.Entries[index].Title}:{quest.Entries[index].State}");

        return string.Join(",", entries);
    }

    private static IEnumerable<S1DeaddropQuest> EnumerateDeaddropQuests()
    {
        var quests = S1DeaddropQuest.DeaddropQuests;
        for (var index = 0; index < quests.Count; index++)
        {
            var quest = quests[index];
            if (quest != null)
                yield return quest;
        }
    }

    private static void ConfirmFirstSupplierOrder(S1Supplier supplier, S1Listing listing)
    {
#if IL2CPP
        var cart = new Il2CppCartEntryList();
        cart.Add(new S1CartEntry(listing, 1));
        supplier.DeaddropConfirmed(cart, listing.Price);
#else
        var cart = new List<S1CartEntry> { new(listing, 1) };
        var method = HarmonyLib.AccessTools.Method(
                         typeof(S1Supplier),
                         "DeaddropConfirmed",
                         new[] { typeof(List<S1CartEntry>), typeof(float) })
                     ?? throw new MissingMethodException(
                         typeof(S1Supplier).FullName,
                         "DeaddropConfirmed");
        method.Invoke(supplier, new object[] { cart, listing.Price });
#endif
    }

    private static void CompleteFirstSupplierDelivery(S1Supplier supplier)
    {
#if IL2CPP
        supplier.CompleteDeaddrop();
#else
        var method = HarmonyLib.AccessTools.Method(typeof(S1Supplier), "CompleteDeaddrop")
                     ?? throw new MissingMethodException(
                         typeof(S1Supplier).FullName,
                         "CompleteDeaddrop");
        method.Invoke(supplier, Array.Empty<object>());
#endif
    }

    private static bool IsVehicleStorage(S1StorageEntity storage) =>
        storage.GetComponentInParent<S1LandVehicle>() != null;

    private static bool IsDeadDrop(S1StorageEntity storage) =>
        storage.GetComponentInParent<S1DeadDrop>() != null;

    private static bool IsPlaceableStorage(S1StorageEntity storage) =>
        storage.GetComponentInParent<S1PlaceableStorageEntity>() != null;

    private static string DescribeStorageKind(S1StorageEntity storage)
    {
        if (IsDeadDrop(storage))
            return "DeadDrop";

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
