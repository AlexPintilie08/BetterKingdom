using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Text;
using HarmonyLib;
using UnityEngine;

namespace BetterKingdom.Collectors
{
    /// <summary>
    /// Normalizes native guard-depth assignments for independent defensive Archers using measured
    /// solid-collider clearance. Native target math, movement, arrival, retreat and shooting remain
    /// authoritative after the assignment setter completes.
    /// </summary>
    internal static class IndependentArcherWallCorrection
    {
        private enum ArcherDiagnosticStage : byte
        {
            Observed,
            ExcludedInactive,
            ExcludedKnightEscort,
            ExcludedGuardSlot,
            ExcludedNotWallDefense,
            ExcludedPlayerControl,
            ExcludedRuntimeGate,
            ExcludedWorldNotReady,
            InvalidIdentity,
            InvalidTarget,
            NoActiveArrowAttack,
            InvalidProjectileData,
            MissingWall,
            WallNotIntact,
            WallSideMismatch,
            ColliderBlocked,
            PlannerRejected,
            NativeFallback,
            AnchorAssigned,
            Error
        }

        private enum NativeGuardReject : byte
        {
            Role = 0,
            Runtime = 1,
            World = 2,
            Wall = 3,
            Geometry = 4,
            Formula = 5,
            Commit = 6,
            Count = 7
        }

        private struct ArcherDiagnosticState
        {
            internal ArcherDiagnosticStage Stage;
            internal bool Eligible;
            internal bool HasActualX;
            internal float ActualX;
            internal bool IsRightSide;
            internal bool HasTargetX;
            internal float NativeTargetX;
            internal float DesiredTargetX;
            internal bool HasMoverGoal;
            internal float MoverGoalX;
            internal float NextMoverSampleAt;
            internal bool HasMoverRequest;
            internal float LastMoverRequestX;
            internal float LastObservedAt;
            internal bool HasNativeShootEligibility;
            internal bool NativeShootEligibility;
            internal bool GeometryValid;
            internal bool AnchorAssigned;
            internal bool ActualConverged;
            internal float WallClearance;
        }

        private sealed class PhysicalColliderCache
        {
            internal int OwnerId;
            internal int SceneHandle;
            internal int Revision;
            internal Collider2D[] Colliders;
            internal float NextRetryAt;
            internal bool SelectionFailed;
        }

        private struct SideWallBoundsCache
        {
            internal IntPtr WallPointer;
            internal int WallId;
            internal int SceneHandle;
            internal int Revision;
            internal float RefreshAt;
            internal bool HasBounds;
            internal Bounds Bounds;
        }

        private struct SideWallComponentCache
        {
            internal GameObject WallObject;
            internal int WallObjectId;
            internal IntPtr WallObjectPointer;
            internal int SceneHandle;
            internal Wall Component;
        }

        private struct KnightDefenseTargetState
        {
            internal IntPtr KnightPointer;
            internal IntPtr WallPointer;
            internal int SceneHandle;
            internal int GeometryRevision;
            internal Side Side;
            internal float TargetX;
        }

        private sealed class ArmySideDiagnostics
        {
            internal int IndependentArchers;
            internal int Knights;
            internal int Escorts;
            internal int OutsideArchers;
            internal int OutsideKnights;
            internal int OutsideEscorts;
            internal int UnsafeGoals;
            internal int NoIntactWall;
            internal int ColliderUnavailable;
            internal int NativeOtherState;
            internal bool HasSafeBoundary;
            internal float SafeBoundary;
            internal bool HasWallEdge;
            internal float WallInteriorEdge;
        }

        // This diagnostic is sampled at a low fixed cadence. Reuse its two accumulators
        // instead of allocating two objects every time the periodic army report runs.
        private static readonly ArmySideDiagnostics[] ArmySideSummary =
        {
            new ArmySideDiagnostics(), new ArmySideDiagnostics()
        };

        private struct SideEvents
        {
            internal int GoalIntercepted;
            internal int GoalApplied;
            internal int GoalOverwritten;
            internal int NativeFireCalls;
            internal int GoalWritesWhilePaused;
        }

        private struct TargetState
        {
            internal IntPtr ArcherPointer;
            internal IntPtr KingdomPointer;
            internal IntPtr WallPointer;
            internal IntPtr ArrowAttackPointer;
            internal IntPtr RangeTargetPointer;
            internal int Island;
            internal int GeometryRevision;
            internal float NativeTargetX;
            internal float AppliedTargetX;
            internal float WallX;
            internal float KingdomCenterX;
            internal float PhysicalPitch;
            internal float ColliderClearBoundaryX;
            internal bool HasColliderGeometry;
            internal int SharedPositionCount;
            internal int SharedPositionIndex;
            internal int ArcherColliderLayer;
            internal float ProjectileRange;
            internal float RangeTargetX;
            internal float RangeTargetY;
            internal float SafeMinX;
            internal float EffectiveMaxX;
            internal float NextPositionSample;
            internal float NextGoalCorrectionAt;
            internal float NextCompactGoalCorrectionAt;
            internal float NextRangeValidationAt;
            internal bool TargetWasInside;
            internal bool PositionWasInside;
            internal bool WasCorrected;
            internal bool IsDaytime;
            internal bool IsSharedPosition;
            internal bool IsRightSide;
            internal bool InEffectiveRange;
            internal bool NativeObstacleScreenClear;
            internal bool HasEffectiveInterval;
            internal string RangeReason;
        }

        private struct NativeGuardAssignment
        {
            internal Archer Instance;
            internal int ArcherId;
            internal IntPtr ArcherPointer;
            internal IntPtr KingdomPointer;
            internal IntPtr WallPointer;
            internal int SceneHandle;
            internal int GeometryRevision;
            internal Side Side;
            internal int OriginalDepth;
            internal float OriginalRandomOffset;
            internal float NormalizedRandomOffset;
            internal float TargetX;
            internal float ClearBoundaryX;
            internal float WallX;
            internal float GuardAnchorX;
            internal float MinimumWallDistance;
            internal float UnitSpacingAtWall;
            internal float AssignedAt;
            internal int NativeFireCalls;
        }

        internal struct NativeGuardPatchState
        {
            internal bool Applied;
            internal int OriginalDepth;
            internal float OriginalRandomOffset;
            internal float NormalizedRandomOffset;
            internal float TargetX;
            internal float ClearBoundaryX;
            internal float WallX;
            internal float GuardAnchorX;
            internal float MinimumWallDistance;
            internal float UnitSpacingAtWall;
            internal IntPtr KingdomPointer;
            internal IntPtr WallPointer;
            internal int SceneHandle;
            internal int GeometryRevision;
            internal Side Side;
            internal RuntimePerformanceDiagnostics.Scope Timing;
        }

        private static readonly Dictionary<int, TargetState> Targets = new Dictionary<int, TargetState>(64);
        private static readonly Dictionary<IntPtr, PhysicalColliderCache> ArcherBodyColliders =
            new Dictionary<IntPtr, PhysicalColliderCache>(128);
        private static readonly Dictionary<IntPtr, PhysicalColliderCache> WallObstacleColliders =
            new Dictionary<IntPtr, PhysicalColliderCache>(8);
        private static readonly SideWallBoundsCache[] SideWallBounds = new SideWallBoundsCache[2];
        private static readonly SideWallComponentCache[] SideWallComponents = new SideWallComponentCache[2];
        private static readonly Dictionary<int, KnightDefenseTargetState> KnightDefenseTargets =
            new Dictionary<int, KnightDefenseTargetState>(16);
        private static readonly Dictionary<int, Archer> TrackedArchers = new Dictionary<int, Archer>(64);
        private static readonly List<int> TrackedArcherIds = new List<int>(64);
        private static readonly Dictionary<int, int> TrackedArcherIndex = new Dictionary<int, int>(64);
        private static readonly Dictionary<IntPtr, int> ArcherByMoverPointer = new Dictionary<IntPtr, int>(64);
        private static readonly Dictionary<int, IntPtr> MoverPointerByArcherId = new Dictionary<int, IntPtr>(64);
        private static readonly List<int> StaleArcherIds = new List<int>(32);
        private static readonly HashSet<int> DiagnosticArcherIds = new HashSet<int>();
        private static readonly HashSet<int> LeftSharedPositionIds = new HashSet<int>();
        private static readonly HashSet<int> RightSharedPositionIds = new HashSet<int>();
        private static readonly HashSet<int> DeferredArcherIds = new HashSet<int>();
        private static readonly HashSet<int> ShootingEligibleArcherIds = new HashSet<int>();
        private static readonly HashSet<int> UnresolvedArcherIds = new HashSet<int>();
        private static readonly Dictionary<int, ArcherDiagnosticState> ArcherDiagnostics =
            new Dictionary<int, ArcherDiagnosticState>(128);
        private static readonly Dictionary<int, NativeGuardAssignment> NativeGuardAssignments =
            new Dictionary<int, NativeGuardAssignment>(256);
        private static readonly List<int> NativeGuardAssignmentIds = new List<int>(256);
        private static readonly Dictionary<int, int> NativeGuardAssignmentIndices = new Dictionary<int, int>(256);
        private static readonly List<int> StaleNativeGuardIds = new List<int>(32);
        private const float FormationRefreshInterval = 0.2f;
        private const float CompactGoalRetryInterval = 0.8f;
        private const int FormationWorkPerTick = 20;
        private const float NativeGuardSampleInterval = 0.5f;
        private const float NativeGuardSummaryInterval = 30f;
        private const float ArcherSideBalanceCheckSeconds = 2f;
        private const float ArcherSideBalanceCooldownSeconds = 15f;
        private const float KnightSideBalanceCooldownSeconds = 20f;
        private const int NativeGuardSampleBatch = 32;
        private const float SharedWallBoundsRefreshInterval = 1f;
        private static int _kingdomId;
        private static int _island = -1;
        private static IntPtr _kingdomPointer;
        private static int _geometryRevision;
        private static int _trackedArcherCursor;
        private static int _bodyLayer = -1;
        private static int _obstacleLayer = -1;
        private static int _obstacleMask;
        private static SideEvents _leftEvents;
        private static SideEvents _rightEvents;
        private static float _nextDiagnosticAt;
        private static int _pendingObservations;
        private static int _pendingCorrections;
        private static float _nextGoalDiagnosticAt;
        private static float _nextClusterDiagnosticAt;
        private static string _lastDiagnostic;
        private static bool _failureLogged;
        private static bool _checkingNativeArcherReturn;
        private static int _clusterEligible;
        private static int _clusterAssigned;
        private static int _clusterConverged;
        private static int _clusterCanShoot;
        private static int _clusterInEffectiveRange;
        private static int _clusterObstacleScreenClear;
        private static int _clusterFiringEvents;
        private static int _clusterGoalCorrections;
        private static int _clusterShootingDeferrals;
        private static int _clusterUnresolvedColliderConditions;
        private static int _clusterNativeGoalOverrides;
        private static int _clusterGoalOverridesDeferredForFiring;
        private static int _clusterSeparated;
        private static int _diagnosticWallTargetCalls;
        private static int _diagnosticNativeArcherCount = -1;
        private static int _diagnosticMoverGoalRequests;
        private static int _diagnosticNativeSetGoalRequests;
        private static int _diagnosticNoHagletRequests;
        private static int _diagnosticMoverGoalRequestsWithoutAnchor;
        private static int _diagnosticNativeMoverGoalWrites;
        private static int _diagnosticShootingEligible;
        private static float _diagnosticKingdomCenterX;
        private static float _nextColliderInventoryAt;
        private static string _lastColliderInventory;
        private static int _nativeDepthKingdomId;
        private static int _nativeDepthIsland = -1;
        private static IntPtr _nativeDepthKingdomPointer;
        private static bool _nativeDepthRedistributionPending;
        private static float _nextNativeDepthRedistributionAt;
        private static float _nextNativeDepthSampleAt;
        private static float _nextNativeDepthSummaryAt;
        private static float _nextArcherSideBalanceCheckAt;
        private static float _nextArcherSideBalanceAt;
        private static float _nextKnightSideBalanceCheckAt;
        private static float _nextKnightSideBalanceAt;
        private static int _nativeDepthSampleCursor;
        private static readonly int[] _nativeGuardRejects = new int[(int)NativeGuardReject.Count];
        private static int _nativeKnightGoToWallState = int.MinValue;
        private static int _nativeGuardAssignmentCalls;
        private static int _nativeGuardAssignmentAccepted;
        private static int _nativeGuardMaximumOriginalDepth;
        private static float _nativeGuardOriginalRandomMin = float.PositiveInfinity;
        private static float _nativeGuardOriginalRandomMax = float.NegativeInfinity;
        private static int _nativeGuardLeftAssignments;
        private static int _nativeGuardRightAssignments;
        private static int _nativeGuardLeftDepthNonzero;
        private static int _nativeGuardRightDepthNonzero;
        private static int _nativeGuardSamples;
        private static int _nativeGuardConverged;
        private static int _nativeGuardGoalMismatch;
        private static int _nativeGuardWallOverlap;
        private static int _nativeGuardLeftFired;
        private static int _nativeGuardRightFired;
        private static int _nativeDepthRedistributions;
        private static readonly int[] _knightGeometryRefusals = new int[2];
        private static readonly int[] _knightMissingWallRefusals = new int[2];
        private static readonly int[] _knightStateRefusals = new int[2];
        private static readonly HashSet<int>[] CorrectedArchersBySide =
            { new HashSet<int>(), new HashSet<int>() };
        private static readonly HashSet<int>[] CorrectedKnightsBySide =
            { new HashSet<int>(), new HashSet<int>() };
        private static readonly HashSet<int>[] ReconciledKnightGoalsBySide =
            { new HashSet<int>(), new HashSet<int>() };
        private static float _nativeGuardLeftActualMin = float.PositiveInfinity;
        private static float _nativeGuardLeftActualMax = float.NegativeInfinity;
        private static float _nativeGuardRightActualMin = float.PositiveInfinity;
        private static float _nativeGuardRightActualMax = float.NegativeInfinity;
        private static float _nativeGuardLeftTargetMin = float.PositiveInfinity;
        private static float _nativeGuardLeftTargetMax = float.NegativeInfinity;
        private static float _nativeGuardRightTargetMin = float.PositiveInfinity;
        private static float _nativeGuardRightTargetMax = float.NegativeInfinity;
        private static float _leftTargetMinX = float.PositiveInfinity;
        private static float _leftTargetMaxX = float.NegativeInfinity;
        private static float _rightTargetMinX = float.PositiveInfinity;
        private static float _rightTargetMaxX = float.NegativeInfinity;
        private static float _leftActualMinX = float.PositiveInfinity;
        private static float _leftActualMaxX = float.NegativeInfinity;
        private static float _rightActualMinX = float.PositiveInfinity;
        private static float _rightActualMaxX = float.NegativeInfinity;
        private static float _leftSafeMinX = float.PositiveInfinity;
        private static float _leftEffectiveMaxX = float.NegativeInfinity;
        private static float _rightSafeMinX = float.PositiveInfinity;
        private static float _rightEffectiveMaxX = float.NegativeInfinity;
        private static int _leftColliderLayer = -1;
        private static int _rightColliderLayer = -1;
        private static string _lastRangeReason;
        private static double _leftWallDistanceTotal;
        private static double _rightWallDistanceTotal;
        private static int _leftWallDistanceSamples;
        private static int _rightWallDistanceSamples;

        private static bool TryReadNativeState(Component agent, out int state)
        {
            state = 0;
            if (agent is Knight knight)
            {
                StateMachine stateMachine = GameAccess.Read<StateMachine>(knight, "_fsm");
                if (stateMachine == null) return false;
                state = stateMachine.Current;
                return true;
            }
            var behaviour = agent == null ? null : GameAccess.Read<object>(agent, "behaviour");
            var haglet = behaviour == null ? null : behaviour.TryCast<Coatsink.Common.Haglet>();
            if (haglet == null) return false;
            state = haglet.latestGoto;
            return true;
        }

        private static bool OwnsNativeWallDefense(Archer archer, Kingdom kingdom)
        {
            if (archer == null || kingdom == null || GameAccess.Read<bool>(kingdom, "_hasOverrideGuardPosition")) return false;
            if (!TryReadNativeState(archer, out int state)) return false;
            if (state == GameAccess.ReadConstant<int>(typeof(Archer), "GoToWall")) return true;
            if (state != GameAccess.ReadConstant<int>(typeof(Archer), "Stand") || _checkingNativeArcherReturn)
                return false;
            // Stand is a defender only when the native return-to-wall predicate is true. Guard
            // this nested query because ShouldGoToWall itself calls GetWallTargetPos; the inner
            // postfix sees the guard and leaves that native predicate evaluation untouched.
            _checkingNativeArcherReturn = true;
            try { return GameAccess.Invoke<bool>(archer, "ShouldGoToWall"); }
            catch { return false; }
            finally { _checkingNativeArcherReturn = false; }
        }

        private static float NativeArrivalTolerance()
        {
            float epsilon = GameAccess.ReadConstant<float>(typeof(Mover), "PositionEpsilon");
            if (!Finite(epsilon) || epsilon <= 0f) return Physics2D.defaultContactOffset;
            float scale = Time.timeScale;
            float scaleFactor = scale > 2f ? scale / 2f : 1f;
            float tolerance = epsilon * scaleFactor;
            return Finite(tolerance) && tolerance > 0f ? tolerance : epsilon;
        }

