using ContainerRoulette.Config;
using MelonLoader;

namespace ContainerRoulette.Logging;

internal static class ModLog
{
#if CONTAINER_ROULETTE_SMOKE
    private static int _debugMessageCount;

    internal static int SmokeDebugMessageCount => _debugMessageCount;
#endif

    internal static void Debug(string message)
    {
        if (!ModPreferences.DebugLogsEnabled)
            return;

        MelonLogger.Msg(message);
#if CONTAINER_ROULETTE_SMOKE
        _debugMessageCount++;
#endif
    }
}
