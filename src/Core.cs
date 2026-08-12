using ContainerRoulette.Config;
using ContainerRoulette.Runtime;
using MelonLoader;

[assembly: MelonInfo(
    typeof(ContainerRoulette.Core),
    ContainerRoulette.Constants.ModName,
    ContainerRoulette.Constants.ModVersion,
    ContainerRoulette.Constants.ModAuthor)]
[assembly: MelonGame("TVGS", "Schedule I")]

namespace ContainerRoulette;

public sealed class Core : MelonMod
{
#if CONTAINER_ROULETTE_SMOKE
    private RuntimeSmokeProbe? _smokeProbe;
#endif

    public override void OnInitializeMelon()
    {
        ModPreferences.Initialize();
#if CONTAINER_ROULETTE_SMOKE
        _smokeProbe = RuntimeSmokeProbe.TryCreate();
#endif
        LoggerInstance.Msg(
            $"{Constants.ModName} {Constants.ModVersion} initialized. " +
            "Containers randomize once on first open in single-player or by the host. " +
            $"SpinnerAnimation={ModPreferences.AnimationEnabled}; " +
            $"DebugLogs={ModPreferences.DebugLogsEnabled}.");
    }

    public override void OnUpdate()
    {
        GearingUpCompatibility.Update();
#if CONTAINER_ROULETTE_SMOKE
        _smokeProbe?.Update();
#endif
    }

    public override void OnApplicationQuit()
    {
        ContainerRandomizerRuntime.Shutdown();
#if CONTAINER_ROULETTE_SMOKE
        _smokeProbe = null;
#endif
    }
}
