using System;
using System.Collections;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace BetterKingdom.Collectors
{
    internal static class BakeryPricePolicy
    {
        private static bool _reportedInvalidCurrency;
        private static bool _reportedBindingFailure;

        internal static bool IsNativeBakery(PayableShop shop)
        { return shop != null && shop.GetComponent<Baker>() != null; }

        internal static bool TryResolveBoundShop(Baker baker, out PayableShop shop, out string reason)
        {
            shop = null;
            reason = null;
            if (baker == null) { reason = "native Baker component is unavailable"; return false; }
            try
            {
                PayableShop bound = GameAccess.Read<PayableShop>(baker, "_shop");
                if (bound == null) { reason = "Baker._shop is not initialized"; return false; }
                PayableShop attached = baker.GetComponent<PayableShop>();
                if (attached == null || attached.GetInstanceID() != bound.GetInstanceID())
                { reason = "Baker._shop does not resolve to the PayableShop attached to its native Bakery"; return false; }
                shop = bound;
                return true;
            }
            catch (Exception ex)
            {
                reason = "Baker._shop read failed: " + ex.GetType().Name + ": " + ex.Message;
                return false;
            }
        }

        internal static bool TrySetBreadPrice(PayableShop shop, out string reason)
        {
            reason = null;
            if (!IsNativeBakery(shop)) { reason = "shop has no native Baker component"; return false; }
            if (shop.Currency != CurrencyType.Coins)
            {
                reason = "native Baker shop currency is " + shop.Currency + "; price override withheld";
                if (!_reportedInvalidCurrency)
                {
                    _reportedInvalidCurrency = true;
                    Plugin.LogSource?.LogWarning("Bakery price change skipped: " + reason + ".");
                }
                return false;
            }
            if (shop.Price != 1) shop.UpdateCurrency(CurrencyType.Coins, 1);
            return shop.Price == 1;
        }

        internal static void ReportBindingFailure(string phase, string reason)
        {
            if (_reportedBindingFailure) return;
            _reportedBindingFailure = true;
            Plugin.LogSource?.LogWarning("Bakery binding was not ready during " + phase + "; native Bakery price was deferred: " + reason + ".");
        }

        internal static void Reset() { _reportedInvalidCurrency = false; _reportedBindingFailure = false; }
    }

    [HarmonyPatch(typeof(Baker), "Start")]
    internal static class BakeryStartPricePatch
    {
        [HarmonyPostfix]
        private static void Postfix(Baker __instance)
        {
            try
            {
                if (!BakeryPricePolicy.TryResolveBoundShop(__instance, out PayableShop shop, out string bindingReason))
                { BakeryPricePolicy.ReportBindingFailure("Baker.Start", bindingReason); return; }
                if (!BakeryPricePolicy.TrySetBreadPrice(shop, out string reason))
                    Plugin.LogSource?.LogWarning("Bakery integration left the native price unchanged after native Start: " + reason + ".");
            }
            catch (Exception ex) { Plugin.LogSource?.LogWarning("Bakery price initialization skipped after native Start: " + ex.GetType().Name + ": " + ex.Message); }
        }
    }

    [HarmonyPatch(typeof(Payable), nameof(Payable.UpdateCurrency), typeof(CurrencyType), typeof(int))]
    internal static class BakeryUpdateCurrencyPricePatch
    {
        [HarmonyPrefix]
        private static void Prefix(Payable __instance, ref CurrencyType currency, ref int price)
        {
            PayableShop shop = __instance as PayableShop;
            if (!BakeryPricePolicy.IsNativeBakery(shop)) return;
            currency = CurrencyType.Coins;
            price = 1;
        }
    }

    [HarmonyPatch(typeof(Payable), "PerformPay")]
    internal static class BakeryCompletedPaymentPricePatch
    {
        [HarmonyPostfix]
        private static void Postfix(Payable __instance)
        {
            PayableShop shop = __instance as PayableShop;
            if (BakeryPricePolicy.IsNativeBakery(shop) && !BakeryPricePolicy.TrySetBreadPrice(shop, out _))
                Plugin.LogSource?.LogWarning("Bakery price was not restored to one coin after native payment.");
        }
    }

    /// <summary>
    /// Replaces Baker's native one-at-a-time, 20-second polling coroutine with a short
    /// native reservation batch. Movement, bread ownership, eating and promotion remain native.
    /// </summary>
    [HarmonyPatch(typeof(Baker), "CallBeggars")]
    internal static class ParallelBakeryAssignmentPatch
    {
        private const float AssignmentPollSeconds = 0.5f;
        private static float _nextWarning;
        private struct BeggarCandidate
        {
            internal Beggar Beggar;
            internal float Distance;
            internal int IterationOrder;
        }
        private static readonly List<BeggarCandidate> CandidateBeggars = new List<BeggarCandidate>(128);
        private static readonly Comparison<BeggarCandidate> CandidateOrder = CompareCandidates;

        private static int CompareCandidates(BeggarCandidate first, BeggarCandidate second)
        {
            int distance = first.Distance.CompareTo(second.Distance);
            return distance != 0 ? distance : first.IterationOrder.CompareTo(second.IterationOrder);
        }

        private static bool IsEligibleCandidate(Beggar candidate, int sceneHandle)
        {
            if (candidate == null || !candidate.isActiveAndEnabled || candidate.gameObject == null ||
                !candidate.gameObject.activeInHierarchy || candidate.gameObject.scene.handle != sceneHandle ||
                candidate.hasFoundBaker) return false;
            return !candidate.ShouldPlayerControl();
        }

        [HarmonyPrefix]
        private static bool Prefix(Baker __instance, ref IEnumerator __result)
        {
            // Keep the native method intact when the feature is not requested. The existing
            // SmartBakeryRecruitmentPatch still applies its configured recruitment gate.
            if (__instance == null || Plugin.AutoRecruitment == null || !Plugin.AutoRecruitment.Value)
                return true;
            __result = AssignAvailableBreadInParallel(__instance);
            return false;
        }

        private static IEnumerator AssignAvailableBreadInParallel(Baker baker)
        {
            var wait = new WaitForSeconds(AssignmentPollSeconds);
            while (baker != null && baker.isActiveAndEnabled)
            {
                yield return wait;
                using (RuntimePerformanceDiagnostics.Measure(PerformanceSubsystem.BakeryRecruitment))
                {
                    int madeAssignments = 0;
                    try
                    {
                        if (!NetworkBigBoss.HasWorldAuth || !Managers.InstExists || Managers.Inst == null ||
                            Managers.Inst.kingdom == null || Managers.Inst.game == null ||
                            !Managers.Inst.game.InPlayableState)
                            continue;

                        Scene scene = SceneManager.GetActiveScene();
                        if (!scene.IsValid() || !scene.isLoaded || baker.gameObject == null ||
                            baker.gameObject.scene.handle != scene.handle)
                            continue;

                        if (!BakeryPricePolicy.TryResolveBoundShop(baker, out PayableShop shop, out _))
                            continue;
                        List<Beggar> reservations = GameAccess.Read<List<Beggar>>(baker, "_beggars");
                        if (reservations == null) continue;

                        Kingdom kingdom = Managers.Inst.kingdom;
                        int stock = Math.Max(0, shop.GetItemCount());
                        int nativeCapacity = Math.Min(Math.Max(0, baker.maxBeggars), stock);
                        int availableSlots = Math.Max(0, nativeCapacity - reservations.Count);
                        if (availableSlots <= 0)
                        { RecordBakeryMetrics(reservations, 0); continue; }

                        int assignmentBudget = SmartRecruitmentPopulation.BeginParallelBakeryAssignment(baker, availableSlots);
                        if (assignmentBudget <= 0)
                        { RecordBakeryMetrics(reservations, 0); continue; }

                        CandidateBeggars.Clear();
                        try
                        {
                            float bakeryX = baker.transform.position.x;
                            int iterationOrder = 0;
                            foreach (Beggar candidate in kingdom.Beggars)
                            {
                                int currentOrder = iterationOrder++;
                                if (!IsEligibleCandidate(candidate, scene.handle)) continue;
                                CandidateBeggars.Add(new BeggarCandidate
                                {
                                    Beggar = candidate,
                                    Distance = Math.Abs(candidate.transform.position.x - bakeryX),
                                    IterationOrder = currentOrder
                                });
                            }
                            CandidateBeggars.Sort(CandidateOrder);
                            int candidateIndex = 0;

                            for (int i = 0; i < assignmentBudget; i++)
                            {
                                // ComeToBaker only removes the Beggar from its camp; AddBeggar
                                // only updates Baker._beggars. Neither changes shop slots inside
                                // this synchronous pass, so reuse the one live native stock read.
                                if (reservations.Count >= nativeCapacity) break;

                                Beggar beggar = null;
                                while (candidateIndex < CandidateBeggars.Count)
                                {
                                    Beggar candidate = CandidateBeggars[candidateIndex++].Beggar;
                                    if (!IsEligibleCandidate(candidate, scene.handle)) continue;
                                    beggar = candidate;
                                    break;
                                }
                                if (beggar == null) break;

                                // ComeToBaker is the native reservation/movement transition. Its
                                // Harmony population guard consumes this batch's shared budget.
                                beggar.ComeToBaker(baker);
                                if (!beggar.hasFoundBaker) continue;
                                baker.AddBeggar(beggar);
                                SmartRecruitmentPopulation.CompleteParallelBakeryAssignment(beggar, baker);
                                madeAssignments++;
                            }
                        }
                        finally
                        {
                            SmartRecruitmentPopulation.EndParallelBakeryAssignment();
                            CandidateBeggars.Clear();
                        }

                        RecordBakeryMetrics(reservations, madeAssignments);
                    }
                    catch (Exception ex)
                    {
                        if (Plugin.LogSource != null && Time.unscaledTime >= _nextWarning)
                        {
                            _nextWarning = Time.unscaledTime + 10f;
                            Plugin.LogSource.LogWarning("Parallel Bakery reservation pass deferred safely: " +
                                ex.GetType().Name + ": " + ex.Message);
                        }
                        SmartRecruitmentPopulation.EndParallelBakeryAssignment();
                        CandidateBeggars.Clear();
                    }
                }
            }
        }

        private static void RecordBakeryMetrics(List<Beggar> reservations, int madeAssignments)
        {
            if (!RuntimePerformanceDiagnostics.IsActive || reservations == null) return;
            int enRoute = 0;
            for (int i = 0; i < reservations.Count; i++)
            {
                Beggar current = reservations[i];
                if (current == null || !current.hasFoundBaker) continue;
                try
                {
                    if (!GameAccess.Read<bool>(current, "_isEating")) enRoute++;
                }
                catch { enRoute++; }
            }
            RuntimePerformanceDiagnostics.RecordBakeryPipeline(madeAssignments, enRoute, reservations.Count);
        }
    }
}