        internal static void CorrectNativeWallTarget(Archer archer, ref float nativeTargetX)
        {
            if (Plugin.EnableIndependentArcherWallCorrection == null ||
                !Plugin.EnableIndependentArcherWallCorrection.Value || archer == null) return;
            int diagnosticId = BeginArcherDiagnostic(archer);

            using (RuntimePerformanceDiagnostics.Measure(PerformanceSubsystem.SmartArchers))
            {
                try
                {
                    if (archer.gameObject == null || !archer.gameObject.activeInHierarchy)
                    { UpdateArcherDiagnostic(diagnosticId, archer, ArcherDiagnosticStage.ExcludedInactive, false, null); return; }
                    if (archer.isKnightSoldier || GameAccess.Read<Knight>(archer, "_knight") != null)
                    { UpdateArcherDiagnostic(diagnosticId, archer, ArcherDiagnosticStage.ExcludedKnightEscort, false, null); return; }
                    if (archer.inGuardSlot || GameAccess.Read<GuardSlot>(archer, "_guardSlot") != null)
                    { UpdateArcherDiagnostic(diagnosticId, archer, ArcherDiagnosticStage.ExcludedGuardSlot, false, null); return; }
                    if (GameAccess.Invoke<bool>(archer, "ShouldPlayerControl"))
                    { UpdateArcherDiagnostic(diagnosticId, archer, ArcherDiagnosticStage.ExcludedPlayerControl, false, null); return; }
                    if (!Managers.InstExists || Managers.IsP2Active || !NetworkBigBoss.HasWorldAuth ||
                        Menu.IsMenuShown || Time.timeScale <= 0f)
                    { UpdateArcherDiagnostic(diagnosticId, archer, ArcherDiagnosticStage.ExcludedRuntimeGate, false, null); return; }

                    Managers managers = Managers.Inst;
                    Kingdom kingdom = managers == null ? null : managers.kingdom;
                    Game game = managers == null ? null : managers.game;
                    if (kingdom == null || game == null || !game.InPlayableState || game.currentLand < 0)
                    { UpdateArcherDiagnostic(diagnosticId, archer, ArcherDiagnosticStage.ExcludedWorldNotReady, false, null); return; }
                    if (!OwnsNativeWallDefense(archer, kingdom))
                    { UpdateArcherDiagnostic(diagnosticId, archer, ArcherDiagnosticStage.ExcludedNotWallDefense, false, null); return; }

                    int kingdomId = kingdom.GetInstanceID();
                    int island = game.currentLand;
                    IntPtr kingdomPointer = NativeObjectIdentity.Get(kingdom);
                    IntPtr archerPointer = NativeObjectIdentity.Get(archer);
                    int archerId = diagnosticId != 0 ? diagnosticId : archer.GetInstanceID();
                    if (kingdomId == 0 || kingdomPointer == IntPtr.Zero || archerPointer == IntPtr.Zero || archerId == 0)
                    {
                        UpdateArcherDiagnostic(archerId, archer, ArcherDiagnosticStage.InvalidIdentity, false, null);
                        return; // Negative Unity instance IDs are valid; only zero is treated as unavailable.
                    }

                    bool contextChanged = _kingdomId != kingdomId || _kingdomPointer != kingdomPointer || _island != island;
                    EnsureContext(kingdomId, kingdomPointer, island);
                    // EnsureContext may reset the prior island's diagnostic window. Re-add this
                    // observation after that reset so the first sample on a new island is kept.
                    if (contextChanged)
                        UpdateArcherDiagnostic(diagnosticId, archer, ArcherDiagnosticStage.Observed, false, null);
                    try { _diagnosticNativeArcherCount = kingdom.Archers == null ? -1 : kingdom.Archers.Count; }
                    catch { _diagnosticNativeArcherCount = -1; }
                    float centerX = kingdom.CampfireWorldPosition;
                    _diagnosticKingdomCenterX = centerX;
                    if (!Finite(centerX) || !Finite(nativeTargetX) || nativeTargetX == centerX)
                    { UpdateArcherDiagnostic(archerId, archer, ArcherDiagnosticStage.InvalidTarget, false, null); return; }
                    TrackArcher(archerId, archer);

                    bool rightSide = nativeTargetX > centerX;
                    Side side = rightSide ? Side.Right : Side.Left;
                    UpdateArcherDiagnostic(archerId, archer, ArcherDiagnosticStage.Observed, true, rightSide);

                    ArrowAttack activeAttack = GameAccess.ReadProperty<ArrowAttack>(archer, "ActiveArrowAttack");
                    if (activeAttack == null || NativeObjectIdentity.Get(activeAttack) == IntPtr.Zero)
                    {
                        UpdateArcherDiagnostic(archerId, archer, ArcherDiagnosticStage.NoActiveArrowAttack, true, rightSide);
                        CacheUnchangedTarget(kingdom, archer, archerId, archerPointer, IntPtr.Zero, island,
                            nativeTargetX, side, centerX, kingdom.IsWithinIntactWalls(nativeTargetX),
                            "active native ArrowAttack is unavailable; native guard target retained");
                        return;
                    }
                    if (!ArcherDefensePositionRules.TrySelectNormalShotRange(activeAttack.Range,
                            GameAccess.Read<float>(activeAttack, "_shotMagnitude"), GameAccess.Read<float>(activeAttack, "_arrowGravity"), out float projectileRange))
                    {
                        UpdateArcherDiagnostic(archerId, archer, ArcherDiagnosticStage.InvalidProjectileData, true, rightSide);
                        return;
                    }
                    Vector2 arrowOriginOffset = GameAccess.Read<Vector2>(activeAttack, "_arrowOriginOffset");
                    if (!Finite(projectileRange) || projectileRange <= 0f ||
                        !Finite(arrowOriginOffset.x) || !Finite(arrowOriginOffset.y))
                    {
                        UpdateArcherDiagnostic(archerId, archer, ArcherDiagnosticStage.InvalidProjectileData, true, rightSide);
                        CacheUnchangedTarget(kingdom, archer, archerId, archerPointer, IntPtr.Zero, island,
                            nativeTargetX, side, centerX, kingdom.IsWithinIntactWalls(nativeTargetX),
                            "active native projectile range/origin is invalid; native guard target retained");
                        return;
                    }

                    GameObject shootingTarget = GameAccess.Read<GameObject>(archer, "_shootingTarget");
                    Enemy shootingEnemy = shootingTarget == null ? null : shootingTarget.GetComponent<Enemy>();
                    bool hasActiveThreat = shootingTarget != null && shootingTarget.activeInHierarchy &&
                        shootingEnemy != null && Enemy.IsActiveThreat(shootingEnemy);
                    Vector3 shootingTargetPosition = hasActiveThreat ? shootingTarget.transform.position : Vector3.zero;
                    IntPtr targetPointer = hasActiveThreat ? NativeObjectIdentity.Get(shootingTarget) : IntPtr.Zero;
                    float targetX = hasActiveThreat ? shootingTargetPosition.x : 0f;
                    float targetY = hasActiveThreat ? shootingTargetPosition.y : 0f;
                    float now = Time.unscaledTime;
                    if (Targets.TryGetValue(archerId, out TargetState cached) &&
                        cached.ArcherPointer == archerPointer && cached.KingdomPointer == kingdomPointer &&
                        cached.Island == island && cached.GeometryRevision == _geometryRevision &&
                        cached.IsDaytime == kingdom.isDaytime && cached.NativeTargetX.Equals(nativeTargetX) &&
                        cached.ArrowAttackPointer == NativeObjectIdentity.Get(activeAttack) &&
                        cached.ProjectileRange.Equals(projectileRange) && cached.RangeTargetPointer == targetPointer &&
                        now < cached.NextRangeValidationAt &&
                        (!hasActiveThreat || (Math.Abs(cached.RangeTargetX - targetX) <= Math.Max(cached.PhysicalPitch, 0.001f) &&
                            Math.Abs(cached.RangeTargetY - targetY) <= Math.Max(cached.PhysicalPitch, 0.001f))))
                    {
                        UpdateArcherDiagnosticTargets(archerId, archer, nativeTargetX, cached.AppliedTargetX);
                        nativeTargetX = cached.AppliedTargetX;
                        SampleCurrentPosition(kingdom, archer, archerId, cached, out TargetState refreshed);
                        if (refreshed.IsSharedPosition)
                            TryMaintainCompactMoverGoal(kingdom, archer, ref refreshed);
                        else
                            TryReplanUnsafeNightGoal(kingdom, archer,
                                cached.NativeTargetX > centerX ? Side.Right : Side.Left,
                                cached.WallPointer, ref refreshed);
                        Targets[archerId] = refreshed;
                        return;
                    }

                    GameObject wallObject = kingdom.intactWall == null ? null : kingdom.intactWall[side];
                    if (wallObject == null || !wallObject.activeInHierarchy)
                    {
                        UpdateArcherDiagnostic(archerId, archer, ArcherDiagnosticStage.MissingWall, true, rightSide);
                        CacheUnchangedTarget(kingdom, archer, archerId, archerPointer, IntPtr.Zero, island,
                            nativeTargetX, side, centerX, false,
                            "native intact-wall reference is missing; target left unchanged");
                        return;
                    }

                    Wall wall = GetCachedWallComponent(wallObject, side);
                    if (wall == null || !wall.isIntact)
                    {
                        UpdateArcherDiagnostic(archerId, archer, ArcherDiagnosticStage.WallNotIntact, true, rightSide);
                        CacheUnchangedTarget(kingdom, archer, archerId, archerPointer, NativeObjectIdentity.Get(wallObject), island,
                            nativeTargetX, side, centerX, false,
                            "selected native wall is not intact; target left unchanged", wall);
                        return;
                    }

                    float wallX = wall.transform.position.x;
                    if (!Finite(wallX) || (rightSide ? wallX <= centerX : wallX >= centerX))
                    {
                        UpdateArcherDiagnostic(archerId, archer, ArcherDiagnosticStage.WallSideMismatch, true, rightSide);
                        CacheUnchangedTarget(kingdom, archer, archerId, archerPointer, NativeObjectIdentity.Get(wall), island,
                            nativeTargetX, side, centerX, false,
                            "native intact-wall geometry does not match target side; target left unchanged", wall);
                        return;
                    }

                    IntPtr wallPointer = NativeObjectIdentity.Get(wall);
                    if (wallPointer == IntPtr.Zero)
                    { UpdateArcherDiagnostic(archerId, archer, ArcherDiagnosticStage.MissingWall, true, rightSide); return; }

                    bool targetInside = kingdom.IsWithinIntactWalls(nativeTargetX);
                    float positionX = archer.transform.position.x;
                    bool positionInside = kingdom.IsWithinIntactWalls(positionX);
                    float appliedTargetX = nativeTargetX;
                    bool corrected = false;
                    bool sharedAssignment = false;
                    bool sharedPositionValid = false;
                    bool inEffectiveRange = false;
                    bool obstacleScreenClear = false;
                    float safeMinX = 0f;
                    float effectiveMaxX = 0f;
                    int sharedPositionCount = 0;
                    int sharedPositionIndex = ArcherDefensePositionRules.GetSharedDefensePositionIndex(archerId);
                    int archerColliderLayer = -1;
                    bool hasColliderGeometry = false;
                    bool rangePlanValid = false;
                    bool targetColliderClear = false;
                    bool sharedCandidateClear = false;
                    string geometryFailure = "not checked";
                    string reason = targetInside
                        ? "native wall target is inside intact walls; awaiting physical collider validation"
                        : "native target failed IsWithinIntactWalls";

                    if (TryGetColliderClearBoundary(kingdom, archer, wall, centerX, rightSide,
                            out float clearBoundaryX, out Bounds wallBounds, out float physicalPitch,
                            out int resolvedArcherColliderLayer, out geometryFailure))
                    {
                        hasColliderGeometry = true;
                        archerColliderLayer = resolvedArcherColliderLayer;
                        targetColliderClear = ArcherDefensePositionRules.IsColliderClear(
                            nativeTargetX, clearBoundaryX, rightSide);
                        bool targetBeyondWall = rightSide
                            ? nativeTargetX > wallBounds.min.x
                            : nativeTargetX < wallBounds.max.x;

                        var nativeGuard = kingdom.GetGuardPosition(GameAccess.Read<Side>(archer, "_guardSide"));
                        bool sameGuardSide = nativeGuard.Key == side;
                        float nearBoundaryX = clearBoundaryX;
                        bool frontRowValid = sameGuardSide &&
                            ArcherDefensePositionRules.TryResolveSharedNearBoundary(nativeGuard.Value,
                                GameAccess.Read<float>(archer, "_minDistanceFromWall"), clearBoundaryX, centerX, rightSide ? 1 : -1,
                                out nearBoundaryX);
                        bool nativeTargetSafe = targetInside && targetColliderClear && !targetBeyondWall &&
                            ArcherDefensePositionRules.IsBetweenCenterAndWall(centerX, nativeTargetX, wallX, rightSide);
                        float outerWallEdgeX = rightSide ? wallBounds.max.x : wallBounds.min.x;
                        bool observedOutsideThreat = hasActiveThreat &&
                            (rightSide ? targetX > outerWallEdgeX : targetX < outerWallEdgeX);
                        float nearShotOriginX = nearBoundaryX + (rightSide ? arrowOriginOffset.x : -arrowOriginOffset.x);
                        bool targetWithinNearRange = observedOutsideThreat && Finite(nearShotOriginX) &&
                            Math.Abs(targetX - nearShotOriginX) <= projectileRange;
                        float rangeThreatX = targetWithinNearRange ? targetX : outerWallEdgeX;

                        float sharedCandidate = nativeTargetX;
                        rangePlanValid = frontRowValid &&
                            ArcherDefensePositionRules.TryPlanSharedWallTarget(nearBoundaryX, outerWallEdgeX,
                                rangeThreatX, targetWithinNearRange, arrowOriginOffset.x, projectileRange,
                                rightSide ? 1 : -1, sharedPositionIndex, centerX,
                                kingdom.IsWithinIntactWalls, out sharedCandidate, out safeMinX,
                                out effectiveMaxX, out sharedPositionCount) &&
                            IsSafeSharedCandidate(kingdom, centerX, wallX, clearBoundaryX, wallBounds,
                                sharedCandidate, rightSide);

                        bool sharedCandidateValid = rangePlanValid;
                        if (sharedCandidateValid && targetWithinNearRange)
                        {
                            obstacleScreenClear = TryPassesNativeObstacleScreen(archer, activeAttack, shootingTarget,
                                sharedCandidate, targetX, rightSide);
                            if (!obstacleScreenClear)
                            {
                                // The crowd remains confined to three shared anchors. Try the
                                // other anchors (constant work) before retaining a native goal.
                                for (int candidateIndex = 0; candidateIndex < sharedPositionCount; candidateIndex++)
                                {
                                    if (candidateIndex == sharedPositionIndex % sharedPositionCount) continue;
                                    if (!ArcherDefensePositionRules.TryPlanSharedWallTarget(nearBoundaryX,
                                            outerWallEdgeX, rangeThreatX, true, arrowOriginOffset.x,
                                            projectileRange, rightSide ? 1 : -1, candidateIndex, centerX,
                                            kingdom.IsWithinIntactWalls, out float alternateCandidate,
                                            out _, out _, out _) ||
                                        !IsSafeSharedCandidate(kingdom, centerX, wallX, clearBoundaryX,
                                            wallBounds, alternateCandidate, rightSide) ||
                                        !TryPassesNativeObstacleScreen(archer, activeAttack, shootingTarget,
                                            alternateCandidate, targetX, rightSide)) continue;

                                    sharedCandidate = alternateCandidate;
                                    sharedPositionIndex = candidateIndex;
                                    obstacleScreenClear = true;
                                    break;
                                }
                            }
                            sharedCandidateValid = obstacleScreenClear;
                            reason = sharedCandidateValid
                                ? "shared native front-row anchor is within normal-shot range and its BestShot arc passed the native sampled Obstacles screen"
                                : "none of the shared anchors passed the native sampled obstacle screen for this target; safe native goal retained";
                        }
                        else if (sharedCandidateValid)
                        {
                            // With no currently reachable target, use native projectile range
                            // to the wall exterior as the conservative approach envelope.
                            reason = observedOutsideThreat
                                ? "live target is beyond the normal-shot envelope; shared native front-row anchors remain bounded for an approaching target at the outer wall edge"
                                : "no reachable live threat; shared native front-row anchors use normal-shot range to the outer wall edge";
                        }

                        sharedPositionValid = sharedCandidateValid;
                        sharedCandidateClear = sharedCandidateValid;
                        if (sharedCandidateValid)
                        {
                            UpdateArcherDiagnostic(archerId, archer, ArcherDiagnosticStage.AnchorAssigned, true, rightSide);
                            if (sharedPositionIndex >= 0 && sharedPositionIndex < sharedPositionCount)
                            {
                                if (rightSide) RightSharedPositionIds.Add(sharedPositionIndex);
                                else LeftSharedPositionIds.Add(sharedPositionIndex);
                            }
                        }
                        else
                            UpdateArcherDiagnostic(archerId, archer,
                                rangePlanValid ? ArcherDiagnosticStage.NativeFallback : ArcherDiagnosticStage.PlannerRejected,
                                true, rightSide);
                        inEffectiveRange = rangePlanValid &&
                            Math.Abs(rangeThreatX - (sharedCandidate + (rightSide ? arrowOriginOffset.x : -arrowOriginOffset.x)))
                                <= projectileRange + 0.0001f && (!targetWithinNearRange || obstacleScreenClear);
                        if (sharedCandidateValid && !sharedCandidate.Equals(nativeTargetX))
                        {
                            appliedTargetX = sharedCandidate;
                            sharedAssignment = true;
                            if (!obstacleScreenClear && !targetWithinNearRange)
                                reason += "; live obstacle screening awaits an outside target; no projectile hit is inferred";
                        }
                        else if (!sharedCandidateValid && nativeTargetSafe)
                        {
                            appliedTargetX = nativeTargetX;
                            inEffectiveRange = rangePlanValid && nativeTargetX >= safeMinX &&
                                nativeTargetX <= effectiveMaxX &&
                                Math.Abs(rangeThreatX - (nativeTargetX + (rightSide ? arrowOriginOffset.x : -arrowOriginOffset.x)))
                                    <= projectileRange + 0.0001f;
                            if (targetWithinNearRange && inEffectiveRange)
                                obstacleScreenClear = TryPassesNativeObstacleScreen(archer, activeAttack, shootingTarget,
                                    nativeTargetX, targetX, rightSide);
                            if (targetWithinNearRange)
                                inEffectiveRange &= obstacleScreenClear;
                            if (obstacleScreenClear && !sharedCandidateValid && targetWithinNearRange)
                                reason = "shared anchors failed the sampled obstacle screen; the safe native goal passed that screen for the current target";
                            else if (string.IsNullOrEmpty(reason) || reason.StartsWith("native wall target", StringComparison.Ordinal))
                                reason = !sameGuardSide
                                    ? "native goal retained because guard side differs from the active wall"
                                    : "native goal retained because no safe shared anchor or live native trajectory is available";
                        }

                        if (!nativeTargetSafe && !sharedCandidateValid && targetBeyondWall &&
                            ArcherDefensePositionRules.TryFindColliderClearTarget(centerX, clearBoundaryX,
                                rightSide, kingdom.IsWithinIntactWalls, out float safeX))
                        {
                            appliedTargetX = safeX;
                            corrected = true;
                            reason = "native wall target failed logical containment or Archer collider clearance; clamped to a physically-clear point inside intact walls";
                        }
                        else if (!nativeTargetSafe && !sharedCandidateValid && targetBeyondWall)
                        {
                            reason = "no point passed both intact-wall containment and collider clearance; native result left unchanged";
                        }
                        else if (!nativeTargetSafe && !sharedCandidateValid && !targetColliderClear)
                        {
                            reason = "native target overlaps the selected wall but is not on its outward side; native result left unchanged";
                        }
                    }
                    else
                    {
                        archerColliderLayer = resolvedArcherColliderLayer;
                        UpdateArcherDiagnostic(archerId, archer, ArcherDiagnosticStage.ColliderBlocked, true, rightSide);
                        if (Plugin.DiagnosticsRunSmartArchers && Time.unscaledTime >= _nextColliderInventoryAt)
                        {
                            _nextColliderInventoryAt = Time.unscaledTime + 5f;
                            _lastColliderInventory = "wall{" + DescribeColliders(wall.gameObject) +
                                "};archer{" + DescribeColliders(archer.gameObject) + "}";
                        }
                        if (!targetInside || !targetColliderClear)
                        {
                            reason = "wall/Archer collider geometry unavailable (" + geometryFailure + "); no logical wall-center fallback was used";
                            RecordUnresolvedCollider(archerId);
                        }
                    }

                    TargetState state = new TargetState
                    {
                        ArcherPointer = archerPointer,
                        KingdomPointer = kingdomPointer,
                        WallPointer = wallPointer,
                        ArrowAttackPointer = NativeObjectIdentity.Get(activeAttack),
                        RangeTargetPointer = targetPointer,
                        Island = island,
                        GeometryRevision = _geometryRevision,
                        NativeTargetX = nativeTargetX,
                        AppliedTargetX = appliedTargetX,
                        WallX = wallX,
                        KingdomCenterX = centerX,
                        PhysicalPitch = physicalPitch,
                        ColliderClearBoundaryX = clearBoundaryX,
                        HasColliderGeometry = hasColliderGeometry,
                        SharedPositionCount = sharedPositionCount,
                        SharedPositionIndex = sharedPositionIndex,
                        ArcherColliderLayer = archerColliderLayer,
                        ProjectileRange = projectileRange,
                        RangeTargetX = targetX,
                        RangeTargetY = targetY,
                        SafeMinX = safeMinX,
                        EffectiveMaxX = effectiveMaxX,
                        NextPositionSample = Time.unscaledTime + 1f,
                        NextRangeValidationAt = Time.unscaledTime + FormationRefreshInterval,
                        TargetWasInside = targetInside,
                        PositionWasInside = positionInside,
                        WasCorrected = corrected,
                        IsDaytime = kingdom.isDaytime,
                        IsSharedPosition = sharedPositionValid,
                        IsRightSide = rightSide,
                        InEffectiveRange = inEffectiveRange,
                        NativeObstacleScreenClear = obstacleScreenClear,
                        HasEffectiveInterval = rangePlanValid,
                        RangeReason = reason
                    };
                    StoreTarget(archerId, state);
                    UpdateArcherDiagnosticTargets(archerId, archer, state.NativeTargetX, state.AppliedTargetX);
                    if (Math.Abs(state.NativeTargetX - state.AppliedTargetX) > 0.002f)
                        CorrectedArchersBySide[rightSide ? 1 : 0].Add(archerId);
                    nativeTargetX = appliedTargetX;
                    if (state.IsSharedPosition)
                        TryMaintainCompactMoverGoal(kingdom, archer, ref state);
                    else if (hasColliderGeometry)
                        TryReplanUnsafeNightGoal(kingdom, archer, side, wallPointer, ref state);
                    StoreTarget(archerId, state);

                    if (corrected || sharedAssignment || !targetInside || !positionInside || !targetColliderClear || !hasColliderGeometry)
                    {
                        ReportInvalidTarget(kingdom, archer, archerId, archerPointer, wall, side, centerX,
                            state.NativeTargetX, targetInside, reason, positionInside, appliedTargetX,
                            hasColliderGeometry ? sharedCandidateClear || targetColliderClear : false);
                    }
                    _failureLogged = false;
                }
                catch (Exception ex)
                {
                    UpdateArcherDiagnostic(diagnosticId, archer, ArcherDiagnosticStage.Error, false, null);
                    if (!_failureLogged)
                    {
                        _failureLogged = true;
                        Plugin.LogSource?.LogWarning("Independent Archer wall-target guard left the native result unchanged after " + ex.GetType().Name + ".");
                    }
                }
            }
        }

