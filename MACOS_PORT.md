# macOS Apple Silicon port status

Status as of 2026-12-09. This is an experimental port of the v1.9.63 baseline, commit `cfe46bccad5305a50d39178205fb0b82dca482c2`, on branch `macos-port`.

## Detected local target

- The requested target was Kingdom Two Crowns 2.5.1 / Steam build `27203942`. The current local Steam manifest and Unity log now identify build `27257709` / version `2.5.2`, revision `25953`.
- Unity `6000.3.8f1`, Mono backend, 64-bit ARM. `Assembly-CSharp.dll` and Unity managed assemblies are present; IL2CPP metadata and `GameAssembly` are absent, so interop generation is not applicable.
- The game executable and `UnityPlayer.dylib` are universal binaries containing `arm64` and `x86_64` slices.
- BepInEx `5.4.23.6` is installed in the game root. Steam's `LaunchOptions` points to `run_bepinex.sh`.
- The previous BepInEx log shows successful chainloader startup, discovery of the Better Kingdom plugin type, and rejection because the `2.0.0-alpha.1` attribute value is invalid as `System.Version`. The loader reported `0 plugins to load`.

## Port and static audit

The Windows/IL2CPP target remains `net6.0`. The macOS build targets `netstandard2.1`, references installed BepInEx 5.4.23.6, its bundled Harmony assembly, and the local game's Mono managed assemblies. `BepInExMonoCompatibility.cs` maps the shared plugin base to BepInEx 5 `BaseUnityPlugin` and adapts CLR arrays and object identity. The active plugin uses the inherited Mono `Awake`/`OnDestroy` lifecycle. Its config is bound before `Harmony.PatchAll`.

The active runtime components (`AutoBankerRuntime`, `PlayerBagCapacityRuntime`, and `BetterKingdomRuntime`) derive from Unity `MonoBehaviour`; their IL2CPP `IntPtr` constructors are excluded on macOS, leaving the parameterless constructors required by Unity Mono. Mono's ClassInjector shim is a no-op, as expected for this non-IL2CPP backend. Harmony references `BepInEx/core/0Harmony.dll`; the active project compiles against the installed game's assembly metadata. Static review and compilation cannot prove Harmony target resolution or patch execution in-game.

The metadata-only correction sets `[BepInPlugin]` to valid `2.0.0` while preserving `2.0.0-alpha.1` as the package, informational, and release version. Installed dependency DLLs and the Better Kingdom configuration are preserved. No game assets or saves are changed.

The preserved v1.9.63 baseline output remains at `work/baseline/BetterKingdom-1.9.63-macos-netstandard2.1/BetterKingdom.dll` (SHA-256 `1bd96f306df1d1fa6debbd87324acebce4715d3f8d39c966db653745be5cc0fc`). The corrected alpha build is staged at `work/builds/BetterKingdom-2.0.0-alpha.1/BetterKingdom.dll` (SHA-256 `17f15c2060df101b9382b823d90f44c2db5a745e86c2f09f9527454c73f95e97`); Release compilation succeeded with zero warnings and zero errors. The output stages `System.Text.Json` and runtime dependencies including `System.Buffers`, `System.Numerics.Vectors`, and `System.Threading.Tasks.Extensions`.

Earlier offline suite results are historical; no automated tests are run for this correction. The Windows/IL2CPP target was not built because this Mac does not have the Windows BepInEx 6 interop references.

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

The active plugin is `BepInEx/plugins/BetterKingdom/BetterKingdom.dll`; that directory was confirmed by the prior chainloader discovery. Before replacing the rejected DLL, the plugin directory, Better Kingdom config, BepInEx log, and Unity log were backed up to `~/Library/Application Support/KingdomTwoCrowns-CodexBackups/KTC-BetterKingdom-invalid-version-before-fix-20261209-mCLsZ8`. The config is preserved byte-for-byte; saves and game assets are untouched.

The game is closed. No launch, smoke test, harness, or automated test was run for this correction. The user's manual launch is still needed to verify plugin initialization, module logs, scene transitions, Harmony execution, and UI behavior. A successful build and static audit do not establish runtime compatibility.
