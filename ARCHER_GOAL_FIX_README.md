# Better Kingdom — Archer convergence source patch

This note describes the local source changes in the v1.9.63-labelled working tree on branch work/v1.9.56-npc-ai-repair. It is a source description, not proof that the shipped binary contains identical IL.

## Archer positioning logic

ArcherDefensePositionRules.TryPlanSharedWallTarget selects up to three shared defensive X targets separated by 0.16 Unity world units. The nearest target is based on the native guard anchor and a physical wall/Archer clearance boundary. A native projectile-range envelope constrains the farthest target; target spread does not increase linearly with Archer count.

## Changes in this source snapshot

- IndependentArcherWallCorrection.cs patches native Mover.SetGoal(float,float) for a tracked independent Archer defending an intact wall, using PreserveSharedWallDefenseGoal.
- The bounded compact-goal refresh uses native Mover.SetGoal.
- A narrowly scoped Archer.ShouldGoToWall postfix marks arrival only after an eligible Archer reaches a verified safe target.
- Diagnostics distinguish SetGoal and SetGoalNoHaglet paths and report bounded left/right summaries.
- tests/Program.cs contains source-level regression contracts for these paths.

The implementation scans solid child Collider2D components in their verified roles/layers rather than selecting the first collider, which may be a trigger.

## Build and verification

Set GameRoot to a local Kingdom Two Crowns installation that has BepInEx 6 IL2CPP and generated interop assemblies. Then run:

    dotnet run --project .\tests\BetterKingdom.Collectors.Rules.Tests.csproj -c Release -p:GameRoot="$GameRoot"
    dotnet build .\BetterKingdom.Collectors.csproj -c Release -p:GameRoot="$GameRoot"

The rules test project passed in the December 9, 2026 source check. The Release build also succeeded with zero warnings and zero errors using .NET SDK 10.0.401. That build produced a different SHA-256 from the installed v1.9.63 DLL; exact source-to-binary equivalence is not established.

Physical convergence, projectile collisions and firing for large Archer populations remain gameplay-dependent.