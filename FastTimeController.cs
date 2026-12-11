using System;
using BepInEx.Configuration;
using UnityEngine;

namespace BetterKingdom.Collectors
{
    /// <summary>
    /// Temporarily scales Unity's simulation clock for native single-player gameplay.
    /// The Director, AI, Haglet/WaitForSeconds routines, and physics continue to use
    /// their normal scaled-time paths; no campaign clock or save data is written.
    /// </summary>
    internal static class FastTimeController
    {
        // Unity's fixed-step physics load grows with scaled simulation speed.
        // Cap at 5x because 10x would multiply catch-up work without local
        // gameplay measurements to show that the Air can sustain it.
        private static readonly float[] Multipliers = { 1f, 2f, 5f };
        private static int _rateIndex;
        private static bool _ownsTimeScale;
        private static float _lastAppliedScale = 1f;
        private static int _kingdomId;
        private static int _island = -1;
        private static bool _reportedConflict;
        private static bool _reportedExternalScale;
        private static bool _reportedFailure;

        internal static float CurrentMultiplier { get { return Multipliers[_rateIndex]; } }
        internal static string MultiplierLabel { get { return "X" + Multipliers[_rateIndex].ToString("0", System.Globalization.CultureInfo.InvariantCulture); } }

        internal static void Tick()
        {
            if (Plugin.EnableFastTime == null || !Plugin.EnableFastTime.Value)
            {
                Reset();
                return;
            }

            try
            {
                if (!Managers.InstExists)
                {
                    Reset();
                    return;
                }

                Managers managers = Managers.Inst;
                Game game = managers == null ? null : managers.game;
                Kingdom kingdom = managers == null ? null : managers.kingdom;
                Director director = managers == null ? null : managers.director;
                if (game == null || kingdom == null || director == null || !game.InPlayableState || game.currentLand < 0)
                {
                    Reset();
                    return;
                }

                int kingdomId = kingdom.GetInstanceID();
                int island = game.currentLand;
                if (_kingdomId != kingdomId || _island != island)
                {
                    RestoreOwnedScale();
                    ClearState();
                    _kingdomId = kingdomId;
                    _island = island;
                    return;
                }

                // If pause/menu/networking changed the scale, relinquish ownership and
                // leave the native value alone. In particular, never turn time back on.
                if (_ownsTimeScale && !Mathf.Approximately(Time.timeScale, _lastAppliedScale))
                {
                    ClearState();
                    return;
                }

                if (Menu.IsMenuShown || Time.timeScale <= 0f || director.IsTimePaused || !director.playing ||
                    Managers.IsP2Active || NetworkBigBoss.IsOnline || !NetworkBigBoss.HasWorldAuth)
                {
                    RestoreOwnedScale();
                    ClearState();
                    _kingdomId = kingdomId;
                    _island = island;
                    return;
                }

                ConfigEntry<KeyboardShortcut> shortcut = Plugin.FastTimeKey;
                if (shortcut == null || shortcut.Value.MainKey == KeyCode.None || !shortcut.Value.IsDown()) return;
                if (ConflictsWithBetterKingdomShortcut(shortcut.Value.MainKey))
                {
                    if (!_reportedConflict)
                    {
                        _reportedConflict = true;
                        Plugin.LogSource?.LogWarning("Fast Time key ignored because it matches Better Kingdom's Q or E shortcut. Choose another FastTimeKey.");
                    }
                    return;
                }

                int nextIndex = (_rateIndex + 1) % Multipliers.Length;
                float currentScale = Time.timeScale;
                if (_ownsTimeScale)
                {
                    if (!Mathf.Approximately(currentScale, _lastAppliedScale))
                    {
                        ClearState();
                        return;
                    }
                }
                else if (!Mathf.Approximately(currentScale, 1f))
                {
                    if (!_reportedExternalScale)
                    {
                        _reportedExternalScale = true;
                        Plugin.LogSource?.LogWarning("Fast Time key ignored because another system owns a non-normal Unity timeScale.");
                    }
                    return;
                }

                float nextScale = Multipliers[nextIndex];
                Time.timeScale = nextScale;
                _rateIndex = nextIndex;
                _lastAppliedScale = nextScale;
                _ownsTimeScale = nextIndex != 0;
                _reportedFailure = false;
                Plugin.LogSource?.LogInfo("Fast Time set to " + MultiplierLabel + " (native Director clock and scaled gameplay only; unscaled mod transaction cadence is unchanged).");
            }
            catch (Exception ex)
            {
                RestoreOwnedScale();
                ClearState();
                if (!_reportedFailure)
                {
                    _reportedFailure = true;
                    Plugin.LogSource?.LogWarning("Fast Time safely reset after a native state or input error: " + ex.GetType().Name + ": " + ex.Message);
                }
            }
        }

        internal static void Reset()
        {
            RestoreOwnedScale();
            ClearState();
            _reportedConflict = false;
            _reportedExternalScale = false;
        }

        private static bool ConflictsWithBetterKingdomShortcut(KeyCode key)
        {
            return (Plugin.WalletModeToggle != null && Plugin.WalletModeToggle.Value.MainKey == key) ||
                (Plugin.QuickWithdrawKey != null && Plugin.QuickWithdrawKey.Value.MainKey == key);
        }

        private static void RestoreOwnedScale()
        {
            if (!_ownsTimeScale) return;
            try
            {
                if (Time.timeScale > 0f && Mathf.Approximately(Time.timeScale, _lastAppliedScale))
                    Time.timeScale = 1f;
            }
            catch { }
        }

        private static void ClearState()
        {
            _rateIndex = 0;
            _ownsTimeScale = false;
            _lastAppliedScale = 1f;
            _kingdomId = 0;
            _island = -1;
        }
    }
}
