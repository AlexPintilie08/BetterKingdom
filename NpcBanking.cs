using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace BetterKingdom.Collectors
{
    [HarmonyPatch(typeof(Wallet), nameof(Wallet.SetCurrency), typeof(CurrencyType), typeof(int))]
    internal static class NpcBankingSetCurrencyPatch
    {
        [HarmonyPostfix]
        private static void AfterSetCurrency(Wallet __instance, CurrencyType currencyType)
        { if (currencyType == CurrencyType.Coins) NpcBanking.EnqueueChangedWallet(__instance); }
    }

    [HarmonyPatch(typeof(Wallet), nameof(Wallet.FastSetCurrency), typeof(CurrencyType), typeof(int))]
    internal static class NpcBankingFastSetCurrencyPatch
    {
        [HarmonyPostfix]
        private static void AfterFastSetCurrency(Wallet __instance, CurrencyType currencyType)
        { if (currencyType == CurrencyType.Coins) NpcBanking.EnqueueChangedWallet(__instance); }
    }

    [HarmonyPatch(typeof(Wallet), "OnDisable")]
    internal static class NpcBankingWalletDisabledPatch
    {
        [HarmonyPostfix]
        private static void Postfix(Wallet __instance) { NpcBanking.RemoveWallet(__instance); }
    }

    [HarmonyPatch(typeof(Wallet), "OnEnable")]
    internal static class NpcBankingWalletEnabledPatch
    {
        [HarmonyPostfix]
        private static void Postfix(Wallet __instance) { NpcBanking.OnWalletEnabled(__instance); }
    }

    [HarmonyPatch(typeof(Character), "Promote", new Type[] { typeof(string), typeof(IUnitController) })]
    internal static class NpcBankingCharacterPromotedPatch
    {
        [HarmonyPostfix]
        private static void Postfix(Character __instance, Character __result)
        { NpcBanking.OnRoleChanged(__instance, __result); }
    }

    [HarmonyPatch(typeof(Character), "Demote")]
    internal static class NpcBankingCharacterDemotedPatch
    {
        [HarmonyPostfix]
        private static void Postfix(Character __instance, Character __result)
        { NpcBanking.OnRoleChanged(__instance, __result); }
    }

    /// <summary>Moves only confirmed economic coin surplus from native NPC wallets to the live Banker.</summary>
    internal static class NpcBanking
    {
        // Wallet.OnEnable, currency updates, disable, promote and demote callbacks enqueue
        // normal work after the active context is established. The delayed first scene-wide
        // Wallet scan repairs events that happened during scene activation before that context.
        private const float ReconcileIntervalSeconds = 30f;
        private const float InitialReconcileDelaySeconds = 2f;
        private const int WalletsPerFrame = 16;
        private static readonly CurrencyType[] CurrencyTypes = (CurrencyType[])Enum.GetValues(typeof(CurrencyType));
        private static readonly int[] BeforeNonCoinBalances = new int[CurrencyTypes.Length];
        private static readonly int[] AfterNonCoinBalances = new int[CurrencyTypes.Length];
        private static readonly int[] RollbackNonCoinBalances = new int[CurrencyTypes.Length];
        private static readonly HashSet<int> BusyWallets = new HashSet<int>();
        private static readonly HashSet<string> ReportedStates = new HashSet<string>(StringComparer.Ordinal);
        private static readonly Dictionary<int, WalletEntry> WalletRegistry = new Dictionary<int, WalletEntry>();
        private static readonly Queue<int> PendingWalletQueue = new Queue<int>();
        private static readonly HashSet<int> PendingWalletIds = new HashSet<int>();
        private static float _nextReconcile;
        private static float _nextSuccessLog;
        private static int _contextKingdomId = int.MinValue;
        private static int _contextIsland = -1;
        private static int _contextSceneHandle = -1;

        private sealed class WalletEntry
        {
            internal Wallet Wallet;
            internal bool RoleResolved;
            internal bool IsEconomic;
            internal string Profession;
        }

        internal static void Tick()
        {
            using (RuntimePerformanceDiagnostics.Measure(PerformanceSubsystem.NpcBanking))
            {
                if (!TryResolveContext(out Kingdom kingdom, out Game game, out int island, out int sceneHandle))
                {
                    if (_contextSceneHandle != -1) Reset();
                    return;
                }
                int kingdomId = kingdom.GetInstanceID();
                if (_contextKingdomId != kingdomId || _contextIsland != island || _contextSceneHandle != sceneHandle)
                    ResetRegistryForContext(kingdomId, island, sceneHandle);

                if (!NetworkBigBoss.HasWorldAuth || Managers.IsP2Active || Menu.IsMenuShown ||
                    Time.timeScale <= 0f || AutoDeposit.IsSuspended) return;

                if (Time.unscaledTime >= _nextReconcile)
                {
                    _nextReconcile = Time.unscaledTime + ReconcileIntervalSeconds;
                    try
                    {
                        var wallets = UnityObjectScanCache.FindObjects<Wallet>(PerformanceSubsystem.NpcBanking);
                        if (wallets == null) throw new InvalidOperationException("Unity returned no Wallet collection");
                        for (int i = 0; i < wallets.Length; i++)
                        {
                            Wallet wallet = wallets[i] == null ? null : wallets[i].TryCast<Wallet>();
                            if (wallet == null || wallet.gameObject == null || !wallet.isActiveAndEnabled ||
                                !wallet.gameObject.activeInHierarchy || wallet.gameObject.scene.handle != sceneHandle) continue;
                            QueueWallet(wallet, false);
                        }
                    }
                    catch (Exception ex)
                    { Report("reconcile-" + ex.GetType().FullName, "NPC wallet registry reconciliation skipped: " + Describe(ex)); }
                }

                ProcessPendingWallets();
            }
        }

        internal static void EnqueueChangedWallet(Wallet wallet) { QueueWallet(wallet, false); }

        internal static void OnWalletEnabled(Wallet wallet) { QueueWallet(wallet, true); }

        internal static void RemoveWallet(Wallet wallet)
        {
            if (wallet == null) return;
            try
            {
                int id = wallet.GetInstanceID();
                WalletRegistry.Remove(id);
                PendingWalletIds.Remove(id);
            }
            catch { }
        }

        internal static void OnRoleChanged(Character previous, Character current)
        {
            try
            {
                Wallet oldWallet = previous == null ? null : previous.GetComponent<Wallet>();
                if (oldWallet != null) RemoveWallet(oldWallet);
                Wallet newWallet = current == null ? null : current.GetComponent<Wallet>();
                if (newWallet != null) QueueWallet(newWallet, true);
            }
            catch (Exception ex)
            { Report("role-invalidation-" + ex.GetBaseException().GetType().FullName,
                "Wallet role cache invalidation after native Character role change failed: " + Describe(ex)); }
        }

        private static bool TryResolveContext(out Kingdom kingdom, out Game game, out int island, out int sceneHandle)
        {
            kingdom = null;
            game = null;
            island = -1;
            sceneHandle = -1;
            try
            {
                if (!Managers.InstExists || Managers.Inst == null) return false;
                kingdom = Managers.Inst.kingdom;
                game = Managers.Inst.game;
                if (kingdom == null || game == null || !game.InPlayableState) return false;
                island = game.currentLand;
                if (island < 0) return false;
                Scene scene = SceneManager.GetActiveScene();
                if (!scene.IsValid() || !scene.isLoaded) return false;
                sceneHandle = scene.handle;
                return true;
            }
            catch (Exception ex)
            {
                Report("context-" + ex.GetBaseException().GetType().FullName,
                    "NPC Banking could not verify the active Kingdom/scene context: " + Describe(ex));
                return false;
            }
        }

        private static void ResetRegistryForContext(int kingdomId, int island, int sceneHandle)
        {
            WalletRegistry.Clear();
            PendingWalletQueue.Clear();
            PendingWalletIds.Clear();
            Array.Clear(BeforeNonCoinBalances, 0, BeforeNonCoinBalances.Length);
            Array.Clear(AfterNonCoinBalances, 0, AfterNonCoinBalances.Length);
            Array.Clear(RollbackNonCoinBalances, 0, RollbackNonCoinBalances.Length);
            BusyWallets.Clear();
            _contextKingdomId = kingdomId;
            _contextIsland = island;
            _contextSceneHandle = sceneHandle;
            // Stagger the broad Wallet repair scan after native scene activation. Lifecycle
            // events after this reset still queue work immediately; the scan repairs any
            // event that occurred before the new island/scene context was established.
            // Product repair is phased later at four seconds.
            _nextReconcile = Time.unscaledTime + InitialReconcileDelaySeconds;
            BankBalanceResolver.Reset();
        }

        private static void QueueWallet(Wallet wallet, bool invalidateRole)
        {
            if (wallet == null) return;
            try
            {
                int id = wallet.GetInstanceID();
                if (id == 0 || BusyWallets.Contains(id)) return;
                if (!WalletRegistry.TryGetValue(id, out WalletEntry entry) ||
                    !ReferenceEquals(entry.Wallet, wallet))
                {
                    entry = new WalletEntry { Wallet = wallet };
                    WalletRegistry[id] = entry;
                }
                else if (invalidateRole)
                {
                    entry.RoleResolved = false;
                    entry.IsEconomic = false;
                    entry.Profession = null;
                }
                if (PendingWalletIds.Add(id)) PendingWalletQueue.Enqueue(id);
            }
            catch (Exception ex)
            { Report("enqueue-" + ex.GetBaseException().GetType().FullName, "Changed Wallet could not enter the NPC Banking queue: " + Describe(ex)); }
        }

        private static void ProcessPendingWallets()
        {
            int processed = 0;
            while (processed < WalletsPerFrame && PendingWalletQueue.Count > 0)
            {
                int id = PendingWalletQueue.Dequeue();
                if (!PendingWalletIds.Remove(id) || !WalletRegistry.TryGetValue(id, out WalletEntry entry) || entry == null)
                    continue;
                Wallet wallet = entry.Wallet;
                if (wallet == null || wallet.gameObject == null || !wallet.isActiveAndEnabled ||
                    !wallet.gameObject.activeInHierarchy || wallet.gameObject.scene.handle != _contextSceneHandle)
                {
                    WalletRegistry.Remove(id);
                    continue;
                }
                processed++;
                RuntimePerformanceDiagnostics.RecordNpcWalletProcessed();
                TryTransferFromWallet(wallet, entry);
            }
        }

        private static void TryTransferFromWallet(Wallet wallet, WalletEntry entry)
        {
            if (wallet == null || !Managers.InstExists || !NetworkBigBoss.HasWorldAuth || Managers.IsP2Active ||
                AutoDeposit.IsSuspended || Wallet.InfiniteMoney || Menu.IsMenuShown || Time.timeScale <= 0f) return;
            int walletId;
            try { walletId = wallet.GetInstanceID(); }
            catch { return; }
            if (walletId == 0 || BusyWallets.Contains(walletId)) return;

            Managers managers = Managers.Inst;
            Kingdom kingdom = managers == null ? null : managers.kingdom;
            Game game = managers == null ? null : managers.game;
            if (kingdom == null || game == null || !game.InPlayableState || game.currentLand < 0) return;
            if (IsPlayerWallet(kingdom, wallet)) return;
            if (entry == null) return;
            if (!entry.RoleResolved)
            {
                entry.RoleResolved = true;
                entry.IsEconomic = TryResolveEconomicProfession(wallet, out entry.Profession);
            }
            if (!entry.IsEconomic) return;
            string profession = entry.Profession;

            int capacity, coins;
            try
            {
                capacity = wallet.TotalCapacity;
                coins = wallet.Coins;
                if (capacity <= 0 || coins < 0)
                {
                    Report("wallet-state-" + profession, profession + " Wallet capacity or currency snapshot is invalid; no transfer was made.");
                    return;
                }
            }
            catch (Exception ex)
            {
                Report("wallet-read-" + profession + "-" + ex.GetType().FullName,
                    profession + " Wallet read failed; no transfer was made: " + Describe(ex));
                return;
            }

            int personalReserve = capacity / 2 + capacity % 2;
            if (coins <= personalReserve) return;
            int amount = coins - personalReserve;

            Banker banker;
            int bankBefore;
            string bankSource, bankReason;
            if (!BankBalanceResolver.TryResolveLiveBanker(kingdom, game, game.currentLand,
                out banker, out bankBefore, out bankSource, out bankReason) || banker == null)
            {
                Report("bank-" + bankReason, "NPC surplus is waiting because a unique live native Banker is unavailable: " + bankReason + ".");
                return;
            }
            long bankAfterLong = (long)bankBefore + amount;
            if (bankBefore < 0 || bankAfterLong > int.MaxValue)
            {
                Report("bank-overflow", "NPC surplus would overflow the native Banker balance; no transfer was made.");
                return;
            }
            int bankAfter = (int)bankAfterLong;

            int total, nonCoinTotal;
            int[] nonCoinBalances;
            try
            {
                total = wallet.TotalCurrency;
                nonCoinBalances = SnapshotNonCoins(wallet, BeforeNonCoinBalances, out nonCoinTotal);
                if (total < 0 || (long)coins + nonCoinTotal != total)
                {
                    Report("wallet-total-" + profession, profession + " Wallet total does not reconcile to its currencies; no transfer was made.");
                    return;
                }
            }
            catch (Exception ex)
            {
                Report("wallet-snapshot-" + profession + "-" + ex.GetBaseException().GetType().FullName,
                    profession + " Wallet currency snapshot failed; no transfer was made: " + Describe(ex));
                return;
            }

            BusyWallets.Add(walletId);
            bool bankWriteAttempted = false;
            try
            {
                if (GameAccess.Read<int>(banker, "_stashedCoins") != bankBefore)
                    throw new InvalidOperationException("Banker balance changed after NPC transfer preflight");
                bankWriteAttempted = true;
                GameAccess.Write<int>(banker, "_stashedCoins", bankAfter);
                if (GameAccess.Read<int>(banker, "_stashedCoins") != bankAfter)
                    throw new InvalidOperationException("Banker balance did not retain the NPC deposit");

                wallet.RemoveCurrency(CurrencyType.Coins, amount);
                int bankActual = GameAccess.Read<int>(banker, "_stashedCoins");
                int afterTotal = wallet.TotalCurrency;
                int afterNonCoinTotal;
                int[] afterNonCoins = SnapshotNonCoins(wallet, AfterNonCoinBalances, out afterNonCoinTotal);
                if (wallet.Coins != personalReserve || afterNonCoinTotal != nonCoinTotal ||
                    !BalancesMatch(nonCoinBalances, afterNonCoins) ||
                    (long)wallet.Coins + afterNonCoinTotal != afterTotal ||
                    (long)coins + bankBefore != (long)wallet.Coins + bankActual || bankActual != bankAfter)
                    throw new InvalidOperationException("NPC Wallet/Banker balances did not reconcile to the exact conserved transfer");
            }
            catch (Exception ex)
            {
                if (bankWriteAttempted) Restore(wallet, banker, coins, total, nonCoinBalances, bankBefore, bankAfter);
                Report("transfer-" + profession + "-" + ex.GetBaseException().GetType().FullName,
                    profession + " surplus transfer could not be confirmed; rollback was attempted: " + Describe(ex));
                return;
            }
            finally { BusyWallets.Remove(walletId); }

            try { AutoDeposit.RefreshNativeBankState(kingdom, bankAfter); }
            catch (Exception ex) { Report("refresh-" + ex.GetType().FullName, "NPC deposit was conserved, but native bank display refresh failed: " + Describe(ex)); }
            RuntimePerformanceDiagnostics.RecordEconomicTransaction();
            if (Plugin.LogSource != null && Time.unscaledTime >= _nextSuccessLog)
            {
                _nextSuccessLog = Time.unscaledTime + 15f;
                Plugin.LogSource.LogInfo("NPC Banking transferred " + amount + " coins from " + profession +
                    "; capacity=" + capacity + "; retained=" + personalReserve + "; bank=" + bankBefore + "->" + bankAfter +
                    "; other currencies unchanged; source=" + bankSource + ".");
            }
        }

        internal static void Reset()
        {
            BusyWallets.Clear();
            ReportedStates.Clear();
            WalletRegistry.Clear();
            PendingWalletQueue.Clear();
            PendingWalletIds.Clear();
            _nextReconcile = 0f;
            _nextSuccessLog = 0f;
            _contextKingdomId = int.MinValue;
            _contextIsland = -1;
            _contextSceneHandle = -1;
            BankBalanceResolver.Reset();
        }

        private static bool TryResolveEconomicProfession(Wallet wallet, out string profession)
        {
            profession = null;
            try
            {
                GameObject owner = wallet.gameObject;
                if (owner == null || owner.GetComponent<Player>() != null || owner.GetComponent<Knight>() != null ||
                    owner.GetComponent<Ninja>() != null || owner.GetComponent<Pikeman>() != null ||
                    owner.GetComponent<WarriorPeasant>() != null || owner.GetComponent<NpcShieldUser>() != null) return false;

                Farmer farmer = owner.GetComponent<Farmer>();
                Worker worker = owner.GetComponent<Worker>();
                Archer archer = owner.GetComponent<Archer>();
                int roleCount = (farmer == null ? 0 : 1) + (worker == null ? 0 : 1) + (archer == null ? 0 : 1);
                if (roleCount != 1) return false;
                if (farmer != null) { profession = "Farmer"; return true; }
                if (worker != null) { profession = "Worker"; return true; }
                if (archer == null || archer.isKnightSoldier || GameAccess.Read<Knight>(archer, "_knight") != null) return false;
                profession = "independent Archer";
                return true;
            }
            catch (Exception ex)
            {
                Report("role-" + ex.GetBaseException().GetType().FullName,
                    "NPC wallet owner was ambiguous; its coins were left untouched: " + Describe(ex));
                return false;
            }
        }

        private static bool IsPlayerWallet(Kingdom kingdom, Wallet wallet)
        {
            if (kingdom == null || wallet == null) return false;
            Player first = kingdom.playerOne;
            if (first != null && first.wallet == wallet) return true;
            Player second = kingdom.playerTwo;
            return second != null && second.wallet == wallet;
        }

        private static int[] SnapshotNonCoins(Wallet wallet, int[] balances, out int total)
        {
            if (balances == null || balances.Length != CurrencyTypes.Length)
                throw new InvalidOperationException("non-coin balance buffer does not match the native CurrencyType set");
            Array.Clear(balances, 0, balances.Length);
            total = 0;
            for (int i = 0; i < CurrencyTypes.Length; i++)
            {
                if (CurrencyTypes[i] == CurrencyType.Coins) continue;
                int value = wallet.GetCurrency(CurrencyTypes[i]);
                if (value < 0) throw new InvalidOperationException("negative non-coin Wallet balance for " + CurrencyTypes[i]);
                balances[i] = value;
                total = checked(total + value);
            }
            return balances;
        }

        private static bool BalancesMatch(int[] first, int[] second)
        {
            if (first == null || second == null || first.Length != second.Length) return false;
            for (int i = 0; i < first.Length; i++) if (first[i] != second[i]) return false;
            return true;
        }

        private static void Restore(Wallet wallet, Banker banker, int coins, int total, int[] nonCoins,
            int bankBefore, int bankAfter)
        {
            bool bankRestored = false;
            try
            {
                int liveBank = GameAccess.Read<int>(banker, "_stashedCoins");
                if (liveBank == bankAfter) GameAccess.Write<int>(banker, "_stashedCoins", bankBefore);
                bankRestored = GameAccess.Read<int>(banker, "_stashedCoins") == bankBefore;
                if (!bankRestored)
                    Report("rollback-bank-diverged", "Banker changed during NPC rollback; its balance was left untouched and the Wallet was not credited to avoid duplicating coins.");
            }
            catch (Exception ex)
            { Report("rollback-bank-" + ex.GetBaseException().GetType().FullName, "Could not confirm the NPC deposit Banker snapshot; the Wallet was not credited to avoid duplicating coins: " + Describe(ex)); }

            if (!bankRestored) return;
            try
            {
                if (wallet.Coins != coins) wallet.SetCurrency(CurrencyType.Coins, coins);
                for (int i = 0; i < CurrencyTypes.Length; i++)
                    if (CurrencyTypes[i] != CurrencyType.Coins && wallet.GetCurrency(CurrencyTypes[i]) != nonCoins[i])
                        wallet.SetCurrency(CurrencyTypes[i], nonCoins[i]);
                int afterOtherTotal;
                int[] afterNonCoins = SnapshotNonCoins(wallet, RollbackNonCoinBalances, out afterOtherTotal);
                if (wallet.Coins != coins || !BalancesMatch(nonCoins, afterNonCoins) || wallet.TotalCurrency != total)
                    Report("rollback-wallet-incomplete", "NPC Wallet rollback did not restore its exact currency snapshot.");
            }
            catch (Exception ex) { Report("rollback-wallet-" + ex.GetBaseException().GetType().FullName, "Could not restore the NPC Wallet snapshot: " + Describe(ex)); }
        }

        private static string Describe(Exception ex)
        { Exception cause = ex.GetBaseException(); return cause.GetType().Name + ": " + cause.Message; }

        private static void Report(string key, string message)
        {
            if (Plugin.LogSource == null || !ReportedStates.Add(key)) return;
            Plugin.LogSource.LogWarning("NPC Banking: " + message);
        }
    }
}
