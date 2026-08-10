using MelonLoader;

namespace ContainerRoulette.Config;

internal static class ModPreferences
{
    private const string CategoryName = "ContainerRoulette";
    private const string AnimationEntryName = "EnableSpinnerAnimation";
    private const string DebugLogsEntryName = "DebugLogs";

    private static MelonPreferences_Entry<bool>? _animationEnabled;
    private static MelonPreferences_Entry<bool>? _debugLogsEnabled;
#if CONTAINER_ROULETTE_SMOKE
    private static bool? _smokeOverride;
    private static bool? _smokeDebugLogsOverride;
#endif

    internal static bool AnimationEnabled =>
#if CONTAINER_ROULETTE_SMOKE
        _smokeOverride ?? _animationEnabled?.Value ?? true;
#else
        _animationEnabled?.Value ?? true;
#endif

    internal static bool DebugLogsEnabled =>
#if CONTAINER_ROULETTE_SMOKE
        _smokeDebugLogsOverride ?? _debugLogsEnabled?.Value ?? false;
#else
        _debugLogsEnabled?.Value ?? false;
#endif

    internal static void Initialize()
    {
        var category = MelonPreferences.CreateCategory(CategoryName, Constants.ModName);
        _animationEnabled = category.CreateEntry(
            AnimationEntryName,
            true,
            "Enable spinner animation",
            "Animate storage slots for about 1.5 seconds before revealing randomized items.");
        _debugLogsEnabled = category.CreateEntry(
            DebugLogsEntryName,
            false,
            "Enable debug logs",
            "Log container opens, spin lifecycle, and individual randomized slot results.");
    }

#if CONTAINER_ROULETTE_SMOKE
    internal static void SetSmokeOverride(bool? enabled) =>
        _smokeOverride = enabled;

    internal static void SetSmokeDebugLogsOverride(bool? enabled) =>
        _smokeDebugLogsOverride = enabled;
#endif
}
