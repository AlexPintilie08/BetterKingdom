namespace BetterKingdom.Collectors
{
    internal enum HudSceneBlockReason
    {
        None,
        MainMenuOrLoading,
        IslandTransition,
        MenuOrOptions,
        Paused,
        NativeManagersUnavailable,
        NativeContextMismatch,
        DirectorUnavailable,
        PlayerUnavailable,
        NativeGetterFailed
    }

    internal static class HudParityRules
    {
        internal static bool ShouldRenderVillageHud(bool moduleEnabled, bool villageVisible,
            bool nativeSnapshotReady)
        { return moduleEnabled && villageVisible && nativeSnapshotReady; }

        internal static string VillageRenderBlockReason(bool moduleEnabled, bool villageVisible,
            bool nativeSnapshotReady)
        {
            if (!moduleEnabled) return "module disabled";
            if (!villageVisible) return "visibility setting disabled";
            if (!nativeSnapshotReady) return "native gameplay snapshot unavailable";
            return null;
        }

        internal static HudSceneBlockReason EvaluateGameScene(bool playable, bool islandMatches,
            bool menuShown, bool paused)
        {
            if (!playable) return HudSceneBlockReason.MainMenuOrLoading;
            if (!islandMatches) return HudSceneBlockReason.IslandTransition;
            if (menuShown) return HudSceneBlockReason.MenuOrOptions;
            if (paused) return HudSceneBlockReason.Paused;
            return HudSceneBlockReason.None;
        }

        internal static HudSceneBlockReason EvaluateManagers(bool managersAvailable, bool contextMatches)
        {
            if (!managersAvailable) return HudSceneBlockReason.NativeManagersUnavailable;
            if (!contextMatches) return HudSceneBlockReason.NativeContextMismatch;
            return HudSceneBlockReason.None;
        }

        internal static HudSceneBlockReason EvaluateGameplayObjects(bool directorAvailable, bool playerAvailable)
        {
            if (!directorAvailable) return HudSceneBlockReason.DirectorUnavailable;
            if (!playerAvailable) return HudSceneBlockReason.PlayerUnavailable;
            return HudSceneBlockReason.None;
        }

        internal static bool ShouldInvalidateSnapshot(bool snapshotReady, int previousIsland,
            int currentIsland, int previousKingdomId, int currentKingdomId)
        {
            return snapshotReady && (previousIsland != currentIsland || previousKingdomId != currentKingdomId);
        }

        internal static bool ShouldReplaceDayClockStatus(bool moduleEnabled, bool villageVisible,
            bool villageRendererReady)
        { return ShouldRenderVillageHud(moduleEnabled, villageVisible, villageRendererReady); }
    }
}
