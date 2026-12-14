using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace BetterKingdom.Collectors
{
    internal struct SmartPopulationSnapshot
    {
        internal int Residents;
        internal int AvailablePeasants;
        internal int Beggars;
        internal int AvailableBeggars;
        internal int BeggarsEnRoute;
        internal int BeggarsEating;
        internal int Knights;
        internal int PikemenLeft;
        internal int PikemenRight;
        internal int NinjasLeft;
        internal int NinjasRight;
        internal bool SpecialistDataKnown;
    }

    /// <summary>
    /// Reads the native island-local Character registry and applies one shared population budget
    /// to AutoBanker planning and the native Baker-to-Beggar recruitment path.
    /// </summary>
    internal static class SmartRecruitmentPopulation
    {
        private const float SnapshotCacheSeconds = 0.45f;
        private static readonly HashSet<int> SeenCharacterIds = new HashSet<int>();
        private static SmartPopulationSnapshot _cachedSnapshot;
        private static int _cachedKingdomId;
        private static int _cachedSceneHandle = -1;
        private static float _cachedAt = -1f;
        private static bool _cacheValid;
        private static string _lastRecruitmentGateIssue;
        private static int _assignmentBatchBakerId;
        private static int _assignmentBatchRemaining;

        internal static string LastRecruitmentGateIssue { get { return _lastRecruitmentGateIssue; } }

        internal static bool TryReadCached(Kingdom kingdom, out SmartPopulationSnapshot snapshot, out string reason)
        {
            snapshot = default(SmartPopulationSnapshot);
            reason = null;
            if (kingdom == null) { reason = "native Kingdom is unavailable"; return false; }

            try
            {
                Scene activeScene = SceneManager.GetActiveScene();
                if (!activeScene.IsValid() || !activeScene.isLoaded)
                { reason = "active playable scene is unavailable"; return false; }
                int kingdomId = kingdom.GetInstanceID();
                float now = Time.unscaledTime;
                if (_cacheValid && _cachedKingdomId == kingdomId && _cachedSceneHandle == activeScene.handle &&
                    now >= _cachedAt && now - _cachedAt <= SnapshotCacheSeconds)
                {
                    snapshot = _cachedSnapshot;
                    return true;
                }

                if (!TryReadNativeRegistry(kingdom, activeScene, out snapshot, out reason))
                {
                    InvalidateCache();
                    return false;
                }
                _cachedSnapshot = snapshot;
                _cachedKingdomId = kingdomId;
                _cachedSceneHandle = activeScene.handle;
                _cachedAt = now;
                _cacheValid = true;
                return true;
            }
            catch (Exception ex)
            {
                snapshot = default(SmartPopulationSnapshot);
                reason = ex.GetType().Name + ": " + ex.Message;
                InvalidateCache();
                return false;
            }
        }

        internal static bool TryCountAvailablePeasantsFromNativeRegistry(Kingdom kingdom,
            out int count, out string reason)
        {
            count = 0;
            reason = null;
            if (kingdom == null) { reason = "native Kingdom is unavailable"; return false; }
            try
            {
                Scene activeScene = SceneManager.GetActiveScene();
                if (!activeScene.IsValid() || !activeScene.isLoaded)
                { reason = "active playable scene is unavailable"; return false; }
                IEnumerable<Character> characters = kingdom.characters;
                if (characters == null)
                { reason = "native Kingdom.characters registry is unavailable"; return false; }

                SeenCharacterIds.Clear();
                try
                {
                    foreach (Character character in characters)
                    {
                        if (character == null)
                        { reason = "native Kingdom.characters contains a null entry"; return false; }
                        GameObject owner = character.gameObject;
                        if (owner == null || !character.isActiveAndEnabled || !owner.activeInHierarchy) continue;
                        Scene characterScene = owner.scene;
                        if (!characterScene.IsValid() || !characterScene.isLoaded || characterScene.handle != activeScene.handle) continue;

                        int instanceId = character.GetInstanceID();
                        if (instanceId == 0 || !SeenCharacterIds.Add(instanceId))
                        { reason = "native Kingdom.characters contains an invalid or duplicate active Character identity"; return false; }

                        if (owner.GetComponent<Peasant>() == null || owner.GetComponent<Farmer>() != null ||
                            owner.GetComponent<Worker>() != null || owner.GetComponent<Archer>() != null ||
                            owner.GetComponent<Knight>() != null) continue;
                        count++;
                    }
                    return true;
                }
                finally { SeenCharacterIds.Clear(); }
            }
            catch (Exception ex)
            {
                count = 0;
                reason = ex.GetType().Name + ": " + ex.Message;
                return false;
            }
        }

        private static bool TryReadFresh(Kingdom kingdom, out SmartPopulationSnapshot snapshot, out string reason)
        {
            snapshot = default(SmartPopulationSnapshot);
            reason = null;
            try
            {
                if (kingdom == null) { reason = "native Kingdom is unavailable"; return false; }
                Scene activeScene = SceneManager.GetActiveScene();
                if (!activeScene.IsValid() || !activeScene.isLoaded)
                { reason = "active playable scene is unavailable"; return false; }
                if (!TryReadNativeRegistry(kingdom, activeScene, out snapshot, out reason))
                { InvalidateCache(); return false; }
                _cachedSnapshot = snapshot;
                _cachedKingdomId = kingdom.GetInstanceID();
                _cachedSceneHandle = activeScene.handle;
                _cachedAt = Time.unscaledTime;
                _cacheValid = true;
                return true;
            }
            catch (Exception ex)
            {
                snapshot = default(SmartPopulationSnapshot);
                reason = ex.GetType().Name + ": " + ex.Message;
                InvalidateCache();
                return false;
            }
        }

        private static bool TryReadNativeRegistry(Kingdom kingdom, Scene activeScene,
            out SmartPopulationSnapshot snapshot, out string reason)
        {
            snapshot = default(SmartPopulationSnapshot);
            reason = null;
            IEnumerable<Character> characters;
            try { characters = kingdom.characters; }
            catch (Exception ex) { reason = "native Kingdom.characters read failed: " + ex.GetType().Name; return false; }
            if (characters == null) { reason = "native Kingdom.characters registry is unavailable"; return false; }

            SeenCharacterIds.Clear();
            snapshot.SpecialistDataKnown = true;
            try
            {
                foreach (Character character in characters)
                {
                    if (character == null)
                    { reason = "native Kingdom.characters contains a null entry"; return false; }
                    GameObject owner = character.gameObject;
                    if (owner == null || !character.isActiveAndEnabled || !owner.activeInHierarchy) continue;
                    Scene characterScene = owner.scene;
                    if (!characterScene.IsValid() || !characterScene.isLoaded || characterScene.handle != activeScene.handle) continue;

                    int instanceId = character.GetInstanceID();
                    if (instanceId == 0 || !SeenCharacterIds.Add(instanceId))
                    { reason = "native Kingdom.characters contains an invalid or duplicate active Character identity"; return false; }

                    Beggar beggar = owner.GetComponent<Beggar>();
                    bool beggarTag = owner.CompareTag("Beggar");
                    if (beggar != null || beggarTag)
                    {
                        if (beggar == null || !beggarTag)
                        { reason = "an active Beggar has inconsistent native component/tag identity"; return false; }
                        snapshot.Beggars++;
                        if (beggar.hasFoundBaker)
                        {
                            if (GameAccess.Read<bool>(beggar, "_isEating")) snapshot.BeggarsEating++;
                            else snapshot.BeggarsEnRoute++;
                        }
                        else if (!beggar.ShouldPlayerControl()) snapshot.AvailableBeggars++;
                        continue;
                    }

                    snapshot.Residents++;
                    Knight knight = owner.GetComponent<Knight>();
                    Peasant peasant = owner.GetComponent<Peasant>();
                    Farmer farmer = owner.GetComponent<Farmer>();
                    Worker worker = owner.GetComponent<Worker>();
                    Archer archer = owner.GetComponent<Archer>();
                    Pikeman pikeman = owner.GetComponent<Pikeman>();
                    Ninja ninja = owner.GetComponent<Ninja>();
                    if (knight != null) snapshot.Knights++;
                    if (peasant != null && farmer == null && worker == null && archer == null && knight == null)
                        snapshot.AvailablePeasants++;
                    if (pikeman != null && ninja != null)
                    {
                        snapshot.SpecialistDataKnown = false;
                        continue;
                    }
                    if (pikeman != null || ninja != null)
                    {
                        Side side = pikeman != null ? GameAccess.Read<Side>(pikeman, "side") : GameAccess.Read<Side>(ninja, "side");
                        if (side == Side.Left)
                        {
                            if (pikeman != null) snapshot.PikemenLeft = checked(snapshot.PikemenLeft + 1);
                            else snapshot.NinjasLeft = checked(snapshot.NinjasLeft + 1);
                        }
                        else if (side == Side.Right)
                        {
                            if (pikeman != null) snapshot.PikemenRight = checked(snapshot.PikemenRight + 1);
                            else snapshot.NinjasRight = checked(snapshot.NinjasRight + 1);
                        }
                        else snapshot.SpecialistDataKnown = false;
                    }
                }

                if ((long)snapshot.BeggarsEnRoute + snapshot.BeggarsEating > snapshot.Beggars)
                { reason = "native Bakery recruitment pipeline exceeds the live Beggar population"; return false; }
                RuntimePerformanceDiagnostics.RecordNpcCount(snapshot.Residents + snapshot.Beggars);
                return true;
            }
            catch (Exception ex)
            {
                snapshot = default(SmartPopulationSnapshot);
                reason = ex.GetType().Name + ": " + ex.Message;
                return false;
            }
            finally { SeenCharacterIds.Clear(); }
        }

        internal static void InvalidateCache()
        {
            _cacheValid = false;
            _cachedAt = -1f;
        }

        internal static int BeginParallelBakeryAssignment(Baker baker, int maximumAssignments)
        {
            _assignmentBatchBakerId = 0;
            _assignmentBatchRemaining = 0;
            if (baker == null || maximumAssignments <= 0 || Plugin.AutoRecruitment == null || !Plugin.AutoRecruitment.Value)
                return 0;

            int allowed = maximumAssignments;
            if (Plugin.SmartRecruitmentEnabled != null && Plugin.SmartRecruitmentEnabled.Value)
            {
                if (!Managers.InstExists || Managers.Inst == null || Managers.Inst.kingdom == null ||
                    !TryGetCurrentPopulationTarget(Managers.Inst.kingdom, out SmartPopulationSnapshot population,
                        out _, out int deficit, out string reason))
                {
                    _lastRecruitmentGateIssue = "native population target unavailable for parallel Bakery assignment";
                    return 0;
                }
                int initiated = Math.Max(0, population.BeggarsEnRoute) + Math.Max(0, population.BeggarsEating);
                allowed = Math.Min(allowed, Math.Max(0, deficit - initiated));
                if (allowed == 0)
                {
                    _lastRecruitmentGateIssue = "population target covered; parallel Bakery reservations=" + initiated +
                        "; deficit=" + deficit;
                    return 0;
                }
            }

            try { _assignmentBatchBakerId = baker.GetInstanceID(); }
            catch { _assignmentBatchBakerId = 0; }
            if (_assignmentBatchBakerId == 0) return 0;
            _assignmentBatchRemaining = allowed;
            _lastRecruitmentGateIssue = null;
            return allowed;
        }

        internal static void CompleteParallelBakeryAssignment(Beggar beggar, Baker baker)
        {
            if (_assignmentBatchRemaining <= 0 || baker == null || beggar == null) return;
            try
            {
                if (baker.GetInstanceID() == _assignmentBatchBakerId && beggar.hasFoundBaker)
                    _assignmentBatchRemaining--;
            }
            catch { }
        }

        internal static void EndParallelBakeryAssignment()
        {
            _assignmentBatchBakerId = 0;
            _assignmentBatchRemaining = 0;
        }

        internal static bool TryGetCurrentPopulationTarget(Kingdom kingdom, out SmartPopulationSnapshot population,
            out int requiredPopulation, out int deficit, out string reason)
        {
            population = default(SmartPopulationSnapshot);
            requiredPopulation = 0;
            deficit = 0;
            reason = null;
            if (!TryReadFresh(kingdom, out population, out reason)) return false;

            if (!ArcherPopulationResolver.TryRead(kingdom, out ArcherPopulationSnapshot archers, out reason) ||
                archers.Unresolved != 0)
            {
                if (string.IsNullOrEmpty(reason)) reason = "native Archer/Knight escort snapshot is incomplete";
                return false;
            }
            if (!AutoBankerRuntime.TryCountUsableFarmPlots(kingdom, out int usableFarmlandPlots))
            { reason = "usable native farmland count is unavailable"; return false; }

            int builderTarget = Plugin.WorkerTarget == null ? 50 : Math.Max(0, Plugin.WorkerTarget.Value);
            int independentArcherTarget = Plugin.IndependentArcherCap == null ? 100 : Math.Max(0, Plugin.IndependentArcherCap.Value);
            int reservePeasants = Plugin.ReservePeasants == null ? 0 : Math.Max(0, Plugin.ReservePeasants.Value);
            long escortTarget = (long)Math.Max(0, archers.KnightAttached) + Math.Max(0, archers.AvailableKnightSlots);
            int escortArchers = escortTarget > int.MaxValue ? int.MaxValue : (int)escortTarget;

            int specialistTarget = 0;
            if (Plugin.EnableSpecialistAutoRecruitment != null && Plugin.EnableSpecialistAutoRecruitment.Value &&
                SpecialistPopulationResolver.TryRead(kingdom, out SpecialistPopulationSnapshot specialists, out _))
            {
                int targetPerSide = Plugin.SpecialistTargetPerSide == null
                    ? 10 : Math.Max(0, Plugin.SpecialistTargetPerSide.Value);
                long totalSpecialists = (long)targetPerSide * specialists.SupportedSideCount;
                specialistTarget = totalSpecialists > int.MaxValue ? int.MaxValue : (int)totalSpecialists;
            }

            requiredPopulation = RequiredPopulation(usableFarmlandPlots, builderTarget, independentArcherTarget,
                escortArchers, reservePeasants, population.Knights, specialistTarget);
            deficit = PopulationDeficit(requiredPopulation, population.Residents);
            return true;
        }

        internal static bool TryHasBeggarSource(Kingdom kingdom, SmartPopulationSnapshot population,
            out bool hasSource, out string reason)
        {
            hasSource = population.AvailableBeggars > 0;
            reason = null;
            if (hasSource) return true;
            if (kingdom == null) { reason = "native Kingdom is unavailable"; return false; }

            try
            {
                Scene activeScene = SceneManager.GetActiveScene();
                if (!activeScene.IsValid() || !activeScene.isLoaded)
                { reason = "active playable scene is unavailable"; return false; }
                var camps = kingdom.BeggarCamps;
                if (camps == null) { reason = "native BeggarCamp registry is unavailable"; return false; }
                foreach (BeggarCamp camp in camps)
                {
                    if (camp == null || camp.gameObject == null || !camp.isActiveAndEnabled || !camp.gameObject.activeInHierarchy) continue;
                    Scene campScene = camp.gameObject.scene;
                    if (campScene.IsValid() && campScene.isLoaded && campScene.handle == activeScene.handle && camp.maxBeggars > 0)
                    { hasSource = true; break; }
                }
                return true;
            }
            catch (Exception ex)
            { reason = "native BeggarCamp availability read failed: " + ex.GetType().Name + ": " + ex.Message; return false; }
        }

        internal static int RequiredPopulation(int farmers, int builders, int independentArchers,
            int escortArchers, int reservePeasants, int knights)
        { return RequiredPopulation(farmers, builders, independentArchers, escortArchers, reservePeasants, knights, 0); }

        internal static int RequiredPopulation(int farmers, int builders, int independentArchers,
            int escortArchers, int reservePeasants, int knights, int specialists)
        {
            long total = (long)Math.Max(0, farmers) + Math.Max(0, builders) +
                Math.Max(0, independentArchers) + Math.Max(0, escortArchers) +
                Math.Max(0, reservePeasants) + Math.Max(0, knights) + Math.Max(0, specialists);
            return total > int.MaxValue ? int.MaxValue : (int)total;
        }

        internal static int PopulationDeficit(int requiredPopulation, int currentPopulation)
        {
            long deficit = (long)Math.Max(0, requiredPopulation) - Math.Max(0, currentPopulation);
            return deficit <= 0 ? 0 : deficit > int.MaxValue ? int.MaxValue : (int)deficit;
        }

        internal static bool TryGetBakeryRecruitmentPipeline(int breadStock, int beggarsEnRoute, int beggarsEating,
            out int unassignedBread, out int totalPipeline)
        {
            unassignedBread = 0;
            totalPipeline = 0;
            if (breadStock < 0 || beggarsEnRoute < 0 || beggarsEating < 0 || beggarsEnRoute > breadStock) return false;
            unassignedBread = breadStock - beggarsEnRoute;
            long total = (long)breadStock + beggarsEating;
            totalPipeline = total > int.MaxValue ? int.MaxValue : (int)total;
            return true;
        }

        internal static int BakeryPurchaseDemand(int requiredPopulation, int currentPopulation,
            int existingBreadStock, int beggarsEnRoute, int beggarsEating, int availableBakerySlots)
        {
            if (!TryGetBakeryRecruitmentPipeline(existingBreadStock, beggarsEnRoute, beggarsEating,
                out _, out int pipeline)) return 0;
            int gap = PopulationDeficit(requiredPopulation, currentPopulation);
            int remaining = Math.Max(0, gap - Math.Min(gap, pipeline));
            return Math.Min(remaining, Math.Max(0, availableBakerySlots));
        }

        internal static int ToolEligiblePeasants(int availablePeasants, int outstandingTools, int reservePeasants)
        {
            long remaining = (long)Math.Max(0, availablePeasants) - Math.Max(0, outstandingTools) -
                Math.Max(0, reservePeasants);
            return remaining <= 0 ? 0 : remaining > int.MaxValue ? int.MaxValue : (int)remaining;
        }

        internal static bool ShouldAllowNativeBakeryRecruitment(Beggar beggar, Baker baker)
        {
            try
            {
                if (beggar == null || baker == null || Plugin.AutoRecruitment == null || !Plugin.AutoRecruitment.Value)
                {
                    _lastRecruitmentGateIssue = "AutoRecruitment is disabled or the native Baker/Beggar reference is unavailable";
                    return false;
                }
                if (Plugin.SmartRecruitmentEnabled == null || !Plugin.SmartRecruitmentEnabled.Value)
                { _lastRecruitmentGateIssue = null; return true; }
                if (_assignmentBatchRemaining > 0 && _assignmentBatchBakerId != 0 &&
                    _assignmentBatchBakerId == baker.GetInstanceID())
                {
                    bool available = !beggar.hasFoundBaker && !beggar.ShouldPlayerControl();
                    _lastRecruitmentGateIssue = available ? null : "beggar is already assigned or player-controlled";
                    return available;
                }
                if (Managers.Inst == null || Managers.Inst.kingdom == null)
                { _lastRecruitmentGateIssue = "native Kingdom is unavailable"; return false; }

                if (!TryGetCurrentPopulationTarget(Managers.Inst.kingdom, out SmartPopulationSnapshot population,
                    out _, out int deficit, out string reason))
                { _lastRecruitmentGateIssue = reason ?? "native population target is unavailable"; return false; }
                long initiated = (long)population.BeggarsEnRoute + population.BeggarsEating;
                bool allowed = !beggar.hasFoundBaker && deficit > initiated;
                _lastRecruitmentGateIssue = allowed ? null : "population target covered; deficit=" + deficit + "; recruitments-in-flight=" + initiated;
                return allowed;
            }
            catch (Exception ex)
            { _lastRecruitmentGateIssue = ex.GetType().Name + ": " + ex.Message; return false; }
        }
    }

    /// <summary>Stops only new automatic Baker assignments when the shared island population budget is covered.</summary>
    [HarmonyPatch(typeof(Beggar), nameof(Beggar.ComeToBaker))]
    internal static class SmartBakeryRecruitmentPatch
    {
        [HarmonyPrefix]
        private static bool Prefix(Beggar __instance, Baker baker)
        { return SmartRecruitmentPopulation.ShouldAllowNativeBakeryRecruitment(__instance, baker); }

        [HarmonyPostfix]
        private static void Postfix(Beggar __instance)
        {
            try
            {
                if (__instance != null && __instance.hasFoundBaker)
                    SmartRecruitmentPopulation.InvalidateCache();
            }
            catch { SmartRecruitmentPopulation.InvalidateCache(); }
        }
    }
}
