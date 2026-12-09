using System;
using System.Collections.Generic;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.Attributes;
using UnityEngine;

namespace BetterKingdom.Collectors
{
    public sealed class CollectorNPC : MonoBehaviour
    {
        internal static readonly List<CollectorNPC> Active = new List<CollectorNPC>();
        internal string SectorKey { get; private set; }
        [HideFromIl2Cpp]
        internal CollectorState State { get; private set; }
        internal Farmer Farmer { get; private set; }
        internal Wallet Wallet { get; private set; }
        [HideFromIl2Cpp]
        internal CollectorEconomy Economy { get; private set; }
        internal int Identity { get; private set; }
        internal int StartingWalletCoins { get; private set; }
        internal bool EconomyValid { get; private set; }
        internal bool HasPendingPickup { get { return _pendingPickupEvents != 0; } }

        private Mover _mover;
        private CollectorGraphics.EquipmentBinding _visualBinding;
        private float _sectorLeft;
        private float _sectorRight;
        private float _patrolTarget = float.NaN;
        private bool _hasSector;
        private bool _eligibleToCollect;
        private float _lastGoal = float.NaN;
        private float _nextGoalRetry;
        private float _nextVisualUpdate;
        private float _nextEconomyReconcile;
        private float _nextCoinScan;
        private float _pendingPickupSince;
        private int _observedCoins;
        private int _pendingPickupEvents;
        private DroppableCurrency _targetCoin;
        private int _targetCoinInstanceId;
        private bool _reportedEconomyFailure;
        private bool _reportedCoinTargetFailure;
        private bool _oldCanGrabCoins;
        private bool _oldCanGrabCoinCurrency;
        private bool _oldOnlyGrabPlayerCoins;
        private bool _changedPickupPermissions;
        private Il2CppSystem.Action<DroppableCurrency> _pickupHandler;
        private readonly Dictionary<int, int> _seenCoinFrames = new Dictionary<int, int>();
        private readonly List<int> _expiredCoinFrameIds = new List<int>(32);

        internal bool NavigationReady { get { return _mover != null; } }

        public CollectorNPC(IntPtr ptr) : base(ptr) { }

        private void OnEnable()
        {
            if (!Active.Contains(this)) Active.Add(this);
            BindNativeComponents();
            _visualBinding = CollectorGraphics.AttachCollectorEquipment(gameObject, State);
            VillageHUDRenderer.InvalidateStatistics();
        }

        private void OnDisable()
        {
            Active.Remove(this);
            _eligibleToCollect = false;
            ReleaseTargetCoin();
            UnbindWallet();
            _visualBinding = null;
            VillageHUDRenderer.InvalidateStatistics();
        }

        [HideFromIl2Cpp]
        internal bool TryGetHudEconomy(out int carrying, out long commissionBanked)
        {
            carrying = 0;
            commissionBanked = 0;
            if (!EconomyValid || Economy == null || Wallet == null || HasPendingPickup ||
                !Economy.IsBalanced || !WalletMatchesExpected()) return false;
            int nativeCoins = Wallet.GetCurrency(CurrencyType.Coins);
            if (nativeCoins < 0 || Economy.CommissionDeposited < 0) return false;
            carrying = nativeCoins;
            commissionBanked = Economy.CommissionDeposited;
            return true;
        }

        private void Update()
        {
            using (RuntimePerformanceDiagnostics.Measure(PerformanceSubsystem.CollectorAI))
            {
            if (Time.unscaledTime >= _nextVisualUpdate)
            {
                _nextVisualUpdate = Time.unscaledTime + 0.1f;
                if (!CollectorGraphics.IsBindingUsable(_visualBinding))
                    _visualBinding = CollectorGraphics.AttachCollectorEquipment(gameObject, State);
                CollectorGraphics.UpdateCollectorEquipment(_visualBinding, State, _mover != null && _mover.movingToGoal);
            }
            if (Managers.IsP2Active || !Plugin.EconomyIntegrationReady)
            {
                if (_pickupHandler != null) UnbindWallet();
                return;
            }
            if (!EconomyValid || Wallet == null) return;
            if (Time.unscaledTime < _nextEconomyReconcile) return;
            _nextEconomyReconcile = Time.unscaledTime + 0.25f;
            try { BindWalletPickup(); EnsureCurrentWallet(); ReconcilePhysicalPickupEvents(); }
            catch (Exception ex) { FreezeEconomy("wallet reconciliation failed: " + ex.GetType().Name); }
            }
        }

