using System;
using HarmonyLib;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.Attributes;
using UnityEngine;

namespace BetterKingdom.Collectors
{
    public sealed class CollectorBagTag : MonoBehaviour
    {
        public CollectorBagTag(IntPtr ptr) : base(ptr) { }
    }

    public sealed class CollectorRecruitmentMarker : MonoBehaviour
    {
        private float _nextCheck;
        private float _expiresAt;
        private bool _reported;
        private bool _reportedAttachBlock;
        private DroppableTool _targetBag;
        private int _targetBagInstanceId;
        private bool _pickupConfirmed;
        private Il2CppSystem.Action<Droppable> _pickupHandler;
        public CollectorRecruitmentMarker(IntPtr ptr) : base(ptr) { }

        private void Awake() { _expiresAt = Time.unscaledTime + 20f; }
        private void Update()
        {
            if (!Plugin.EnableRecruitment.Value || !Plugin.EnableSectorAI.Value) { UnityEngine.Object.Destroy(this); return; }
            if (Time.unscaledTime < _nextCheck) return;
            _nextCheck = Time.unscaledTime + 0.5f;
            if (!ObserveTargetPickup())
            {
                bool targetAvailable = _targetBag != null;
                bool timedOut = Time.unscaledTime >= _expiresAt;
                if (!CollectorPickupRules.ShouldWaitForPickupConfirmation(
                    _targetBagInstanceId != 0, targetAvailable, timedOut))
                {
                    if (!_reported && Plugin.LogSource != null)
                        Plugin.LogSource.LogWarning(targetAvailable
                            ? "Authenticated Collector bag was not picked up before the confirmation timeout; temporary marker released and vanilla Farmer behavior resumed."
                            : "Authenticated Collector bag disappeared without native pickup confirmation; temporary marker released and vanilla Farmer behavior resumed.");
                    _reported = true;
                    DetachPickupWatch();
                    UnityEngine.Object.Destroy(this);
                }
                return;
            }

            var farmer = gameObject.GetComponent<Farmer>();
            bool attached = farmer != null && TryAttachCollector(farmer);
            if (attached) return;
            if (Time.unscaledTime >= _expiresAt && !_reported)
            {
                _reported = true;
                if (Plugin.LogSource != null)
                    Plugin.LogSource.LogWarning(farmer == null
                        ? "Confirmed Collector bag pickup did not expose a Farmer before the attachment timeout; the temporary marker was released."
                        : "Collector prerequisites did not become ready before the attachment timeout; the temporary marker was released and vanilla Farmer behavior resumed.");
                DetachPickupWatch();
                UnityEngine.Object.Destroy(this);
            }
        }

        [HideFromIl2Cpp]
        internal bool BeginPickupWatch(DroppableTool bag)
        {
            if (bag == null || bag.gameObject == null) return false;
            try
            {
                int instanceId = bag.GetInstanceID();
                if (instanceId == 0) return false;
                _targetBag = bag;
                _targetBagInstanceId = instanceId;
                _pickupConfirmed = bag.pickedUp;
                if (!_pickupConfirmed)
                {
                    try
                    {
                        _pickupHandler = DelegateSupport.ConvertDelegate<Il2CppSystem.Action<Droppable>>(
                            (Action<Droppable>)OnTrackedBagPickedUp);
                        if (_pickupHandler != null) bag.add_OnPickedUp(_pickupHandler);
                    }
                    catch
                    {
                        _pickupHandler = null;
                        // The verified native pickedUp property remains the fallback.
                    }
                }
                return true;
            }
            catch { return false; }
        }

        [HideFromIl2Cpp]
        internal bool ObserveNativeHandlerReturn(DroppableTool bag)
        {
            if (bag != null)
            {
                try
                {
                    if (bag.GetInstanceID() == _targetBagInstanceId && bag.pickedUp)
                        _pickupConfirmed = true;
                }
                catch { }
            }
            return ObserveTargetPickup();
        }

