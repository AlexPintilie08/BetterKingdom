using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace BetterKingdom.Collectors
{
    [HarmonyPatch(typeof(Wallet), nameof(Wallet.SetCurrency))]
    internal static class AutoDepositSetCurrencyPatch
    {
        [HarmonyPostfix]
        private static void AfterSetCurrency(Wallet __instance, CurrencyType currencyType)
        {
            if (currencyType == CurrencyType.Coins) AutoDeposit.TryTransferSurplus(__instance);
        }
    }

    [HarmonyPatch(typeof(Wallet), nameof(Wallet.FastSetCurrency))]
    internal static class AutoDepositFastSetCurrencyPatch
    {
        [HarmonyPostfix]
        private static void AfterFastSetCurrency(Wallet __instance, CurrencyType currencyType)
        {
            if (currencyType == CurrencyType.Coins) AutoDeposit.TryTransferSurplus(__instance);
        }
    }

    internal static class AutoDeposit
    {
        private static readonly HashSet<int> BusyWallets = new HashSet<int>();
        private static readonly HashSet<string> ReportedFailures = new HashSet<string>(StringComparer.Ordinal);
        private static int _suspensionDepth;

        private sealed class SuspensionLease : IDisposable
        {
            private bool _disposed;
            public void Dispose()
            {
                if (_disposed) return;
                _disposed = true;
                if (_suspensionDepth > 0) _suspensionDepth--;
            }
        }

        internal static IDisposable Suspend()
        {
            _suspensionDepth++;
            return new SuspensionLease();
        }

        internal static void Tick()
        {
            if (Plugin.EnableAutoDeposit == null || !Plugin.EnableAutoDeposit.Value ||
                _suspensionDepth > 0 || !Managers.InstExists) return;
            try
            {
                Managers managers = Managers.Inst;
                Kingdom kingdom = managers == null ? null : managers.kingdom;
                Game game = managers == null ? null : managers.game;
                if (kingdom == null || game == null || !game.InPlayableState || game.currentLand < 0 ||
                    !NetworkBigBoss.HasWorldAuth) return;
                TryTransferWallet(kingdom, game, kingdom.playerOne, kingdom.playerOne == null ? null : kingdom.playerOne.wallet);
                TryTransferWallet(kingdom, game, kingdom.playerTwo, kingdom.playerTwo == null ? null : kingdom.playerTwo.wallet);
            }
            catch (Exception ex) { ReportFailure("runtime-" + ex.GetType().FullName, "automatic deposit evaluation skipped: " + ex.GetType().Name); }
        }

        internal static void TryTransferSurplus(Wallet wallet)
        {
            if (wallet == null || Plugin.EnableAutoDeposit == null || !Plugin.EnableAutoDeposit.Value ||
                _suspensionDepth > 0 || !Managers.InstExists) return;
            try
            {
                Managers managers = Managers.Inst;
                Kingdom kingdom = managers == null ? null : managers.kingdom;
                Game game = managers == null ? null : managers.game;
                if (kingdom == null || game == null || !game.InPlayableState || game.currentLand < 0 ||
                    !NetworkBigBoss.HasWorldAuth) return;
                Player player = FindPlayerWithWallet(kingdom, wallet);
                if (player != null) TryTransferWallet(kingdom, game, player, wallet);
            }
            catch (Exception ex) { ReportFailure("wallet-event-" + ex.GetType().FullName, "automatic deposit deferred after a native Wallet update: " + ex.GetType().Name); }
        }

        internal static void Reset()
        {
            BusyWallets.Clear();
            ReportedFailures.Clear();
            _suspensionDepth = 0;
        }

        private static void TryTransferWallet(Kingdom kingdom, Game game, Player player, Wallet wallet)
        {
            if (player == null || !player.hasLocalAuthority || wallet == null || Wallet.InfiniteMoney) return;
            int walletId = wallet.GetInstanceID();
            if (walletId == 0 || BusyWallets.Contains(walletId)) return;

            int coins = wallet.Coins;
            if (coins <= AutoDepositRules.DefaultWalletCoinLimit) return;
            int gems = wallet.Gems;
            int total = wallet.TotalCurrency;
            int bankBefore;
            Banker banker;
            string source, reason;
            if (!BankBalanceResolver.TryResolveLiveBanker(kingdom, game, game.currentLand,
                out banker, out bankBefore, out source, out reason) || banker == null)
                return;

            int amount, bankAfter;
            if (!AutoDepositRules.TryPlan(coins, gems, total, bankBefore, true, true,
                _suspensionDepth > 0, AutoDepositRules.DefaultWalletCoinLimit, out amount, out bankAfter) || amount <= 0)
                return;

            BusyWallets.Add(walletId);
            bool bankWriteAttempted = false;
            try
            {
                if (GameAccess.Read<int>(banker, "_stashedCoins") != bankBefore) return;
                bankWriteAttempted = true;
                GameAccess.Write<int>(banker, "_stashedCoins", bankAfter);
                if (GameAccess.Read<int>(banker, "_stashedCoins") != bankAfter)
                    throw new InvalidOperationException("native Banker balance did not retain the deposit");

                wallet.RemoveCurrency(CurrencyType.Coins, amount);
                int bankActual = GameAccess.Read<int>(banker, "_stashedCoins");
                if (!AutoDepositRules.IsExactConservedTransfer(coins, gems, total, bankBefore,
                    wallet.Coins, wallet.Gems, wallet.TotalCurrency, bankActual, amount) ||
                    wallet.Coins != AutoDepositRules.DefaultWalletCoinLimit)
                    throw new InvalidOperationException("post-deposit Wallet/Banker balances did not match the exact transfer");

                try { RefreshNativeBankState(kingdom, bankAfter); }
                catch (Exception ex)
                { ReportFailure("bank-refresh-" + ex.GetType().FullName, "deposit completed, but a native Banker display/stat refresh failed: " + ex.GetType().Name); }

                if (Plugin.LogSource != null)
                    Plugin.LogSource.LogInfo("AutoDeposit transferred " + amount + " coins; wallet=" + coins + "->" + wallet.Coins +
                        "; bank=" + bankBefore + "->" + bankAfter + "; gems=" + gems + " unchanged; source=" + source + ".");
            }
            catch (Exception ex)
            {
                if (bankWriteAttempted) RestoreBalances(wallet, banker, coins, gems, total, bankBefore);
                ReportFailure("transaction-" + ex.GetType().FullName, "automatic deposit was rolled back where possible: " + ex.GetType().Name);
            }
            finally { BusyWallets.Remove(walletId); }
        }

        private static void RestoreBalances(Wallet wallet, Banker banker, int coins, int gems, int total, int bank)
        {
            try { GameAccess.Write<int>(banker, "_stashedCoins", bank); }
            catch { }
            try { wallet.SetCurrency(CurrencyType.Coins, coins); }
            catch { }
            try
            {
                if (wallet.Coins != coins || wallet.Gems != gems || wallet.TotalCurrency != total ||
                    GameAccess.Read<int>(banker, "_stashedCoins") != bank)
                    ReportFailure("rollback-incomplete", "automatic deposit rollback could not restore the exact native Wallet/Banker snapshot");
            }
            catch (Exception ex) { ReportFailure("rollback-verify-" + ex.GetType().FullName, "automatic deposit rollback verification failed: " + ex.GetType().Name); }
        }

        private static void RefreshNativeBankState(Kingdom kingdom, int balance)
        {
            Managers managers = Managers.Inst;
            Castle castle = kingdom == null ? null : kingdom.castle;
            if (castle != null) castle.SetStash(balance);

            Stats stats = managers == null ? null : managers.stats;
            if (stats == null) return;
            stats.SetMax(Stat.BiggestStash, balance);
            Director director = managers.director;
            // Mirrors Banker.DropOff's version-specific update of the winter-stash statistic.
            if (director != null && director.CurrentSeason == (Season)2)
                stats.SetMax(Stat.BiggestWinterStash, balance);
            stats.SetStat(Stat.CoinsInBank, balance, false);
        }

        private static Player FindPlayerWithWallet(Kingdom kingdom, Wallet wallet)
        {
            if (kingdom == null || wallet == null) return null;
            Player first = kingdom.playerOne;
            if (first != null && first.wallet == wallet) return first;
            Player second = kingdom.playerTwo;
            if (second != null && second.wallet == wallet) return second;
            return null;
        }

        private static void ReportFailure(string key, string message)
        {
            if (Plugin.LogSource == null || !ReportedFailures.Add(key)) return;
            Plugin.LogSource.LogWarning("AutoDeposit: " + message);
        }
    }
}