        internal static void CorrectNativeKnightWallTarget(Knight knight, ref float nativeTargetX)
        {
            if (Plugin.EnableIndependentArcherWallCorrection == null ||
                !Plugin.EnableIndependentArcherWallCorrection.Value || knight == null) return;

            using (RuntimePerformanceDiagnostics.Measure(PerformanceSubsystem.ArcherGeometry))
            {
                try
                {
                    if (knight.gameObject == null || !knight.gameObject.activeInHierarchy ||
                        !Managers.InstExists || Managers.IsP2Active || !NetworkBigBoss.HasWorldAuth ||
                        Menu.IsMenuShown || Time.timeScale <= 0f) return;

                    Managers managers = Managers.Inst;
                    Kingdom kingdom = managers == null ? null : managers.kingdom;
                    Game game = managers == null ? null : managers.game;
                    if (kingdom == null || game == null || !game.InPlayableState || game.currentLand < 0 ||
                        GameAccess.Read<bool>(kingdom, "_hasOverrideGuardPosition")) return;

                    // This target method is also queried while evaluating native state transitions.
                    // Correct only after the FSM has entered GoToWall; formations, charge, embark,
                    // portal commands and the native idle/hunting routines retain their own goals.
                    if (!OwnsNativeKnightWallDefense(knight))
                    {
                        Side inactiveSide = knight.side;
                        if (inactiveSide == Side.Left) _knightStateRefusals[0]++;
                        else if (inactiveSide == Side.Right) _knightStateRefusals[1]++;
                        return;
                    }

                    Side side = knight.side;
                    int sideIndex = side == Side.Left ? 0 : side == Side.Right ? 1 : -1;
                    if (sideIndex < 0) return;

                    IntPtr knightPointer = NativeObjectIdentity.Get(knight);
                    int knightId = knight.GetInstanceID();
                    if (knightPointer == IntPtr.Zero || knightId == 0) return;
                    GameObject wallObject = kingdom.intactWall == null ? null : kingdom.intactWall[side];
                    Wall wall = GetCachedWallComponent(wallObject, side);
                    if (wall == null || !wall.isIntact || NativeObjectIdentity.Get(wall) == IntPtr.Zero)
                    {
                        _knightMissingWallRefusals[sideIndex]++;
                        KnightDefenseTargets.Remove(knightId);
                        return;
                    }

                    float centerX = kingdom.CampfireWorldPosition;
                    if (!TryGetColliderClearBoundary(kingdom, knight, wall, centerX, side == Side.Right,
                            out float clearBoundaryX, out Bounds wallBounds, out _, out _, out _))
                    {
                        _knightGeometryRefusals[sideIndex]++;
                        return; // Fail closed; keep the exact native target when collider metadata is unavailable.
                    }

                    bool rightSide = side == Side.Right;
                    float wallX = wall.transform.position.x;
                    bool nativeTargetSafe = kingdom.IsWithinIntactWalls(nativeTargetX) &&
                        ArcherDefensePositionRules.IsColliderClear(nativeTargetX, clearBoundaryX, rightSide) &&
                        ArcherDefensePositionRules.IsBetweenCenterAndWall(centerX, nativeTargetX, wallX, rightSide) &&
                        !(rightSide ? nativeTargetX > wallBounds.min.x : nativeTargetX < wallBounds.max.x);
                    if (!nativeTargetSafe)
                    {
                        if (!ArcherDefensePositionRules.TryFindColliderClearTarget(centerX, clearBoundaryX,
                                rightSide, kingdom.IsWithinIntactWalls, out float safeTargetX) ||
                            !ArcherDefensePositionRules.IsBetweenCenterAndWall(centerX, safeTargetX, wallX, rightSide) ||
                            !(rightSide ? safeTargetX <= wallBounds.min.x : safeTargetX >= wallBounds.max.x))
                        {
                            _knightGeometryRefusals[sideIndex]++;
                            return;
                        }
                        nativeTargetX = safeTargetX;
                        CorrectedKnightsBySide[sideIndex].Add(knightId);
                    }

                    IntPtr wallPointer = NativeObjectIdentity.Get(wall);
                    int sceneHandle = knight.gameObject.scene.handle;
                    bool geometryChanged = !KnightDefenseTargets.TryGetValue(knightId,
                        out KnightDefenseTargetState previous) || previous.KnightPointer != knightPointer ||
                        previous.SceneHandle != sceneHandle || previous.Side != side ||
                        previous.WallPointer != wallPointer || previous.GeometryRevision != _geometryRevision ||
                        Math.Abs(previous.TargetX - nativeTargetX) > NativeArrivalTolerance();

                    Mover mover = GameAccess.Read<Mover>(knight, "_mover");
                    if (mover != null && NativeObjectIdentity.Get(mover) != IntPtr.Zero)
                    {
                        float goalX = mover.GetGoal().x;
                        bool goalSafe = Finite(goalX) && kingdom.IsWithinIntactWalls(goalX) &&
                            ArcherDefensePositionRules.IsColliderClear(goalX, clearBoundaryX, rightSide) &&
                            ArcherDefensePositionRules.IsBetweenCenterAndWall(centerX, goalX, wallX, rightSide);
                        if ((geometryChanged || !goalSafe) && mover.movingToGoal)
                        {
                            float speed = mover.goalSpeed;
                            if (!Finite(speed) || speed <= 0f) speed = mover.Speed;
                            if (!Finite(speed) || speed <= 0f) speed = GameAccess.Read<float>(knight, "_runSpeed");
                            if (Finite(speed) && speed > 0f)
                            {
                                mover.SetGoalNoHaglet(nativeTargetX, speed);
                                ReconciledKnightGoalsBySide[sideIndex].Add(knightId);
                            }
                        }
                    }

                    KnightDefenseTargets[knightId] = new KnightDefenseTargetState
                    {
                        KnightPointer = knightPointer,
                        WallPointer = wallPointer,
                        SceneHandle = sceneHandle,
                        GeometryRevision = _geometryRevision,
                        Side = side,
                        TargetX = nativeTargetX
                    };
                }
                catch (Exception ex)
                {
                    if (!_failureLogged)
                    {
                        _failureLogged = true;
                        Plugin.LogSource?.LogWarning("Knight wall target correction left the native target unchanged after " + ex.GetType().Name + ".");
                    }
                }
            }
        }

        private static bool OwnsNativeKnightWallDefense(Knight knight)
        {
            if (knight == null || knight.gameObject == null || !knight.gameObject.activeInHierarchy ||
                GameAccess.Read<Formation>(knight, "_currentFormation") != null ||
                !TryReadNativeState(knight, out int state) || !TryGetNativeKnightGoToWallState(out int goToWallState))
                return false;
            return state == goToWallState;
        }

        private static bool TryGetNativeKnightGoToWallState(out int state)
        {
            state = 0;
            try
            {
                if (_nativeKnightGoToWallState != int.MinValue)
                {
                    state = _nativeKnightGoToWallState;
                    return true;
                }
                Type nativeState = typeof(Knight).GetNestedType("State", BindingFlags.Public | BindingFlags.NonPublic);
                if (nativeState == null) return false;
                _nativeKnightGoToWallState = GameAccess.ReadConstant<int>(nativeState, "GoToWall");
                state = _nativeKnightGoToWallState;
                return true;
            }
            catch { return false; }
        }

        internal static void Forget(Archer archer)
        {
            try
            {
                if (archer == null) return;
                int id = archer.GetInstanceID();
                IntPtr pointer = NativeObjectIdentity.Get(archer);
                ArcherBodyColliders.Remove(pointer);
                if (NativeGuardAssignments.TryGetValue(id, out NativeGuardAssignment nativeAssignment) &&
                    nativeAssignment.ArcherPointer == pointer)
                    RemoveNativeGuardAssignment(id);
                ArcherDiagnostics.Remove(id);
                if (TrackedArchers.TryGetValue(id, out Archer tracked) && tracked != null &&
                    NativeObjectIdentity.Get(tracked) == pointer)
                {
                    UntrackArcher(id);
                    return;
                }
                if (Targets.TryGetValue(id, out TargetState state) && state.ArcherPointer == pointer)
                    Targets.Remove(id);
            }
            catch { }
        }

        internal static void NotifyWallGeometryChanged()
        {
            unchecked { _geometryRevision++; }
            Targets.Clear();
            WallObstacleColliders.Clear();
            InvalidateSideWallBounds();
            _nativeDepthRedistributionPending = true;
            ResetClusterDiagnostics();
        }

        private static void InvalidateSideWallBounds()
        {
            Array.Clear(SideWallBounds, 0, SideWallBounds.Length);
            Array.Clear(SideWallComponents, 0, SideWallComponents.Length);
        }

        /// <summary>
        /// Changes guard depth at the native assignment boundary; native target math, movement,
        /// arrival, retreat and aiming continue to own the Archer after the setter returns.
        /// </summary>
        internal static void BeginNativeGuardDepthAssignment(Archer archer, Side side, ref int depth,
            out NativeGuardPatchState state)
        {
            state = default;
            state.Timing = RuntimePerformanceDiagnostics.Measure(PerformanceSubsystem.ArcherDepthAssignment);
            _nativeGuardAssignmentCalls++;
            try
            {
                if (!TryPlanNativeGuardAssignment(archer, side, depth, out NativeGuardPatchState planned,
                        out NativeGuardReject rejection))
                {
                    _nativeGuardRejects[(int)rejection]++;
                    if (rejection == NativeGuardReject.Role && archer != null && NativeObjectIdentity.Get(archer) != IntPtr.Zero)
                    {
                        int id = archer.GetInstanceID();
                        if (NativeGuardAssignments.TryGetValue(id, out NativeGuardAssignment assigned) &&
                            assigned.ArcherPointer == NativeObjectIdentity.Get(archer))
                            RemoveNativeGuardAssignment(id);
                    }
                    return;
                }

                planned.Timing = state.Timing;
                planned.Applied = true;
                state = planned;
                depth = 0;
            }
            catch
            {
                _nativeGuardRejects[(int)NativeGuardReject.Formula]++;
            }
        }

        internal static Exception CompleteNativeGuardDepthAssignment(Archer archer,
            NativeGuardPatchState state, Exception exception)
        {
            try
            {
                if (!state.Applied) return exception;
                if (exception != null)
                {
                    RestoreOriginalGuardValues(archer, state);
                    _nativeGuardRejects[(int)NativeGuardReject.Commit]++;
                    return exception;
                }

                if (archer == null || NativeObjectIdentity.Get(archer) == IntPtr.Zero ||
                    GameAccess.Read<Side>(archer, "_guardSide") != state.Side || GameAccess.Read<int>(archer, "_guardDepth") != 0)
                {
                    RestoreOriginalGuardValues(archer, state);
                    _nativeGuardRejects[(int)NativeGuardReject.Commit]++;
                    return exception;
                }

                GameAccess.Write<float>(archer, "_guardRandomOffset", state.NormalizedRandomOffset);
                int sideSign = state.Side == Side.Right ? 1 : -1;
                float reconstructed = ArcherDefensePositionRules.ComputeNativeGuardTargetX(
                    state.GuardAnchorX, sideSign, GameAccess.Read<int>(archer, "_guardDepth"), GameAccess.Read<float>(archer, "_unitSpacingAtWall"),
                    GameAccess.Read<float>(archer, "_minDistanceFromWall"), GameAccess.Read<float>(archer, "_guardRandomOffset"));
                bool targetMatches = Finite(reconstructed) && Math.Abs(reconstructed - state.TargetX) <= 0.002f;
                if (!targetMatches)
                {
                    RestoreOriginalGuardValues(archer, state);
                    _nativeGuardRejects[(int)NativeGuardReject.Commit]++;
                    return exception;
                }

                RegisterNativeGuardAssignment(archer, state);
            }
            catch
            {
                RestoreOriginalGuardValues(archer, state);
                _nativeGuardRejects[(int)NativeGuardReject.Commit]++;
            }
            finally { state.Timing.Dispose(); }
            return exception;
        }

        private static bool TryPlanNativeGuardAssignment(Archer archer, Side side, int originalDepth,
            out NativeGuardPatchState plan, out NativeGuardReject rejection)
        {
            plan = default;
            rejection = NativeGuardReject.Role;
            if (Plugin.EnableIndependentArcherWallCorrection == null ||
                !Plugin.EnableIndependentArcherWallCorrection.Value || archer == null ||
                (side != Side.Left && side != Side.Right) || NativeObjectIdentity.Get(archer) == IntPtr.Zero ||
                archer.gameObject == null || !archer.gameObject.activeInHierarchy ||
                archer.isKnightSoldier || GameAccess.Read<Knight>(archer, "_knight") != null || archer.inGuardSlot ||
                GameAccess.Read<GuardSlot>(archer, "_guardSlot") != null || GameAccess.Invoke<bool>(archer, "ShouldPlayerControl")) return false;

            rejection = NativeGuardReject.Runtime;
            if (!Managers.InstExists || Managers.IsP2Active || !NetworkBigBoss.HasWorldAuth ||
                Menu.IsMenuShown || Time.timeScale <= 0f) return false;

            rejection = NativeGuardReject.World;
            Managers managers = Managers.Inst;
            Kingdom kingdom = managers == null ? null : managers.kingdom;
            Game game = managers == null ? null : managers.game;
            if (kingdom == null || game == null || !game.InPlayableState || game.currentLand < 0 ||
                GameAccess.Read<bool>(kingdom, "_hasOverrideGuardPosition")) return false;

            int kingdomId = kingdom.GetInstanceID();
            IntPtr kingdomPointer = NativeObjectIdentity.Get(kingdom);
            int archerId = archer.GetInstanceID();
            if (kingdomId == 0 || kingdomPointer == IntPtr.Zero || archerId == 0) return false;
            EnsureNativeGuardContext(kingdom, game.currentLand, requestDistribution: false);

            rejection = NativeGuardReject.Wall;
            float centerX = kingdom.CampfireWorldPosition;
            GameObject wallObject = kingdom.intactWall == null ? null : kingdom.intactWall[side];
            Wall wall = GetCachedWallComponent(wallObject, side);
            if (wall == null || !wall.isIntact || NativeObjectIdentity.Get(wall) == IntPtr.Zero ||
                !Finite(centerX) || !Finite(wall.transform.position.x) ||
                (side == Side.Right ? wall.transform.position.x <= centerX : wall.transform.position.x >= centerX))
                return false;

            var nativeGuard = kingdom.GetGuardPosition(side);
            if (nativeGuard.Key != side || !Finite(nativeGuard.Value)) return false;

            rejection = NativeGuardReject.Geometry;
            bool geometryValid;
            float clearBoundaryX;
            Bounds wallBounds;
            using (RuntimePerformanceDiagnostics.Measure(PerformanceSubsystem.ArcherGeometry))
            {
                geometryValid = TryGetColliderClearBoundary(kingdom, archer, wall, centerX,
                    side == Side.Right, out clearBoundaryX, out wallBounds, out _, out _, out _);
            }
            if (!geometryValid) return false;

            rejection = NativeGuardReject.Formula;
            float wallX = wall.transform.position.x;
            float minimumWallDistance = GameAccess.Read<float>(archer, "_minDistanceFromWall");
            float unitSpacingAtWall = GameAccess.Read<float>(archer, "_unitSpacingAtWall");
            float originalRandomOffset = GameAccess.Read<float>(archer, "_guardRandomOffset");
            if (!ArcherDefensePositionRules.TryPlanNativeGuardSlot(nativeGuard.Value, wallX,
                    clearBoundaryX, centerX, minimumWallDistance, unitSpacingAtWall, originalDepth,
                    originalRandomOffset, side == Side.Right, out int normalizedDepth,
                    out float normalizedOffset, out float targetX) || normalizedDepth != 0 ||
                !kingdom.IsWithinIntactWalls(targetX) ||
                !ArcherDefensePositionRules.IsColliderClear(targetX, clearBoundaryX, side == Side.Right) ||
                (side == Side.Right ? targetX > wallBounds.min.x : targetX < wallBounds.max.x)) return false;

            plan = new NativeGuardPatchState
            {
                Applied = true,
                OriginalDepth = originalDepth,
                OriginalRandomOffset = originalRandomOffset,
                NormalizedRandomOffset = normalizedOffset,
                TargetX = targetX,
                ClearBoundaryX = clearBoundaryX,
                WallX = wallX,
                GuardAnchorX = nativeGuard.Value,
                MinimumWallDistance = minimumWallDistance,
                UnitSpacingAtWall = unitSpacingAtWall,
                KingdomPointer = kingdomPointer,
                WallPointer = NativeObjectIdentity.Get(wall),
                SceneHandle = archer.gameObject.scene.handle,
                GeometryRevision = _geometryRevision,
                Side = side
            };
            return true;
        }

        private static void RestoreOriginalGuardValues(Archer archer, NativeGuardPatchState state)
        {
            try
            {
                if (archer == null || NativeObjectIdentity.Get(archer) == IntPtr.Zero) return;
                GameAccess.Write<int>(archer, "_guardDepth", state.OriginalDepth);
                GameAccess.Write<float>(archer, "_guardRandomOffset", state.OriginalRandomOffset);
            }
            catch { }
        }

        private static void RegisterNativeGuardAssignment(Archer archer, NativeGuardPatchState state)
        {
            int id = archer.GetInstanceID();
            IntPtr pointer = NativeObjectIdentity.Get(archer);
            if (id == 0 || pointer == IntPtr.Zero) return;
            if (NativeGuardAssignments.TryGetValue(id, out NativeGuardAssignment existing) &&
                existing.ArcherPointer != pointer)
                RemoveNativeGuardAssignment(id);

            if (!NativeGuardAssignmentIndices.ContainsKey(id))
            {
                NativeGuardAssignmentIndices[id] = NativeGuardAssignmentIds.Count;
                NativeGuardAssignmentIds.Add(id);
            }
            NativeGuardAssignments[id] = new NativeGuardAssignment
            {
                ArcherId = id,
                Instance = archer,
                ArcherPointer = pointer,
                KingdomPointer = state.KingdomPointer,
                WallPointer = state.WallPointer,
                SceneHandle = state.SceneHandle,
                GeometryRevision = state.GeometryRevision,
                Side = state.Side,
                OriginalDepth = state.OriginalDepth,
                OriginalRandomOffset = state.OriginalRandomOffset,
                NormalizedRandomOffset = state.NormalizedRandomOffset,
                TargetX = state.TargetX,
                ClearBoundaryX = state.ClearBoundaryX,
                WallX = state.WallX,
                GuardAnchorX = state.GuardAnchorX,
                MinimumWallDistance = state.MinimumWallDistance,
                UnitSpacingAtWall = state.UnitSpacingAtWall,
                AssignedAt = Time.unscaledTime
            };
            _nativeGuardAssignmentAccepted++;
            _nativeGuardMaximumOriginalDepth = Math.Max(_nativeGuardMaximumOriginalDepth, state.OriginalDepth);
            _nativeGuardOriginalRandomMin = Math.Min(_nativeGuardOriginalRandomMin, state.OriginalRandomOffset);
            _nativeGuardOriginalRandomMax = Math.Max(_nativeGuardOriginalRandomMax, state.OriginalRandomOffset);
            if (state.Side == Side.Right) _nativeGuardRightAssignments++;
            else _nativeGuardLeftAssignments++;
            if (state.Side == Side.Right)
            {
                _nativeGuardRightTargetMin = Math.Min(_nativeGuardRightTargetMin, state.TargetX);
                _nativeGuardRightTargetMax = Math.Max(_nativeGuardRightTargetMax, state.TargetX);
            }
            else
            {
                _nativeGuardLeftTargetMin = Math.Min(_nativeGuardLeftTargetMin, state.TargetX);
                _nativeGuardLeftTargetMax = Math.Max(_nativeGuardLeftTargetMax, state.TargetX);
            }
        }

        private static void RemoveNativeGuardAssignment(int id)
        {
            if (NativeGuardAssignmentIndices.TryGetValue(id, out int index))
            {
                int lastIndex = NativeGuardAssignmentIds.Count - 1;
                if (index >= 0 && index <= lastIndex)
                {
                    int movedId = NativeGuardAssignmentIds[lastIndex];
                    NativeGuardAssignmentIds[index] = movedId;
                    NativeGuardAssignmentIndices[movedId] = index;
                    NativeGuardAssignmentIds.RemoveAt(lastIndex);
                }
                NativeGuardAssignmentIndices.Remove(id);
            }
            NativeGuardAssignments.Remove(id);
            if (_nativeDepthSampleCursor >= NativeGuardAssignmentIds.Count) _nativeDepthSampleCursor = 0;
        }