        internal void InitializeNew()
        {
            BindNativeComponents();
            if (Economy == null) Economy = new CollectorEconomy();
            if (Wallet == null)
            {
                FreezeEconomy("Farmer wallet unavailable.");
                return;
            }
            Identity = GetIdentity(Farmer);
            StartingWalletCoins = Wallet.GetCurrency(CurrencyType.Coins);
            _observedCoins = StartingWalletCoins;
            EconomyValid = Identity > 0 && StartingWalletCoins >= 0;
            if (!EconomyValid) FreezeEconomy("stable Farmer identity or starting balance unavailable.");
            BindWalletPickup();
        }

        [HideFromIl2Cpp]
        internal bool Restore(CollectorRecord record)
        {
            if (record == null || !record.IsValid() || record.PendingAmount != 0) return false;
            BindNativeComponents();
            if (Farmer == null || Wallet == null || GetIdentity(Farmer) != record.Identity) return false;
            long expected;
            try { expected = checked((long)record.StartingWalletCoins + record.GrossCollected - record.NetPaid - record.CommissionDeposited); }
            catch (OverflowException) { return false; }
            int actual = Wallet.GetCurrency(CurrencyType.Coins);
            if (expected < 0 || expected > int.MaxValue || actual != expected)
            {
                FreezeEconomy("saved ledger does not match the native Farmer wallet; reattachment withheld.");
                return false;
            }
            var economy = new CollectorEconomy();
            if (!economy.Restore(record)) return false;
            Economy = economy;
            Identity = record.Identity;
            SectorKey = record.SectorKey;
            StartingWalletCoins = record.StartingWalletCoins;
            _observedCoins = actual;
            EconomyValid = true;
            BindWalletPickup();
            return true;
        }

        [HideFromIl2Cpp]
        internal bool Capture(CollectorRecord record)
        {
            if (record == null || !EconomyValid || Farmer == null || Wallet == null || Economy == null || HasPendingPickup) return false;
            if (Economy.PendingId.HasValue || GetIdentity(Farmer) != Identity) return false;
            if (Plugin.EconomyIntegrationReady && Wallet.GetCurrency(CurrencyType.Coins) != _observedCoins) return false;
            record.Identity = Identity;
            record.SectorKey = SectorKey ?? "";
            record.StartingWalletCoins = StartingWalletCoins;
            Economy.Capture(record);
            return record.IsValid();
        }

        internal bool CanAcceptPhysicalCoin(DroppableCurrency coin)
        {
            if (Managers.IsP2Active || !Plugin.EconomyIntegrationReady || !EconomyValid || Wallet == null || coin == null || coin.gameObject == null) return false;
            if (!_hasSector || !_eligibleToCollect || !Managers.InstExists) return false;
            var managers = Managers.Inst;
            var kingdom = managers == null ? null : managers.kingdom;
            if (kingdom == null || !kingdom.isDaytime || !kingdom.isSafe) return false;
            float coinX = coin.transform.position.x;
            bool insideSector = !float.IsNaN(coinX) && !float.IsInfinity(coinX) && coinX >= _sectorLeft && coinX <= _sectorRight;
            if (!CollectorRules.IsEligibleWildlifeCoin(
                coin.CurrencyType == CurrencyType.Coins,
                !coin.pickedUp,
                !coin._moving && coin._hasHitGround,
                coin.droppedBy == DropType.Wildlife,
                insideSector,
                kingdom.isDaytime,
                kingdom.isSafe)) return false;
            return Economy.IsBalanced && Wallet.GetCurrency(CurrencyType.Coins) == _observedCoins;
        }

        internal void ObserveNativePickup(DroppableCurrency coin)
        {
            if (!CanAcceptPickupEvent(coin)) return;
            int instanceId = coin.GetInstanceID();
            int lastFrame;
            if (_seenCoinFrames.TryGetValue(instanceId, out lastFrame) && lastFrame == Time.frameCount) return;
            _seenCoinFrames[instanceId] = Time.frameCount;
            if (_seenCoinFrames.Count > 256)
            {
                _expiredCoinFrameIds.Clear();
                foreach (var pair in _seenCoinFrames)
                    if (Time.frameCount - pair.Value > 2) _expiredCoinFrameIds.Add(pair.Key);
                for (int i = 0; i < _expiredCoinFrameIds.Count; i++)
                    _seenCoinFrames.Remove(_expiredCoinFrameIds[i]);
            }
            _pendingPickupEvents++;
            if (_pendingPickupEvents == 1) _pendingPickupSince = Time.unscaledTime;
        }