        private void OnTrackedBagPickedUp(Droppable bag)
        {
            if (bag == null || _targetBagInstanceId == 0) return;
            try
            {
                if (bag.GetInstanceID() == _targetBagInstanceId) _pickupConfirmed = true;
            }
            catch { }
        }

        [HideFromIl2Cpp]
        private bool ObserveTargetPickup()
        {
            if (_pickupConfirmed) { DetachPickupWatch(); return true; }
            DroppableTool bag = _targetBag;
            if (bag == null || _targetBagInstanceId == 0) return false;
            try
            {
                if (bag.GetInstanceID() != _targetBagInstanceId || !bag.pickedUp) return false;
                _pickupConfirmed = true;
                DetachPickupWatch();
                return true;
            }
            catch { return false; }
        }

        private void OnDestroy()
        { DetachPickupWatch(); }

        [HideFromIl2Cpp]
        private void DetachPickupWatch()
        {
            DroppableTool bag = _targetBag;
            Il2CppSystem.Action<Droppable> handler = _pickupHandler;
            _pickupHandler = null;
            if (bag != null && handler != null)
            {
                try { bag.remove_OnPickedUp(handler); }
                catch { }
            }
            if (_pickupConfirmed) _targetBag = null;
        }

        [HideFromIl2Cpp]
        internal bool TryAttachCollector(Farmer farmer)
        {
            CollectorNPC collector = null;
            bool added = false;
            try
            {
                if (!CollectorPickupRules.CanRecruitAfterPickup(_targetBagInstanceId != 0, ObserveTargetPickup()))
                    return ReportAttachBlock("native Droppable pickup has not been confirmed");
                bool farmerReady = farmer != null && farmer.gameObject == gameObject;
                bool walletReady = farmerReady && farmer._wallet != null;
                int nativeIdentity = farmerReady ? CollectorNPC.GetIdentity(farmer) : -1;
                bool navigationReady = farmerReady && farmer.GetComponent<Mover>() != null;
                string blockReason = CollectorPickupRules.AttachmentBlockReason(
                    farmerReady, walletReady, nativeIdentity > 0, navigationReady);
                if (blockReason != null) return ReportAttachBlock(blockReason);

                collector = gameObject.GetComponent<CollectorNPC>();
                if (collector == null)
                {
                    collector = gameObject.AddComponent<CollectorNPC>();
                    added = collector != null;
                }
                if (collector == null) return ReportAttachBlock("CollectorNPC component could not be added");
                if (collector.Identity <= 0) collector.InitializeNew();
                if (collector.Identity != nativeIdentity || collector.Farmer != farmer ||
                    !collector.NavigationReady || !collector.EconomyValid)
                {
                    if (added) UnityEngine.Object.Destroy(collector);
                    return ReportAttachBlock("Collector initialization did not reconcile the native Farmer, Wallet, PersistentId, and Mover");
                }

                _reportedAttachBlock = false;
                if (Plugin.LogSource != null)
                    Plugin.LogSource.LogInfo("Collector initialized for native Farmer " + collector.Identity +
                        "; Mover and Wallet are ready; economy ledger=" + (collector.EconomyValid ? "ready" : "withheld") +
                        "; vanilla farming assignments are suppressed.");
                UnityEngine.Object.Destroy(this);
                return true;
            }
            catch (Exception ex)
            {
                if (added && collector != null) UnityEngine.Object.Destroy(collector);
                return ReportAttachBlock("native Collector attachment failed with " + ex.GetType().Name);
            }
        }

        [HideFromIl2Cpp]
        private bool ReportAttachBlock(string reason)
        {
            if (!_reportedAttachBlock && Plugin.LogSource != null)
                Plugin.LogSource.LogWarning("Collector bag pickup is waiting for a valid native Farmer: " + reason + ".");
            _reportedAttachBlock = true;
            return false;
        }
    }

    [HarmonyPatch]
    internal static class PeasantCollectorBagPatch
    {
        private static bool _reportedInspectionFailure;

        private static System.Reflection.MethodBase TargetMethod()
        { return AccessTools.Method(typeof(Peasant), nameof(Peasant.HandleToolPickup), new[] { typeof(DroppableTool) }); }
        private static bool Prepare() { return Plugin.RecruitmentRuntimeReady && TargetMethod() != null; }

