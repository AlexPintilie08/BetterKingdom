# Independent Collector Shop prototype 0.1.4

This is a visual-only, mod-owned building. It has no `ShopTag`, `Payable`, collider, stock, payment path, or `ShopPlanner` registration. Placement remains disabled unless the existing prototype config enables it; purchases remain disabled in all cases.

The active biome's Scythe prefab is read only to measure the complete renderer bounds and native pixel scale, then to reuse its material, sprite PPU, layer, and sorting metadata. The kiosk is fitted into that measured pixel canvas with nearest-neighbor sampling, a bottom-center pivot, point filtering, clamp wrapping, and no mipmaps. Four separate decorative bag `SpriteRenderer` children use the same native rendering metadata. All PNGs are transparent RGBA files in `Assets`; the installed IL2CPP Unity `ImageConversion.LoadImage(Texture2D, Il2CppStructArray<byte>)` signature is used by the loader.

`Assets/collector-kiosk.px` is a palette preview/source derived from `Assets/collector-shop.png`. `Assets/collector-bag.png` supplies the four display slots. The native Farmer-backed Collector keeps its existing animation/controller; the main project's `Assets/collector-bag.px` now uses the new satchel art for the existing equipment overlay. No NPC or movement code changed.

Placement still uses actual intact Stone-or-better wall intervals, continuous solid Ground spans, collider clearance, and measured native shop bounds. It creates one marked root per campaign/island and removes its own root on scene, island, disable, or unload transitions. The existing Dojo and native shops are only read for spacing.

Offline rule and asset-container checks can verify paths, dimensions, alpha, and registry isolation. Unity rendering, actual native-prefab dimensions in the current biome, in-world bag alignment, sorting, and scene-transition behavior remain unverified until gameplay testing. When placement is enabled, its existing position record is stored under the BepInEx config path, not in a campaign save.