        private static void EnsureNativeGuardContext(Kingdom kingdom, int island, bool requestDistribution)
        {
            if (kingdom == null || NativeObjectIdentity.Get(kingdom) == IntPtr.Zero) return;
            int id = kingdom.GetInstanceID();
            IntPtr pointer = NativeObjectIdentity.Get(kingdom);
            if (_nativeDepthKingdomId == id && _nativeDepthKingdomPointer == pointer && _nativeDepthIsland == island)
                return;

            NativeGuardAssignments.Clear();
            NativeGuardAssignmentIds.Clear();
            NativeGuardAssignmentIndices.Clear();
            StaleNativeGuardIds.Clear();
            KnightDefenseTargets.Clear();
            ArcherBodyColliders.Clear();
            WallObstacleColliders.Clear();
            InvalidateSideWallBounds();
            _bodyLayer = _obstacleLayer = -1;
            _nativeDepthKingdomId = id;
            _nativeDepthKingdomPointer = pointer;
            _nativeDepthIsland = island;
            unchecked { _geometryRevision++; }
            _nativeDepthSampleCursor = 0;
            _nextNativeDepthSampleAt = 0f;
            _nextNativeDepthRedistributionAt = 0f;
            _nextNativeDepthSummaryAt = 0f;
            _nextArcherSideBalanceCheckAt = 0f;
            _nextArcherSideBalanceAt = 0f;
            _nextKnightSideBalanceCheckAt = 0f;
            _nextKnightSideBalanceAt = 0f;
            _nativeDepthRedistributionPending = requestDistribution;
            ResetNativeGuardDiagnosticWindow();
        }

        internal static void TickCompactFormation()
        {
            if (Plugin.EnableIndependentArcherWallCorrection == null ||
                !Plugin.EnableIndependentArcherWallCorrection.Value) return;
            float now = Time.unscaledTime;
            if (now < _nextNativeDepthSampleAt &&
                (!_nativeDepthRedistributionPending || now < _nextNativeDepthRedistributionAt) &&
                now < _nextArcherSideBalanceCheckAt) return;

            try
            {
                if (!Managers.InstExists || Managers.IsP2Active || !NetworkBigBoss.HasWorldAuth ||
                    Menu.IsMenuShown || Time.timeScale <= 0f)
                {
                    if (_nativeDepthKingdomId != 0) ResetNativeGuardContext();
                    return;
                }
                Managers managers = Managers.Inst;
                Kingdom kingdom = managers == null ? null : managers.kingdom;
                Game game = managers == null ? null : managers.game;
                if (kingdom == null || game == null || !game.InPlayableState || game.currentLand < 0)
                {
                    if (_nativeDepthKingdomId != 0) ResetNativeGuardContext();
                    return;
                }

                bool contextChanged = _nativeDepthKingdomId != kingdom.GetInstanceID() ||
                    _nativeDepthKingdomPointer != NativeObjectIdentity.Get(kingdom) || _nativeDepthIsland != game.currentLand;
                if (contextChanged) EnsureNativeGuardContext(kingdom, game.currentLand, requestDistribution: true);

                using (RuntimePerformanceDiagnostics.Measure(PerformanceSubsystem.ArcherPlanner))
                {
                    if (_nativeDepthRedistributionPending && now >= _nextNativeDepthRedistributionAt)
                    {
                        _nativeDepthRedistributionPending = false;
                        _nextNativeDepthRedistributionAt = now + 2f;
                        try
                        {
                            kingdom.DistributeFreeArchers();
                            _nextArcherSideBalanceAt = Math.Max(_nextArcherSideBalanceAt, now + 5f);
                            ArcherPopulationResolver.Invalidate();
                            _nativeDepthRedistributions++;
                        }
                        catch
                        {
                            _nativeDepthRedistributionPending = true;
                            _nextNativeDepthRedistributionAt = now + 5f;
                            if (!_failureLogged)
                            {
                                _failureLogged = true;
                                Plugin.LogSource?.LogWarning("SmartArchers native guard reassignment failed; vanilla depth values remain authoritative.");
                            }
                        }
                    }

                    TryBalanceFreeArcherSides(kingdom, now);
                    TryBalanceKnightSides(kingdom, now);

                    if (now < _nextNativeDepthSampleAt) return;
                    _nextNativeDepthSampleAt = now + NativeGuardSampleInterval;
                    if (Plugin.DiagnosticsRunSmartArchers && Plugin.LogSource != null)
                        SampleNativeGuardAssignments(kingdom, game.currentLand);
                    if (Plugin.DiagnosticsRunSmartArchers && Plugin.LogSource != null && now >= _nextNativeDepthSummaryAt)
                    {
                        _nextNativeDepthSummaryAt = now + NativeGuardSummaryInterval;
                        LogNativeGuardSummary();
                        LogArmyDefenseDiagnostics(kingdom);
                    }
                }
            }
            catch (Exception ex)
            {
                if (!_failureLogged)
                {
                    _failureLogged = true;
                    Plugin.LogSource?.LogWarning("SmartArchers native guard-depth monitor skipped after " + ex.GetType().Name + ".");
                }
            }
        }

        private static void TryBalanceFreeArcherSides(Kingdom kingdom, float now)
        {
            if (now < _nextArcherSideBalanceCheckAt) return;
            _nextArcherSideBalanceCheckAt = now + ArcherSideBalanceCheckSeconds;
            if (kingdom == null || !kingdom.isSafe ||
                GameAccess.Read<bool>(kingdom, "_hasOverrideGuardPosition") ||
                now < _nextArcherSideBalanceAt || !HasActivePortalOnBothSides(kingdom)) return;
            if (!ArcherPopulationResolver.TryRead(kingdom, out ArcherPopulationSnapshot snapshot, out _) ||
                snapshot.Unresolved != 0 || snapshot.AvailableGuardLeft + snapshot.AvailableGuardRight < 8) return;

            int difference = Math.Abs(snapshot.AvailableGuardLeft - snapshot.AvailableGuardRight);
            int distributable = snapshot.AvailableGuardLeft + snapshot.AvailableGuardRight;
            int imbalanceThreshold = Math.Max(4, distributable / 5);
            if (difference <= imbalanceThreshold) return;

            _nextArcherSideBalanceAt = now + ArcherSideBalanceCooldownSeconds;
            try
            {
                // Ask the native distributor to rebalance only in a safe, non-combat state
                // and only while both normal portal sides remain active. Side assignment,
                // movement and AI stay owned by the game.
                kingdom.DistributeFreeArchers();
                ArcherPopulationResolver.Invalidate();
                _nativeDepthRedistributions++;
                Plugin.LogSource?.LogInfo("SmartArchers requested native side rebalance while the kingdom was safe: " +
                    "native-available independent assignment Left=" + snapshot.AvailableGuardLeft + ", Right=" + snapshot.AvailableGuardRight +
                    "; both regular portal sides are active; cooldown=" + ArcherSideBalanceCooldownSeconds + "s.");
            }
            catch (Exception ex)
            {
                if (!_failureLogged)
                {
                    _failureLogged = true;
                    Plugin.LogSource?.LogWarning("SmartArchers native side rebalance was skipped after " + ex.GetType().Name + ": " + ex.Message + ".");
                }
            }
        }

        private static void TryBalanceKnightSides(Kingdom kingdom, float now)
        {
            if (now < _nextKnightSideBalanceCheckAt) return;
            _nextKnightSideBalanceCheckAt = now + ArcherSideBalanceCheckSeconds;
            if (kingdom == null || !kingdom.isSafe ||
                GameAccess.Read<bool>(kingdom, "_hasOverrideGuardPosition") ||
                now < _nextKnightSideBalanceAt || !HasActivePortalOnBothSides(kingdom)) return;

            try
            {
                var knights = kingdom.Knights;
                if (knights == null || knights.Count < 2) return;
                int left = 0, right = 0, observed = 0;
                foreach (Knight knight in knights)
                {
                    if (knight == null || knight.gameObject == null || !knight.isActiveAndEnabled ||
                        !knight.gameObject.activeInHierarchy) return;
                    observed++;

                    // The native distributor changes every Knight's side in one pass. Wait
                    // until all members are idle and uncommitted so an attack, retreat,
                    // embarkation, target pursuit, or player formation cannot be redirected.
                    if (!GameAccess.Invoke<bool>(knight, "IsStationary") || knight.isCharging || knight.isRetreating ||
                        GameAccess.Read<bool>(knight, "_beingControlled") || knight.summonedToBoat ||
                        GameAccess.Read<Embarkee>(knight, "_embarkee") != null ||
                        GameAccess.Read<Formation>(knight, "_currentFormation") != null ||
                        GameAccess.Read<Damageable>(knight, "_enemy") != null ||
                        GameAccess.Read<DroppableCurrency>(knight, "_targetCoin") != null ||
                        GameAccess.Read<Droppable>(knight, "_targetArmor") != null) return;

                    if (knight.side == Side.Left) left++;
                    else if (knight.side == Side.Right) right++;
                    else return;
                }
                if (observed != knights.Count || Math.Abs(left - right) <= 1) return;

                _nextKnightSideBalanceAt = now + KnightSideBalanceCooldownSeconds;
                kingdom.DistributeKnightsAcrossSides();
                ArcherPopulationResolver.Invalidate();
                Plugin.LogSource?.LogInfo("SmartArchers requested native Knight side rebalance while the kingdom was safe and all Knights were uncommitted: " +
                    "before Left=" + left + ", Right=" + right + "; escorts remain linked through native Knight references; cooldown=" + KnightSideBalanceCooldownSeconds + "s.");
            }
            catch (Exception ex)
            {
                if (!_failureLogged)
                {
                    _failureLogged = true;
                    Plugin.LogSource?.LogWarning("SmartArchers native Knight side rebalance was skipped after " + ex.GetType().Name + ": " + ex.Message + ".");
                }
            }
        }

        private static bool HasActivePortalOnBothSides(Kingdom kingdom)
        {
            try
            {
                var portals = kingdom.AllPortals;
                if (portals == null) return false;
                float center = kingdom.CampfireWorldPosition;
                bool left = false, right = false;
                foreach (Portal portal in portals)
                {
                    if (portal == null || portal.gameObject == null || !portal.gameObject.activeInHierarchy ||
                        portal.type == Portal.Type.Cliff) continue;
                    if (portal.transform.position.x < center) left = true;
                    else right = true;
                    if (left && right) return true;
                }
            }
            catch { }
            return false;
        }

        private static void SampleNativeGuardAssignments(Kingdom kingdom, int island)
        {
            int budget = Math.Min(NativeGuardSampleBatch, NativeGuardAssignmentIds.Count);
            StaleNativeGuardIds.Clear();
            for (int processed = 0; processed < budget && NativeGuardAssignmentIds.Count > 0; processed++)
            {
                if (_nativeDepthSampleCursor >= NativeGuardAssignmentIds.Count) _nativeDepthSampleCursor = 0;
                int id = NativeGuardAssignmentIds[_nativeDepthSampleCursor++];
                if (!NativeGuardAssignments.TryGetValue(id, out NativeGuardAssignment assignment))
                { StaleNativeGuardIds.Add(id); continue; }

                Archer archer = assignment.Instance != null && NativeObjectIdentity.Get(assignment.Instance) == assignment.ArcherPointer
                    ? assignment.Instance : null;
                if (archer == null || NativeObjectIdentity.Get(archer) == IntPtr.Zero || archer.gameObject == null ||
                    archer.gameObject.scene.handle != assignment.SceneHandle || assignment.SceneHandle == 0 ||
                    assignment.KingdomPointer != NativeObjectIdentity.Get(kingdom) || _nativeDepthIsland != island)
                { StaleNativeGuardIds.Add(id); continue; }
                if (archer.isKnightSoldier || GameAccess.Read<Knight>(archer, "_knight") != null || archer.inGuardSlot ||
                    GameAccess.Read<GuardSlot>(archer, "_guardSlot") != null || GameAccess.Invoke<bool>(archer, "ShouldPlayerControl"))
                { StaleNativeGuardIds.Add(id); continue; }
                // Hunting, portal commands, fleeing and ordinary regrouping deliberately leave
                // the wall target. They are valid native AI states, not a reason to redistribute.
                if (!OwnsNativeWallDefense(archer, kingdom)) continue;

                _nativeGuardSamples++;
                float actualX = archer.transform.position.x;
                if (assignment.Side == Side.Right)
                {
                    _nativeGuardRightActualMin = Math.Min(_nativeGuardRightActualMin, actualX);
                    _nativeGuardRightActualMax = Math.Max(_nativeGuardRightActualMax, actualX);
                    if (GameAccess.Read<int>(archer, "_guardDepth") != 0) _nativeGuardRightDepthNonzero++;
                }
                else
                {
                    _nativeGuardLeftActualMin = Math.Min(_nativeGuardLeftActualMin, actualX);
                    _nativeGuardLeftActualMax = Math.Max(_nativeGuardLeftActualMax, actualX);
                    if (GameAccess.Read<int>(archer, "_guardDepth") != 0) _nativeGuardLeftDepthNonzero++;
                }

                float nativeTargetX = GameAccess.Invoke<float>(archer, "GetWallTargetPos");
                float comparisonTargetX = Finite(nativeTargetX) ? nativeTargetX : assignment.TargetX;
                float arrivalTolerance = NativeArrivalTolerance();
                if (ArcherDefensePositionRules.HasArrived(actualX, comparisonTargetX, arrivalTolerance)) _nativeGuardConverged++;
                Mover mover = GameAccess.Read<Mover>(archer, "_mover");
                if (mover != null && NativeObjectIdentity.Get(mover) != IntPtr.Zero)
                {
                    float goalX = mover.GetGoal().x;
                    if (Finite(goalX) && Math.Abs(goalX - comparisonTargetX) > arrivalTolerance)
                        _nativeGuardGoalMismatch++;
                }

                GameObject wallObject = kingdom.intactWall == null ? null : kingdom.intactWall[assignment.Side];
                Wall wall = GetCachedWallComponent(wallObject, assignment.Side);
                if (wall == null || !wall.isIntact || NativeObjectIdentity.Get(wall) != assignment.WallPointer)
                {
                    _nativeDepthRedistributionPending = true;
                    continue;
                }
                if (TryGetCachedWallBounds(wall, assignment.Side, out Bounds wallBounds, out _) &&
                    TryGetRoleBounds(archer, LayerMask.NameToLayer("CollideWithGround"), ArcherBodyColliders,
                        0, out Bounds bodyBounds, out _) && bodyBounds.Intersects(wallBounds))
                    _nativeGuardWallOverlap++;
                if (GameAccess.Read<int>(archer, "_guardDepth") != 0 || GameAccess.Read<Side>(archer, "_guardSide") != assignment.Side ||
                    Math.Abs(GameAccess.Read<float>(archer, "_guardRandomOffset") - assignment.NormalizedRandomOffset) > 0.002f)
                    _nativeDepthRedistributionPending = true;
            }

            for (int i = 0; i < StaleNativeGuardIds.Count; i++) RemoveNativeGuardAssignment(StaleNativeGuardIds[i]);
            StaleNativeGuardIds.Clear();
        }

        private static void LogNativeGuardSummary()
        {
            Plugin.LogSource.LogInfo("SmartArchers native guard-depth sample: assigned-current=" + NativeGuardAssignments.Count +
                "; assignmentCalls=" + _nativeGuardAssignmentCalls + "; accepted=" + _nativeGuardAssignmentAccepted +
                "; assignedBySide(L=" + _nativeGuardLeftAssignments + ",R=" + _nativeGuardRightAssignments + ")" +
                "; nativeDepthMaxBefore=" + _nativeGuardMaximumOriginalDepth +
                "; originalRandomOffsetRange=" + FormatRange(_nativeGuardOriginalRandomMin, _nativeGuardOriginalRandomMax) +
                "; normalizedDepth=0; offset=replaced with collider-safe native-formula clearance" +
                "; sampledNativeDepthNonzero(L=" + _nativeGuardLeftDepthNonzero + ",R=" +
                _nativeGuardRightDepthNonzero + ")" +
                "; rejected(role=" + _nativeGuardRejects[(int)NativeGuardReject.Role] +
                ",runtime=" + _nativeGuardRejects[(int)NativeGuardReject.Runtime] +
                ",world=" + _nativeGuardRejects[(int)NativeGuardReject.World] +
                ",wall=" + _nativeGuardRejects[(int)NativeGuardReject.Wall] +
                ",geometry=" + _nativeGuardRejects[(int)NativeGuardReject.Geometry] +
                ",formula=" + _nativeGuardRejects[(int)NativeGuardReject.Formula] +
                ",commit=" + _nativeGuardRejects[(int)NativeGuardReject.Commit] + ")" +
                "; samples=" + _nativeGuardSamples + "; actualXSpan(sampled,L=" +
                FormatRange(_nativeGuardLeftActualMin, _nativeGuardLeftActualMax) + ",R=" +
                FormatRange(_nativeGuardRightActualMin, _nativeGuardRightActualMax) + ")" +
                "; targetXSpan(assigned,L=" + FormatRange(_nativeGuardLeftTargetMin, _nativeGuardLeftTargetMax) +
                ",R=" + FormatRange(_nativeGuardRightTargetMin, _nativeGuardRightTargetMax) + ")" +
                "; converged=" + _nativeGuardConverged + "; nativeGoalMismatch=" + _nativeGuardGoalMismatch +
                "; wallColliderOverlap=" + _nativeGuardWallOverlap +
                "; nativeFireArrowCalls(L=" + _nativeGuardLeftFired + ",R=" + _nativeGuardRightFired +
                ") (calls are not confirmed projectile hits); nativeRedistributions=" + _nativeDepthRedistributions +
                "; pendingRedistribution=" + _nativeDepthRedistributionPending + ".");
            ResetNativeGuardDiagnosticWindow();
        }

        private static void LogArmyDefenseDiagnostics(Kingdom kingdom)
        {
            if (kingdom == null || Plugin.LogSource == null) return;
            ArmySideDiagnostics[] sides = ArmySideSummary;
            ResetArmySideDiagnostics(sides[0]);
            ResetArmySideDiagnostics(sides[1]);
            bool overridden = GameAccess.Read<bool>(kingdom, "_hasOverrideGuardPosition");

            try
            {
                if (kingdom.Archers != null)
                {
                    foreach (Archer archer in kingdom.Archers)
                    {
                        if (archer == null || archer.gameObject == null || !archer.gameObject.activeInHierarchy) continue;
                        Knight owner = GameAccess.Read<Knight>(archer, "_knight");
                        if (owner != null && OwnsNativeKnightWallDefense(owner) && !overridden)
                        {
                            int sideIndex = owner.side == Side.Left ? 0 : owner.side == Side.Right ? 1 : -1;
                            if (sideIndex >= 0)
                            {
                                sides[sideIndex].Escorts++;
                                AccumulateDefenderDiagnostics(kingdom, archer, owner.side, sides[sideIndex],
                                    DefenderDiagnosticKind.Escort);
                            }
                            continue;
                        }

                        if (archer.isKnightSoldier || archer.inGuardSlot ||
                            GameAccess.Read<GuardSlot>(archer, "_guardSlot") != null) continue;
                        Side side = GameAccess.Read<Side>(archer, "_guardSide");
                        int index = side == Side.Left ? 0 : side == Side.Right ? 1 : -1;
                        if (index < 0) continue;
                        if (overridden || !OwnsNativeWallDefense(archer, kingdom))
                        {
                            sides[index].NativeOtherState++;
                            continue;
                        }
                        sides[index].IndependentArchers++;
                        AccumulateDefenderDiagnostics(kingdom, archer, side, sides[index],
                            DefenderDiagnosticKind.IndependentArcher);
                    }
                }

                if (kingdom.Knights != null)
                {
                    foreach (Knight knight in kingdom.Knights)
                    {
                        if (knight == null || knight.gameObject == null || !knight.gameObject.activeInHierarchy) continue;
                        int index = knight.side == Side.Left ? 0 : knight.side == Side.Right ? 1 : -1;
                        if (index < 0) continue;
                        if (overridden || !OwnsNativeKnightWallDefense(knight))
                        {
                            sides[index].NativeOtherState++;
                            continue;
                        }
                        sides[index].Knights++;
                        AccumulateDefenderDiagnostics(kingdom, knight, knight.side, sides[index],
                            DefenderDiagnosticKind.Knight);
                    }
                }

                LogArmyDefenseSide(kingdom, Side.Left, sides[0], 0, overridden);
                LogArmyDefenseSide(kingdom, Side.Right, sides[1], 1, overridden);
            }
            catch (Exception ex)
            {
                Plugin.LogSource.LogWarning("Army defense diagnostics skipped after " + ex.GetType().Name + ".");
            }
        }

