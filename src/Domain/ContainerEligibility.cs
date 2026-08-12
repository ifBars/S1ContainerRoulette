using System;

namespace ContainerRoulette.Domain;

public static class ContainerEligibility
{
    public const string TutorialSceneName = "Tutorial";

    public static bool ShouldRandomizeScene(string? sceneName) =>
        !string.Equals(
            sceneName?.Trim(),
            TutorialSceneName,
            StringComparison.OrdinalIgnoreCase);
}