        [HarmonyPrefix]
        private static bool Prefix(Peasant __instance, DroppableTool __0, ref bool __state)
        {
            __state = false;
            if (__instance == null || __0 == null || __0.gameObject == null) return true;
            bool collectorBagIdentified = false;
            try
            {
                CollectorBagTag component = __0.gameObject.GetComponent<CollectorBagTag>();
                collectorBagIdentified = component != null;
                if (component == null && Plugin.CollectorBagSalesReady)
                {
                    bool ownedStock = false;
                    bool decorated = CollectorShopRuntime.TryDecorateIfOwnedStock(__0, out ownedStock);
                    collectorBagIdentified = ownedStock;
                    component = __0.gameObject.GetComponent<CollectorBagTag>();
                    if (component == null)
                    {
                        if (!ownedStock) return true;
                        if (Plugin.LogSource != null) Plugin.LogSource.LogError("Collector bag pickup blocked because paid Collector Shop stock could not be safely tagged.");
                        return false;
                    }
                    if (ownedStock && !decorated)
                    {
                        if (Plugin.LogSource != null) Plugin.LogSource.LogError("Collector bag pickup blocked because paid stock decoration did not complete.");
                        return false;
                    }
                }
                if (component == null) return true;
                collectorBagIdentified = true;
                var farmer = __instance.gameObject.GetComponent<Farmer>();
                if (__instance.gameObject.GetComponent<CollectorNPC>() != null) return false;
                if (farmer != null && !farmer.IsAvailable()) return false;
                var marker = __instance.gameObject.GetComponent<CollectorRecruitmentMarker>();
                if (marker != null) return false;
                marker = __instance.gameObject.AddComponent<CollectorRecruitmentMarker>();
                if (marker == null || !marker.BeginPickupWatch(__0))
                {
                    if (marker != null) UnityEngine.Object.Destroy(marker);
                    return false;
                }
                __state = true;
                try
                {
                    if (Plugin.LogSource != null)
                        Plugin.LogSource.LogInfo("Native Peasant pickup handler acquired authenticated Collector bag target; peasant=" +
                            __instance.GetInstanceID() + "; bag=" + __0.GetInstanceID() + "; vanilla pickup continues.");
                }
                catch { }
                return true;
            }
            catch (Exception ex)
            {
                bool allowNative = CollectorPickupRules.AllowNativePickupAfterInspectionFailure(collectorBagIdentified);
                if (!_reportedInspectionFailure)
                {
                    _reportedInspectionFailure = true;
                    if (Plugin.LogSource != null)
                        Plugin.LogSource.LogWarning("Collector bag pickup inspection failed; " +
                            (allowNative ? "preserving vanilla tool pickup. " : "blocking only the identified Collector bag. ") + ex);
                }
                return allowNative;
            }
        }

        [HarmonyPostfix]
        private static void Postfix(Peasant __instance, DroppableTool __0, bool __state)
        {
            if (!__state || __instance == null) return;
            try
            {
                var marker = __instance.gameObject.GetComponent<CollectorRecruitmentMarker>();
                bool pickupConfirmed = marker != null && marker.ObserveNativeHandlerReturn(__0);
                bool attached = pickupConfirmed && marker.TryAttachCollector(__instance.gameObject.GetComponent<Farmer>());
                if (Plugin.LogSource != null)
                    Plugin.LogSource.LogInfo("Native Peasant.HandleToolPickup returned for authenticated Collector bag; native pickup confirmed=" +
                        (pickupConfirmed ? "yes" : "no; conversion deferred") + "; Collector initialized=" +
                        (attached ? "yes" : pickupConfirmed ? "pending native component readiness" : "no") + ".");
                VillageHUDRenderer.InvalidateStatistics();
            }
            catch (Exception ex)
            { if (Plugin.LogSource != null) Plugin.LogSource.LogWarning("Collector bag pickup hook skipped: " + ex.GetType().Name); }
        }
    }
}
