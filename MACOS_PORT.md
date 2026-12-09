# macOS Apple Silicon port status

Status as of 2026-12-09. This is an experimental port of the v1.9.63 baseline, commit `cfe46bccad5305a50d39178205fb0b82dca482c2`, on branch `macos-port`.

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