        private static void ResetArmySideDiagnostics(ArmySideDiagnostics summary)
        {
            summary.IndependentArchers = 0;
            summary.Knights = 0;
            summary.Escorts = 0;
            summary.OutsideArchers = 0;
            summary.OutsideKnights = 0;
            summary.OutsideEscorts = 0;
            summary.UnsafeGoals = 0;
            summary.NoIntactWall = 0;
            summary.ColliderUnavailable = 0;
            summary.NativeOtherState = 0;
            summary.HasSafeBoundary = false;
            summary.SafeBoundary = 0f;
            summary.HasWallEdge = false;
            summary.WallInteriorEdge = 0f;
        }

        private enum DefenderDiagnosticKind : byte
        {
            IndependentArcher,
            Knight,
            Escort
        }

        private static void AccumulateDefenderDiagnostics(Kingdom kingdom, Component defender, Side side,
            ArmySideDiagnostics summary, DefenderDiagnosticKind kind)
        {
            GameObject wallObject = kingdom.intactWall == null ? null : kingdom.intactWall[side];
            Wall wall = GetCachedWallComponent(wallObject, side);
            if (wall == null || !wall.isIntact)
            {
                summary.NoIntactWall++;
                return;
            }

            float centerX = kingdom.CampfireWorldPosition;
            bool rightSide = side == Side.Right;
            if (!TryGetColliderClearBoundary(kingdom, defender, wall, centerX, rightSide,
                    out float boundaryX, out Bounds wallBounds, out _, out _, out _))
            {
                summary.ColliderUnavailable++;
                return;
            }

            float innerEdge = rightSide ? wallBounds.min.x : wallBounds.max.x;
            if (!summary.HasWallEdge)
            {
                summary.WallInteriorEdge = innerEdge;
                summary.HasWallEdge = true;
            }
            if (!summary.HasSafeBoundary)
            {
                summary.SafeBoundary = boundaryX;
                summary.HasSafeBoundary = true;
            }
            else if (rightSide)
            {
                summary.SafeBoundary = Math.Min(summary.SafeBoundary, boundaryX);
            }
            else
            {
                summary.SafeBoundary = Math.Max(summary.SafeBoundary, boundaryX);
            }

            float actualX = defender.transform.position.x;
            bool positionSafe = Finite(actualX) && kingdom.IsWithinIntactWalls(actualX) &&
                ArcherDefensePositionRules.IsColliderClear(actualX, boundaryX, rightSide);
            if (!positionSafe)
            {
                if (kind == DefenderDiagnosticKind.IndependentArcher) summary.OutsideArchers++;
                else if (kind == DefenderDiagnosticKind.Knight) summary.OutsideKnights++;
                else summary.OutsideEscorts++;
            }

            Mover mover = GameAccess.Read<Mover>(defender, "_mover");
            if (mover == null || NativeObjectIdentity.Get(mover) == IntPtr.Zero || !mover.movingToGoal) return;
            float goalX = mover.GetGoal().x;
            bool goalSafe = Finite(goalX) && kingdom.IsWithinIntactWalls(goalX) &&
                ArcherDefensePositionRules.IsColliderClear(goalX, boundaryX, rightSide);
            if (!goalSafe) summary.UnsafeGoals++;
        }

        private static void LogArmyDefenseSide(Kingdom kingdom, Side side, ArmySideDiagnostics summary,
            int sideIndex, bool overridden)
        {
            GameObject wallObject = kingdom.intactWall == null ? null : kingdom.intactWall[side];
            Wall wall = GetCachedWallComponent(wallObject, side);
            string wallId = wallObject == null ? "none" : wallObject.GetInstanceID().ToString(CultureInfo.InvariantCulture);
            string wallState = wall == null ? "unavailable" : wall.isIntact ? "intact" : "broken";
            string wallEdge = summary.HasWallEdge ? F(summary.WallInteriorEdge) : "unavailable";
            string safeEdge = summary.HasSafeBoundary ? F(summary.SafeBoundary) : "unavailable";
            Plugin.LogSource.LogInfo("Army defense " + (side == Side.Left ? "Left" : "Right") +
                ": outerIntactWall=" + wallId + "/" + wallState + "; wallInteriorColliderEdge=" + wallEdge +
                "; mostRestrictiveSafeCenter=" + safeEdge + "; defending(independentArchers=" +
                summary.IndependentArchers + ",knights=" + summary.Knights + ",escorts=" + summary.Escorts +
                "); outside(archers=" + summary.OutsideArchers + ",knights=" + summary.OutsideKnights +
                ",escorts=" + summary.OutsideEscorts + "); unsafeMoverGoals=" + summary.UnsafeGoals +
                "; correctedDestinations(archers=" + CorrectedArchersBySide[sideIndex].Count +
                ",knights=" + CorrectedKnightsBySide[sideIndex].Count + ",reconciledKnightGoals=" +
                ReconciledKnightGoalsBySide[sideIndex].Count + "); refused(noIntactWall=" + summary.NoIntactWall +
                ",colliderGeometryUnavailable=" + summary.ColliderUnavailable + ",nativeOtherState=" +
                summary.NativeOtherState + ",overrideGuardPosition=" + overridden +
                ",knightNoWall=" + _knightMissingWallRefusals[sideIndex] + ",knightGeometry=" +
                _knightGeometryRefusals[sideIndex] + ",knightNonDefensiveTargetQueries=" +
                _knightStateRefusals[sideIndex] + ").");

            CorrectedArchersBySide[sideIndex].Clear();
            CorrectedKnightsBySide[sideIndex].Clear();
            ReconciledKnightGoalsBySide[sideIndex].Clear();
            _knightMissingWallRefusals[sideIndex] = 0;
            _knightGeometryRefusals[sideIndex] = 0;
            _knightStateRefusals[sideIndex] = 0;
        }

        private static void ResetNativeGuardDiagnosticWindow()
        {
            Array.Clear(_nativeGuardRejects, 0, _nativeGuardRejects.Length);
            _nativeGuardAssignmentCalls = _nativeGuardAssignmentAccepted = 0;
            _nativeGuardMaximumOriginalDepth = 0;
            _nativeGuardOriginalRandomMin = float.PositiveInfinity;
            _nativeGuardOriginalRandomMax = float.NegativeInfinity;
            _nativeGuardLeftAssignments = _nativeGuardRightAssignments = 0;
            _nativeGuardLeftDepthNonzero = _nativeGuardRightDepthNonzero = 0;
            _nativeGuardSamples = _nativeGuardConverged = _nativeGuardGoalMismatch = _nativeGuardWallOverlap = 0;
            _nativeGuardLeftFired = _nativeGuardRightFired = _nativeDepthRedistributions = 0;
            _nativeGuardLeftActualMin = _nativeGuardRightActualMin = float.PositiveInfinity;
            _nativeGuardLeftActualMax = _nativeGuardRightActualMax = float.NegativeInfinity;
            _nativeGuardLeftTargetMin = _nativeGuardRightTargetMin = float.PositiveInfinity;
            _nativeGuardLeftTargetMax = _nativeGuardRightTargetMax = float.NegativeInfinity;
        }

        private static void ResetNativeGuardContext()
        {
            NativeGuardAssignments.Clear();
            NativeGuardAssignmentIds.Clear();
            NativeGuardAssignmentIndices.Clear();
            StaleNativeGuardIds.Clear();
            KnightDefenseTargets.Clear();
            ArcherBodyColliders.Clear();
            WallObstacleColliders.Clear();
            InvalidateSideWallBounds();
            _bodyLayer = _obstacleLayer = -1;
            unchecked { _geometryRevision++; }
            _nativeDepthKingdomId = 0;
            _nativeDepthKingdomPointer = IntPtr.Zero;
            _nativeDepthIsland = -1;
            _nativeDepthRedistributionPending = false;
            _nativeDepthSampleCursor = 0;
            _nextNativeDepthSampleAt = 0f;
            _nextNativeDepthRedistributionAt = 0f;
            _nextNativeDepthSummaryAt = 0f;
            ResetNativeGuardDiagnosticWindow();
        }

        /// <summary>Legacy per-frame planner is inert; the active hooks correct native wall-target methods.</summary>
        private static void TickLegacyCompactFormationDisabled()
        {
            // Intentionally inert. No separate per-frame army planner is installed.
        }
        private static void RecordFormationSample(int archerId, Archer archer, TargetState state,
            bool hasAssignedCluster, bool? canShoot)
        {
            if (!Plugin.DiagnosticsRunSmartArchers || Plugin.LogSource == null || archerId == 0 ||
                !DiagnosticArcherIds.Add(archerId)) return;

            _clusterEligible++;
            if (state.ArcherPointer == IntPtr.Zero)
            {
                _lastRangeReason = "tracked Archer has no current range-planner state";
                return;
            }
            _lastRangeReason = state.RangeReason;
            if (state.InEffectiveRange) _clusterInEffectiveRange++;
            if (state.NativeObstacleScreenClear) _clusterObstacleScreenClear++;
            float actualX = archer.transform.position.x;
            if (Finite(actualX))
            {
                if (state.IsRightSide)
                {
                    _rightTargetMinX = Math.Min(_rightTargetMinX, state.AppliedTargetX);
                    _rightTargetMaxX = Math.Max(_rightTargetMaxX, state.AppliedTargetX);
                    _rightActualMinX = Math.Min(_rightActualMinX, actualX);
                    _rightActualMaxX = Math.Max(_rightActualMaxX, actualX);
                    _rightWallDistanceTotal += Math.Abs(state.WallX - actualX);
                    _rightWallDistanceSamples++;
                    if (_rightColliderLayer < 0) _rightColliderLayer = state.ArcherColliderLayer;
                    if (state.HasEffectiveInterval && Finite(state.SafeMinX)) _rightSafeMinX = Math.Min(_rightSafeMinX, state.SafeMinX);
                    if (state.HasEffectiveInterval && Finite(state.EffectiveMaxX)) _rightEffectiveMaxX = Math.Max(_rightEffectiveMaxX, state.EffectiveMaxX);
                }
                else
                {
                    _leftTargetMinX = Math.Min(_leftTargetMinX, state.AppliedTargetX);
                    _leftTargetMaxX = Math.Max(_leftTargetMaxX, state.AppliedTargetX);
                    _leftActualMinX = Math.Min(_leftActualMinX, actualX);
                    _leftActualMaxX = Math.Max(_leftActualMaxX, actualX);
                    _leftWallDistanceTotal += Math.Abs(state.WallX - actualX);
                    _leftWallDistanceSamples++;
                    if (_leftColliderLayer < 0) _leftColliderLayer = state.ArcherColliderLayer;
                    if (state.HasEffectiveInterval && Finite(state.SafeMinX)) _leftSafeMinX = Math.Min(_leftSafeMinX, state.SafeMinX);
                    if (state.HasEffectiveInterval && Finite(state.EffectiveMaxX)) _leftEffectiveMaxX = Math.Max(_leftEffectiveMaxX, state.EffectiveMaxX);
                }
            }
            if (!hasAssignedCluster || !state.IsSharedPosition) return;
            _clusterAssigned++;
            if (state.SharedPositionIndex >= 0 && state.SharedPositionIndex < state.SharedPositionCount)
            {
                if (state.IsRightSide) RightSharedPositionIds.Add(state.SharedPositionIndex);
                else LeftSharedPositionIds.Add(state.SharedPositionIndex);
            }
            if (!Finite(actualX)) return;
            if (ArcherDefensePositionRules.HasArrived(actualX, state.AppliedTargetX, NativeArrivalTolerance())) _clusterConverged++;
            else
            {
                Mover mover = GameAccess.Read<Mover>(archer, "_mover");
                if (mover != null && !mover.movingToGoal) _clusterSeparated++;
            }
            if (canShoot == true) _clusterCanShoot++;
        }

        private static void RecordUnresolvedCollider(int archerId)
        {
            if (Plugin.DiagnosticsRunSmartArchers && archerId != 0 &&
                UnresolvedArcherIds.Add(archerId)) _clusterUnresolvedColliderConditions++;
        }

        private static bool? ReadObservedNativeShootEligibility(int archerId)
        {
            return ArcherDiagnostics.TryGetValue(archerId, out ArcherDiagnosticState state) &&
                state.HasNativeShootEligibility ? state.NativeShootEligibility : (bool?)null;
        }

        internal static void ObserveNativeShootEligibility(Archer archer, bool result)
        {
            if (!Plugin.DiagnosticsRunSmartArchers || archer == null) return;
            try
            {
                int id = archer.GetInstanceID();
                if (id == 0 || !ArcherDiagnostics.TryGetValue(id, out ArcherDiagnosticState state)) return;
                state.HasNativeShootEligibility = true;
                state.NativeShootEligibility = result;
                ArcherDiagnostics[id] = state;
                if (result && state.Eligible && ShootingEligibleArcherIds.Add(id)) _diagnosticShootingEligible++;
            }
            catch { }
        }

        private static bool TryPassesNativeObstacleScreen(Archer archer, ArrowAttack attack, GameObject target,
            float candidateRootX, float targetX, bool rightSide)
        {
            if (archer == null || attack == null || target == null || !target.activeInHierarchy ||
                !Finite(candidateRootX) || !Finite(targetX)) return false;
            try
            {
                Transform sourceTransform = archer.transform;
                if (sourceTransform == null) return false;
                Vector3 sourcePosition = sourceTransform.position;
                Vector2 originOffset = GameAccess.Read<Vector2>(attack, "_arrowOriginOffset");
                float direction = rightSide ? 1f : -1f;
                Vector2 arrowOrigin = new Vector2(candidateRootX + direction * originOffset.x,
                    sourcePosition.y + originOffset.y);
                float gravity = GameAccess.Read<float>(attack, "_arrowGravity");
                if (!Finite(arrowOrigin.x) || !Finite(arrowOrigin.y) || !Finite(gravity) || gravity >= 0f)
                    return false;

                // BestShot can return a high/fallback arc even when its low arc is blocked.
                // Screen the returned force as native code does. ParabolaCast uses five
                // segments and world gravity: clear is a sampled obstacle result, never a hit.
                Vector2 force = GameAccess.Invoke<UnityEngine.Vector2>(attack, "BestShot", target, arrowOrigin, gravity, false, false);
                if (!Finite(force.x) || !Finite(force.y) || force.x * direction <= 0.0001f) return false;
                Collider2D targetCollider = target.GetComponentInChildren<Collider2D>();
                if (targetCollider == null) return false;
                Vector3 center = targetCollider.bounds.center;
                Vector2 relativeTarget = new Vector2(center.x - arrowOrigin.x, center.y - arrowOrigin.y);
                if (!Finite(relativeTarget.x) || !Finite(relativeTarget.y) || relativeTarget.x * direction <= 0f)
                    return false;
                if (_obstacleMask == 0) _obstacleMask = LayerMask.GetMask("Obstacles");
                return _obstacleMask != 0 && !Util.ParabolaCast(force, arrowOrigin, relativeTarget, _obstacleMask);
            }
            catch
            {
                return false;
            }
        }

        private static void FlushClusterDiagnostics(float now)
        {
            if (now < _nextClusterDiagnosticAt || ArcherDiagnostics.Count == 0 || Plugin.LogSource == null) return;
            _nextClusterDiagnosticAt = now + 30f;
            int eligible = 0, assigned = 0, colliderBlocked = 0, plannerRejected = 0, nativeFallback = 0;
            int inactive = 0, knight = 0, guardSlot = 0, notWallDefense = 0, playerControl = 0;
            int runtimeGate = 0, worldNotReady = 0, invalidIdentity = 0, invalidTarget = 0;
            int noArrowAttack = 0, invalidProjectile = 0, missingWall = 0, wallNotIntact = 0;
            int sideMismatch = 0, diagnosticError = 0;
            float observedLeftMin = float.PositiveInfinity, observedLeftMax = float.NegativeInfinity;
            float observedRightMin = float.PositiveInfinity, observedRightMax = float.NegativeInfinity;
            float targetLeftMin = float.PositiveInfinity, targetLeftMax = float.NegativeInfinity;
            float targetRightMin = float.PositiveInfinity, targetRightMax = float.NegativeInfinity;
            float desiredLeftMin = float.PositiveInfinity, desiredLeftMax = float.NegativeInfinity;
            float desiredRightMin = float.PositiveInfinity, desiredRightMax = float.NegativeInfinity;
            float moverLeftMin = float.PositiveInfinity, moverLeftMax = float.NegativeInfinity;
            float moverRightMin = float.PositiveInfinity, moverRightMax = float.NegativeInfinity;
            float requestedLeftMin = float.PositiveInfinity, requestedLeftMax = float.NegativeInfinity;
            float requestedRightMin = float.PositiveInfinity, requestedRightMax = float.NegativeInfinity;
            foreach (KeyValuePair<int, ArcherDiagnosticState> pair in ArcherDiagnostics)
            {
                ArcherDiagnosticState state = pair.Value;
                if (state.Eligible)
                {
                    eligible++;
                    if (state.Stage == ArcherDiagnosticStage.AnchorAssigned) assigned++;
                    else if (state.Stage == ArcherDiagnosticStage.ColliderBlocked) colliderBlocked++;
                    else if (state.Stage == ArcherDiagnosticStage.PlannerRejected) plannerRejected++;
                    else if (state.Stage == ArcherDiagnosticStage.NativeFallback) nativeFallback++;
                    if (state.HasActualX)
                    {
                        if (state.IsRightSide)
                        {
                            observedRightMin = Math.Min(observedRightMin, state.ActualX);
                            observedRightMax = Math.Max(observedRightMax, state.ActualX);
                        }
                        else
                        {
                            observedLeftMin = Math.Min(observedLeftMin, state.ActualX);
                            observedLeftMax = Math.Max(observedLeftMax, state.ActualX);
                        }
                    }
                    if (state.HasTargetX)
                    {
                        if (state.IsRightSide)
                        {
                            targetRightMin = Math.Min(targetRightMin, state.NativeTargetX);
                            targetRightMax = Math.Max(targetRightMax, state.NativeTargetX);
                            desiredRightMin = Math.Min(desiredRightMin, state.DesiredTargetX);
                            desiredRightMax = Math.Max(desiredRightMax, state.DesiredTargetX);
                        }
                        else
                        {
                            targetLeftMin = Math.Min(targetLeftMin, state.NativeTargetX);
                            targetLeftMax = Math.Max(targetLeftMax, state.NativeTargetX);
                            desiredLeftMin = Math.Min(desiredLeftMin, state.DesiredTargetX);
                            desiredLeftMax = Math.Max(desiredLeftMax, state.DesiredTargetX);
                        }
                    }
                    if (state.HasMoverGoal)
                    {
                        if (state.IsRightSide)
                        {
                            moverRightMin = Math.Min(moverRightMin, state.MoverGoalX);
                            moverRightMax = Math.Max(moverRightMax, state.MoverGoalX);
                        }
                        else
                        {
                            moverLeftMin = Math.Min(moverLeftMin, state.MoverGoalX);
                            moverLeftMax = Math.Max(moverLeftMax, state.MoverGoalX);
                        }
                    }
                    if (state.HasMoverRequest)
                    {
                        if (state.IsRightSide)
                        {
                            requestedRightMin = Math.Min(requestedRightMin, state.LastMoverRequestX);
                            requestedRightMax = Math.Max(requestedRightMax, state.LastMoverRequestX);
                        }
                        else
                        {
                            requestedLeftMin = Math.Min(requestedLeftMin, state.LastMoverRequestX);
                            requestedLeftMax = Math.Max(requestedLeftMax, state.LastMoverRequestX);
                        }
                    }
                    continue;
                }

                switch (state.Stage)
                {
                    case ArcherDiagnosticStage.ExcludedInactive: inactive++; break;
                    case ArcherDiagnosticStage.ExcludedKnightEscort: knight++; break;
                    case ArcherDiagnosticStage.ExcludedGuardSlot: guardSlot++; break;
                    case ArcherDiagnosticStage.ExcludedNotWallDefense: notWallDefense++; break;
                    case ArcherDiagnosticStage.ExcludedPlayerControl: playerControl++; break;
                    case ArcherDiagnosticStage.ExcludedRuntimeGate: runtimeGate++; break;
                    case ArcherDiagnosticStage.ExcludedWorldNotReady: worldNotReady++; break;
                    case ArcherDiagnosticStage.InvalidIdentity: invalidIdentity++; break;
                    case ArcherDiagnosticStage.InvalidTarget: invalidTarget++; break;
                    case ArcherDiagnosticStage.NoActiveArrowAttack: noArrowAttack++; break;
                    case ArcherDiagnosticStage.InvalidProjectileData: invalidProjectile++; break;
                    case ArcherDiagnosticStage.MissingWall: missingWall++; break;
                    case ArcherDiagnosticStage.WallNotIntact: wallNotIntact++; break;
                    case ArcherDiagnosticStage.WallSideMismatch: sideMismatch++; break;
                    case ArcherDiagnosticStage.Error: diagnosticError++; break;
                }
            }

            int observedUnique = ArcherDiagnostics.Count;
            int unobservedNative = _diagnosticNativeArcherCount >= observedUnique
                ? _diagnosticNativeArcherCount - observedUnique : -1;
            Plugin.LogSource.LogInfo("SmartArchers wall convergence trace: totalArchers(native)=" + _diagnosticNativeArcherCount +
                "; wallTargetCalls=" + _diagnosticWallTargetCalls + "; observedUnique=" + observedUnique +
                "; nativeArcherEntriesUnobserved=" + unobservedNative +
                "; eligible=" + eligible + "; excludedByReason(inactive=" + inactive + ",knightEscort=" + knight +
                ",guardSlot=" + guardSlot + ",notWallDefense=" + notWallDefense + ",playerControl=" + playerControl +
                ",runtimeGate=" + runtimeGate + ",worldNotReady=" + worldNotReady + ",invalidIdentity=" + invalidIdentity +
                ",invalidTarget=" + invalidTarget + ",error=" + diagnosticError + ")" +
                "; anchorsAssigned=" + assigned + "; uniquePositions(L=" + LeftSharedPositionIds.Count +
                ",R=" + RightSharedPositionIds.Count + "); goalsIssued=" + _clusterGoalCorrections +
                "; moverGoalRequests(total=" + _diagnosticMoverGoalRequests +
                ",nativeSetGoal=" + _diagnosticNativeSetGoalRequests +
                ",noHaglet=" + _diagnosticNoHagletRequests + ")" +
                "; wallGoalWrites(Left:intercepted=" + _leftEvents.GoalIntercepted +
                ",applied=" + _leftEvents.GoalApplied + ",overwritten=" + _leftEvents.GoalOverwritten +
                ";Right:intercepted=" + _rightEvents.GoalIntercepted +
                ",applied=" + _rightEvents.GoalApplied + ",overwritten=" + _rightEvents.GoalOverwritten + ")" +
                "; moverRequestsWithoutSharedAnchor=" + _diagnosticMoverGoalRequestsWithoutAnchor +
                "; nativeMoverGoalWritesObserved=" + _diagnosticNativeMoverGoalWrites +
                "; goalsOverwritten=" + _clusterNativeGoalOverrides +
                "; actualXSpan(L=" + FormatRange(observedLeftMin, observedLeftMax) +
                ",R=" + FormatRange(observedRightMin, observedRightMax) + ")" +
                "; nativeTargetXSpan(L=" + FormatRange(targetLeftMin, targetLeftMax) +
                ",R=" + FormatRange(targetRightMin, targetRightMax) + ")" +
                "; desiredTargetXSpan(L=" + FormatRange(desiredLeftMin, desiredLeftMax) +
                ",R=" + FormatRange(desiredRightMin, desiredRightMax) + ")" +
                "; currentMoverGoalXSpan(L=" + FormatRange(moverLeftMin, moverLeftMax) +
                ",R=" + FormatRange(moverRightMin, moverRightMax) + ")" +
                "; nativeMoverRequestXSpan(L=" + FormatRange(requestedLeftMin, requestedLeftMax) +
                ",R=" + FormatRange(requestedRightMin, requestedRightMax) + ")" +
                "; converged(sampled)=" + _clusterConverged +
                "; shootingBlockedMovement=" + _clusterShootingDeferrals +
                "; ShouldShootEnemyTrue(sampled)=" + _diagnosticShootingEligible +
                "; colliderBlocked=" + colliderBlocked + "; plannerRejected=" + plannerRejected +
                "; nativeFallback=" + nativeFallback + "; fallbackReason=" + (_lastRangeReason ?? "none") +
                "; colliderInventory=" + (_lastColliderInventory ?? "not sampled") +
                "; nativeGoalOverridesDeferredForFiring=" + _clusterGoalOverridesDeferredForFiring +
                "; stationaryOffAnchor(separationSignalOnly; not a physics collision event)=" + _clusterSeparated +
                "; archerColliderLayer(L=" + _leftColliderLayer + ",R=" + _rightColliderLayer +
                "); exportedLayer10SelfCollision=disabled; runtimeArcherColliderLayerIsSeparatelyReported=true" +
                "; inEffectiveRange(sampled)=" + _clusterInEffectiveRange +
                "; nativeObstacleScreenClear=" + _clusterObstacleScreenClear +
                "; firingObserved=" + _clusterFiringEvents + "; nativeCanShoot(sampled)=" + _clusterCanShoot +
                "; targetXSpan(L=" + FormatRange(_leftTargetMinX, _leftTargetMaxX) +
                ",R=" + FormatRange(_rightTargetMinX, _rightTargetMaxX) + ")" +
                "; reason=" + (_lastRangeReason ?? "none") + ".");
            ResetClusterDiagnosticWindow();
        }

