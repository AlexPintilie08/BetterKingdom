using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using BepInEx.Configuration;
using HarmonyLib;
using Il2CppInterop.Runtime;
using UnityEngine;

namespace BetterKingdom.Collectors
{
    internal static class CollectorLifecycle
    {
        private static CollectorPersistence _store;
        private static string _campaignKey;
        private static string _campaignNamespace;
        private static string _lastLoadToken;
        private static string _pendingRestoreToken;
        private static float _restoreDeadline;
        private static float _nextRestoreAttempt;
        private static string _reportedUnmatchedRestoreToken;
        private static string _reportedRestoreFailureToken;
        private static bool _restoreRequested;
        private static bool _reportedIdentityBlock;
        private static readonly HashSet<string> ReportedLoads = new HashSet<string>(StringComparer.Ordinal);
        private static readonly HashSet<int> RestoredCollectorIdentities = new HashSet<int>();

        internal static bool PersistenceReady { get; private set; }
        internal static bool StorageConfigured { get { return _store != null; } }
        internal static string CurrentCampaignKey { get { return _campaignKey; } }

        internal static bool TryLoadAutoBankerLedger(out AutoBankerLedger ledger, out string error)
        {
            ledger = null;
            if (!PersistenceReady || _store == null || string.IsNullOrEmpty(_campaignKey))
            { error = "Verified campaign sidecar identity is not ready."; return false; }
            return _store.TryLoadAutoBankerLedger(_campaignKey, out ledger, out error);
        }

        internal static bool TrySaveAutoBankerLedger(AutoBankerLedger ledger, out string error)
        {
            if (!PersistenceReady || _store == null || string.IsNullOrEmpty(_campaignKey))
            { error = "Verified campaign sidecar identity is not ready."; return false; }
            return _store.TrySaveAutoBankerLedger(_campaignKey, ledger, out error);
        }

        internal static void Configure(ConfigFile config, string configPath)
        {
            PersistenceReady = false;
            _store = null;
            _campaignKey = null;
            _campaignNamespace = null;
            try
            {
                if (Plugin.EnablePersistence == null || !Plugin.EnablePersistence.Value || Plugin.CampaignKey == null) return;
                string key = string.IsNullOrWhiteSpace(Plugin.CampaignKey.Value) ? "local" : Plugin.CampaignKey.Value.Trim();
                if (!ValidCampaignKey(key) || string.IsNullOrWhiteSpace(configPath)) return;
                string directory = Path.Combine(configPath, "BetterKingdom.Collectors");
                _store = new CollectorPersistence(directory);
                _campaignNamespace = key;
                if (Plugin.LogSource != null) Plugin.LogSource.LogInfo("Collector sidecar storage configured; persistence waits for a verified native campaign identity.");
            }
            catch (Exception ex)
            {
                _store = null;
                _campaignKey = null;
                _campaignNamespace = null;
                if (Plugin.LogSource != null) Plugin.LogSource.LogWarning("Collector sidecar persistence unavailable: " + ex.GetType().Name);
            }
        }

        internal static void RequestRestore()
        {
            PersistenceReady = false;
            _restoreRequested = true;
            _lastLoadToken = null;
            _pendingRestoreToken = null;
            _restoreDeadline = 0f;
            _nextRestoreAttempt = 0f;
            _reportedUnmatchedRestoreToken = null;
            RestoredCollectorIdentities.Clear();
        }

        internal static void MarkUnavailable()
        { PersistenceReady = false; }