        [HideFromIl2Cpp]
        internal void Assign(ProtectedSector sector)
        {
            ReleaseTargetCoin();
            SectorKey = sector == null ? null : sector.Key;
            _hasSector = sector != null;
            _nextCoinScan = 0f;
            _eligibleToCollect = false;
            _lastGoal = float.NaN;
            _nextGoalRetry = 0f;
            _patrolTarget = float.NaN;
            if (sector != null) { _sectorLeft = sector.Left; _sectorRight = sector.Right; }
        }
        [HideFromIl2Cpp]
        internal bool HasSector(ProtectedSector sector) { return sector != null && string.Equals(SectorKey, sector.Key, StringComparison.Ordinal); }

        [HideFromIl2Cpp]
        internal void Tick(Kingdom kingdom, Banker banker, ProtectedSector sector)
        {
            if (kingdom == null || _mover == null || Managers.IsP2Active) return;
            bool hasSector = sector != null;
            float x = transform.position.x;
            bool atSector = hasSector && x >= sector.Left && x <= sector.Right;
            bool atBanker = banker != null && Mathf.Abs(x - banker.transform.position.x) <= 1.25f;
            _eligibleToCollect = hasSector && kingdom.isDaytime && kingdom.isSafe;
            _hasSector = hasSector;
            if (hasSector) { _sectorLeft = sector.Left; _sectorRight = sector.Right; }
            State = CollectorAI.Decide(hasSector, kingdom.isDaytime, kingdom.isSafe, atSector, atBanker);

            if (atBanker && Plugin.DepositsReady && TryDepositCommission(banker))
                State = CollectorState.Depositing;

            float target;
            if (!kingdom.isDaytime || !kingdom.isSafe || !hasSector)
            {
                ReleaseTargetCoin();
                _patrolTarget = float.NaN;
                if (banker != null) target = banker.transform.position.x;
                else
                {
                    try { target = kingdom.CampfireWorldPosition; }
                    catch (Exception ex) { Warn("Campfire target is not ready: " + ex.GetType().Name); return; }
                }
            }
            else if (TryGetCoinTarget(x, out target))
            {
                _patrolTarget = float.NaN;
            }
            else
            {
                target = sector.Center;
                if (atSector)
                {
                    float margin = Mathf.Min(0.35f, (sector.Right - sector.Left) * 0.1f);
                    float leftGoal = sector.Left + margin;
                    float rightGoal = sector.Right - margin;
                    if (rightGoal >= leftGoal)
                    {
                        float reachThreshold = Mathf.Min(0.35f, (rightGoal - leftGoal) * 0.12f);
                        if (float.IsNaN(_patrolTarget))
                            _patrolTarget = Mathf.Abs(x - leftGoal) < Mathf.Abs(x - rightGoal) ? rightGoal : leftGoal;
                        else if (Mathf.Abs(x - _patrolTarget) <= reachThreshold)
                            _patrolTarget = Mathf.Abs(x - leftGoal) < Mathf.Abs(x - rightGoal) ? rightGoal : leftGoal;
                        target = _patrolTarget;
                    }
                }
            }

            bool goalChanged = float.IsNaN(_lastGoal) || Mathf.Abs(target - _lastGoal) > 0.4f;
            bool awayFromGoal = !Mathf.Approximately(x, target);
            bool retryGoal = awayFromGoal && !_mover.movingToGoal && Time.unscaledTime >= _nextGoalRetry;
            if (goalChanged || retryGoal)
            {
                float speed = _mover.Speed;
                if (speed > 0f && !float.IsNaN(speed) && !float.IsInfinity(speed))
                {
                    _mover.SetGoal(target, speed);
                    _lastGoal = target;
                    _nextGoalRetry = Time.unscaledTime + 2f;
                }
            }
        }

