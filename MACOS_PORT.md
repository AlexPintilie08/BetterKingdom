# macOS Apple Silicon port status

## Smart recruitment and population — 2026-12-11

- The island target is `usableFarmlandPlots + BuilderTarget + IndependentArcherCap + (KnightAttached + AvailableKnightSlots) + currentKnights + ReservePeasants`. Population comes from the live `Kingdom.characters` registry, excluding Beggars. Tool purchases reserve `max(0, availablePeasants - outstandingTools - ReservePeasants)`.
- AutoBanker now computes one Bakery demand for the whole island: `min(max(0, populationDeficit - breadStock - beggarsEating), aggregateNativeBakerySlots)`. Beggars still en route are validated against the stocked loaves; their bread is counted once. The native Beggar `_isEating` state is counted separately because the Bakery consumes bread before the Beggar's four-second promotion routine finishes.
- Local Mono assembly inspection showed `Baker.CallBeggars` respects its native `maxBeggars`, available shop item count, and `callBeggarInterval` (20 seconds by default). The SmartRecruitment Harmony guard checks the fresh population target immediately before native `Beggar.ComeToBaker`; already assigned Beggars finish, direct coin recruitment is untouched, and natural `BeggarCamp` spawn cadence/capacity is not adjusted by population demand.
- Read-only pre-install logs recorded 51 Farmers for 46 usable plots and 102 independent Archers for the 100 cap. The existing DLL's diagnostics showed role-based purchases while role deficits were present. The Unity log tail had no relevant error; these logs predate the new DLL and are not post-install runtime evidence.
- Release macOS build against local Kingdom Two Crowns 2.5.2 / Steam build `27257709`, Unity `6000.3.8f1`, Mono / Apple Silicon succeeded with zero warnings and zero errors. Output: `/tmp/betterkingdom-smart-recruitment-release/BetterKingdom.dll`; SHA-256 `70cee3bef45aeb7cb1bb5839f384d208b3fc80363902dab42c53da5a39dac133`.
- After confirming the game process had exited, installed that DLL to `BepInEx/plugins/BetterKingdom/BetterKingdom.dll`. The dependency manifest was byte-identical and left in place. The active config now has `AutoRecruitment = true`, `SmartRecruitmentEnabled = true`, and `ReservePeasants = 10`; other config values were preserved. Exactly one active `BetterKingdom.dll` was found.
- Persistent pre-install backup: `/Users/alex/Library/Application Support/KingdomTwoCrowns-CodexBackups/BetterKingdom-before-smart-recruitment-20261211`. It contains the original DLL, dependency manifest, config, SHA-256 manifest and executable `restore.sh`.
- The game was not relaunched. No automated tests, harness, smoke run or gameplay session was started; saves and Unity assets were not changed. Harmony initialization, population behavior and HUD layout await the user's manual play.

## Faster Beggar Camps and audio review — 2026-12-11

- Source defaults are 20 beggars per native camp and one second between spawns. The integration dynamically resolves `BeggarCamp`'s compiler-generated `SlowUpdate` iterator and adjusts its hardcoded five-second scan so the configured interval is total elapsed spawn cadence. It preserves native `SpawnBeggar`, tutorial gating, recruitment and the native five-unit horizontal population grouping. A Harmony prefix checks the live nearby Beggar count immediately before spawn and withholds creation at capacity or when the count cannot be verified.
- Existing `Kingdom.BeggarCamps` are refreshed during playable runtime ticks so settings cover camps present during save-load/island transitions. Active configuration is set to `MaxBeggars = 20` and `SpawnIntervalSeconds = 1` after persistent backup.
- Audio logs showed no Unity/BepInEx audio errors. Static tracing found no sound calls in economic Wallet transfers. AutoBuy directly invokes `PayableShop.Pay()`, which triggers its animator and item particle but skips the native `Payable.PerformPay()` `soundOnPay` call. There is no demonstrated repeating sound call to suppress; a sound event inside the shop's `OnBuy` animation remains unverified.
- The closed session provides no live `AudioSource` count or frame-time sample, and current logs do not record either. Audio-source concurrency and its performance impact remain unmeasured.
- Release build against the installed Kingdom Two Crowns 2.5.2 / Steam build `27257709`, Unity `6000.3.8f1`, Mono / Apple Silicon succeeded with zero warnings and zero errors. No tests, harness, smoke test, gameplay or save modification was performed, and the game was not launched.
- Installed while a fresh process check found no Kingdom/Unity process. The active config now has `Camps.MaxBeggars = 20` and `Camps.SpawnIntervalSeconds = 1`; only those settings and the camp help text were changed.
- The installed DLL matches the Release output SHA-256 `54655c9aaa24f7d2a8d22ee724fbdc7a8c05e57d71be3387b65f9870ce9d7751`. A plugin-directory search found exactly one active `BetterKingdom.dll`.
- Persistent pre-install backup: `/Users/alex/Library/Application Support/KingdomTwoCrowns-CodexBackups/BetterKingdom-2.1.0-alpha.1-before-faster-camps-20261211`; `restore.sh` restores the previous DLL and configuration. Saves and game assets were not touched.
- Source and documentation were committed and pushed on `macos-port` as `75c50a0` (`feat: speed up native beggar camps`).

## 2.1.0-alpha.1 update — 2026-12-10

