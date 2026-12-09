using System;
using System.Globalization;
using System.Reflection;
using System.Text;
using HarmonyLib;
using UnityEngine;

namespace BetterKingdom.Collectors
{
    internal static class GreedWaveDiagnostics
    {
        private const int MaxScheduleReportsPerIslandDay = 8;
        private const int MaxPortalsInDetail = 8;
        private const float UnknownContextReportInterval = 15f;
        private static MethodBase _scheduleTarget;
        private static bool _targetResolved;
        private static bool _reportedFailure;
        private static int _lastIsland = -1;
        private static int _lastDay = -1;
        private static int _lastKingdomId;
        private static int _scheduleReports;
        private static float _nextUnknownContextReport;

        internal static bool HookAvailable { get { return ResolveScheduleTarget() != null; } }

        internal static MethodBase ResolveTargetForPatch() { return ResolveScheduleTarget(); }
        internal static void RecordScheduleForPatch(Director director) { RecordSchedule(director); }

        internal static void Reset()
        {
            _lastIsland = -1;
            _lastDay = -1;
            _lastKingdomId = 0;
            _scheduleReports = 0;
            _nextUnknownContextReport = 0f;
            _reportedFailure = false;
        }

        private static MethodBase ResolveScheduleTarget()
        {
            if (_targetResolved) return _scheduleTarget;
            _targetResolved = true;
            MethodInfo match = null;
            MethodInfo[] methods = typeof(Director).GetMethods(
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            for (int i = 0; i < methods.Length; i++)
            {
                MethodInfo method = methods[i];
                if (method == null || method.Name != "ScheduleWaveToday") continue;
                ParameterInfo[] parameters = method.GetParameters();
                if (parameters.Length != 3 || parameters[0].ParameterType.Name != "Wave" ||
                    parameters[1].ParameterType.Name != "Side" || parameters[2].ParameterType != typeof(float))
                    continue;
                if (match != null) return null;
                match = method;
            }
            _scheduleTarget = match;
            return _scheduleTarget;
        }

        private static void RecordSchedule(Director director)
        {
            if (Plugin.EnableGreedDiagnostics == null || !Plugin.EnableGreedDiagnostics.Value) return;
            try
            {
                if (director == null) return;
                int day = director.CurrentIslandDays;
                float time = director.currentTime;
                int island = -1;
                int kingdomId = 0;
                bool daytime = false;
                Kingdom kingdom = null;
                if (Managers.InstExists)
                {
                    Managers managers = Managers.Inst;
                    if (managers != null)
                    {
                        Game game = managers.game;
                        kingdom = managers.kingdom;
                        if (game != null) island = game.currentLand;
                    }
                }
                if (kingdom != null)
                {
                    kingdomId = kingdom.GetInstanceID();
                    daytime = kingdom.isDaytime;
                }

                if (!ShouldReport(island, day, kingdomId)) return;
                var message = new StringBuilder(320);
                message.Append("Greed observer: native Director.ScheduleWaveToday completed; island=")
                    .Append(island >= 0 ? island.ToString(CultureInfo.InvariantCulture) : "unknown")
                    .Append("; islandDay=").Append(day >= 0 ? day.ToString(CultureInfo.InvariantCulture) : "unknown")
                    .Append("; Director.currentTime=")
                    .Append(Finite(time) ? time.ToString("0.00", CultureInfo.InvariantCulture) : "unknown")
                    .Append("; daytime=").Append(kingdom == null ? "unknown" : daytime.ToString())
                    .Append("; portalSnapshot=");
                AppendPortals(message, kingdom);
                message.Append("; scope=scheduling only (does not confirm spawn eligibility or spawned Greed)");
                if (Plugin.LogSource != null) Plugin.LogSource.LogInfo(message.ToString());
            }
            catch (Exception ex)
            {
                if (_reportedFailure) return;
                _reportedFailure = true;
                if (Plugin.LogSource != null)
                    Plugin.LogSource.LogWarning("Greed schedule observer could not read the native world safely: " + ex.GetType().Name + ": " + ex.Message);
            }
        }

        private static bool ShouldReport(int island, int day, int kingdomId)
        {
            if (island >= 0 && day >= 0 && kingdomId != 0)
            {
                if (island != _lastIsland || day != _lastDay || kingdomId != _lastKingdomId)
                {
                    _lastIsland = island;
                    _lastDay = day;
                    _lastKingdomId = kingdomId;
                    _scheduleReports = 0;
                }
                if (_scheduleReports >= MaxScheduleReportsPerIslandDay) return false;
                _scheduleReports++;
                return true;
            }

            float now = Time.unscaledTime;
            if (now < _nextUnknownContextReport) return false;
            _nextUnknownContextReport = now + UnknownContextReportInterval;
            return true;
        }

        private static void AppendPortals(StringBuilder message, Kingdom kingdom)
        {
            if (kingdom == null)
            {
                message.Append("unavailable");
                return;
            }
            var portals = kingdom.AllPortals;
            if (portals == null)
            {
                message.Append("unavailable");
                return;
            }

            int count = 0;
            foreach (Portal portal in portals)
            {
                count++;
                if (count > MaxPortalsInDetail) continue;
                if (count > 1) message.Append(',');
                try
                {
                    if (portal == null || portal.gameObject == null)
                    {
                        message.Append("destroyed");
                        continue;
                    }
                    message.Append(portal.type.ToString())
                        .Append('@').Append(portal.transform.position.x.ToString("0.0", CultureInfo.InvariantCulture))
                        .Append(":activeInHierarchy=").Append(portal.gameObject.activeInHierarchy);
                }
                catch
                {
                    message.Append("unreadable");
                }
            }
            if (count == 0) message.Append("none");
            else if (count > MaxPortalsInDetail) message.Append("...(+").Append(count - MaxPortalsInDetail).Append(')');
        }

        private static bool Finite(float value)
        { return !float.IsNaN(value) && !float.IsInfinity(value); }
    }

    [HarmonyPatch]
    internal static class GreedWaveScheduleObserverPatch
    {
        private static bool Prepare()
        {
            return Plugin.EnableGreedDiagnostics != null && Plugin.EnableGreedDiagnostics.Value &&
                GreedWaveDiagnostics.HookAvailable;
        }
        private static MethodBase TargetMethod() { return GreedWaveDiagnostics.ResolveTargetForPatch(); }

        [HarmonyPostfix]
        private static void Postfix(Director __instance)
        { GreedWaveDiagnostics.RecordScheduleForPatch(__instance); }
    }
}