        internal static void Tick(Game game, Kingdom kingdom)
        {
            if (_store == null || game == null || kingdom == null)
            {
                PersistenceReady = false;
                return;
            }
            string campaignKey;
            if (!TryResolveCampaignKey(out campaignKey))
            {
                PersistenceReady = false;
                _campaignKey = null;
                _lastLoadToken = null;
                _pendingRestoreToken = null;
                _reportedUnmatchedRestoreToken = null;
                if (!_reportedIdentityBlock)
                {
                    _reportedIdentityBlock = true;
                    Warn("waiting for a valid native campaign slot and start identity; economy and sidecar restoration remain disabled.");
                }
                return;
            }
            _reportedIdentityBlock = false;
            if (!string.Equals(_campaignKey, campaignKey, StringComparison.Ordinal))
            {
                PersistenceReady = false;
                _campaignKey = campaignKey;
                _lastLoadToken = null;
                _pendingRestoreToken = null;
                _reportedUnmatchedRestoreToken = null;
                _restoreRequested = true;
            }
            int island = game.currentLand;
            if (island < 0)
            {
                PersistenceReady = false;
                return;
            }
            string token = _campaignKey + ":" + island.ToString(System.Globalization.CultureInfo.InvariantCulture);
            if (!_restoreRequested && string.Equals(_lastLoadToken, token, StringComparison.Ordinal))
            {
                PersistenceReady = CollectorPersistenceRules.IsRestoreReady(true, false, 0);
                return;
            }
            if (!string.Equals(_pendingRestoreToken, token, StringComparison.Ordinal))
            {
                _pendingRestoreToken = token;
                _restoreDeadline = Time.unscaledTime + 30f;
                _nextRestoreAttempt = 0f;
                _reportedUnmatchedRestoreToken = null;
                RestoredCollectorIdentities.Clear();
            }
            PersistenceReady = false;
            if (Time.unscaledTime < _nextRestoreAttempt) return;

            bool sidecarReadable;
            int withheld;
            try { withheld = RestoreIsland(island, out sidecarReadable); }
            catch (Exception ex)
            {
                PersistenceReady = false;
                _restoreRequested = true;
                _nextRestoreAttempt = Time.unscaledTime + 5f;
                if (!string.Equals(_reportedRestoreFailureToken, token, StringComparison.Ordinal))
                {
                    _reportedRestoreFailureToken = token;
                    Warn("sidecar restoration deferred after " + ex.GetType().Name + "; persistence and Collector economy remain disabled.");
                }
                return;
            }
            if (!sidecarReadable)
            {
                _restoreRequested = true;
                _nextRestoreAttempt = Time.unscaledTime + 5f;
                return;
            }
            if (withheld > 0)
            {
                _restoreRequested = true;
                if (Time.unscaledTime < _restoreDeadline)
                    _nextRestoreAttempt = Time.unscaledTime + 1.5f;
                else
                {
                    if (!string.Equals(_reportedUnmatchedRestoreToken, token, StringComparison.Ordinal))
                    {
                        _reportedUnmatchedRestoreToken = token;
                        Warn("sidecar restore remains blocked after the native Farmer load window: " + withheld +
                            " Collector record(s) are unmatched; persistence and Collector economy remain disabled.");
                    }
                    _nextRestoreAttempt = Time.unscaledTime + 5f;
                }
                return;
            }
            _restoreRequested = false;
            _lastLoadToken = token;
            _pendingRestoreToken = null;
            _restoreDeadline = 0f;
            _nextRestoreAttempt = 0f;
            _reportedUnmatchedRestoreToken = null;
            RestoredCollectorIdentities.Clear();
            PersistenceReady = CollectorPersistenceRules.IsRestoreReady(sidecarReadable, false, withheld);
        }

        internal static void SaveAfterNativeSuccess(Game game)
        {
            if (!PersistenceReady || _store == null || game == null) return;
            int island = game.currentLand;
            if (island < 0) return;
            try
            {
                var snapshot = CaptureIsland(island);
                string error;
                if (!_store.TrySave(_campaignKey, island, snapshot, out error))
                    Warn("sidecar save skipped: " + error);
            }
            catch (Exception ex) { Warn("sidecar save failed: " + ex.GetType().Name); }
        }

        internal static void Shutdown()
        {
            try { RemoveRuntimeBagTags(); }
            catch (Exception ex) { Warn("bag-tag cleanup failed: " + ex.GetType().Name); }
            _store = null;
            _campaignKey = null;
            _campaignNamespace = null;
            _lastLoadToken = null;
            _pendingRestoreToken = null;
            _restoreDeadline = 0f;
            _nextRestoreAttempt = 0f;
            _reportedUnmatchedRestoreToken = null;
            _restoreRequested = false;
            _reportedIdentityBlock = false;
            _reportedRestoreFailureToken = null;
            PersistenceReady = false;
            ReportedLoads.Clear();
            RestoredCollectorIdentities.Clear();
        }