        private static string FormatRange(float minimum, float maximum)
        {
            return Finite(minimum) && Finite(maximum) && maximum >= minimum
                ? F(minimum) + ".." + F(maximum) + " (" + F(maximum - minimum) + "u)"
                : "none";
        }

        private static string FormatAverage(double total, int count)
        { return count > 0 ? (total / count).ToString("0.###", CultureInfo.InvariantCulture) + "u" : "none"; }

        private static void ResetClusterDiagnostics()
        {
            _nextClusterDiagnosticAt = 0f;
            ArcherDiagnostics.Clear();
            ResetClusterDiagnosticWindow();
        }

        private static void ResetClusterDiagnosticWindow()
        {
            DiagnosticArcherIds.Clear();
            LeftSharedPositionIds.Clear();
            RightSharedPositionIds.Clear();
            DeferredArcherIds.Clear();
            UnresolvedArcherIds.Clear();
            ShootingEligibleArcherIds.Clear();
            _clusterEligible = 0;
            _clusterAssigned = 0;
            _clusterConverged = 0;
            _clusterCanShoot = 0;
            _clusterInEffectiveRange = 0;
            _clusterObstacleScreenClear = 0;
            _clusterFiringEvents = 0;
            _clusterGoalCorrections = 0;
            _clusterNativeGoalOverrides = 0;
            _clusterGoalOverridesDeferredForFiring = 0;
            _clusterSeparated = 0;
            _diagnosticWallTargetCalls = 0;
            _diagnosticNativeArcherCount = -1;
            _diagnosticMoverGoalRequests = 0;
            _diagnosticNativeSetGoalRequests = 0;
            _diagnosticNoHagletRequests = 0;
            _leftEvents = default;
            _rightEvents = default;
            _diagnosticMoverGoalRequestsWithoutAnchor = 0;
            _diagnosticNativeMoverGoalWrites = 0;
            _diagnosticShootingEligible = 0;
            _diagnosticKingdomCenterX = float.NaN;
            _nextColliderInventoryAt = 0f;
            _lastColliderInventory = null;
            _leftColliderLayer = -1;
            _rightColliderLayer = -1;
            _clusterShootingDeferrals = 0;
            _clusterUnresolvedColliderConditions = 0;
            _leftTargetMinX = float.PositiveInfinity;
            _leftTargetMaxX = float.NegativeInfinity;
            _rightTargetMinX = float.PositiveInfinity;
            _rightTargetMaxX = float.NegativeInfinity;
            _leftActualMinX = float.PositiveInfinity;
            _leftActualMaxX = float.NegativeInfinity;
            _rightActualMinX = float.PositiveInfinity;
            _rightActualMaxX = float.NegativeInfinity;
            _leftSafeMinX = float.PositiveInfinity;
            _leftEffectiveMaxX = float.NegativeInfinity;
            _rightSafeMinX = float.PositiveInfinity;
            _rightEffectiveMaxX = float.NegativeInfinity;
            _leftWallDistanceTotal = 0d;
            _rightWallDistanceTotal = 0d;
            _leftWallDistanceSamples = 0;
            _rightWallDistanceSamples = 0;
            _lastRangeReason = null;
        }

        private static int BeginArcherDiagnostic(Archer archer)
        {
            if (!Plugin.DiagnosticsRunSmartArchers || Plugin.LogSource == null) return 0;
            _diagnosticWallTargetCalls++;
            if (archer == null) return 0;
            try
            {
                int id = archer.GetInstanceID();
                if (id != 0)
                {
                    bool hasState = ArcherDiagnostics.TryGetValue(id, out ArcherDiagnosticState state);
                    if (!hasState) state.Stage = ArcherDiagnosticStage.Observed;
                    try
                    {
                        float x = archer.transform.position.x;
                        if (Finite(x))
                        {
                            state.ActualX = x;
                            state.HasActualX = true;
                            if (Finite(_diagnosticKingdomCenterX)) state.IsRightSide = x > _diagnosticKingdomCenterX;
                        }
                    }
                    catch { }
                    ArcherDiagnostics[id] = state;
                }
                return id;
            }
            catch { return 0; }
        }

        private static void UpdateArcherDiagnostic(int archerId, Archer archer,
            ArcherDiagnosticStage stage, bool eligible, bool? rightSide)
        {
            if (!Plugin.DiagnosticsRunSmartArchers || Plugin.LogSource == null || archerId == 0) return;
            ArcherDiagnosticState state = ArcherDiagnostics.TryGetValue(archerId, out ArcherDiagnosticState found)
                ? found : default;
            state.Stage = stage;
            state.Eligible = eligible;
            state.LastObservedAt = Time.unscaledTime;
            if (!eligible)
            {
                state.GeometryValid = false;
                state.AnchorAssigned = false;
                state.ActualConverged = false;
                state.HasTargetX = false;
            }
            try
            {
                float x = archer == null || archer.transform == null ? float.NaN : archer.transform.position.x;
                if (Finite(x))
                {
                    state.ActualX = x;
                    state.HasActualX = true;
                    if (Finite(_diagnosticKingdomCenterX)) state.IsRightSide = x > _diagnosticKingdomCenterX;
                }
            }
            catch { }
            if (rightSide.HasValue) state.IsRightSide = rightSide.Value;
            ArcherDiagnostics[archerId] = state;
        }

        private static void UpdateArcherDiagnosticTargets(int archerId, Archer archer,
            float nativeTargetX, float desiredTargetX)
        {
            if (!Plugin.DiagnosticsRunSmartArchers || Plugin.LogSource == null || archerId == 0) return;
            if (!ArcherDiagnostics.TryGetValue(archerId, out ArcherDiagnosticState state)) return;
            if (Finite(nativeTargetX) && Finite(desiredTargetX))
            {
                state.NativeTargetX = nativeTargetX;
                state.DesiredTargetX = desiredTargetX;
                state.HasTargetX = true;
                state.IsRightSide = nativeTargetX > _diagnosticKingdomCenterX;
            }
            float now = Time.unscaledTime;
            state.LastObservedAt = now;
            if (Targets.TryGetValue(archerId, out TargetState target) && target.ArcherPointer == NativeObjectIdentity.Get(archer))
            {
                state.GeometryValid = target.HasColliderGeometry;
                state.AnchorAssigned = target.IsSharedPosition;
                state.ActualConverged = target.IsSharedPosition && state.HasActualX &&
                    ArcherDefensePositionRules.HasArrived(state.ActualX, target.AppliedTargetX, NativeArrivalTolerance());
                state.WallClearance = target.IsRightSide
                    ? target.ColliderClearBoundaryX - state.ActualX
                    : state.ActualX - target.ColliderClearBoundaryX;
            }
            if (now >= state.NextMoverSampleAt)
            {
                state.NextMoverSampleAt = now + 0.5f;
                try
                {
                    Mover mover = archer == null ? null : GameAccess.Read<Mover>(archer, "_mover");
                    if (mover != null && NativeObjectIdentity.Get(mover) != IntPtr.Zero)
                    {
                        float moverGoalX = mover.GetGoal().x;
                        if (Finite(moverGoalX))
                        {
                            state.MoverGoalX = moverGoalX;
                            state.HasMoverGoal = true;
                        }
                    }
                }
                catch { }
            }
            ArcherDiagnostics[archerId] = state;
        }

        private static string DescribeColliders(GameObject root)
        {
            if (root == null) return "root-missing";
            try
            {
                Collider2D[] colliders = root.GetComponentsInChildren<Collider2D>(true);
                if (colliders == null || colliders.Length == 0) return "none";
                StringBuilder description = new StringBuilder(192);
                int limit = Math.Min(colliders.Length, 8);
                for (int i = 0; i < limit; i++)
                {
                    Collider2D collider = colliders[i];
                    if (i > 0) description.Append('|');
                    if (collider == null)
                    {
                        description.Append("null");
                        continue;
                    }
                    description.Append(collider.GetType().Name).Append('#').Append(i)
                        .Append("[obj=").Append(collider.gameObject == null ? "missing" : collider.gameObject.name)
                        .Append(",layer=").Append(collider.gameObject == null ? -1 : collider.gameObject.layer)
                        .Append(",trigger=").Append(collider.isTrigger)
                        .Append(",enabled=").Append(collider.enabled)
                        .Append(",active=").Append(collider.gameObject != null && collider.gameObject.activeInHierarchy);
                    if (collider.enabled && collider.gameObject != null && collider.gameObject.activeInHierarchy)
                    {
                        Bounds bounds = collider.bounds;
                        description.Append(",x=").Append(F(bounds.min.x)).Append("..").Append(F(bounds.max.x));
                    }
                    description.Append(']');
                }
                if (colliders.Length > limit) description.Append("|+").Append(colliders.Length - limit).Append(" more");
                return description.ToString();
            }
            catch (Exception ex)
            {
                return "inspection-failed:" + ex.GetType().Name;
            }
        }

        internal static void TickDiagnostics()
        {
            if (!Plugin.DiagnosticsRunSmartArchers || Plugin.LogSource == null) return;
            float now = Time.unscaledTime;
            FlushDiagnostics(now);
            FlushClusterDiagnostics(now);
        }

        internal static void ObserveArrowFired(Archer archer)
        {
            if (!Plugin.DiagnosticsRunSmartArchers || archer == null) return;
            try
            {
                int id = archer.GetInstanceID();
                if (id != 0 && NativeGuardAssignments.TryGetValue(id, out NativeGuardAssignment assignment) &&
                    assignment.ArcherPointer == NativeObjectIdentity.Get(archer))
                {
                    if (assignment.Side == Side.Right) _nativeGuardRightFired++;
                    else _nativeGuardLeftFired++;
                    assignment.NativeFireCalls++;
                    NativeGuardAssignments[id] = assignment;
                }
                if (id != 0 && TrackedArchers.TryGetValue(id, out Archer tracked) &&
                    tracked != null && NativeObjectIdentity.Get(tracked) == NativeObjectIdentity.Get(archer) &&
                    Targets.TryGetValue(id, out TargetState state) &&
                    TryGetCurrentDefenseKingdom(archer, state, out Kingdom kingdom) &&
                    OwnsNativeWallDefense(archer, kingdom))
                {
                    _clusterFiringEvents++;
                    if (state.IsRightSide) _rightEvents.NativeFireCalls++;
                    else _leftEvents.NativeFireCalls++;
                }
            }
            catch { }
        }

        private static bool IsSafeSharedCandidate(Kingdom kingdom, float centerX, float wallX,
            float colliderClearBoundaryX, Bounds wallBounds, float candidateX, bool rightSide)
        {
            return kingdom != null && Finite(candidateX) &&
                ArcherDefensePositionRules.IsBetweenCenterAndWall(centerX, candidateX, wallX, rightSide) &&
                kingdom.IsWithinIntactWalls(candidateX) &&
                ArcherDefensePositionRules.IsColliderClear(candidateX, colliderClearBoundaryX, rightSide) &&
                !(rightSide ? candidateX > wallBounds.min.x : candidateX < wallBounds.max.x);
        }

        internal static void Reset()
        {
            Targets.Clear();
            ArcherBodyColliders.Clear();
            WallObstacleColliders.Clear();
            InvalidateSideWallBounds();
            TrackedArchers.Clear();
            TrackedArcherIds.Clear();
            TrackedArcherIndex.Clear();
            ArcherByMoverPointer.Clear();
            MoverPointerByArcherId.Clear();
            StaleArcherIds.Clear();
            _trackedArcherCursor = 0;
            _bodyLayer = _obstacleLayer = -1;
            _obstacleMask = 0;
            _kingdomId = 0;
            _island = -1;
            _kingdomPointer = IntPtr.Zero;
            _geometryRevision = 0;
            ResetNativeGuardContext();
            KnightDefenseTargets.Clear();
            _nextDiagnosticAt = 0f;
            _pendingObservations = 0;
            _pendingCorrections = 0;
            _nextGoalDiagnosticAt = 0f;
            ResetClusterDiagnostics();
            _lastDiagnostic = null;
            _failureLogged = false;
        }

        private static void EnsureContext(int kingdomId, IntPtr kingdomPointer, int island)
        {
            if (_kingdomId == kingdomId && _kingdomPointer == kingdomPointer && _island == island) return;
            Targets.Clear();
            ArcherBodyColliders.Clear();
            WallObstacleColliders.Clear();
            InvalidateSideWallBounds();
            KnightDefenseTargets.Clear();
            TrackedArchers.Clear();
            TrackedArcherIds.Clear();
            TrackedArcherIndex.Clear();
            ArcherByMoverPointer.Clear();
            MoverPointerByArcherId.Clear();
            StaleArcherIds.Clear();
            _trackedArcherCursor = 0;
            _bodyLayer = _obstacleLayer = -1;
            _obstacleMask = 0;
            _kingdomId = kingdomId;
            _kingdomPointer = kingdomPointer;
            _island = island;
            unchecked { _geometryRevision++; }
            _nextDiagnosticAt = 0f;
            _pendingObservations = 0;
            _pendingCorrections = 0;
            _nextGoalDiagnosticAt = 0f;
            ResetClusterDiagnostics();
            _lastDiagnostic = null;
        }

        private static void TrackArcher(int archerId, Archer archer)
        {
            if (archerId == 0 || archer == null) return;
            if (TrackedArchers.TryGetValue(archerId, out Archer existing))
            {
                if (existing != null && NativeObjectIdentity.Get(existing) == NativeObjectIdentity.Get(archer))
                {
                    RegisterTrackedMover(archerId, archer);
                    return;
                }
                UntrackArcher(archerId);
            }
            TrackedArchers[archerId] = archer;
            TrackedArcherIndex[archerId] = TrackedArcherIds.Count;
            TrackedArcherIds.Add(archerId);
            RegisterTrackedMover(archerId, archer);
        }

        private static void RegisterTrackedMover(int archerId, Archer archer)
        {
            if (MoverPointerByArcherId.TryGetValue(archerId, out IntPtr previousPointer))
            {
                if (ArcherByMoverPointer.TryGetValue(previousPointer, out int previousArcherId) &&
                    previousArcherId == archerId)
                    ArcherByMoverPointer.Remove(previousPointer);
                MoverPointerByArcherId.Remove(archerId);
            }

            Mover mover = archer == null ? null : GameAccess.Read<Mover>(archer, "_mover");
            IntPtr moverPointer = mover == null ? IntPtr.Zero : NativeObjectIdentity.Get(mover);
            if (moverPointer == IntPtr.Zero) return;
            ArcherByMoverPointer[moverPointer] = archerId;
            MoverPointerByArcherId[archerId] = moverPointer;
        }

        private static void UntrackArcher(int archerId)
        {
            if (TrackedArchers.TryGetValue(archerId, out Archer previous) && previous != null)
                ArcherBodyColliders.Remove(NativeObjectIdentity.Get(previous));
            TrackedArchers.Remove(archerId);
            Targets.Remove(archerId);
            if (MoverPointerByArcherId.TryGetValue(archerId, out IntPtr moverPointer))
            {
                if (ArcherByMoverPointer.TryGetValue(moverPointer, out int mappedArcherId) &&
                    mappedArcherId == archerId)
                    ArcherByMoverPointer.Remove(moverPointer);
                MoverPointerByArcherId.Remove(archerId);
            }
            if (TrackedArcherIndex.TryGetValue(archerId, out int index))
            {
                TrackedArcherIndex.Remove(archerId);
                int lastIndex = TrackedArcherIds.Count - 1;
                int lastId = TrackedArcherIds[lastIndex];
                if (index != lastIndex)
                {
                    TrackedArcherIds[index] = lastId;
                    TrackedArcherIndex[lastId] = index;
                }
                TrackedArcherIds.RemoveAt(lastIndex);
                if (index < _trackedArcherCursor) _trackedArcherCursor--;
                if (_trackedArcherCursor < 0 || _trackedArcherCursor >= TrackedArcherIds.Count)
                    _trackedArcherCursor = 0;
            }
        }

