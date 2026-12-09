# Changelog

## 2.0.0-alpha.1 — 2026-12-09

### Added

- AutoDeposit transfers only the exact player-coin surplus above 500 into the native Banker. Gems and player progress are preserved; bank resolution failure leaves the wallet untouched.
- AutoBanker uses strict recruitment order: usable farm plots, Builders up to 100, then unreserved Peasants for Archers. Pending native tools and transactions reserve population.
- AutoBanker retains island-day spending totals for diagnostics, with no daily spend gate. Native reserve, stock capacity, serial transaction confirmation and persistence checks remain active.
- VillageHUD shows available villagers, Farmers / plots, Builders / 100, Archers with Knight followers, shop tools, wallet/bank totals and automation states in its pixel-text layout.
- Frame-scoped shared Unity scene scans reduce repeated queries and use unsorted Unity 6 APIs on the macOS Mono build.

### Preserved

- Existing Larger Camps, Better Knights, Compact Archer Defense, Worker Distribution, Enhanced Statues, Wall Integrity & History, DayClock, and established tuning values.
- Collector gameplay and SmartKnightFormationPlanner remain excluded.

### Validation

- macOS Apple Silicon Release build succeeds with zero warnings and zero errors.
- Offline rules suite passes, including exact surplus/conservation checks, population priority, unlimited Archer demand, and 124 coins of diagnostic same-day spending across save/reload.
- Runtime loading, HUD appearance, gameplay, and campaign save/reload have not been tested; the game session and active installation were left untouched.
