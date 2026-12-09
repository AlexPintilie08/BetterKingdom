# macOS Apple Silicon port status

Status as of 2026-12-09. This is an experimental port of the v1.9.63 baseline, commit `cfe46bccad5305a50d39178205fb0b82dca482c2`, on branch `macos-port`.

## Detected local target

- Kingdom Two Crowns Steam build `27203942`, version `2.5.1`.
- Unity `6000.3.8f1`.
- The installed game uses the Mono backend: `Assembly-CSharp.dll` and Unity managed assemblies are present; IL2CPP metadata and `GameAssembly` are absent. Interop generation is therefore not applicable.
- The game executable and `UnityPlayer.dylib` are universal binaries containing `arm64` and `x86_64` slices. The target Mac is Apple Silicon.
- The active installation, plugin directories and saves have not been modified. All alpha files and build outputs are staged under the task's `work/` directory.

## Port changes and offline verification

The Windows/IL2CPP target remains `net6.0`. The conditional macOS build targets `netstandard2.1`, uses staged BepInEx 5.4.23.6 and its bundled HarmonyX assembly, and compiles against the local game's Mono-managed assemblies. `BepInExMonoCompatibility.cs` adapts the shared plugin lifecycle, CLR arrays, object identity, and private game-member/method access. Its cached accessors handle Mono fields and IL2CPP-generated properties. Harmony targets and accessed members were checked against metadata from the installed `Assembly-CSharp.dll`; this avoids depending on offsets from earlier game versions.

The preserved v1.9.63 baseline output remains at `work/baseline/BetterKingdom-1.9.63-macos-netstandard2.1/BetterKingdom.dll` (SHA-256 `1bd96f306df1d1fa6debbd87324acebce4715d3f8d39c966db653745be5cc0fc`). The alpha build is staged at `work/builds/BetterKingdom-2.0.0-alpha.1/BetterKingdom.dll` (SHA-256 `a345593481a3ac72758870b6e0d2a71fb1dac22177718371e7ebc2c043d25fce`). Its Release build completed with zero warnings and zero errors. The output stages `System.Text.Json` and its runtime dependencies, including `System.Buffers`, `System.Numerics.Vectors`, and `System.Threading.Tasks.Extensions`, which are not present in the installed game bundle. Both offline suites pass: the main rules suite and the Independent Shop prototype suite. The .NET 6 test targets emit SDK end-of-support warnings. Tests do not launch Unity or validate Harmony patches in-game.

BepInEx `5.4.23.6` macOS universal was downloaded and unpacked only under the task's `work/deps` staging directory. The downloaded archive SHA-256 was `2e711e21f6570da964fce4654b1976500dbe043f61778bce0008500078564638`. Its Doorstop library contains `arm64`, `arm64e`, and `x86_64` slices. This dependency has not been installed into the game bundle.

Example build command (set these paths for the machine doing the build):

```sh
dotnet build BetterKingdom.Collectors.csproj -c Release \
  -p:BetterKingdomPlatform=macOS \
  -p:GameRoot="$GameRoot" \
  -p:ManagedPath="$GameRoot/Contents/Resources/Data/Managed" \
  -p:BepInExRoot="$BepInExRoot" \
  -p:OutputPath="$BUILD_OUTPUT/"
```

Offline rules tests:

```sh
DOTNET_ROLL_FORWARD=Major KTC_GAME_ROOT="$KTC_TEST_FIXTURE_ROOT" \
  dotnet run --project tests/BetterKingdom.Collectors.Rules.Tests.csproj -c Release

DOTNET_ROLL_FORWARD=Major \
  dotnet run --project Prototypes/IndependentShop/tests/IndependentShop.Prototype.Tests.csproj -c Release
```

## Runtime gate and next validation

No BepInEx files or BetterKingdom DLL have been copied to the active game. The game must be closed before backing up and installing the loader/plugin, and before the first runtime initialization test. That step is pending the user's notice that the game is closed. Saves remain untouched; once that condition is met, the active app/plugin files will be backed up before writes.

The Windows/IL2CPP target was not built here because this Mac does not have the Windows BepInEx 6 interop reference set. After installation, runtime testing is still needed for loader startup, plugin discovery, initialization/logging of each module, scene transitions, Harmony patch execution, UI behavior, and confirmation that campaign saves remain usable. A successful compile and offline tests do not establish runtime compatibility.