        private static bool TryGetCurrentDefenseKingdom(Archer archer, TargetState state, out Kingdom kingdom)
        {
            kingdom = null;
            if (archer == null || NativeObjectIdentity.Get(archer) != state.ArcherPointer || !archer.gameObject.activeInHierarchy ||
                archer.isKnightSoldier || GameAccess.Read<Knight>(archer, "_knight") != null || archer.inGuardSlot || GameAccess.Read<GuardSlot>(archer, "_guardSlot") != null ||
                GameAccess.Invoke<bool>(archer, "ShouldPlayerControl") || !Managers.InstExists || Managers.IsP2Active ||
                !NetworkBigBoss.HasWorldAuth || Menu.IsMenuShown || Time.timeScale <= 0f) return false;
            Managers managers = Managers.Inst;
            Game game = managers == null ? null : managers.game;
            kingdom = managers == null ? null : managers.kingdom;
            if (game == null || !game.InPlayableState || game.currentLand != state.Island || kingdom == null ||
                NativeObjectIdentity.Get(kingdom) != state.KingdomPointer || NativeObjectIdentity.Get(kingdom) != _kingdomPointer ||
                GameAccess.Read<bool>(kingdom, "_hasOverrideGuardPosition") || state.GeometryRevision != _geometryRevision) return false;
            Side side = state.IsRightSide ? Side.Right : Side.Left;
            GameObject wallObject = kingdom.intactWall == null ? null : kingdom.intactWall[side];
            Wall wall = GetCachedWallComponent(wallObject, side);
            return GameAccess.Read<Side>(archer, "_guardSide") == side && wall != null && wall.isIntact &&
                NativeObjectIdentity.Get(wall) == state.WallPointer && state.HasColliderGeometry &&
                kingdom.IsWithinIntactWalls(state.AppliedTargetX) &&
                ArcherDefensePositionRules.IsColliderClear(state.AppliedTargetX, state.ColliderClearBoundaryX, state.IsRightSide);
        }

        internal static void CorrectNativeWallArrival(Archer archer, ref bool shouldGo)
        {
            if (!shouldGo || Plugin.EnableIndependentArcherWallCorrection == null ||
                !Plugin.EnableIndependentArcherWallCorrection.Value || archer == null) return;
            try
            {
                int id = archer.GetInstanceID();
                if (id == 0 || !Targets.TryGetValue(id, out TargetState state) || !state.IsSharedPosition ||
                    !TryGetCurrentDefenseKingdom(archer, state, out Kingdom kingdom) ||
                    !TryReadNativeState(archer, out int nativeState)) return;
                // ShouldGoToWall contains its own depth formula. Align arrival with the
                // corrected goal; never call that predicate recursively from this postfix.
                if (nativeState != GameAccess.ReadConstant<int>(typeof(Archer), "GoToWall") && (nativeState != GameAccess.ReadConstant<int>(typeof(Archer), "Stand") || kingdom.isSafe)) return;
                float x = archer.transform.position.x;
                if (ArcherDefensePositionRules.HasArrived(x, state.AppliedTargetX, NativeArrivalTolerance()) &&
                    kingdom.IsWithinIntactWalls(x) &&
                    ArcherDefensePositionRules.IsColliderClear(x, state.ColliderClearBoundaryX, state.IsRightSide))
                    shouldGo = false;
            }
            catch { }
        }

        internal static void PreserveSharedWallDefenseGoal(Mover mover, ref float requestedGoalX, bool nativeSetGoal = false)
        {
            if (Plugin.EnableIndependentArcherWallCorrection == null ||
                !Plugin.EnableIndependentArcherWallCorrection.Value || mover == null) return;
            try
            {
                IntPtr moverPointer = NativeObjectIdentity.Get(mover);
                if (moverPointer == IntPtr.Zero || !ArcherByMoverPointer.TryGetValue(moverPointer, out int archerId) ||
                    !TrackedArchers.TryGetValue(archerId, out Archer archer) || archer == null ||
                    !MoverPointerByArcherId.TryGetValue(archerId, out IntPtr expectedMoverPointer) ||
                    expectedMoverPointer != moverPointer || NativeObjectIdentity.Get(archer) == IntPtr.Zero ||
                    GameAccess.Read<Mover>(archer, "_mover") == null || NativeObjectIdentity.Get(GameAccess.Read<Mover>(archer, "_mover")) != moverPointer ||
                    !Finite(requestedGoalX)) return;

                bool hasState = Targets.TryGetValue(archerId, out TargetState state) &&
                    state.ArcherPointer == NativeObjectIdentity.Get(archer) && state.KingdomPointer == _kingdomPointer &&
                    state.GeometryRevision == _geometryRevision;
                if (Plugin.DiagnosticsRunSmartArchers)
                {
                    _diagnosticMoverGoalRequests++;
                    if (nativeSetGoal) _diagnosticNativeSetGoalRequests++;
                    else _diagnosticNoHagletRequests++;
                    if (!hasState || !state.IsSharedPosition) _diagnosticMoverGoalRequestsWithoutAnchor++;
                    if (ArcherDiagnostics.TryGetValue(archerId, out ArcherDiagnosticState diagnostic))
                    {
                        diagnostic.HasMoverRequest = true;
                        diagnostic.LastMoverRequestX = requestedGoalX;
                        ArcherDiagnostics[archerId] = diagnostic;
                    }
                }

                if (!hasState || !state.IsSharedPosition || state.WallPointer == IntPtr.Zero ||
                    !Finite(requestedGoalX)) return;
                if (!TryGetCurrentDefenseKingdom(archer, state, out Kingdom kingdom) ||
                    !OwnsNativeWallDefense(archer, kingdom)) return;
                if (Plugin.DiagnosticsRunSmartArchers)
                {
                    if (state.IsRightSide) _rightEvents.GoalIntercepted++;
                    else _leftEvents.GoalIntercepted++;
                    // Goal setters do not clear Mover's pause timeout. Native shooting
                    // retains Pause/UnPause ownership even when its next goal is corrected.
                    if (mover.IsPaused())
                    {
                        if (state.IsRightSide) _rightEvents.GoalWritesWhilePaused++;
                        else _leftEvents.GoalWritesWhilePaused++;
                    }
                }

                float tolerance = Math.Max(0.015f, state.PhysicalPitch * 0.1f);
                if (Math.Abs(requestedGoalX - state.AppliedTargetX) <= tolerance) return;
                requestedGoalX = state.AppliedTargetX;
                if (Plugin.DiagnosticsRunSmartArchers) _clusterNativeGoalOverrides++;
            }
            catch
            {
                // A stale IL2CPP object or transition leaves the original native goal intact.
            }
        }

        internal static void ObserveNativeMoverGoalWrite(Mover mover)
        {
            if (!Plugin.DiagnosticsRunSmartArchers || mover == null) return;
            try
            {
                IntPtr moverPointer = NativeObjectIdentity.Get(mover);
                if (moverPointer == IntPtr.Zero || !ArcherByMoverPointer.TryGetValue(moverPointer, out int archerId) ||
                    !TrackedArchers.TryGetValue(archerId, out Archer archer) || archer == null ||
                    NativeObjectIdentity.Get(archer) == IntPtr.Zero || GameAccess.Read<Mover>(archer, "_mover") == null || NativeObjectIdentity.Get(GameAccess.Read<Mover>(archer, "_mover")) != moverPointer ||
                    !ArcherDiagnostics.TryGetValue(archerId, out ArcherDiagnosticState diagnostic)) return;
                _diagnosticNativeMoverGoalWrites++;
                float goalX = mover.GetGoal().x;
                if (Finite(goalX))
                {
                    diagnostic.MoverGoalX = goalX;
                    diagnostic.HasMoverGoal = true;
                    diagnostic.NextMoverSampleAt = Time.unscaledTime + 0.5f;
                    ArcherDiagnostics[archerId] = diagnostic;
                    if (Targets.TryGetValue(archerId, out TargetState target) && target.IsSharedPosition &&
                        TryGetCurrentDefenseKingdom(archer, target, out Kingdom kingdom) && OwnsNativeWallDefense(archer, kingdom))
                    {
                        bool applied = ArcherDefensePositionRules.HasArrived(goalX, target.AppliedTargetX, NativeArrivalTolerance());
                        if (target.IsRightSide)
                        { if (applied) _rightEvents.GoalApplied++; else _rightEvents.GoalOverwritten++; }
                        else
                        { if (applied) _leftEvents.GoalApplied++; else _leftEvents.GoalOverwritten++; }
                    }
                }
            }
            catch { }
        }

        private static void StoreTarget(int archerId, TargetState state)
        {
            Targets[archerId] = state;
        }

        private static void CacheUnchangedTarget(Kingdom kingdom, Archer archer, int archerId,
            IntPtr archerPointer, IntPtr wallPointer, int island, float nativeTargetX, Side targetSide,
            float centerX, bool targetInside, string reason, Wall wall = null)
        {
            float positionX = archer.transform.position.x;
            bool positionInside = kingdom.IsWithinIntactWalls(positionX);
            float now = Time.unscaledTime;
            TargetState state = new TargetState
            {
                ArcherPointer = archerPointer,
                KingdomPointer = NativeObjectIdentity.Get(kingdom),
                WallPointer = wallPointer,
                Island = island,
                GeometryRevision = _geometryRevision,
                NativeTargetX = nativeTargetX,
                AppliedTargetX = nativeTargetX,
                NextPositionSample = now + 1f,
                TargetWasInside = targetInside,
                PositionWasInside = positionInside,
                WasCorrected = false,
                IsDaytime = kingdom.isDaytime,
                IsSharedPosition = false
            };
            StoreTarget(archerId, state);
            ReportInvalidTarget(kingdom, archer, archerId, archerPointer, wall, targetSide, centerX,
                nativeTargetX, targetInside, reason, positionInside, nativeTargetX);
        }

        private static void SampleCurrentPosition(Kingdom kingdom, Archer archer, int archerId,
            TargetState state, out TargetState refreshed)
        {
            refreshed = state;
            float now = Time.unscaledTime;
            if (now < state.NextPositionSample) return;
            refreshed.NextPositionSample = now + 1f;
            float positionX = archer.transform.position.x;
            bool positionInside = kingdom.IsWithinIntactWalls(positionX);
            if (positionInside == state.PositionWasInside) return;
            refreshed.PositionWasInside = positionInside;
            Wall wall = null;
            try
            {
                GameObject wallObject = kingdom.intactWall[state.NativeTargetX > kingdom.CampfireWorldPosition ? Side.Right : Side.Left];
                if (wallObject != null) wall = GetCachedWallComponent(wallObject,
                    state.NativeTargetX > kingdom.CampfireWorldPosition ? Side.Right : Side.Left);
            }
            catch { }
            Side side = state.NativeTargetX > kingdom.CampfireWorldPosition ? Side.Right : Side.Left;
            ReportInvalidTarget(kingdom, archer, archerId, state.ArcherPointer, wall, side,
                kingdom.CampfireWorldPosition, state.NativeTargetX, state.TargetWasInside,
                positionInside ? "Archer returned to the intact-wall protected region" :
                    "Archer position left the intact-wall protected region while native wall target remained cached",
                positionInside, state.AppliedTargetX);
        }

        private static void TryMaintainCompactMoverGoal(Kingdom kingdom, Archer archer, ref TargetState state)
        {
            float now = Time.unscaledTime;
            if (now < state.NextCompactGoalCorrectionAt || !state.IsSharedPosition || kingdom == null || archer == null)
                return;
            state.NextCompactGoalCorrectionAt = now + CompactGoalRetryInterval;

            try
            {
                if (archer.gameObject == null || !archer.gameObject.activeInHierarchy ||
                    archer.isKnightSoldier || GameAccess.Read<Knight>(archer, "_knight") != null || archer.inGuardSlot ||
                    GameAccess.Read<GuardSlot>(archer, "_guardSlot") != null || !OwnsNativeWallDefense(archer, kingdom) || GameAccess.Invoke<bool>(archer, "ShouldPlayerControl")) return;

                float centerX = kingdom.CampfireWorldPosition;
                float desiredX = state.AppliedTargetX;
                if (!Finite(centerX) || !Finite(desiredX) || desiredX == centerX) return;
                bool rightSide = desiredX > centerX;
                Side side = rightSide ? Side.Right : Side.Left;
                if (GameAccess.Read<Side>(archer, "_guardSide") != side) return;

                GameObject wallObject = kingdom.intactWall == null ? null : kingdom.intactWall[side];
                Wall wall = GetCachedWallComponent(wallObject, side);
                if (wall == null || !wall.isIntact || NativeObjectIdentity.Get(wall) == IntPtr.Zero || NativeObjectIdentity.Get(wall) != state.WallPointer)
                    return;

                float wallX = wall.transform.position.x;
                if (!ArcherDefensePositionRules.IsBetweenCenterAndWall(centerX, desiredX, wallX, rightSide) ||
                    !kingdom.IsWithinIntactWalls(desiredX)) return;
                if (!TryGetColliderClearBoundary(kingdom, archer, wall, centerX, rightSide,
                        out float clearBoundaryX, out Bounds wallBounds, out float physicalPitch, out _, out _)) return;
                bool colliderClear = ArcherDefensePositionRules.IsColliderClear(desiredX, clearBoundaryX, rightSide) &&
                    !(rightSide ? desiredX > wallBounds.min.x : desiredX < wallBounds.max.x);
                if (!colliderClear) return;

                Mover mover = GameAccess.Read<Mover>(archer, "_mover");
                if (mover == null) return;
                float actualX = archer.transform.position.x;
                float goalX = mover.GetGoal().x;
                if (!Finite(actualX) || !Finite(goalX)) return;
                float tolerance = NativeArrivalTolerance();
                bool atDesiredPosition = ArcherDefensePositionRules.HasArrived(actualX, desiredX, tolerance);
                bool goalAtDesiredPosition = ArcherDefensePositionRules.HasArrived(goalX, desiredX, tolerance);
                if ((goalAtDesiredPosition && mover.movingToGoal) ||
                    (atDesiredPosition && !mover.movingToGoal)) return;

                // Set the destination without clearing native shooting pauses. Enemy
                // eligibility is not an executing-shot signal and must not block regrouping.
                float speed = mover.Speed;
                if (!Finite(speed) || speed <= 0f) speed = mover.goalSpeed;
                if (!Finite(speed) || speed <= 0f) return;

                // The vanilla wall-defense state machine dispatches through SetGoal,
                // not SetGoalNoHaglet. Use that same path to start/correct movement;
                // its narrowly scoped prefix preserves the shared goal if native AI
                // tries to restore a guard-depth destination afterward.
                mover.SetGoal(desiredX, speed);
                if (Plugin.DiagnosticsRunSmartArchers) _clusterGoalCorrections++;
                if (Plugin.LogSource != null && now >= _nextGoalDiagnosticAt)
                {
                    _nextGoalDiagnosticAt = now + 30f;
                    Plugin.LogSource.LogInfo("SmartArchers compact formation goal refreshed: Archer=" + archer.GetInstanceID() +
                        "; actualX=" + F(actualX) + "; previousGoalX=" + F(goalX) + "; desiredX=" + F(desiredX) +
                        "; physicalPitch=" + F(physicalPitch) + "; colliderClear=true; side=" +
                        (rightSide ? "Right" : "Left") + ".");
                }
            }
            catch (Exception ex)
            {
                if (!_failureLogged)
                {
                    _failureLogged = true;
                    Plugin.LogSource?.LogWarning("SmartArchers withheld a compact formation goal refresh after " + ex.GetType().Name + ".");
                }
            }
        }

        private static void ReportInvalidTarget(Kingdom kingdom, Archer archer, int archerId,
            IntPtr archerPointer, Wall wall, Side targetSide, float centerX, float nativeTargetX,
            bool targetInside, string reason, bool? knownPositionInside = null, float? appliedTargetX = null,
            bool colliderClear = false)
        {
            if (!Plugin.DiagnosticsRunSmartArchers || Plugin.LogSource == null) return;
            float now = Time.unscaledTime;
            bool positionInside = knownPositionInside ?? kingdom.IsWithinIntactWalls(archer.transform.position.x);
            float positionX = archer.transform.position.x;
            float moverGoalX = float.NaN;
            try
            {
                Mover mover = GameAccess.Read<Mover>(archer, "_mover");
                if (mover != null) moverGoalX = mover.GetGoal().x;
            }
            catch { }

            string wallHealth = "unknown";
            string wallHealthDisplay = "--";
            bool wallIntact = wall != null && wall.isIntact;
            float wallX = float.NaN;
            int currentWallHitPoints = -1;
            int maximumWallHitPoints = -1;
            try
            {
                if (wall != null)
                {
                    wallX = wall.transform.position.x;
                    Damageable damageable = GameAccess.Read<Damageable>(wall, "_damageable");
                    if (damageable != null)
                    {
                        currentWallHitPoints = damageable.hitPoints;
                        maximumWallHitPoints = GameAccess.Invoke<int>(wall, "GetTotalMaxHitPoints");
                        if (WallIntegrityRules.TryFormatHealth(currentWallHitPoints, maximumWallHitPoints,
                                out wallHealthDisplay))
                            wallHealth = currentWallHitPoints.ToString(CultureInfo.InvariantCulture) + "/" +
                                maximumWallHitPoints.ToString(CultureInfo.InvariantCulture);
                    }
                }
            }
            catch { }

            bool? observedEligibility = ReadObservedNativeShootEligibility(archerId);
            string nativeFiringEligibility = !observedEligibility.HasValue ? "not-observed" :
                observedEligibility.Value ? "eligible" : "not-eligible";

            bool archerOnRight = positionX > centerX;
            string detail = "Archer=" + archerId + "/0x" + archerPointer.ToInt64().ToString("X", CultureInfo.InvariantCulture) +
                "; stateEvent=Archer.GetWallTargetPos; actualX=" + F(positionX) +
                "; moverGoalX=" + F(moverGoalX) + "; nativeTargetX=" + F(nativeTargetX) +
                "; desiredTargetX=" + F(appliedTargetX ?? nativeTargetX) +
                "; centerX=" + F(centerX) + "; archerSide=" + (archerOnRight ? "Right" : "Left") +
                "; targetSide=" + (targetSide == Side.Right ? "Right" : "Left") +
                "; wallSide=" + (targetSide == Side.Right ? "Right" : "Left") +
                "; wallX=" + F(wallX) + "; wallIntact=" + wallIntact + "; wallHP=" + wallHealth +
                "; wallHealthDisplay=" + wallHealthDisplay + "; colliderClear=" + colliderClear +
                "; positionWithinIntactWalls=" + positionInside + "; nativeResultWithinIntactWalls=" + targetInside +
                "; shootRange=" + F(archer.shootRange) + "; nativeCanShoot=" + nativeFiringEligibility +
                "; KnightAssociated=" + (archer.isKnightSoldier || GameAccess.Read<Knight>(archer, "_knight") != null) +
                "; inGuardSlot=" + archer.inGuardSlot + "; reason=" + reason;

            _pendingObservations++;
            if (appliedTargetX.HasValue && !appliedTargetX.Value.Equals(nativeTargetX)) _pendingCorrections++;
            _lastDiagnostic = detail;
            FlushDiagnostics(now);
        }

        private static void FlushDiagnostics(float now)
        {
            if (_pendingObservations <= 0 || now < _nextDiagnosticAt || Plugin.LogSource == null) return;
            _nextDiagnosticAt = now + 30f;
            Plugin.LogSource.LogInfo("SmartArchers wall-position diagnostics: observed=" + _pendingObservations +
                "; corrected=" + _pendingCorrections + "; last=" + _lastDiagnostic);
            _pendingObservations = 0;
            _pendingCorrections = 0;
            _lastDiagnostic = null;
        }