        [HideFromIl2Cpp]
        private bool TryGetCoinTarget(float currentX, out float targetX)
        {
            targetX = currentX;
            if (!_eligibleToCollect || !EconomyValid || !Plugin.EconomyIntegrationReady || Managers.IsP2Active)
            { ReleaseTargetCoin(); return false; }

            int collectorId = GetInstanceID();
            if (_targetCoin != null)
            {
                try
                {
                    if (_targetCoin.GetInstanceID() == _targetCoinInstanceId &&
                        CanAcceptPhysicalCoin(_targetCoin) && CollectorCoinClaims.TryClaim(_targetCoinInstanceId, collectorId))
                    {
                        targetX = _targetCoin.transform.position.x;
                        return true;
                    }
                }
                catch (Exception ex) { ReportCoinTargetFailure(ex); }
                ReleaseTargetCoin();
            }

            if (Time.unscaledTime < _nextCoinScan) return false;
            _nextCoinScan = Time.unscaledTime + 1.5f;
            try
            {
                var coins = CollectorCoinClaims.GetWorldCoinSnapshot();
                DroppableCurrency nearest = null;
                int nearestId = 0;
                float nearestDistance = float.PositiveInfinity;
                for (int i = 0; i < coins.Count; i++)
                {
                    DroppableCurrency coin = coins[i];
                    if (coin == null || !CanAcceptPhysicalCoin(coin)) continue;
                    int coinId = coin.GetInstanceID();
                    if (CollectorCoinClaims.IsClaimedByOther(coinId, collectorId)) continue;
                    float distance = Mathf.Abs(coin.transform.position.x - currentX);
                    if (distance < nearestDistance)
                    { nearest = coin; nearestId = coinId; nearestDistance = distance; }
                }
                if (nearest == null || !CollectorCoinClaims.TryClaim(nearestId, collectorId)) return false;
                _targetCoin = nearest;
                _targetCoinInstanceId = nearestId;
                targetX = nearest.transform.position.x;
                return true;
            }
            catch (Exception ex)
            {
                ReportCoinTargetFailure(ex);
                ReleaseTargetCoin();
                return false;
            }
        }

        [HideFromIl2Cpp]
        private void ReleaseTargetCoin()
        {
            int coinId = _targetCoinInstanceId;
            _targetCoin = null;
            _targetCoinInstanceId = 0;
            _lastGoal = float.NaN;
            if (coinId != 0) CollectorCoinClaims.Release(coinId, GetInstanceID());
        }

        [HideFromIl2Cpp]
        private void ReportCoinTargetFailure(Exception exception)
        {
            if (_reportedCoinTargetFailure) return;
            _reportedCoinTargetFailure = true;
            Warn("wildlife coin target lookup failed; native sector patrol remains active: " + exception.GetType().Name);
        }

        internal bool TryTransferTo(Player player)
        {
            if (!Plugin.EconomyIntegrationReady || !EconomyValid || player == null || Managers.IsP2Active || Wallet == null || Economy == null) return false;
            if (!Managers.InstExists) return false;
            var managers = Managers.Inst;
            var kingdom = managers == null ? null : managers.kingdom;
            if (kingdom == null || player != kingdom.playerOne) return false;
            Wallet recipient = player.wallet;
            if (recipient == null || recipient == Wallet || !recipient.CanGrabCurrency(CurrencyType.Coins)) return false;
            bool transferred = TransferOneCoin(recipient);
            if (transferred) { State = CollectorState.InteractingWithPlayer; VillageHUDRenderer.InvalidateStatistics(); }
            return transferred;
        }

        internal bool TryDepositCommission(Banker banker)
        {
            return false;
        }

        internal static int GetIdentity(Farmer farmer)
        {
            if (farmer == null) return -1;
            var component = farmer.GetComponent(Il2CppType.Of<PersistentId>());
            var persistentId = component == null ? null : component.TryCast<PersistentId>();
            return persistentId == null ? -1 : persistentId.Id;
        }

        internal static void DetachAll()
        {
            var copy = Active.ToArray();
            foreach (var collector in copy)
            {
                if (collector == null) continue;
                var visual = collector.transform.Find(CollectorGraphics.BagVisualName);
                if (visual != null) UnityEngine.Object.Destroy(visual.gameObject);
                visual = collector.transform.Find(CollectorGraphics.UniformVisualName);
                if (visual != null) UnityEngine.Object.Destroy(visual.gameObject);
                UnityEngine.Object.Destroy(collector);
            }
            Active.Clear();
        }