- BepInEx metadata is `2.1.0`; package/informational version is `2.1.0-alpha.1`.
- Added dynamic free-Archer/ Knight-escort demand, persistent Q wallet threshold mode, fixed runtime Coins bag scale `0.14`, one-coin native Bakery transactions and once-per-second NPC Banking for unambiguous Farmer/Worker/free-Archer wallets.
- Added configurable E Quick Withdraw from the native Banker up to the active 200/1000-coin wallet threshold, with aggregate capacity checks, exact currency conservation, rollback and immediate HUD refresh.
- Fixed Quick Withdraw's single-player resolver: the native inactive Player 2 object retains `hasLocalAuthority=true`, so it is excluded by active hierarchy now. Added E-input/block logs and deferral behind an active AutoBuy transaction; unresolved purchase reservations remain fail-closed.
- Updated the HUD with active wallet threshold, Bakery stock/capacity and important AutoBuy blocking codes. Gems and original Unity asset files remain untouched; technical wallet capacity remains 10000.
- Local Release compilation against Kingdom Two Crowns 2.5.2 / build `27257709`, Unity `6000.3.8f1`, Mono / Apple Silicon succeeded with zero warnings and zero errors.
- No game was launched. No tests, smoke session, harness, gameplay, or save modification was performed. Runtime integration, transaction behavior, Bakery price display, coin collision scale and HUD layout await manual validation.
- Safe exterior Builder risk estimation, a health/damage-aware Archer threat coordinator with in-flight projectile reservations, and Max Upgrade's resumable pre-paid queue remain unimplemented; see [ARCHITECTURE.md](ARCHITECTURE.md#explicit-scope-limits).
- A persistent pre-install backup of the Better Kingdom plugin directory and config was created while the game was closed at `~/Library/Application Support/KingdomTwoCrowns-CodexBackups/BetterKingdom-2.1.0-alpha.1-before-install-20261210`; it includes `restore.sh` and a SHA-256 manifest. Saves and game assets were not included or modified.
- The active `BepInEx/plugins/BetterKingdom/BetterKingdom.dll` and `.deps.json` were replaced from the successful Release output and verified byte-for-byte by SHA-256. A recursive plugin-directory search found exactly one active `BetterKingdom.dll`.
- Steam launch options, Doorstop files, BepInEx loader files and macOS security settings were left unchanged. The game remains closed.

Status as of 2026-12-09 for baseline details. This is an experimental port of the v1.9.63 baseline, commit `cfe46bccad5305a50d39178205fb0b82dca482c2`, on branch `macos-port`.

## Detected local target

- The requested target was Kingdom Two Crowns 2.5.1 / Steam build `27203942`. The current local Steam manifest and Unity log now identify build `27257709` / version `2.5.2`, revision `25953`.
- Unity `6000.3.8f1`, Mono backend, 64-bit ARM. `Assembly-CSharp.dll` and Unity managed assemblies are present; IL2CPP metadata and `GameAssembly` are absent, so interop generation is not applicable.
- The game executable and `UnityPlayer.dylib` are universal binaries containing `arm64` and `x86_64` slices.
- BepInEx `5.4.23.6` is installed in the game root. Steam's `LaunchOptions` points to `run_bepinex.sh`.
- The latest BepInEx log confirms successful startup of Better Kingdom with plugin metadata `2.0.0` and the package label `2.0.0-alpha.1`.

## Port and static audit

The Windows/IL2CPP target remains `net6.0`. The macOS build targets `netstandard2.1`, references installed BepInEx 5.4.23.6, its bundled Harmony assembly, and the local game's Mono managed assemblies. `BepInExMonoCompatibility.cs` maps the shared plugin base to BepInEx 5 `BaseUnityPlugin` and adapts CLR arrays and object identity. The active plugin uses the inherited Mono `Awake`/`OnDestroy` lifecycle. Its config is bound before `Harmony.PatchAll`.

The active runtime components (`AutoBankerRuntime`, `PlayerBagCapacityRuntime`, and `BetterKingdomRuntime`) derive from Unity `MonoBehaviour`; their IL2CPP `IntPtr` constructors are excluded on macOS, leaving the parameterless constructors required by Unity Mono. Mono's ClassInjector shim is a no-op, as expected for this non-IL2CPP backend. Harmony references `BepInEx/core/0Harmony.dll`; the active project compiles against the installed game's assembly metadata. Static review and compilation cannot prove Harmony target resolution or patch execution in-game.

## Economy diagnosis and fix

The session logged 277 coins, zero gems, and 278 total currency. The local Mono assembly shows `Wallet.TotalCurrency` sums every native currency. AutoDeposit now verifies each other currency alongside the exact coin and bank deltas.

AutoBuy had single player world authority, resolved campaign identity, and read 246 coins from the live Banker. The Scythe cost 4 with a reserve of 200. Both ledger initialization and transaction reservation failed with `TypeLoadException` before payment. The old diagnostic retained only the exception class. Another cycle deferred while the Scythe shop was handling a manual interaction.

The macOS build now references the game's Newtonsoft.Json for the existing ledger schema. The old System.Text.Json dependency files are no longer part of the macOS package. AutoBuy still requires verified campaign identity and a successful ledger write before payment.

## Build command

```sh
dotnet build BetterKingdom.Collectors.csproj -c Release \
  -p:BetterKingdomPlatform=macOS \
  -p:GameRoot="$GameRoot" \
  -p:ManagedPath="$GameRoot/KingdomTwoCrowns.app/Contents/Resources/Data/Managed" \
  -p:BepInExRoot="$GameRoot" \
  -p:OutputPath="$BUILD_OUTPUT/"
```

## Installation and next validation

The active plugin is `BepInEx/plugins/BetterKingdom/BetterKingdom.dll`. The plugin directory, configuration and existing diagnostic logs were backed up before installation.

The Release build succeeded with zero warnings and zero errors. AutoDeposit startup diagnostics report both wallet hooks and the periodic runtime. The first manual launch can confirm the transfer to the live Banker, the ledger write, and a purchase above the configured reserve.
