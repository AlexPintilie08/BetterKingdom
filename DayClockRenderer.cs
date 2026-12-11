using System;
using UnityEngine;

namespace BetterKingdom.Collectors
{
    internal static class DayClockRenderer
    {
        private const float RefreshSeconds = 0.5f;
        private const float NativeCheckSeconds = 0.25f;
        private const int FontSize = 20;
        private const string LegacyAssembly = "KingdomMod.DayClock";
        private static float _nextSample;
        private static float _nextNativeCheck;
        private static float _nextLegacyCheck;
        private static string _text;
        private static int _island = -1;
        private static int _kingdomId;
        private static bool _ready;
        private static bool _legacyClockPresent;
        private static bool _legacyWarningLogged;
        private static float _nextErrorLog;

        internal static bool IsReady { get { return _ready && _text != null; } }

        internal static void Tick()
        {
            if (!Plugin.DiagnosticsRunDayClock || Plugin.EnableIntegratedDayClock == null || !Plugin.EnableIntegratedDayClock.Value)
            { Hide(); return; }

            using (RuntimePerformanceDiagnostics.Measure(PerformanceSubsystem.DayClock))
            {
            try
            {
                if (Time.unscaledTime >= _nextLegacyCheck)
                {
                    _nextLegacyCheck = Time.unscaledTime + 2f;
                    _legacyClockPresent = LegacyModSettings.IsAssemblyLoaded(LegacyAssembly);
                    if (_legacyClockPresent && !_legacyWarningLogged)
                    {
                        Plugin.LogSource?.LogInfo("Integrated DayClock is suppressed while KingdomMod.DayClock is loaded; duplicate clock rendering is avoided.");
                        _legacyWarningLogged = true;
                    }
                }
                if (_legacyClockPresent) { Hide(); return; }

                if (Time.unscaledTime < _nextNativeCheck) return;
                _nextNativeCheck = Time.unscaledTime + NativeCheckSeconds;

                if (!Managers.InstExists) { Hide(); return; }
                Managers managers = Managers.Inst;
                if (managers == null) { Hide(); return; }
                Game game = managers.game;
                Kingdom kingdom = managers.kingdom;
                Director director = managers.director;
                if (game == null || kingdom == null || director == null || !game.InPlayableState ||
                    game.currentLand < 0 || Menu.IsMenuShown || Time.timeScale <= 0f)
                { Hide(); return; }
                Player player = kingdom.GetPlayer(0);
                if (player == null) { Hide(); return; }

                _ready = true;
                int kingdomId = kingdom.GetInstanceID();
                int island = game.currentLand;
                if (_island != island || _kingdomId != kingdomId)
                {
                    _island = island;
                    _kingdomId = kingdomId;
                    _nextSample = 0f;
                    _text = null;
                }
                if (Time.unscaledTime < _nextSample) return;
                _nextSample = Time.unscaledTime + RefreshSeconds;

                string formatted;
                if (!DayClockRules.TryFormat(director.CurrentDayForSpawning, director.currentTime,
                    director.CurrentSeason.ToString(), director.CurrentSeasonDay, out formatted))
                { _text = null; return; }
                _text = formatted;
            }
            catch (Exception ex)
            {
                Hide();
                if (Time.unscaledTime >= _nextErrorLog)
                {
                    Plugin.LogSource?.LogWarning("Integrated DayClock safely withheld during native state transition: " + ex.GetType().Name + ": " + ex.Message);
                    _nextErrorLog = Time.unscaledTime + 30f;
                }
            }
            }
        }

        internal static void OnGUI()
        {
            if (!Plugin.DiagnosticsRunDayClock || !IsReady || Plugin.IntegratedDayClockVisible == null || !Plugin.IntegratedDayClockVisible.Value ||
                Time.timeScale <= 0f || _legacyClockPresent) return;
            Event current = Event.current;
            if (current == null || current.type != EventType.Repaint) return;
            using (RuntimePerformanceDiagnostics.Measure(PerformanceSubsystem.DayClock))
            {
            try
            {
                HudPanelBounds bounds = HudLayoutRules.DayClock(Screen.width, Screen.height);
                PixelTextRenderer.DrawDayClockBlock(WithFastTimeMultiplier(_text), FontSize,
                    new Rect(bounds.X, bounds.Y, bounds.Width, bounds.Height));
            }
            catch (Exception ex)
            {
                if (Time.unscaledTime >= _nextErrorLog)
                {
                    Plugin.LogSource?.LogWarning("Integrated DayClock draw skipped: " + ex.GetType().Name);
                    _nextErrorLog = Time.unscaledTime + 30f;
                }
            }
            }
        }

        internal static void Reset()
        {
            _nextSample = 0f;
            _nextNativeCheck = 0f;
            _nextLegacyCheck = 0f;
            _text = null;
            _island = -1;
            _kingdomId = 0;
            _ready = false;
            _legacyClockPresent = false;
            _legacyWarningLogged = false;
        }

        private static void Hide()
        {
            _ready = false;
            _text = null;
            _island = -1;
            _kingdomId = 0;
        }

        private static string WithFastTimeMultiplier(string clockText)
        {
            if (string.IsNullOrEmpty(clockText)) return clockText;
            int newline = clockText.IndexOf('\n');
            if (newline < 0) return clockText + "  " + FastTimeController.MultiplierLabel;
            return clockText.Substring(0, newline + 1) + clockText.Substring(newline + 1) +
                "  " + FastTimeController.MultiplierLabel;
        }
    }
}
