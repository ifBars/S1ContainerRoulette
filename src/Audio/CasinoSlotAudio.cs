using System;
using ContainerRoulette.Logging;
using MelonLoader;
using UnityEngine;

#if IL2CPP
using S1AudioSourceController = Il2CppScheduleOne.Audio.AudioSourceController;
using S1SlotMachine = Il2CppScheduleOne.Casino.SlotMachine;
#else
using S1AudioSourceController = ScheduleOne.Audio.AudioSourceController;
using S1SlotMachine = ScheduleOne.Casino.SlotMachine;
#endif

namespace ContainerRoulette.Audio;

internal static class CasinoSlotAudio
{
    private const string PlayerName = "Container Roulette Casino Audio";

    private static GameObject? _playerObject;
    private static S1AudioSourceController? _spinLoop;
    private static S1AudioSourceController? _stopSound;
    private static bool _lookupAttempted;
    private static bool _spinStarted;
    private static bool _playbackFailureReported;

#if CONTAINER_ROULETTE_SMOKE
    private static int _settleSoundCount;

    internal static bool SmokeResolved => _spinLoop != null && _stopSound != null;

    internal static bool SmokeSpinIsPlaying => _spinLoop?.IsPlaying == true;

    internal static int SmokeSettleSoundCount => _settleSoundCount;
#endif

    internal static void StartSpin()
    {
        if (!TryInitialize())
            return;

        try
        {
            _spinLoop!.SetTime(0f);
            _spinLoop.Play();
            _spinStarted = true;
        }
        catch (Exception ex)
        {
            ReportPlaybackFailure(ex);
        }
    }

    internal static void PlaySettle()
    {
        if (!TryInitialize())
            return;

        try
        {
            _stopSound!.PlayOneShot();
#if CONTAINER_ROULETTE_SMOKE
            _settleSoundCount++;
#endif
        }
        catch (Exception ex)
        {
            ReportPlaybackFailure(ex);
        }
    }

    internal static void StopSpin()
    {
        if (!_spinStarted)
            return;

        try
        {
            _spinLoop?.Stop();
        }
        catch (Exception ex)
        {
            ReportPlaybackFailure(ex);
        }

        _spinStarted = false;
    }

    internal static void Shutdown()
    {
        StopSpin();

        if (_playerObject != null)
            UnityEngine.Object.Destroy(_playerObject);

        _playerObject = null;
        _spinLoop = null;
        _stopSound = null;
        _lookupAttempted = false;
        _playbackFailureReported = false;
    }

    private static bool TryInitialize()
    {
        if (_spinLoop != null && _stopSound != null)
            return true;

        if (_lookupAttempted)
            return false;

        _lookupAttempted = true;

        try
        {
            if (!TryFindTemplates(out var spinTemplate, out var stopTemplate))
            {
                MelonLogger.Warning(
                    $"{Constants.LogTag} Casino slot sounds are unavailable in the loaded scene; " +
                    "the spinner will continue silently.");
                return false;
            }

            _playerObject = new GameObject(PlayerName);
            UnityEngine.Object.DontDestroyOnLoad(_playerObject);

            _spinLoop = CreatePlayer(_playerObject, spinTemplate, " Spin Loop", loop: true);
            _stopSound = CreatePlayer(_playerObject, stopTemplate, " Reel Stop", loop: false);

            ModLog.Debug($"{Constants.LogTag} Casino slot sounds ready.");
            return true;
        }
        catch (Exception ex)
        {
            MelonLogger.Warning(
                $"{Constants.LogTag} Could not initialize casino slot sounds; " +
                $"the spinner will continue silently: {ex.Message}");
            Shutdown();
            _lookupAttempted = true;
            return false;
        }
    }

    private static bool TryFindTemplates(
        out S1AudioSourceController spinTemplate,
        out S1AudioSourceController stopTemplate)
    {
        foreach (var machine in Resources.FindObjectsOfTypeAll<S1SlotMachine>())
        {
            if (machine == null || !machine.gameObject.scene.IsValid())
                continue;

            var spin = machine.SpinLoop;
            if (spin?.Clip == null || machine.Reels == null)
                continue;

            for (var index = 0; index < machine.Reels.Length; index++)
            {
                var stop = machine.Reels[index]?.StopSound;
                if (stop?.Clip == null)
                    continue;

                spinTemplate = spin;
                stopTemplate = stop;
                return true;
            }
        }

        spinTemplate = null!;
        stopTemplate = null!;
        return false;
    }

    private static S1AudioSourceController CreatePlayer(
        GameObject root,
        S1AudioSourceController template,
        string suffix,
        bool loop)
    {
        var child = new GameObject(PlayerName + suffix);
        child.transform.SetParent(root.transform, false);
        child.AddComponent<AudioSource>();

        var controller = child.AddComponent<S1AudioSourceController>();
        controller.ApplyAudioSettings(template.ExtractAudioSettings(), excludeClip: false);
        controller.SetSpacialBlend(0f);
        controller.SetLoop(loop);
        return controller;
    }

    private static void ReportPlaybackFailure(Exception ex)
    {
        if (_playbackFailureReported)
            return;

        _playbackFailureReported = true;
        MelonLogger.Warning(
            $"{Constants.LogTag} Casino slot audio playback failed; " +
            $"the spinner will continue silently: {ex.Message}");
    }
}
