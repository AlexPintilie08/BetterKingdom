using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace BetterKingdom.Collectors
{
    [HarmonyPatch(typeof(Wallet), nameof(Wallet.SetCurrency), typeof(CurrencyType), typeof(int))]
    internal static class NpcBankingSetCurrencyPatch
    {
        [HarmonyPostfix]
        private static void AfterSetCurrency(Wallet __instance, CurrencyType currencyType)
        { if (currencyType == CurrencyType.Coins) NpcBanking.TryTransferFromWallet(__instance); }
    }

    [HarmonyPatch(typeof(Wallet), nameof(Wallet.FastSetCurrency), typeof(CurrencyType), typeof(int))]
    internal static class NpcBankingFastSetCurrencyPatch
    {
        [HarmonyPostfix]
        private static void AfterFastSetCurrency(Wallet __instance, CurrencyType currencyType)
        { if (currencyType == CurrencyType.Coins) NpcBanking.TryTransferFromWallet(__instance); }
    }

    /// <summary>Moves only confirmed economic coin surplus from native NPC wallets to the live Banker.</summary>
    internal static class NpcBanking
    {
        private const float ReconcileIntervalSeconds = 1f;
        private static readonly CurrencyType[] CurrencyTypes = (CurrencyType[])Enum.GetValues(typeof(CurrencyType));
        private static readonly HashSet<int> BusyWallets = new HashSet<int>();
        private static readonly HashSet<string> ReportedStates = new HashSet<string>(StringComparer.Ordinal);
        private static float _nextReconcile;
        private static float _nextSuccessLog;

        internal static void Tick()
        {
            if (Time.unscaledTime < _nextReconcile) return;
            _nextReconcile = Time.unscaledTime + ReconcileIntervalSeconds;
            if (!Managers.InstExists || !NetworkBigBoss.HasWorldAuth || Managers.IsP2Active ||
                Menu.IsMenuShown || Time.timeScale <= 0f || AutoDeposit.IsSuspended) return;

            try
            {
                var wallets = UnityObjectScanCache.FindObjects<Wallet>(PerformanceSubsystem.AutoBanker);
                if (wallets == null) throw new InvalidOperationException("Unity returned no Wallet collection");
                for (int i = 0; i < wallets.Length; i++)
                {
                    Wallet wallet = wallets[i] == null ? null : wallets[i].TryCast<Wallet>();
                    if (wallet == null || wallet.gameObject == null || !wallet.isActiveAndEnabled ||
                        !wallet.gameObject.activeInHierarchy) continue;
                    TryTransferFromWallet(wallet);
                }
            }
            catch (Exception ex) { Report("reconcile-" + ex.GetType().FullName, "NPC wallet reconciliation skipped: " + Describe(ex)); }
        }

        internal static void TryTransferFromWallet(Wallet wallet)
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
            string profession;
            if (!TryResolveEconomicProfession(wallet, out profession)) return;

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
                nonCoinBalances = SnapshotNonCoins(wallet, out nonCoinTotal);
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
                int[] afterNonCoins = SnapshotNonCoins(wallet, out afterNonCoinTotal);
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
            _nextReconcile = 0f;
            _nextSuccessLog = 0f;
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

        private static int[] SnapshotNonCoins(Wallet wallet, out int total)
        {
            int[] balances = new int[CurrencyTypes.Length];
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
                int[] afterNonCoins = SnapshotNonCoins(wallet, out afterOtherTotal);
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