        private void BindNativeComponents()
        {
            var farmerComponent = GetComponent(Il2CppType.Of<Farmer>());
            Farmer = farmerComponent == null ? null : farmerComponent.TryCast<Farmer>();
            Wallet = Farmer == null ? null : Farmer._wallet;
            var moverComponent = GetComponent(Il2CppType.Of<Mover>());
            _mover = moverComponent == null ? null : moverComponent.TryCast<Mover>();
        }

        private void EnsureCurrentWallet()
        {
            Wallet current = Farmer == null ? null : Farmer._wallet;
            if (current == Wallet) return;
            UnbindWallet();
            Wallet = current;
            if (Wallet == null || !WalletMatchesExpected())
            {
                FreezeEconomy("Farmer Wallet changed without a matching saved balance.");
                return;
            }
            _observedCoins = Wallet.GetCurrency(CurrencyType.Coins);
            BindWalletPickup();
        }

        private void BindWalletPickup()
        {
            if (!Plugin.EconomyIntegrationReady || Managers.IsP2Active || Wallet == null || _pickupHandler != null) return;
            try
            {
                if (Economy == null) Economy = new CollectorEconomy();
                if (Identity <= 0) Identity = GetIdentity(Farmer);
                if (StartingWalletCoins < 0) StartingWalletCoins = Wallet.GetCurrency(CurrencyType.Coins);
                if (_observedCoins < 0) _observedCoins = Wallet.GetCurrency(CurrencyType.Coins);
                EconomyValid = Identity > 0 && Economy.IsBalanced && WalletMatchesExpected();
                if (!EconomyValid) { FreezeEconomy("native wallet does not reconcile with the Collector ledger."); return; }

                _oldCanGrabCoins = Wallet.CanGrabCoins;
                _oldCanGrabCoinCurrency = Wallet.CanGrabCurrency(CurrencyType.Coins);
                _oldOnlyGrabPlayerCoins = Wallet.onlyGrabPlayerCoins;
                _changedPickupPermissions = true;
                Wallet.CanGrabCoins = true;
                Wallet.SetCanGrabCurrency(CurrencyType.Coins, true);
                Wallet.onlyGrabPlayerCoins = false;
                _pickupHandler = DelegateSupport.ConvertDelegate<Il2CppSystem.Action<DroppableCurrency>>(
                    (Action<DroppableCurrency>)OnNativeWalletPickup);
                Wallet.add_OnPickupCurrency(_pickupHandler);
            }
            catch (Exception ex)
            {
                UnbindWallet();
                FreezeEconomy("native Wallet pickup hook unavailable: " + ex.GetType().Name);
            }
        }

        private void UnbindWallet()
        {
            if (Wallet != null && _pickupHandler != null)
            {
                try { Wallet.remove_OnPickupCurrency(_pickupHandler); }
                catch (Exception ex) { Warn("could not detach native pickup callback: " + ex.GetType().Name); }
            }
            _pickupHandler = null;
            if (Wallet != null && _changedPickupPermissions)
            {
                try { Wallet.SetCanGrabCurrency(CurrencyType.Coins, _oldCanGrabCoinCurrency); }
                catch (Exception ex) { Warn("could not restore native coin permission: " + ex.GetType().Name); }
                try { Wallet.CanGrabCoins = _oldCanGrabCoins; }
                catch (Exception ex) { Warn("could not restore native coin pickup flag: " + ex.GetType().Name); }
                try { Wallet.onlyGrabPlayerCoins = _oldOnlyGrabPlayerCoins; }
                catch (Exception ex) { Warn("could not restore native coin source filter: " + ex.GetType().Name); }
            }
            _changedPickupPermissions = false;
        }

        private void OnNativeWalletPickup(DroppableCurrency coin)
        {
            try
            {
                if (coin == null) return;
                int coinId = coin.GetInstanceID();
                if (!CollectorCoinClaims.IsClaimedBy(coinId, GetInstanceID())) return;
                ObserveNativePickup(coin);
                if (_targetCoinInstanceId == coinId) ReleaseTargetCoin();
                else CollectorCoinClaims.Release(coinId, GetInstanceID());
            }
            catch (Exception ex) { FreezeEconomy("native pickup callback failed: " + ex.GetType().Name); }
        }

        private bool CanAcceptPickupEvent(DroppableCurrency coin)
        {
            return Plugin.EconomyIntegrationReady && EconomyValid && Wallet != null && coin != null &&
                coin.CurrencyType == CurrencyType.Coins;
        }

