using System;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using Il2CppInterop.Runtime.Injection;
using UnityEngine;

namespace BetterKingdom.Collectors.IndependentShop
{
    [BepInPlugin("betterkingdom.collectors.independent-shop-prototype", "Better Kingdom Independent Collector Shop Prototype", "0.1.5")]
    [BepInDependency("betterkingdom.collectors", BepInDependency.DependencyFlags.HardDependency)]
    public sealed class IndependentShopPlugin : BasePlugin
    {
        internal static ManualLogSource LogSource;
        internal static ConfigEntry<bool> Enabled;
        internal static ConfigEntry<bool> DetailedPlacementLog;
        private GameObject _runtimeRoot;

        public override void Load()
        {
            LogSource = Log;
            Enabled = Config.Bind("Prototype", "Enabled", false,
                "Enable the isolated mod-owned Collector Shop prototype. Requires the legacy Collector shop to be disabled in Better Kingdom.");
            DetailedPlacementLog = Config.Bind("Prototype", "DetailedPlacementLog", true,
                "Write bounded placement acceptance and rejection diagnostics.");

            if (!Register<IndependentShopRuntime>() || !Register<IndependentShopMarker>())
            {
                Log.LogError("Independent shop prototype withheld: one or more IL2CPP component types failed registration.");
                return;
            }

            try
            {
                _runtimeRoot = new GameObject("BetterKingdom.Collectors.IndependentShopPrototype.Runtime");
                UnityEngine.Object.DontDestroyOnLoad(_runtimeRoot);
                _runtimeRoot.AddComponent<IndependentShopRuntime>();
                Log.LogInfo("Independent Collector Shop prototype loaded; Enabled=" + Enabled.Value +
                    "; purchases=disabled (placement-only v0.1.5); nearest eligible right-side protected sector is preferred; four bag sprites are decorative; native shops are read for spacing only; no ShopPlanner registration is used.");
            }
            catch (Exception ex)
            {
                Log.LogError("Independent Collector Shop prototype initialization failed: " + ex.GetType().Name + ": " + ex.Message);
                if (_runtimeRoot != null) UnityEngine.Object.Destroy(_runtimeRoot);
            }
        }

        public override bool Unload()
        {
            try
            {
                if (_runtimeRoot != null)
                {
                    UnityEngine.Object.Destroy(_runtimeRoot);
                    _runtimeRoot = null;
                }
                return true;
            }
            catch (Exception ex)
            {
                Log.LogWarning("Prototype runtime cleanup failed: " + ex.GetType().Name);
                return false;
            }
        }

        private static bool Register<T>() where T : class
        {
            try { ClassInjector.RegisterTypeInIl2Cpp<T>(); return true; }
            catch (Exception ex)
            {
                if (LogSource != null) LogSource.LogError("IL2CPP type registration failed for " + typeof(T).Name + ": " + ex.GetType().Name);
                return false;
            }
        }
    }
}
