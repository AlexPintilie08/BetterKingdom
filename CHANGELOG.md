# Changelog

## 2.0.0-alpha.1 — 2026-12-09

### Fixed

- BepInEx 5 plugin metadata now uses the valid `System.Version` value `2.0.0`; the package, assembly informational version, and release remain `2.0.0-alpha.1`.
- AutoDeposit reconciles the complete native wallet, including currencies other than coins and gems. Its periodic check runs independently of the capacity update and reports blocked transfers.
- AutoBuy on macOS uses the game's Newtonsoft.Json for the existing campaign ledger. Failed persistence leaves the transaction blocked and reports the operation and exception details.

### Changed

- AutoDeposit now leaves up to 200 coins in the player's wallet; the coin visual scale remains calibrated against 500 coins, so the economic threshold change does not resize coins.
- AutoBuy schedules all three professions in round-robin order and continues within the same evaluation when a shop is full, busy, unavailable or unaffordable. The default check interval is 0.5 seconds, the minimum is 0.1 seconds, and a fully confirmed purchase schedules reevaluation after 0.05 seconds. Planning reuses scene data and native payments remain serial.

### Added

- AutoDeposit transfers only the exact player-coin surplus above 200 into the native Banker. Gems and player progress are preserved; bank resolution failure leaves the wallet untouched.
- AutoBanker derives Farmer demand from usable plots, targets 100 Builders by default, and uses the remaining unreserved Peasants for Archers. Each outstanding tool or pending purchase reserves one Peasant.
- AutoBanker retains island-day spending totals for diagnostics, with no daily spend gate. Native reserve, stock capacity, serial transaction confirmation and persistence checks remain active.
- VillageHUD shows available villagers, Farmers / plots, Builders / 100, Archers with Knight followers, shop tools, wallet/bank totals and automation states in its pixel-text layout.
- Frame-scoped shared Unity scene scans reduce repeated queries and use unsorted Unity 6 APIs on the macOS Mono build.

### Preserved

- Existing Larger Camps, Better Knights, Compact Archer Defense, Worker Distribution, Enhanced Statues, Wall Integrity & History, DayClock, and established tuning values.
- Collector gameplay and SmartKnightFormationPlanner remain excluded.

### Validation

- The corrected macOS Apple Silicon Release build is recorded in `MACOS_PORT.md`.
- The last gameplay logs confirmed plugin initialization, a live Banker balance, and world authority. The economy fixes are compiled against Steam build `27257709`. Deposit, purchase and ledger write confirmation await manual play.