        private void ReconcilePhysicalPickupEvents()
        {
            int current = Wallet.GetCurrency(CurrencyType.Coins);
            int delta = current - _observedCoins;
            if (delta < 0 || delta > _pendingPickupEvents)
            {
                FreezeEconomy("unclaimed wallet balance change detected; collection and transfers stopped.");
                return;
            }
            if (delta > 0)
            {
                for (int i = 0; i < delta; i++) Economy.RecordPhysicalCoin();
                _observedCoins = current;
                _pendingPickupEvents -= delta;
                VillageHUDRenderer.InvalidateStatistics();
                if (!Economy.IsBalanced || !WalletMatchesExpected())
                { FreezeEconomy("physical coin accounting failed to reconcile."); return; }
            }
            if (_pendingPickupEvents > 0 && Time.unscaledTime - _pendingPickupSince > 2f)
                FreezeEconomy("native pickup event did not match a one-coin wallet increase.");
        }

        private bool TransferOneCoin(Wallet recipient)
        {
            if (!WalletMatchesExpected() || recipient.GetCurrency(CurrencyType.Coins) == int.MaxValue) return false;
            Guid token;
            if (!Economy.TryBeginNetPayment(1, out token)) return false;
            int sourceBefore = Wallet.GetCurrency(CurrencyType.Coins);
            int recipientBefore = recipient.GetCurrency(CurrencyType.Coins);
            Wallet.RemoveCurrency(CurrencyType.Coins, 1);
            if (Wallet.GetCurrency(CurrencyType.Coins) != sourceBefore - 1)
            {
                RollBackWalletRemoval(sourceBefore);
                Economy.Cancel(token);
                return false;
            }
            try { recipient.AddCurrency(CurrencyType.Coins, 1); }
            catch (Exception ex)
            {
                RollBackWalletRemoval(sourceBefore);
                Economy.Cancel(token);
                FreezeEconomy("player wallet credit failed: " + ex.GetType().Name);
                return false;
            }
            int recipientAfter = recipient.GetCurrency(CurrencyType.Coins);
            if (recipientAfter != recipientBefore + 1)
            {
                int extra = recipientAfter - recipientBefore;
                if (extra > 0)
                {
                    try { recipient.RemoveCurrency(CurrencyType.Coins, extra); }
                    catch (Exception ex) { FreezeEconomy("player wallet rollback failed: " + ex.GetType().Name); }
                }
                RollBackWalletRemoval(sourceBefore);
                Economy.Cancel(token);
                return false;
            }
            if (!Economy.Commit(token))
            {
                try { recipient.RemoveCurrency(CurrencyType.Coins, 1); }
                catch (Exception ex) { FreezeEconomy("player wallet rollback failed: " + ex.GetType().Name); }
                RollBackWalletRemoval(sourceBefore);
                FreezeEconomy("player transfer could not commit consistently.");
                return false;
            }
            _observedCoins = Wallet.GetCurrency(CurrencyType.Coins);
            return WalletMatchesExpected();
        }

        private bool WalletMatchesExpected()
        {
            if (Wallet == null || Economy == null) return false;
            long expected;
            try { expected = checked((long)StartingWalletCoins + Economy.GrossCollected - Economy.NetPaid - Economy.CommissionDeposited); }
            catch (OverflowException) { return false; }
            return expected >= 0 && expected <= int.MaxValue && Wallet.GetCurrency(CurrencyType.Coins) == expected;
        }

        private void RollBackWalletRemoval(int originalBalance)
        {
            try
            {
                int current = Wallet.GetCurrency(CurrencyType.Coins);
                if (current < originalBalance) Wallet.AddCurrency(CurrencyType.Coins, originalBalance - current);
                if (Wallet.GetCurrency(CurrencyType.Coins) != originalBalance) FreezeEconomy("wallet rollback failed.");
            }
            catch (Exception ex) { FreezeEconomy("wallet rollback failed: " + ex.GetType().Name); }
        }

        private void Warn(string message)
        {
            if (Plugin.LogSource != null) Plugin.LogSource.LogWarning("Collector " + Identity + ": " + message);
        }

        private void FreezeEconomy(string reason)
        {
            EconomyValid = false;
            VillageHUDRenderer.InvalidateStatistics();
            if (_reportedEconomyFailure) return;
            _reportedEconomyFailure = true;
            if (Plugin.LogSource != null) Plugin.LogSource.LogWarning("Collector economy frozen for Farmer " + Identity + ": " + reason);
        }
    }
}
