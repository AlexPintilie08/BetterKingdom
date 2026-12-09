using System;
using System.IO;

namespace BetterKingdom.Collectors
{
    internal static class AutoBankerPersistence
    {
        private static AutoBankerLedgerStore _store;
        private static string _campaignNamespace;
        private static string _campaignKey;
        private static bool _reportedIdentityBlock;

        internal static bool PersistenceReady { get; private set; }
        internal static bool StorageConfigured { get { return _store != null; } }
        internal static string CurrentCampaignKey { get { return _campaignKey; } }

        internal static void Configure(string configPath)
        {
            PersistenceReady = false;
            _store = null;
            _campaignKey = null;
            _campaignNamespace = null;
            try
            {
                if (Plugin.EnablePersistence == null || !Plugin.EnablePersistence.Value || Plugin.CampaignKey == null ||
                    string.IsNullOrWhiteSpace(configPath)) return;
                string key = string.IsNullOrWhiteSpace(Plugin.CampaignKey.Value) ? "local" : Plugin.CampaignKey.Value.Trim();
                if (!ValidCampaignNamespace(key)) return;
                _store = new AutoBankerLedgerStore(Path.Combine(configPath, "BetterKingdom.Collectors"));
                _campaignNamespace = key;
                Plugin.LogSource?.LogInfo("AutoBanker campaign ledger storage configured; transactions wait for a verified native campaign identity.");
            }
            catch (Exception ex)
            {
                _store = null;
                _campaignKey = null;
                _campaignNamespace = null;
                Plugin.LogSource?.LogWarning("AutoBanker campaign ledger storage unavailable: " + ex.GetType().Name + ".");
            }
        }

        internal static void Tick(Game game, Kingdom kingdom)
        {
            PersistenceReady = false;
            if (_store == null || game == null || kingdom == null || !game.InPlayableState || game.currentLand < 0) return;
            if (!TryResolveCampaignKey(out string campaignKey))
            {
                _campaignKey = null;
                if (!_reportedIdentityBlock)
                {
                    _reportedIdentityBlock = true;
                    Plugin.LogSource?.LogWarning("AutoBanker ledger waits for a valid native campaign slot and start identity; purchases remain blocked.");
                }
                return;
            }

            _reportedIdentityBlock = false;
            if (!string.Equals(_campaignKey, campaignKey, StringComparison.Ordinal))
            {
                _campaignKey = campaignKey;
                Plugin.LogSource?.LogInfo("AutoBanker ledger campaign identity resolved or changed; transaction ledger will be loaded before purchase evaluation.");
            }
            PersistenceReady = true;
        }

        internal static bool TryLoadAutoBankerLedger(out AutoBankerLedger ledger, out string error)
        {
            ledger = null;
            if (!PersistenceReady || _store == null || string.IsNullOrEmpty(_campaignKey))
            { error = "Verified campaign sidecar identity is not ready."; return false; }
            return _store.TryLoad(_campaignKey, out ledger, out error);
        }

        internal static bool TrySaveAutoBankerLedger(AutoBankerLedger ledger, out string error)
        {
            if (!PersistenceReady || _store == null || string.IsNullOrEmpty(_campaignKey))
            { error = "Verified campaign sidecar identity is not ready."; return false; }
            return _store.TrySave(_campaignKey, ledger, out error);
        }

        internal static void MarkUnavailable() { PersistenceReady = false; }

        internal static void Shutdown()
        {
            PersistenceReady = false;
            _store = null;
            _campaignNamespace = null;
            _campaignKey = null;
            _reportedIdentityBlock = false;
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
                else if (GameAccess.Read<System.Collections.Generic.List<CampaignSaveData>>(global, "campaigns") == null || slot >= GameAccess.Read<System.Collections.Generic.List<CampaignSaveData>>(global, "campaigns").Count) return false;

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
                Plugin.LogSource?.LogWarning("AutoBanker native campaign identity lookup failed: " + ex.GetType().Name + ".");
                return false;
            }
        }

        private static bool ValidCampaignNamespace(string key)
        {
            if (string.IsNullOrWhiteSpace(key) || key.Length > 24) return false;
            foreach (char c in key) if (!(char.IsLetterOrDigit(c) || c == '-' || c == '_')) return false;
            return true;
        }
    }
}