        private static CollectorSnapshot CaptureIsland(int island)
        {
            var records = new List<CollectorRecord>();
            long gross = 0, commissionDue = 0, commissionDeposited = 0, netDue = 0, netPaid = 0;
            var identities = new HashSet<int>();
            foreach (var collector in CollectorNPC.Active.ToArray())
            {
                if (collector == null || !collector.gameObject.activeInHierarchy) continue;
                var record = new CollectorRecord();
                if (!collector.Capture(record)) throw new InvalidOperationException("Collector wallet or identity did not reconcile.");
                if (record.Identity <= 0 || !identities.Add(record.Identity)) throw new InvalidOperationException("Duplicate or invalid Farmer PersistentId.");
                gross = checked(gross + record.GrossCollected);
                commissionDue = checked(commissionDue + record.CommissionDue);
                commissionDeposited = checked(commissionDeposited + record.CommissionDeposited);
                netDue = checked(netDue + record.NetDue);
                netPaid = checked(netPaid + record.NetPaid);
                records.Add(record);
            }

            var bagIds = CaptureBagIds();
            return new CollectorSnapshot
            {
                IslandIndex = island,
                Collectors = records.ToArray(),
                BagPersistentIds = bagIds,
                GrossCollected = gross,
                CommissionDue = commissionDue,
                CommissionDeposited = commissionDeposited,
                NetDue = netDue,
                NetPaid = netPaid
            };
        }

        private static int[] CaptureBagIds()
        {
            var ids = new HashSet<int>();
            RuntimePerformanceDiagnostics.RecordGlobalScan();
            var objects = UnityEngine.Object.FindObjectsByType(Il2CppType.Of<DroppableTool>(), FindObjectsSortMode.None);
            if (objects == null) return Array.Empty<int>();
            for (int i = 0; i < objects.Length; i++)
            {
                var tool = objects[i] == null ? null : objects[i].TryCast<DroppableTool>();
                if (tool == null || tool.gameObject == null || tool.gameObject.GetComponent<CollectorBagTag>() == null) continue;
                int id = GetPersistentId(tool.gameObject);
                if (id > 0) ids.Add(id);
            }
            var result = new int[ids.Count];
            ids.CopyTo(result);
            Array.Sort(result);
            return result;
        }

        private static int RestoreIsland(int island, out bool sidecarReadable)
        {
            sidecarReadable = false;
            CollectorSnapshot snapshot;
            string error;
            if (!_store.TryLoad(_campaignKey, island, out snapshot, out error))
            {
                string reportKey = _campaignKey + ":" + island.ToString(System.Globalization.CultureInfo.InvariantCulture);
                if (ReportedLoads.Add(reportKey) && error != "No sidecar exists.") Warn("sidecar load skipped: " + error);
                if (error == "No sidecar exists.") sidecarReadable = true;
                return 0;
            }

            sidecarReadable = true;
            RestoreBagTags(snapshot.BagPersistentIds);
            var farmersById = new Dictionary<int, Farmer>();
            RuntimePerformanceDiagnostics.RecordGlobalScan();
            var objects = UnityEngine.Object.FindObjectsByType(Il2CppType.Of<Farmer>(), FindObjectsSortMode.None);
            if (objects != null)
            {
                for (int i = 0; i < objects.Length; i++)
                {
                    var farmer = objects[i] == null ? null : objects[i].TryCast<Farmer>();
                    if (farmer == null || farmer.gameObject == null) continue;
                    int id = CollectorNPC.GetIdentity(farmer);
                    if (id > 0 && !farmersById.ContainsKey(id)) farmersById.Add(id, farmer);
                }
            }

            int restored = 0;
            int withheld = 0;
            foreach (var record in snapshot.Collectors)
            {
                Farmer farmer;
                if (!farmersById.TryGetValue(record.Identity, out farmer)) { withheld++; continue; }
                var collector = farmer.GetComponent<CollectorNPC>();
                if (collector != null && collector.Identity == record.Identity && RestoredCollectorIdentities.Contains(record.Identity))
                {
                    restored++;
                    continue;
                }
                if (collector != null && collector.Identity > 0)
                {
                    withheld++;
                    continue;
                }
                bool added = false;
                if (collector == null)
                {
                    collector = farmer.gameObject.AddComponent<CollectorNPC>();
                    added = true;
                }
                if (collector == null || !collector.Restore(record))
                {
                    if (added && collector != null) UnityEngine.Object.Destroy(collector);
                    withheld++;
                    continue;
                }
                RestoredCollectorIdentities.Add(record.Identity);
                restored++;
            }
            if (withheld == 0 && restored > 0) Info("reattached " + restored + " saved Collector(s) to their native Farmers.");
            return withheld;
        }

        private static void RestoreBagTags(int[] persistentIds)
        {
            if (persistentIds == null || persistentIds.Length == 0) return;
            var wanted = new HashSet<int>(persistentIds);
            RuntimePerformanceDiagnostics.RecordGlobalScan();
            var objects = UnityEngine.Object.FindObjectsByType(Il2CppType.Of<DroppableTool>(), FindObjectsSortMode.None);
            if (objects == null) return;
            for (int i = 0; i < objects.Length; i++)
            {
                var tool = objects[i] == null ? null : objects[i].TryCast<DroppableTool>();
                if (tool == null || tool.gameObject == null || !wanted.Contains(GetPersistentId(tool.gameObject))) continue;
                if (tool.gameObject.GetComponent<CollectorBagTag>() == null) tool.gameObject.AddComponent<CollectorBagTag>();
            }
        }