        private static bool TryGetRoleBounds(Component owner, int requiredLayer,
            Dictionary<IntPtr, PhysicalColliderCache> cache, int revision,
            out Bounds bounds, out string failureReason)
        {
            bounds = default;
            failureReason = "native physical collider layer unavailable";
            if (owner == null || NativeObjectIdentity.Get(owner) == IntPtr.Zero || owner.gameObject == null || requiredLayer < 0)
                return false;
            IntPtr pointer = NativeObjectIdentity.Get(owner);
            int ownerId = owner.GetInstanceID();
            int sceneHandle = owner.gameObject.scene.handle;
            float now = Time.unscaledTime;
            if (!cache.TryGetValue(pointer, out PhysicalColliderCache entry) ||
                entry.OwnerId != ownerId || entry.SceneHandle != sceneHandle || entry.Revision != revision ||
                (entry.SelectionFailed && now >= entry.NextRetryAt))
            {
                entry = new PhysicalColliderCache
                {
                    OwnerId = ownerId,
                    SceneHandle = sceneHandle,
                    Revision = revision,
                    Colliders = owner.GetComponentsInChildren<Collider2D>(true),
                    NextRetryAt = now + 5f
                };
                cache[pointer] = entry;
            }

            bool found = false;
            Transform ownerTransform = owner.transform;
            Collider2D[] colliders = entry.Colliders;
            if (colliders != null)
            {
                for (int i = 0; i < colliders.Length; i++)
                {
                    Collider2D collider = colliders[i];
                    if (collider == null || NativeObjectIdentity.Get(collider) == IntPtr.Zero || !collider.enabled || collider.isTrigger ||
                        collider.gameObject == null || !collider.gameObject.activeInHierarchy ||
                        collider.gameObject.layer != requiredLayer || collider.gameObject.scene.handle != sceneHandle ||
                        !collider.transform.IsChildOf(ownerTransform)) continue;
                    Bounds candidate = collider.bounds;
                    if (!Finite(candidate.min.x) || !Finite(candidate.max.x) || candidate.size.x <= 0f ||
                        !Finite(candidate.min.y) || !Finite(candidate.max.y) || candidate.size.y <= 0f) continue;
                    if (found) bounds.Encapsulate(candidate);
                    else { bounds = candidate; found = true; }
                }
            }
            entry.SelectionFailed = !found;
            failureReason = found ? "none" : "no active solid collider in the verified native physical layer";
            return found;
        }

        private static Wall GetCachedWallComponent(GameObject wallObject, Side side)
        {
            int index = side == Side.Left ? 0 : side == Side.Right ? 1 : -1;
            if (index < 0 || wallObject == null || !wallObject.activeInHierarchy) return null;
            try
            {
                int instanceId = wallObject.GetInstanceID();
                IntPtr pointer = NativeObjectIdentity.Get(wallObject);
                int sceneHandle = wallObject.scene.handle;
                if (instanceId == 0 || pointer == IntPtr.Zero) return null;

                SideWallComponentCache cached = SideWallComponents[index];
                if (cached.WallObjectId == instanceId && cached.WallObjectPointer == pointer &&
                    cached.SceneHandle == sceneHandle && cached.WallObject == wallObject &&
                    cached.Component != null && cached.Component.gameObject == wallObject &&
                    NativeObjectIdentity.Get(cached.Component) != IntPtr.Zero)
                    return cached.Component;

                Wall component = wallObject.GetComponent<Wall>();
                if (component == null) return null;
                SideWallComponents[index] = new SideWallComponentCache
                {
                    WallObject = wallObject,
                    WallObjectId = instanceId,
                    WallObjectPointer = pointer,
                    SceneHandle = sceneHandle,
                    Component = component
                };
                return component;
            }
            catch { return null; }
        }

        private static bool TryGetCachedWallBounds(Wall wall, Side side, out Bounds bounds, out string failureReason)
        {
            bounds = default;
            failureReason = "invalid wall side";
            int index = side == Side.Left ? 0 : side == Side.Right ? 1 : -1;
            if (index < 0 || wall == null || NativeObjectIdentity.Get(wall) == IntPtr.Zero ||
                wall.gameObject == null || !wall.gameObject.activeInHierarchy) return false;

            if (_obstacleLayer < 0) _obstacleLayer = LayerMask.NameToLayer("Obstacles");
            SideWallBoundsCache cached = SideWallBounds[index];
            IntPtr wallPointer = NativeObjectIdentity.Get(wall);
            int wallId = wall.GetInstanceID();
            int sceneHandle = wall.gameObject.scene.handle;
            float now = Time.unscaledTime;
            if (cached.WallPointer == wallPointer && cached.WallId == wallId &&
                cached.SceneHandle == sceneHandle && cached.Revision == _geometryRevision &&
                now < cached.RefreshAt)
            {
                bounds = cached.Bounds;
                failureReason = cached.HasBounds ? "none" : "cached wall collider unavailable";
                return cached.HasBounds;
            }

            bool found = TryGetRoleBounds(wall, _obstacleLayer, WallObstacleColliders,
                _geometryRevision, out bounds, out failureReason);
            SideWallBounds[index] = new SideWallBoundsCache
            {
                WallPointer = wallPointer,
                WallId = wallId,
                SceneHandle = sceneHandle,
                Revision = _geometryRevision,
                RefreshAt = now + SharedWallBoundsRefreshInterval,
                HasBounds = found,
                Bounds = bounds
            };
            return found;
        }

        private static bool TryGetColliderClearBoundary(Kingdom kingdom, Component defender, Wall wall,
            float centerX, bool rightSide, out float boundaryX, out Bounds wallBounds, out float physicalPitch,
            out int defenderColliderLayer, out string failureReason)
        {
            boundaryX = 0f;
            wallBounds = default;
            physicalPitch = 0f;
            defenderColliderLayer = -1;
            failureReason = "unknown";
            // Serialized base/Bamboo/Norselands/Greece prefabs distinguish the Citizens query
            // capsule (a trigger) from the solid CollideWithGround child body. Wall obstacle
            // polygons belong to Obstacles. Resolve every collider in those roles, never the
            // first child collider. Bounds are live; only component discovery is cached.
            if (_bodyLayer < 0) _bodyLayer = LayerMask.NameToLayer("CollideWithGround");
            if (_obstacleLayer < 0) _obstacleLayer = LayerMask.NameToLayer("Obstacles");
            if (_obstacleMask == 0) _obstacleMask = LayerMask.GetMask("Obstacles");
            defenderColliderLayer = _bodyLayer;
            if (!TryGetCachedWallBounds(wall, rightSide ? Side.Right : Side.Left,
                    out wallBounds, out failureReason))
            { failureReason = "wall Obstacles: " + failureReason; return false; }
            if (!TryGetRoleBounds(defender, _bodyLayer, ArcherBodyColliders, 0,
                    out Bounds defenderBounds, out failureReason))
            { failureReason = "defender CollideWithGround: " + failureReason; return false; }
            float contactOffset = Math.Max(Physics2D.defaultContactOffset, NativeArrivalTolerance());
            float rootX = defender.transform.position.x;
            if (!ArcherDefensePositionRules.TryComputePhysicalBoundary(wallBounds.min.x, wallBounds.max.x,
                    defenderBounds.min.x - rootX, defenderBounds.max.x - rootX, contactOffset, centerX,
                    rightSide ? 1 : -1, out boundaryX, out physicalPitch))
            { failureReason = "invalid native body/wall bounds or protected-side clearance"; return false; }
            // A center position deeper into the protected region must be clear too.
            if (!ArcherDefensePositionRules.IsColliderClear(centerX, boundaryX, rightSide))
            { failureReason = "kingdom center fails the collider-clear interval"; return false; }
            if (Plugin.DiagnosticsRunSmartArchers && Time.unscaledTime >= _nextColliderInventoryAt)
            {
                _nextColliderInventoryAt = Time.unscaledTime + 5f;
                _lastColliderInventory = "bodyLayer=" + _bodyLayer + ";wallLayer=" + _obstacleLayer +
                    ";bodySelfCollisionIgnored=" + Physics2D.GetIgnoreLayerCollision(_bodyLayer, _bodyLayer) +
                    ";bodyWallLayerCollisionIgnored=" + Physics2D.GetIgnoreLayerCollision(_bodyLayer, _obstacleLayer) +
                    ";bodyBoundsX=" + F(defenderBounds.min.x) + ".." + F(defenderBounds.max.x) +
                    ";wallBoundsX=" + F(wallBounds.min.x) + ".." + F(wallBounds.max.x);
            }
            failureReason = "none";
            return true;
        }

        private static void TryReplanUnsafeNightGoal(Kingdom kingdom, Archer archer, Side side,
            IntPtr expectedWallPointer, ref TargetState state)
        {
            float now = Time.unscaledTime;
            if (now < state.NextGoalCorrectionAt || kingdom == null || archer == null) return;
            state.NextGoalCorrectionAt = now + 1f;
            if (kingdom.isDaytime || archer.isKnightSoldier || GameAccess.Read<Knight>(archer, "_knight") != null || archer.inGuardSlot ||
                GameAccess.Read<GuardSlot>(archer, "_guardSlot") != null || !OwnsNativeWallDefense(archer, kingdom)) return;

            try
            {
                GameObject wallObject = kingdom.intactWall == null ? null : kingdom.intactWall[side];
                Wall wall = GetCachedWallComponent(wallObject, side);
                if (wall == null || !wall.isIntact || NativeObjectIdentity.Get(wall) != expectedWallPointer) return;

                float centerX = kingdom.CampfireWorldPosition;
                bool rightSide = side == Side.Right;
                if (!TryGetColliderClearBoundary(kingdom, archer, wall, centerX, rightSide,
                        out float clearBoundaryX, out _, out _, out _, out _)) return;
                float positionX = archer.transform.position.x;
                // Do not interrupt legitimate daytime hunting or route a unit across the kingdom.
                if (rightSide ? positionX <= centerX : positionX >= centerX) return;

                Mover mover = GameAccess.Read<Mover>(archer, "_mover");
                if (mover == null) return;
                float goalX = mover.GetGoal().x;
                bool positionSafe = kingdom.IsWithinIntactWalls(positionX) &&
                    ArcherDefensePositionRules.IsColliderClear(positionX, clearBoundaryX, rightSide);
                bool goalSafe = kingdom.IsWithinIntactWalls(goalX) &&
                    ArcherDefensePositionRules.IsColliderClear(goalX, clearBoundaryX, rightSide);
                if (!ArcherDefensePositionRules.ShouldReplanDefensiveGoal(
                        positionSafe, mover.movingToGoal, goalSafe)) return;
                if (!kingdom.IsWithinIntactWalls(state.AppliedTargetX) ||
                    !ArcherDefensePositionRules.IsColliderClear(state.AppliedTargetX, clearBoundaryX, rightSide)) return;

                float speed = mover.Speed;
                if (!Finite(speed) || speed <= 0f) speed = mover.goalSpeed;
                if (!Finite(speed) || speed <= 0f) return;

                float oldGoalX = goalX;
                mover.SetGoalNoHaglet(state.AppliedTargetX, speed);
                if (Plugin.LogSource != null && now >= _nextGoalDiagnosticAt)
                {
                    _nextGoalDiagnosticAt = now + 30f;
                    Plugin.LogSource.LogInfo("SmartArchers defensive mover replan: Archer=" + archer.GetInstanceID() +
                        "; oldGoalX=" + F(oldGoalX) + "; safeGoalX=" + F(state.AppliedTargetX) +
                        "; speed=" + F(speed) + "; side=" + (rightSide ? "Right" : "Left") + ".");
                }
            }
            catch (Exception ex)
            {
                if (!_failureLogged)
                {
                    _failureLogged = true;
                    Plugin.LogSource?.LogWarning("SmartArchers withheld a defensive mover replan after " + ex.GetType().Name + ".");
                }
            }
        }

        private static string F(float value)
        { return Finite(value) ? value.ToString("0.###", CultureInfo.InvariantCulture) : "unavailable"; }

        private static bool Finite(float value)
        { return !float.IsNaN(value) && !float.IsInfinity(value); }
    }

    [HarmonyPatch(typeof(Archer), "GetWallTargetPos")]
    internal static class IndependentArcherWallTargetPatch
    {
        private static bool Prepare()
        {
            return Plugin.EnableIndependentArcherWallCorrection != null &&
                Plugin.EnableIndependentArcherWallCorrection.Value;
        }

        [HarmonyPostfix]
        private static void Postfix(Archer __instance, ref float __result)
        { IndependentArcherWallCorrection.CorrectNativeWallTarget(__instance, ref __result); }
    }

    [HarmonyPatch(typeof(Knight), "GetTargetPos")]
    internal static class IndependentKnightWallTargetPatch
    {
        private static bool Prepare()
        {
            return Plugin.EnableIndependentArcherWallCorrection != null &&
                Plugin.EnableIndependentArcherWallCorrection.Value;
        }

        [HarmonyPostfix]
        private static void Postfix(Knight __instance, ref float __result)
        { IndependentArcherWallCorrection.CorrectNativeKnightWallTarget(__instance, ref __result); }
    }

    [HarmonyPatch(typeof(Archer), nameof(Archer.SetGuardSide), typeof(Side), typeof(int))]
    internal static class IndependentArcherNativeGuardDepthPatch
    {
        private static bool Prepare()
        {
            return Plugin.EnableIndependentArcherWallCorrection != null &&
                Plugin.EnableIndependentArcherWallCorrection.Value;
        }

        [HarmonyPrefix]
        private static void Prefix(Archer __instance, Side __0, ref int __1,
            out IndependentArcherWallCorrection.NativeGuardPatchState __state)
        { IndependentArcherWallCorrection.BeginNativeGuardDepthAssignment(__instance, __0, ref __1, out __state); }

        [HarmonyFinalizer]
        private static Exception Finalizer(Archer __instance,
            IndependentArcherWallCorrection.NativeGuardPatchState __state, Exception __exception)
        {
            ArcherPopulationResolver.Invalidate();
            return IndependentArcherWallCorrection.CompleteNativeGuardDepthAssignment(__instance, __state, __exception);
        }
    }

    // Legacy movement interception is intentionally disabled. Native SetGuardSide owns depth.
    [HarmonyPatch(typeof(Mover), nameof(Mover.SetGoal), typeof(float), typeof(float))]
    internal static class IndependentArcherNativeSetGoalPatch
    {
        private static bool Prepare() => false;
    }

    // Legacy arrival override is intentionally disabled; the active target postfix keeps
    // the native predicate and GoToWall destination on the same corrected target.
    [HarmonyPatch(typeof(Archer), "ShouldGoToWall")]
    internal static class IndependentArcherWallArrivalPatch
    {
        private static bool Prepare() => false;
    }

    [HarmonyPatch(typeof(Mover), nameof(Mover.SetGoalNoHaglet), typeof(float), typeof(float))]
    internal static class IndependentArcherSharedMoverGoalPatch
    {
        private static bool Prepare() => false;
    }

    [HarmonyPatch(typeof(Archer), "FireArrow", typeof(int), typeof(bool))]
    internal static class IndependentArcherFireObservationPatch
    {
        private static bool Prepare()
        {
            return Plugin.EnableIndependentArcherWallCorrection != null &&
                Plugin.EnableIndependentArcherWallCorrection.Value && Plugin.DiagnosticsRunSmartArchers;
        }

        [HarmonyPostfix]
        private static void Postfix(Archer __instance)
        { IndependentArcherWallCorrection.ObserveArrowFired(__instance); }
    }

    [HarmonyPatch(typeof(Kingdom), "CalculateIntactWallOnSide", typeof(Side))]
    internal static class IndependentArcherWallGeometryRefreshPatch
    {
        private static bool Prepare()
        {
            return Plugin.EnableIndependentArcherWallCorrection != null &&
                Plugin.EnableIndependentArcherWallCorrection.Value;
        }

        [HarmonyPostfix]
        private static void Postfix()
        { IndependentArcherWallCorrection.NotifyWallGeometryChanged(); }
    }

    [HarmonyPatch(typeof(Kingdom), "CalculateBorderOnSide", typeof(Side))]
    internal static class IndependentArcherBorderGeometryRefreshPatch
    {
        private static bool Prepare()
        {
            return Plugin.EnableIndependentArcherWallCorrection != null &&
                Plugin.EnableIndependentArcherWallCorrection.Value;
        }

        [HarmonyPostfix]
        private static void Postfix()
        { IndependentArcherWallCorrection.NotifyWallGeometryChanged(); }
    }

    [HarmonyPatch(typeof(Wall), "HandleOnDeath", typeof(GameObject))]
    internal static class IndependentArcherWallDestroyedPatch
    {
        private static bool Prepare()
        {
            return Plugin.EnableIndependentArcherWallCorrection != null &&
                Plugin.EnableIndependentArcherWallCorrection.Value;
        }

        [HarmonyPostfix]
        private static void Postfix()
        { IndependentArcherWallCorrection.NotifyWallGeometryChanged(); }
    }

    [HarmonyPatch(typeof(Wall), nameof(Wall.HandleOnPayableUpgrade), typeof(GameObject))]
    internal static class IndependentArcherWallUpgradePatch
    {
        private static bool Prepare()
        {
            return Plugin.EnableIndependentArcherWallCorrection != null &&
                Plugin.EnableIndependentArcherWallCorrection.Value;
        }

        [HarmonyPostfix]
        private static void Postfix()
        { IndependentArcherWallCorrection.NotifyWallGeometryChanged(); }
    }

    [HarmonyPatch(typeof(Wall), nameof(Wall.OnJobFinish), typeof(Worker))]
    internal static class IndependentArcherWallRepairFinishedPatch
    {
        private static bool Prepare()
        {
            return Plugin.EnableIndependentArcherWallCorrection != null &&
                Plugin.EnableIndependentArcherWallCorrection.Value;
        }

        [HarmonyPostfix]
        private static void Postfix()
        { IndependentArcherWallCorrection.NotifyWallGeometryChanged(); }
    }

    [HarmonyPatch(typeof(Archer), "GetWallTargetPos")]
    internal static class ArcherWallTargetProfilerPatch
    {
        private static bool Prepare() => Plugin.EnablePerformanceDiagnostics != null && Plugin.EnablePerformanceDiagnostics.Value;
        [HarmonyPrefix]
        private static void Prefix(out RuntimePerformanceDiagnostics.Scope __state)
        { __state = RuntimePerformanceDiagnostics.MeasureSampled(PerformanceSubsystem.ArcherWallTarget, 8); }
        [HarmonyPostfix]
        private static void Postfix(RuntimePerformanceDiagnostics.Scope __state) { __state.Dispose(); }
    }

    [HarmonyPatch(typeof(Archer), "ShouldGoToWall")]
    internal static class ArcherShouldGoToWallProfilerPatch
    {
        private static bool Prepare() => Plugin.EnablePerformanceDiagnostics != null && Plugin.EnablePerformanceDiagnostics.Value;
        [HarmonyPrefix]
        private static void Prefix(out RuntimePerformanceDiagnostics.Scope __state)
        { __state = RuntimePerformanceDiagnostics.MeasureSampled(PerformanceSubsystem.ArcherShouldGoToWall, 16); }
        [HarmonyPostfix]
        private static void Postfix(RuntimePerformanceDiagnostics.Scope __state) { __state.Dispose(); }
    }

    [HarmonyPatch(typeof(Mover), nameof(Mover.SetGoal), typeof(float), typeof(float))]
    internal static class ArcherMoverSetGoalProfilerPatch
    {
        private static bool Prepare() => Plugin.EnablePerformanceDiagnostics != null && Plugin.EnablePerformanceDiagnostics.Value;
        [HarmonyPrefix]
        private static void Prefix(out RuntimePerformanceDiagnostics.Scope __state)
        { __state = RuntimePerformanceDiagnostics.MeasureSampled(PerformanceSubsystem.ArcherMoverHooks, 64); }
        [HarmonyPostfix]
        private static void Postfix(RuntimePerformanceDiagnostics.Scope __state) { __state.Dispose(); }
    }

    [HarmonyPatch(typeof(Mover), nameof(Mover.SetGoalNoHaglet), typeof(float), typeof(float))]
    internal static class ArcherMoverSetGoalNoHagletProfilerPatch
    {
        private static bool Prepare() => Plugin.EnablePerformanceDiagnostics != null && Plugin.EnablePerformanceDiagnostics.Value;
        [HarmonyPrefix]
        private static void Prefix(out RuntimePerformanceDiagnostics.Scope __state)
        { __state = RuntimePerformanceDiagnostics.MeasureSampled(PerformanceSubsystem.ArcherMoverHooks, 64); }
        [HarmonyPostfix]
        private static void Postfix(RuntimePerformanceDiagnostics.Scope __state) { __state.Dispose(); }
    }

    [HarmonyPatch]
    internal static class ArcherShouldShootProfilerPatch
    {
        private static MethodBase TargetMethod() => AccessTools.Method(typeof(Archer), "ShouldShootEnemy");
        private static bool Prepare() => Plugin.EnablePerformanceDiagnostics != null &&
            Plugin.EnablePerformanceDiagnostics.Value && TargetMethod() != null;
        [HarmonyPrefix]
        private static void Prefix(out RuntimePerformanceDiagnostics.Scope __state)
        { __state = RuntimePerformanceDiagnostics.MeasureSampled(PerformanceSubsystem.ArcherShouldShoot, 16); }
        [HarmonyPostfix]
        private static void Postfix(RuntimePerformanceDiagnostics.Scope __state) { __state.Dispose(); }
    }
}
