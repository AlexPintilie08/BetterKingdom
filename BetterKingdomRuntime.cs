using System;
using Il2CppInterop.Runtime.Attributes;
using UnityEngine;

namespace BetterKingdom.Collectors
{
    /// <summary>Low-frequency driver for non-Collector Better Kingdom systems.</summary>
    public sealed class BetterKingdomRuntime : MonoBehaviour
    {
        private const float HudPollInterval = 0.1f;
        private const float KingdomTickInterval = 0.5f;
        private float _nextDayClockPoll;
        private float _nextHudPoll;
        private float _nextKingdomTick;
        private float _nextWarning;
        private int _kingdomId;
        private int _island = -1;
        private bool _hudWasEnabled;
        private bool _dayClockWasRequested;

#if !BETTERKINGDOM_MACOS
        public BetterKingdomRuntime(IntPtr ptr) : base(ptr) { }
#endif

        private void Update()
        {
            try { FastTimeController.Tick(); }
            catch (Exception ex) { WarnThrottled("Fast Time input/state handling skipped: " + ex.GetType().Name + "."); }
            bool walletHudRefreshNeeded = false;
            try { walletHudRefreshNeeded = AutoDeposit.TickInput(); }
            catch (Exception ex) { WarnThrottled("Wallet mode hotkey handling skipped: " + ex.GetType().Name + "."); }
            try { RuntimePerformanceDiagnostics.TickInput(); }
            catch (Exception ex) { WarnThrottled("Performance overlay input handling skipped: " + ex.GetType().Name + "."); }
            float deltaTime = Time.unscaledDeltaTime;
            float now = Time.unscaledTime;
            RuntimePerformanceDiagnostics.SampleFrame(deltaTime);
            using (RuntimePerformanceDiagnostics.Measure(PerformanceSubsystem.RuntimeDriver))
            {
                bool dayClockRequested = Plugin.DiagnosticsRunDayClock &&
                    Plugin.EnableIntegratedDayClock != null && Plugin.EnableIntegratedDayClock.Value;
                if (dayClockRequested)
                {
                    _dayClockWasRequested = true;
                    if (now >= _nextDayClockPoll)
                    {
                        _nextDayClockPoll = now + DayClockRules.DriverPollIntervalSeconds;
                        DayClockRenderer.Tick();
                    }
                }
                else
                {
                    if (_dayClockWasRequested) DayClockRenderer.Tick();
                    _dayClockWasRequested = false;
                    _nextDayClockPoll = 0f;
                }
                if (walletHudRefreshNeeded) _nextHudPoll = 0f;
                TickHud();
                try { NpcBanking.Tick(); }
                catch (Exception ex) { WarnThrottled("NPC banking reconciliation skipped: " + ex.GetType().Name + "."); }
                if (now < _nextKingdomTick) return;
                _nextKingdomTick = now + KingdomTickInterval;
                try { TickKingdom(); }
                catch (Exception ex) { WarnThrottled("Kingdom runtime tick skipped: " + ex.GetType().Name + "."); }
                IndependentArcherWallCorrection.TickCompactFormation();
            }
        }

        [HideFromIl2Cpp]
        private void TickHud()
        {
            bool enabled = Plugin.DiagnosticsRunVillageHUD && Plugin.EnableHUD != null && Plugin.EnableHUD.Value &&
                Plugin.VillageHudVisible != null && Plugin.VillageHudVisible.Value;
            if (!enabled)
            {
                if (_hudWasEnabled) VillageHUDRenderer.SuspendForDiagnostics();
                _hudWasEnabled = false;
                return;
            }

            if (Time.unscaledTime < _nextHudPoll) return;
            _nextHudPoll = Time.unscaledTime + HudPollInterval;
            _hudWasEnabled = true;
            Kingdom kingdom = null;
            Game game = null;
            int island = -1;
            try
            {
                if (Managers.InstExists)
                {
                    Managers managers = Managers.Inst;
                    kingdom = managers == null ? null : managers.kingdom;
                    game = managers == null ? null : managers.game;
                    if (game != null) island = game.currentLand;
                }
            }
            catch (Exception ex) { WarnThrottled("VillageHUD manager lookup skipped: " + ex.GetType().Name + "."); }

            try { VillageHUDRenderer.Tick(kingdom, game, island); }
            catch (Exception ex) { WarnThrottled("VillageHUD sampling skipped: " + ex.GetType().Name + "."); }
        }