        private static int GetPersistentId(GameObject root)
        {
            if (root == null) return -1;
            var component = root.GetComponent(Il2CppType.Of<PersistentId>());
            if (component == null) component = root.GetComponentInParent(Il2CppType.Of<PersistentId>());
            var persistentId = component == null ? null : component.TryCast<PersistentId>();
            return persistentId == null ? -1 : persistentId.Id;
        }

        private static void RemoveRuntimeBagTags()
        {
            RuntimePerformanceDiagnostics.RecordGlobalScan();
            var objects = UnityEngine.Object.FindObjectsByType(Il2CppType.Of<DroppableTool>(), FindObjectsSortMode.None);
            if (objects == null) return;
            for (int i = 0; i < objects.Length; i++)
            {
                var tool = objects[i] == null ? null : objects[i].TryCast<DroppableTool>();
                if (tool == null || tool.gameObject == null) continue;
                var tag = tool.gameObject.GetComponent<CollectorBagTag>();
                if (tag != null) UnityEngine.Object.Destroy(tag);
            }
        }

        private static bool TryResolveCampaignKey(out string key)
        {
            key = null;
            try
            {
                GlobalSaveData global = GlobalSaveData.loaded;
                if (global == null || string.IsNullOrEmpty(_campaignNamespace)) return false;
                bool challenge = global.InChallenge;
                int slot = challenge ? global.currentChallenge : global.currentCampaign;
                if (slot < 0) return false;
                if (challenge)
                {
                    if (global.challenges == null || slot >= global.challenges.Count) return false;
                }
                else if (global.campaigns == null || slot >= global.campaigns.Count) return false;

                CampaignSaveData campaign = global.GetCurrentCampaign();
                if (campaign == null || campaign.realStartDateTime <= 0) return false;
                string kind = challenge ? "challenge" : "campaign";
                key = _campaignNamespace + "-" + kind + "-slot" + slot.ToString(System.Globalization.CultureInfo.InvariantCulture) +
                    "-start" + campaign.realStartDateTime.ToString(System.Globalization.CultureInfo.InvariantCulture) +
                    "-id" + campaign.challengeId.ToString(System.Globalization.CultureInfo.InvariantCulture);
                return key.Length <= 80;
            }
            catch (Exception ex)
            {
                Warn("native campaign identity lookup failed: " + ex.GetType().Name);
                return false;
            }
        }

        private static bool ValidCampaignKey(string key)
        {
            if (string.IsNullOrWhiteSpace(key) || key.Length > 24) return false;
            foreach (char c in key) if (!(char.IsLetterOrDigit(c) || c == '-' || c == '_')) return false;
            return true;
        }

        private static void Warn(string message)
        { if (Plugin.LogSource != null) Plugin.LogSource.LogWarning("Collector lifecycle: " + message); }
        private static void Info(string message)
        { if (Plugin.LogSource != null) Plugin.LogSource.LogInfo("Collector lifecycle: " + message); }
    }

    [HarmonyPatch]
    internal static class CollectorGameLoadPatch
    {
        private static MethodBase TargetMethod() { return AccessTools.Method(typeof(Game), nameof(Game.OnLevelLoaded)); }
        private static bool Prepare() { return CollectorLifecycle.StorageConfigured && TargetMethod() != null; }
        [HarmonyPostfix]
        private static void Postfix() { CollectorLifecycle.RequestRestore(); }
    }

    [HarmonyPatch]
    internal static class CollectorGameSavePatch
    {
        private static MethodBase TargetMethod() { return AccessTools.Method(typeof(Game), "HandleAsyncSaveCompleted"); }
        private static bool Prepare() { return CollectorLifecycle.StorageConfigured && TargetMethod() != null; }
        [HarmonyPostfix]
        private static void Postfix(Game __instance, object[] __args)
        {
            try
            {
                if (__args == null || __args.Length == 0 || __args[0] == null || !string.Equals(__args[0].ToString(), "Success", StringComparison.Ordinal)) return;
                CollectorLifecycle.SaveAfterNativeSuccess(__instance);
            }
            catch (Exception ex)
            { if (Plugin.LogSource != null) Plugin.LogSource.LogWarning("Collector save callback skipped: " + ex.GetType().Name); }
        }
    }
}
