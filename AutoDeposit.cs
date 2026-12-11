using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace BetterKingdom.Collectors
{
    [HarmonyPatch(typeof(Wallet), nameof(Wallet.SetCurrency), typeof(CurrencyType), typeof(int))]
    internal static class AutoDepositSetCurrencyPatch
    {
        [HarmonyPostfix]
        private static void AfterSetCurrency(Wallet __instance, CurrencyType currencyType)
        {
            if (currencyType == CurrencyType.Coins) AutoDeposit.TryTransferSurplus(__instance);
        }
    }

    [HarmonyPatch(typeof(Wallet), nameof(Wallet.FastSetCurrency), typeof(CurrencyType), typeof(int))]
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
        // CurrencyManager builds AllCurrencyTypes from the same enum.
        private static readonly CurrencyType[] CurrencyTypes = (CurrencyType[])Enum.GetValues(typeof(CurrencyType));
        private static int _suspensionDepth;
        private static float _nextSuccessLog;
        private static bool _quickWithdrawPending;
        private static bool _quickWithdrawWaitLogged;

        private enum QuickWithdrawResult
        {
            Blocked,
            Deferred,
            Completed
        }

        internal static int ActiveWalletCoinLimit
        {
            get { return AutoDepositRules.ResolveWalletCoinLimit(Plugin.TravelWalletMode != null && Plugin.TravelWalletMode.Value); }
        }

        internal static bool IsSuspended { get { return _suspensionDepth > 0; } }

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
            Managers managers = Managers.Inst;
            Kingdom kingdom = managers == null ? null : managers.kingdom;
            Game game = managers == null ? null : managers.game;
            if (kingdom == null || game == null || !game.InPlayableState || game.currentLand < 0) return;
            TryTransferPlayerWallet(kingdom, game, kingdom.playerOne);
            TryTransferPlayerWallet(kingdom, game, kingdom.playerTwo);
        }

        internal static bool TickInput()
        {
            bool walletStateChanged = false;
            if (Plugin.WalletModeToggle != null && Plugin.TravelWalletMode != null &&
                Plugin.WalletModeToggle.Value.IsDown())
            {
                Plugin.TravelWalletMode.Value = !Plugin.TravelWalletMode.Value;
                Plugin.SaveConfiguration();
                VillageHUDRenderer.InvalidateStatistics();
                int limit = ActiveWalletCoinLimit;
                Plugin.LogSource?.LogInfo("AutoDeposit wallet mode changed: " +
                    (Plugin.TravelWalletMode.Value ? "Travel" : "Normal") + " (" + limit + " coins). Mode saved to Better Kingdom config.");
                walletStateChanged = true;
                if (Plugin.EnableAutoDeposit != null && Plugin.EnableAutoDeposit.Value)
                {
                    try { Tick(); }
                    catch (Exception ex) { ReportException("wallet mode toggle reconciliation", ex); }
                }
            }

            if (Plugin.QuickWithdrawKey != null && Plugin.QuickWithdrawKey.Value.IsDown())
            {
                _quickWithdrawPending = true;
                _quickWithdrawWaitLogged = false;
                Plugin.LogSource?.LogInfo("Quick Withdraw input detected; configured shortcut=" +
                    Plugin.QuickWithdrawKey.Value + ".");
            }

            if (_quickWithdrawPending)
            {
                QuickWithdrawResult result = QuickWithdrawResult.Blocked;
                try { result = TryQuickWithdraw(); }
                catch (Exception ex) { ReportException("Quick Withdraw input", ex); }
                if (result == QuickWithdrawResult.Deferred)
                {
                    if (!_quickWithdrawWaitLogged)
                    {
                        Plugin.LogSource?.LogInfo("Quick Withdraw queued until the active native bank transaction finishes.");
                        _quickWithdrawWaitLogged = true;
                    }
                }
                else
                {
                    _quickWithdrawPending = false;
                    _quickWithdrawWaitLogged = false;
                    walletStateChanged = result == QuickWithdrawResult.Completed || walletStateChanged;
                }
            }
            return walletStateChanged;
        }

        private static QuickWithdrawResult TryQuickWithdraw()
        {
            if (IsSuspended || AutoBankerRuntime.IsNativePurchaseInProgress) return QuickWithdrawResult.Deferred;
            if (AutoBankerRuntime.HasUnresolvedPurchase)
            {
                LogQuickWithdrawBlock("AUTOBUY_TRANSACTION_UNRESOLVED",
                    "an earlier native purchase is not confirmed; the queued withdrawal was withheld.");
                return QuickWithdrawResult.Blocked;
            }
            if (!Managers.InstExists)
                return QuickWithdrawBlocked("NO_MANAGERS", "game managers are unavailable.");
            if (!NetworkBigBoss.HasWorldAuth)
                return QuickWithdrawBlocked("NO_WORLD_AUTHORITY", "this client does not own native world authority.");
            if (Wallet.InfiniteMoney)
                return QuickWithdrawBlocked("INFINITE_MONEY", "native infinite-money mode is active.");
            if (Menu.IsMenuShown || Time.timeScale <= 0f)
                return QuickWithdrawBlocked("GAME_PAUSED", "gameplay is paused or a menu is open.");

            Managers managers = Managers.Inst;
            Kingdom kingdom = managers == null ? null : managers.kingdom;
            Game game = managers == null ? null : managers.game;
            if (kingdom == null || game == null || !game.InPlayableState || game.currentLand < 0)
                return QuickWithdrawBlocked("WORLD_NOT_PLAYABLE", "the current game or island is not playable.");

            Player player;
            string playerResolution;
            if (!TryResolveUniqueLocalPlayer(kingdom, out player, out playerResolution))
                return QuickWithdrawBlocked("LOCAL_PLAYER_UNAVAILABLE", playerResolution);

            Wallet wallet = player.wallet;
            if (wallet == null) return QuickWithdrawBlocked("PLAYER_WALLET_MISSING", "the active local player has no Wallet component.");
            int walletId = wallet.GetInstanceID();
            if (walletId == 0) return QuickWithdrawBlocked("WALLET_ID_INVALID", "the active player Wallet has no valid Unity instance ID.");
            if (BusyWallets.Contains(walletId)) return QuickWithdrawResult.Deferred;

            using (Suspend())
            {
                if (!BusyWallets.Add(walletId)) return QuickWithdrawResult.Deferred;
                try
                {
                    int walletCoins = wallet.Coins;
                    int walletTotal = wallet.TotalCurrency;
                    int walletCapacity = wallet.TotalCapacity;
                    int nonCoinTotal;
                    int[] nonCoinBalances = SnapshotNonCoinBalances(wallet, out nonCoinTotal);
                    if (walletCoins < 0 || walletTotal < 0 || walletCapacity <= 0 ||
                        (long)walletCoins + nonCoinTotal != walletTotal || walletTotal > walletCapacity)
                        return QuickWithdrawBlocked("WALLET_SNAPSHOT_INVALID",
                            "wallet coins, aggregate currency total, or technical capacity are inconsistent.");

                    int coinLimit = ActiveWalletCoinLimit;
                    if (walletCoins >= coinLimit)
                        return QuickWithdrawBlocked("LIMIT_ALREADY_REACHED", "wallet coins=" + walletCoins + "; active limit=" + coinLimit + ".");
                    if (walletTotal >= walletCapacity)
                        return QuickWithdrawBlocked("WALLET_CAPACITY_FULL", "wallet total=" + walletTotal + "; technical capacity=" + walletCapacity + ".");

                    Banker banker;
                    int bankBefore;
                    string source, reason;
                    if (!BankBalanceResolver.TryResolveLiveBanker(kingdom, game, game.currentLand,
                        out banker, out bankBefore, out source, out reason) || banker == null || bankBefore < 0)
                        return QuickWithdrawBlocked("BANK_UNAVAILABLE", "live Banker resolution failed: " + reason + ".");
                    if (bankBefore == 0)
                        return QuickWithdrawBlocked("BANK_EMPTY", "the live Banker has no coins to withdraw.");

                    int amount, bankAfter;
                    if (!AutoDepositRules.TryPlanWithdrawal(walletCoins, nonCoinTotal, walletTotal,
                        walletCapacity, bankBefore, coinLimit, out amount, out bankAfter))
                        return QuickWithdrawBlocked("WITHDRAWAL_PLAN_REJECTED",
                            "no safe amount fits; walletCoins=" + walletCoins + ", otherCurrencies=" + nonCoinTotal +
                            ", walletTotal=" + walletTotal + ", capacity=" + walletCapacity +
                            ", bank=" + bankBefore + ", activeLimit=" + coinLimit + ".");

                    if (!player.hasLocalAuthority || !NetworkBigBoss.HasWorldAuth || Wallet.InfiniteMoney ||
                        wallet.Coins != walletCoins || wallet.TotalCurrency != walletTotal ||
                        wallet.TotalCapacity != walletCapacity || !NonCoinBalancesMatch(wallet, nonCoinBalances) ||
                        GameAccess.Read<int>(banker, "_stashedCoins") != bankBefore)
                        return QuickWithdrawBlocked("PREFLIGHT_STATE_CHANGED",
                            "authority, wallet currencies/capacity, or live Banker balance changed during preflight.");

                    bool bankWriteAttempted = false;
                    try
                    {
                        bankWriteAttempted = true;
                        GameAccess.Write<int>(banker, "_stashedCoins", bankAfter);
                        if (GameAccess.Read<int>(banker, "_stashedCoins") != bankAfter)
                            throw new InvalidOperationException("native Banker did not retain the withdrawal debit");

                        wallet.AddCurrency(CurrencyType.Coins, amount);
                        int coinsAfter = wallet.Coins;
                        int totalAfter = wallet.TotalCurrency;
                        int bankActual = GameAccess.Read<int>(banker, "_stashedCoins");
                        int nonCoinAfter;
                        SnapshotNonCoinBalances(wallet, out nonCoinAfter);
                        if (!NonCoinBalancesMatch(wallet, nonCoinBalances) ||
                            !AutoDepositRules.IsExactConservedWithdrawal(walletCoins, nonCoinTotal, walletTotal,
                                walletCapacity, bankBefore, coinsAfter, nonCoinAfter, totalAfter,
                                wallet.TotalCapacity, bankActual, amount, coinLimit))
                            throw new InvalidOperationException("post-withdrawal native Wallet/Banker balances did not match the exact conserved plan");
                    }
                    catch (Exception ex)
                    {
                        bool rollbackComplete = RestoreQuickWithdrawSnapshot(wallet, banker, kingdom, walletCoins, nonCoinBalances,
                            walletTotal, bankBefore, bankAfter, bankWriteAttempted);
                        ReportException("Quick Withdraw transaction (rollback " + (rollbackComplete ? "complete" : "incomplete") + ")", ex);
                        return QuickWithdrawResult.Blocked;
                    }

                    try { RefreshNativeBankState(kingdom, bankAfter); }
                    catch (Exception ex) { ReportException("Quick Withdraw Banker display/stat refresh", ex); }
                    VillageHUDRenderer.InvalidateStatistics();
                    RuntimePerformanceDiagnostics.RecordEconomicTransaction();
                    Plugin.LogSource?.LogInfo("Quick Withdraw transferred " + amount + " coins; wallet=" +
                        walletCoins + "->" + (walletCoins + amount) + "; bank=" + bankBefore + "->" +
                        bankAfter + "; activeLimit=" + coinLimit + "; gems and other currencies unchanged; source=" + source + ".");
                    return QuickWithdrawResult.Completed;
                }
                catch (Exception ex)
                {
                    ReportException("Quick Withdraw preflight", ex);
                    return QuickWithdrawResult.Blocked;
                }
                finally { BusyWallets.Remove(walletId); }
            }
        }

        private static QuickWithdrawResult QuickWithdrawBlocked(string code, string message)
        {
            LogQuickWithdrawBlock(code, message);
            return QuickWithdrawResult.Blocked;
        }

        private static void LogQuickWithdrawBlock(string code, string message)
        {
            Plugin.LogSource?.LogWarning("Quick Withdraw blocked [" + code + "]: " + message);
        }

        private static bool TryResolveUniqueLocalPlayer(Kingdom kingdom, out Player player, out string reason)
        {
            player = null;
            reason = "Kingdom is unavailable.";
            if (kingdom == null) return false;
            Player first = kingdom.playerOne;
            Player second = kingdom.playerTwo;
            bool firstActive, firstAuthority, secondActive, secondAuthority;
            bool firstLocal = IsActiveLocalPlayer(first, out firstActive, out firstAuthority);
            bool secondLocal = IsActiveLocalPlayer(second, out secondActive, out secondAuthority);
            reason = "P1(active=" + firstActive + ", localAuthority=" + firstAuthority + "), P2(active=" +
                secondActive + ", localAuthority=" + secondAuthority + "); expected one active local player.";
            if (firstLocal == secondLocal) return false;
            player = firstLocal ? first : second;
            return player != null;
        }

        private static bool IsActiveLocalPlayer(Player player, out bool active, out bool localAuthority)
        {
            active = false;
            localAuthority = false;
            if (player == null) return false;
            localAuthority = player.hasLocalAuthority;
            GameObject gameObject = player.gameObject;
            active = player.isActiveAndEnabled && gameObject != null && gameObject.activeInHierarchy;
            return active && localAuthority;
        }

        private static bool RestoreQuickWithdrawSnapshot(Wallet wallet, Banker banker, Kingdom kingdom,
            int coins, int[] nonCoinBalances, int total, int bank, int expectedBankAfter, bool bankWriteAttempted)
        {
            bool bankRestored = !bankWriteAttempted;
            try
            {
                if (bankWriteAttempted)
                {
                    int currentBank = GameAccess.Read<int>(banker, "_stashedCoins");
                    if (currentBank == bank) bankRestored = true;
                    else if (currentBank == expectedBankAfter)
                    {
                        GameAccess.Write<int>(banker, "_stashedCoins", bank);
                        bankRestored = GameAccess.Read<int>(banker, "_stashedCoins") == bank;
                    }
                }
            }
            catch (Exception ex) { ReportException("Quick Withdraw Banker rollback", ex); }

            bool walletRestored = false;
            try
            {
                if (wallet != null)
                {
                    if (wallet.Coins != coins) wallet.SetCurrency(CurrencyType.Coins, coins);
                    for (int i = 0; i < CurrencyTypes.Length; i++)
                    {
                        CurrencyType type = CurrencyTypes[i];
                        if (type == CurrencyType.Coins || wallet.GetCurrency(type) == nonCoinBalances[i]) continue;
                        wallet.SetCurrency(type, nonCoinBalances[i]);
                    }
                    int nonCoinTotal;
                    SnapshotNonCoinBalances(wallet, out nonCoinTotal);
                    walletRestored = wallet.Coins == coins && nonCoinTotal >= 0 && wallet.TotalCurrency == total &&
                        NonCoinBalancesMatch(wallet, nonCoinBalances);
                    if (!walletRestored)
                        ReportFailure("quick-withdraw-wallet-rollback-incomplete",
                            "Quick Withdraw rollback did not restore the exact native Wallet currency snapshot.");
                }
            }
            catch (Exception ex) { ReportException("Quick Withdraw Wallet rollback", ex); }

            if (!bankRestored)
                ReportFailure("quick-withdraw-bank-rollback-incomplete",
                    "Quick Withdraw could not safely restore the exact native Banker snapshot.");
            else if (bankWriteAttempted)
            {
                try { RefreshNativeBankState(kingdom, bank); }
                catch (Exception ex) { ReportException("Quick Withdraw rollback Banker display/stat refresh", ex); }
            }
            return bankRestored && walletRestored;
        }

        private static void TryTransferPlayerWallet(Kingdom kingdom, Game game, Player player)
        {
            if (player == null) return;
            try { TryTransferWallet(kingdom, game, player, player.wallet); }
            catch (Exception ex) { ReportException("periodic wallet evaluation", ex); }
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
                if (kingdom == null || game == null || !game.InPlayableState || game.currentLand < 0) return;
                Player player = FindPlayerWithWallet(kingdom, wallet);
                if (player != null) TryTransferWallet(kingdom, game, player, wallet);
            }
            catch (Exception ex) { ReportException("native Wallet update", ex); }
        }

        internal static void Reset()
        {
            BusyWallets.Clear();
            ReportedFailures.Clear();
            _suspensionDepth = 0;
            _nextSuccessLog = 0f;
            _quickWithdrawPending = false;
            _quickWithdrawWaitLogged = false;
        }

        private static void TryTransferWallet(Kingdom kingdom, Game game, Player player, Wallet wallet)
        {
            if (player == null || wallet == null) return;
            int walletId = wallet.GetInstanceID();
            if (walletId == 0 || BusyWallets.Contains(walletId)) return;

            int coins = wallet.Coins;
            int coinLimit = ActiveWalletCoinLimit;
            if (coins <= coinLimit) return;
            bool worldAuthority = NetworkBigBoss.HasWorldAuth;
            bool localAuthority = player.hasLocalAuthority;
            if (!worldAuthority || !localAuthority)
            {
                ReportFailure("authority-" + worldAuthority + "-" + localAuthority,
                    "surplus detected but authority check failed: world=" + worldAuthority + ", local player=" + localAuthority + ".");
                return;
            }
            if (Wallet.InfiniteMoney)
            {
                ReportFailure("infinite-money", "surplus detected but Wallet.InfiniteMoney is active.");
                return;
            }
            int gems = wallet.Gems;
            int total = wallet.TotalCurrency;
            int nonCoinTotal;
            int[] nonCoinBalances = SnapshotNonCoinBalances(wallet, out nonCoinTotal);
            int bankBefore;
            Banker banker;
            string source, reason;
            if (!BankBalanceResolver.TryResolveLiveBanker(kingdom, game, game.currentLand,
                out banker, out bankBefore, out source, out reason) || banker == null)
            {
                ReportFailure("bank-unavailable-" + reason, "surplus detected but no live Banker could be resolved: " + reason + ".");
                return;
            }

            int amount, bankAfter;
            if (!AutoDepositRules.TryPlan(coins, nonCoinTotal, total, bankBefore, true, true,
                _suspensionDepth > 0, coinLimit, out amount, out bankAfter) || amount <= 0)
            {
                string details = "coins=" + coins + ", non-coin total=" + nonCoinTotal +
                    ", wallet total=" + total + ", bank=" + bankBefore + ".";
                if ((long)coins + nonCoinTotal != total)
                    ReportFailure("wallet-total-mismatch", "native wallet total does not match the currency balances: " + details);
                else if ((long)bankBefore + coins - coinLimit > int.MaxValue)
                    ReportFailure("bank-overflow", "surplus would overflow the live Banker balance: " + details);
                else
                    ReportFailure("plan-rejected", "transfer preflight could not produce a positive deposit: " + details);
                return;
            }

            BusyWallets.Add(walletId);
            bool bankWriteAttempted = false;
            try
            {
                if (GameAccess.Read<int>(banker, "_stashedCoins") != bankBefore)
                {
                    ReportFailure("bank-changed", "live Banker balance changed after preflight. Deposit deferred.");
                    return;
                }
                bankWriteAttempted = true;
                GameAccess.Write<int>(banker, "_stashedCoins", bankAfter);
                if (GameAccess.Read<int>(banker, "_stashedCoins") != bankAfter)
                    throw new InvalidOperationException("native Banker balance did not retain the deposit");

                wallet.RemoveCurrency(CurrencyType.Coins, amount);
                int bankActual = GameAccess.Read<int>(banker, "_stashedCoins");
                if (!NonCoinBalancesMatch(wallet, nonCoinBalances) ||
                    !AutoDepositRules.IsExactConservedTransfer(coins, nonCoinTotal, total, bankBefore,
                    wallet.Coins, nonCoinTotal, wallet.TotalCurrency, bankActual, amount) ||
                    wallet.Coins != coinLimit)
                    throw new InvalidOperationException("post-deposit Wallet/Banker balances did not match the exact transfer");
            }
            catch (Exception ex)
            {
                if (bankWriteAttempted) RestoreBalances(wallet, banker, coins, nonCoinBalances, total, bankBefore);
                ReportException("transfer (balance rollback attempted if a write was issued)", ex);
                return;
            }
            finally { BusyWallets.Remove(walletId); }

            try { RefreshNativeBankState(kingdom, bankAfter); }
            catch (Exception ex) { ReportException("native Banker display/stat refresh after a completed deposit", ex); }
            RuntimePerformanceDiagnostics.RecordEconomicTransaction();

            if (Plugin.LogSource != null && Time.unscaledTime >= _nextSuccessLog)
            {
                _nextSuccessLog = Time.unscaledTime + 15f;
                Plugin.LogSource.LogInfo("AutoDeposit transferred " + amount + " coins; wallet=" + coins + "->" +
                    coinLimit + "; bank=" + bankBefore + "->" + bankAfter +
                    "; gems=" + gems + " unchanged; source=" + source + ".");
            }
        }

        internal static void ReportInitialization(bool periodicRuntimeAttached, string harmonyId)
        {
            try
            {
                bool setCurrency = HasWalletPostfix(nameof(Wallet.SetCurrency), harmonyId);
                bool fastSetCurrency = HasWalletPostfix(nameof(Wallet.FastSetCurrency), harmonyId);
                string message = "AutoDeposit initialized: periodic runtime=" + periodicRuntimeAttached +
                    ", Wallet.SetCurrency postfix=" + setCurrency +
                    ", Wallet.FastSetCurrency postfix=" + fastSetCurrency +
                    ", active threshold=" + ActiveWalletCoinLimit + " (normal=" + AutoDepositRules.DefaultWalletCoinLimit +
                    ", travel=" + AutoDepositRules.TravelWalletCoinLimit + ").";
                if (periodicRuntimeAttached && setCurrency && fastSetCurrency) Plugin.LogSource.LogInfo(message);
                else Plugin.LogSource.LogWarning(message);
            }
            catch (Exception ex) { ReportException("checking the AutoDeposit Harmony hooks", ex); }
        }

        private static bool HasWalletPostfix(string name, string harmonyId)
        {
            var target = AccessTools.Method(typeof(Wallet), name, new[] { typeof(CurrencyType), typeof(int) });
            var patches = target == null ? null : Harmony.GetPatchInfo(target);
            if (patches == null) return false;
            foreach (Patch patch in patches.Postfixes)
                if (patch.owner == harmonyId) return true;
            return false;
        }

        private static int[] SnapshotNonCoinBalances(Wallet wallet, out int total)
        {
            var balances = new int[CurrencyTypes.Length];
            total = 0;
            for (int i = 0; i < CurrencyTypes.Length; i++)
            {
                CurrencyType type = CurrencyTypes[i];
                if (type == CurrencyType.Coins) continue;
                int balance = wallet.GetCurrency(type);
                if (balance < 0) throw new InvalidOperationException("negative native wallet balance for " + type);
                balances[i] = balance;
                total = checked(total + balance);
            }
            return balances;
        }

        private static bool NonCoinBalancesMatch(Wallet wallet, int[] balances)
        {
            for (int i = 0; i < CurrencyTypes.Length; i++)
                if (CurrencyTypes[i] != CurrencyType.Coins && wallet.GetCurrency(CurrencyTypes[i]) != balances[i]) return false;
            return true;
        }

        private static void RestoreBalances(Wallet wallet, Banker banker, int coins, int[] nonCoinBalances, int total, int bank)
        {
            try { GameAccess.Write<int>(banker, "_stashedCoins", bank); }
            catch (Exception ex) { ReportException("Banker rollback", ex); }
            try { if (wallet.Coins != coins) wallet.SetCurrency(CurrencyType.Coins, coins); }
            catch (Exception ex) { ReportException("Wallet rollback", ex); }
            try
            {
                if (wallet.Coins != coins || !NonCoinBalancesMatch(wallet, nonCoinBalances) || wallet.TotalCurrency != total ||
                    GameAccess.Read<int>(banker, "_stashedCoins") != bank)
                    ReportFailure("rollback-incomplete", "automatic deposit rollback could not restore the exact native Wallet/Banker snapshot");
            }
            catch (Exception ex) { ReportException("rollback verification", ex); }
        }

        internal static void RefreshNativeBankState(Kingdom kingdom, int balance)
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

        internal static void ReportException(string stage, Exception exception)
        {
            Exception cause = exception.GetBaseException();
            ReportFailure(stage + "-" + cause.GetType().FullName, stage + " failed: " + cause);
        }
    }
}