        [HideFromIl2Cpp]
        private void TickKingdom()
        {
            if (!Managers.InstExists)
            {
                ResetWorldCaches();
                return;
            }

            Managers managers = Managers.Inst;
            Kingdom kingdom = managers == null ? null : managers.kingdom;
            Game game = managers == null ? null : managers.game;
            if (kingdom == null || game == null || !game.InPlayableState || game.currentLand < 0)
            {
                ResetWorldCaches();
                return;
            }
            LargerCampsIntegration.ApplyToKingdom(kingdom);
            if (Menu.IsMenuShown || Time.timeScale <= 0f) return;

            int kingdomId = kingdom.GetInstanceID();
            int island = game.currentLand;
            if (kingdomId == 0)
            {
                ResetWorldCaches();
                return;
            }

            if (_kingdomId != kingdomId || _island != island)
            {
                NativeShopRegistry.Reset();
                NativeArcherMembershipRegistry.Reset();
                WorkerDistribution.Reset();
                SmartWorkerJobPlanner.Reset();
                SmartArcherTargeting.Reset();
                IndependentArcherWallCorrection.Reset();
                WallDestructionHistory.Reset();
                _kingdomId = kingdomId;
                _island = island;
            }

            if (Plugin.DiagnosticsRunWallIntegrity)
            {
                try { WallDestructionHistory.Tick(); }
                catch (Exception ex) { WarnThrottled("Wall history update skipped: " + ex.GetType().Name + "."); }
            }
            if (Plugin.DiagnosticsRunEnhancedStatues && Plugin.EnableEnhancedStatues != null && Plugin.EnableEnhancedStatues.Value)
            {
                try { StatueEnhancements.Tick(kingdom); }
                catch (Exception ex) { WarnThrottled("Statue reconciliation skipped: " + ex.GetType().Name + "."); }
            }
            if (Plugin.EnableSmartWorkerJobDispatch != null && Plugin.EnableSmartWorkerJobDispatch.Value)
                SmartWorkerJobPlanner.Tick(kingdom, game);
            WorkerDistribution.Tick(kingdom, game);
        }

        [HideFromIl2Cpp]
        private void ResetWorldCaches()
        {
            if (_kingdomId == 0 && _island < 0) return;
            _kingdomId = 0;
            _island = -1;
            NativeShopRegistry.Reset();
            NativeArcherMembershipRegistry.Reset();
            WorkerDistribution.Reset();
            SmartWorkerJobPlanner.Reset();
            SmartArcherTargeting.Reset();
            IndependentArcherWallCorrection.Reset();
            WallDestructionHistory.Reset();
        }

        [HideFromIl2Cpp]
        private void WarnThrottled(string message)
        {
            if (Time.unscaledTime < _nextWarning) return;
            _nextWarning = Time.unscaledTime + 10f;
            Plugin.LogSource?.LogWarning(message);
        }

        private void OnGUI()
        {
            if (Plugin.DiagnosticsRunVillageHUD) VillageHUDRenderer.OnGUI();
            if (Plugin.DiagnosticsRunDayClock) DayClockRenderer.OnGUI();
            RuntimePerformanceDiagnostics.OnGUI();
        }

        private void OnDestroy()
        {
            FastTimeController.Reset();
            ResetWorldCaches();
            VillageHUDRenderer.SuspendForDiagnostics();
        }
    }
}
