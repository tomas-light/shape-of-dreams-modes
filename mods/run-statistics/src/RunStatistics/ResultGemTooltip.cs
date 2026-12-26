using System.Collections.Generic;
using DewInternal;
using HarmonyLib;

namespace RunStatistics
{
    [HarmonyPatch(typeof(DewLocalization), nameof(DewLocalization.ConvertDescriptionNodesToText))]
    internal static class ResultGemTooltip
    {
        // Both result tooltips pass a Gem prefab without an owner. The game has
        // already rendered its expressions on the equipped instance at run end.
        [HarmonyPrefix]
        private static void Prefix(ref IReadOnlyList<LocaleNode> nodes, DewLocalization.DescriptionSettings settings)
        {
            if (settings.capturedFields is not { Count: > 0 } || !settings.stats.HasValue ||
                !settings.currentLevel.HasValue || settings.contextEntity is not null || settings.contextObject is not Gem gem)
                return;

            nodes = ResultGemDescription.RevealProgress(nodes, settings.capturedFields, gem is Gem_L_DivineFaith);
        }
    }
}
