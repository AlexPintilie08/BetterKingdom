using System;
using System.IO;

namespace BetterKingdom.Collectors
{
    internal static class AutoBankerPersistence
    {
        private static AutoBankerLedgerStore _store;
        private static string _campaignNamespace;
        private static string _campaignKey;
        private static string _readinessDiagnostic = "AutoBanker persistence has not been configured.";
        private static string _lastLoggedReadinessDiagnostic;

        internal static bool PersistenceReady { get; private set; }
        internal static bool StorageConfigured { get { return _store != null; } }
        internal static string CurrentCampaignKey { get { return _campaignKey; } }
        internal static string ReadinessDiagnostic { get { return _readinessDiagnostic; } }

        internal static void Configure(string configPath)
        {
            PersistenceReady = false;
            _store = null;
            _campaignKey = null;
            _campaignNamespace = null;
            _readinessDiagnostic = "AutoBanker persistence configuration is unavailable.";
            _lastLoggedReadinessDiagnostic = null;
            try
            {
                if (Plugin.EnablePersistence == null)
                { SetNotReady("EnablePersistence config entry is missing."); return; }
                if (!Plugin.EnablePersistence.Value)
                { SetNotReady("EnablePersistence=false; AutoBuy requires sidecar persistence."); return; }
                if (Plugin.CampaignKey == null)
                { SetNotReady("CampaignKey config entry is missing."); return; }
                if (string.IsNullOrWhiteSpace(configPath))
                { SetNotReady("BepInEx config path is empty."); return; }
                string key = string.IsNullOrWhiteSpace(Plugin.CampaignKey.Value) ? "local" : Plugin.CampaignKey.Value.Trim();
                if (!ValidCampaignNamespace(key))
                { SetNotReady("CampaignKey contains unsupported characters or exceeds 24 characters."); return; }
                _store = new AutoBankerLedgerStore(Path.Combine(configPath, "BetterKingdom.Collectors"));
                _campaignNamespace = key;
                _readinessDiagnostic = "Storage configured; waiting for a verified native campaign identity.";
                Plugin.LogSource?.LogInfo("AutoBanker campaign ledger storage configured; transactions wait for a verified native campaign identity.");
            }
            catch (Exception ex)
            {
                _store = null;
                _campaignKey = null;
                _campaignNamespace = null;
                SetNotReady("Storage initialization failed: " + ex.GetType().Name + ": " + ex.Message);
            }
        }

        internal static void Tick(Game game, Kingdom kingdom)
        {
            PersistenceReady = false;
            if (_store == null)
            {
                if (string.IsNullOrEmpty(_readinessDiagnostic))
                    SetNotReady("Ledger storage is not configured; check EnablePersistence, CampaignKey, and the BepInEx config path.");
                return;
            }
            if (game == null) { SetNotReady("Native Game reference is unavailable."); return; }
            if (kingdom == null) { SetNotReady("Native Kingdom reference is unavailable."); return; }
            try
            {
                if (!game.InPlayableState) { SetNotReady("Game is not in a playable state."); return; }
                if (game.currentLand < 0) { SetNotReady("Current island is unavailable during a transition."); return; }
            }
            catch (Exception ex) { SetNotReady("Native game state lookup failed: " + ex.GetType().Name + ": " + ex.Message); return; }

            if (!TryResolveCampaignKey(out string campaignKey, out string identityError))
            {
                _campaignKey = null;
                SetNotReady("Campaign identity unavailable: " + identityError);
                return;
            }

            if (!string.Equals(_campaignKey, campaignKey, StringComparison.Ordinal))
            {
                _campaignKey = campaignKey;
                Plugin.LogSource?.LogInfo("AutoBanker ledger campaign identity resolved or changed; transaction ledger will be loaded before purchase evaluation.");
            }
            _readinessDiagnostic = "Ready; verified campaign key is available and sidecar storage is configured.";
            _lastLoggedReadinessDiagnostic = null;
            PersistenceReady = true;
        }

        internal static bool TryLoadAutoBankerLedger(out AutoBankerLedger ledger, out string error)
        {
            ledger = null;
            if (!PersistenceReady || _store == null || string.IsNullOrEmpty(_campaignKey))
            { error = "CAMPAIGN_IDENTITY_UNAVAILABLE: " + _readinessDiagnostic; return false; }
            return _store.TryLoad(_campaignKey, out ledger, out error);
        }

        internal static bool TrySaveAutoBankerLedger(AutoBankerLedger ledger, out string error)
        {
            if (!PersistenceReady || _store == null || string.IsNullOrEmpty(_campaignKey))
            { error = "CAMPAIGN_IDENTITY_UNAVAILABLE: " + _readinessDiagnostic; return false; }
            return _store.TrySave(_campaignKey, ledger, out error);
        }

        // The key is captured only after TryResolveCampaignKey has verified the native
        // campaign. This supports retrying a confirmed/rolled-back ledger write if the
        // player changes islands or campaigns before a transient filesystem error clears.
        internal static bool TrySaveAutoBankerLedgerForVerifiedCampaign(string campaignKey,
            AutoBankerLedger ledger, out string error)
        {
            if (_store == null || Plugin.EnablePersistence == null || !Plugin.EnablePersistence.Value)
            { error = "PERSISTENCE_STORAGE_UNAVAILABLE: configured sidecar storage is disabled or unavailable."; return false; }
            if (string.IsNullOrEmpty(campaignKey))
            { error = "CAMPAIGN_IDENTITY_UNAVAILABLE: deferred write has no previously verified campaign key."; return false; }
            return _store.TrySave(campaignKey, ledger, out error);
        }

        internal static void MarkUnavailable() { PersistenceReady = false; }

        internal static void Shutdown()
        {
            PersistenceReady = false;
            _store = null;
            _campaignNamespace = null;
            _campaignKey = null;
            _readinessDiagnostic = "AutoBanker persistence has been shut down.";
            _lastLoggedReadinessDiagnostic = null;
        }

        private static bool TryResolveCampaignKey(out string key, out string error)
        {
            key = null;
            error = null;
            try
            {
                GlobalSaveData global = GlobalSaveData.loaded;
                if (global == null) { error = "GlobalSaveData.loaded is null."; return false; }
                if (string.IsNullOrEmpty(_campaignNamespace)) { error = "campaign namespace was not configured."; return false; }
                bool challenge = global.InChallenge;
                int slot = challenge ? global.currentChallenge : global.currentCampaign;
                if (slot < 0) { error = (challenge ? "currentChallenge" : "currentCampaign") + " is negative (" + slot + ")."; return false; }
                if (challenge)
                {
                    if (global.challenges == null) { error = "challenge collection is null."; return false; }
                    if (slot >= global.challenges.Count) { error = "challenge slot " + slot + " is outside the collection count " + global.challenges.Count + "."; return false; }
                }
                else
                {
                    System.Collections.Generic.List<CampaignSaveData> campaigns = GameAccess.Read<System.Collections.Generic.List<CampaignSaveData>>(global, "campaigns");
                    if (campaigns == null) { error = "campaign collection could not be resolved or is null."; return false; }
                    if (slot >= campaigns.Count) { error = "campaign slot " + slot + " is outside the collection count " + campaigns.Count + "."; return false; }
                }

                CampaignSaveData campaign = global.GetCurrentCampaign();
                if (campaign == null) { error = "GetCurrentCampaign() returned null."; return false; }
                if (campaign.realStartDateTime <= 0) { error = "campaign realStartDateTime is not initialized (" + campaign.realStartDateTime + ")."; return false; }
                string kind = challenge ? "challenge" : "campaign";
                key = _campaignNamespace + "-" + kind + "-slot" + slot.ToString(System.Globalization.CultureInfo.InvariantCulture) +
                    "-start" + campaign.realStartDateTime.ToString(System.Globalization.CultureInfo.InvariantCulture) +
                    "-id" + campaign.challengeId.ToString(System.Globalization.CultureInfo.InvariantCulture);
                if (key.Length <= 80) return true;
                error = "derived campaign key exceeds the store limit of 80 characters.";
                key = null;
                return false;
            }
            catch (Exception ex)
            {
                error = "native campaign identity lookup threw " + ex.GetType().Name + ": " + ex.Message;
                return false;
            }
        }

        private static void SetNotReady(string diagnostic)
        {
            PersistenceReady = false;
            _readinessDiagnostic = diagnostic ?? "unspecified persistence readiness failure";
            // Log only when the readiness cause changes. Repeated frame/tick retries remain quiet.
            if (string.Equals(_lastLoggedReadinessDiagnostic, _readinessDiagnostic, StringComparison.Ordinal)) return;
            _lastLoggedReadinessDiagnostic = _readinessDiagnostic;
            Plugin.LogSource?.LogWarning("AutoBanker persistence not ready: " + _readinessDiagnostic);
        }

        private static bool ValidCampaignNamespace(string key)
        {
            if (string.IsNullOrWhiteSpace(key) || key.Length > 24) return false;
            foreach (char c in key) if (!(char.IsLetterOrDigit(c) || c == '-' || c == '_')) return false;
            return true;
        }
    }
}
