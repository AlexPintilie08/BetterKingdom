using System;
using System.Collections.Generic;
using System.IO;
using Il2CppInterop.Runtime;
using UnityEngine;

namespace BetterKingdom.Collectors
{
    internal static class CollectorGraphics
    {
        internal sealed class EquipmentBinding
        {
            internal GameObject Actor;
            internal SpriteRenderer Body;
            internal Transform Uniform;
            internal SpriteRenderer UniformRenderer;
            internal Transform Bag;
            internal SpriteRenderer BagRenderer;
        }

        internal const string UniformVisualName = "Better Kingdom Collector Uniform Visual";
        internal const string BagVisualName = "Better Kingdom Collector Bag Visual";

        private static readonly List<Sprite> Sprites = new List<Sprite>();
        private static readonly List<Texture2D> Textures = new List<Texture2D>();
        private static readonly Dictionary<float, Sprite> BagSprites = new Dictionary<float, Sprite>();
        private static readonly Dictionary<int, Dictionary<float, Sprite>> UniformSprites = new Dictionary<int, Dictionary<float, Sprite>>();
        private static readonly string[] UniformResources =
        {
            "BetterKingdom.Collectors.Assets.collector-uniform.px",
            "BetterKingdom.Collectors.Assets.collector-uniform-walk-a.px",
            "BetterKingdom.Collectors.Assets.collector-uniform-walk-b.px",
            "BetterKingdom.Collectors.Assets.collector-uniform-collect.px",
            "BetterKingdom.Collectors.Assets.collector-uniform-deposit.px"
        };
        private static bool _reportedAssetFailure;

        internal static Sprite GetBagSprite(float pixelsPerUnit)
        {
            if (!Finite(pixelsPerUnit) || pixelsPerUnit <= 0f) return null;
            Sprite sprite;
            if (BagSprites.TryGetValue(pixelsPerUnit, out sprite) && sprite != null) return sprite;
            int width, height;
            Color32[] pixels = ReadPixelAsset("BetterKingdom.Collectors.Assets.collector-bag.px", out width, out height);
            if (pixels == null) return null;
            sprite = CreateSprite(pixels, width, height, new Vector2(0.5f, 0.05f), pixelsPerUnit);
            BagSprites[pixelsPerUnit] = sprite;
            return sprite;
        }

        private static Sprite GetUniformSprite(float pixelsPerUnit, int frame)
        {
            if (!Finite(pixelsPerUnit) || pixelsPerUnit <= 0f) return null;
            frame = Mathf.Clamp(frame, 0, UniformResources.Length - 1);
            Dictionary<float, Sprite> byScale;
            if (!UniformSprites.TryGetValue(frame, out byScale))
            {
                byScale = new Dictionary<float, Sprite>();
                UniformSprites.Add(frame, byScale);
            }
            Sprite cached;
            if (byScale.TryGetValue(pixelsPerUnit, out cached) && cached != null) return cached;
            int width, height;
            Color32[] pixels = ReadPixelAsset(UniformResources[frame], out width, out height);
            if (pixels == null) return null;
            Sprite sprite = CreateSprite(pixels, width, height, new Vector2(0.5f, 0.5f), pixelsPerUnit);
            byScale[pixelsPerUnit] = sprite;
            return sprite;
        }

        internal static SpriteRenderer[] GetBaseRenderers(GameObject root)
        {
            if (root == null) return new SpriteRenderer[0];
            SpriteRenderer[] all = root.GetComponentsInChildren<SpriteRenderer>(true);
            var result = new List<SpriteRenderer>();
            for (int i = 0; i < all.Length; i++)
            {
                SpriteRenderer renderer = all[i];
                if (renderer == null || HasCustomVisualAncestor(renderer.transform, root.transform)) continue;
                result.Add(renderer);
            }
            return result.ToArray();
        }

        private static bool HasCustomVisualAncestor(Transform child, Transform root)
        {
            for (Transform current = child; current != null && current != root; current = current.parent)
                if (current.name == UniformVisualName || current.name == BagVisualName) return true;
            return false;
        }

        internal static bool ApplyCollectorBagVisual(DroppableTool tool)
        {
            if (tool == null || tool.gameObject == null) return false;
            var component = tool.gameObject.GetComponentInChildren(Il2CppType.Of<SpriteRenderer>(), true);
            SpriteRenderer renderer = component == null ? null : component.TryCast<SpriteRenderer>();
            if (renderer == null || renderer.sprite == null) return false;
            Sprite bag = GetBagSprite(renderer.sprite.pixelsPerUnit);
            if (bag == null) return false;
            renderer.sprite = bag;
            return true;
        }

        internal static bool CanDecorateCollectorBagPrefab(Droppable prefab)
        {
            if (prefab == null) return false;
            DroppableTool tool = prefab.TryCast<DroppableTool>();
            if (tool == null || tool.gameObject == null) return false;
            var component = tool.gameObject.GetComponentInChildren(Il2CppType.Of<SpriteRenderer>(), true);
            SpriteRenderer renderer = component == null ? null : component.TryCast<SpriteRenderer>();
            return renderer != null && renderer.sprite != null && GetBagSprite(renderer.sprite.pixelsPerUnit) != null;
        }

        internal static EquipmentBinding AttachCollectorEquipment(GameObject actor, CollectorState state)
        {
            if (actor == null) return null;
            SpriteRenderer body = GetCharacterBodyRenderer(actor);
            if (body == null || body.sprite == null) return null;
            float ppu = body.sprite.pixelsPerUnit;
            Sprite uniformSprite = GetUniformSprite(ppu, SelectUniformFrame(state, false));
            Sprite bagSprite = GetBagSprite(ppu);
            if (uniformSprite == null || bagSprite == null) return null;

            Vector3 center = actor.transform.InverseTransformPoint(body.bounds.center);
            Vector3 bodySize = body.bounds.size;
            Vector3 actorScale = actor.transform.lossyScale;
            float sx = Mathf.Max(0.0001f, Mathf.Abs(actorScale.x));
            float sy = Mathf.Max(0.0001f, Mathf.Abs(actorScale.y));

            Transform uniform = actor.transform.Find(UniformVisualName);
            if (uniform == null)
            {
                GameObject go = new GameObject(UniformVisualName);
                go.transform.SetParent(actor.transform, false);
                go.layer = actor.layer;
                SpriteRenderer overlay = go.AddComponent<SpriteRenderer>();
                overlay.sprite = uniformSprite;
                overlay.sortingLayerID = body.sortingLayerID;
                overlay.sortingOrder = body.sortingOrder + 1;
                uniform = go.transform;
            }
            uniform.localPosition = new Vector3(center.x, center.y, center.z - 0.01f);
            uniform.localScale = new Vector3((bodySize.x * 0.48f / sx) / uniformSprite.bounds.size.x,
                (bodySize.y * 0.48f / sy) / uniformSprite.bounds.size.y, 1f);

            Transform bag = actor.transform.Find(BagVisualName);
            if (bag == null)
            {
                GameObject go = new GameObject(BagVisualName);
                go.transform.SetParent(actor.transform, false);
                go.layer = actor.layer;
                SpriteRenderer overlay = go.AddComponent<SpriteRenderer>();
                overlay.sprite = bagSprite;
                overlay.sortingLayerID = body.sortingLayerID;
                overlay.sortingOrder = body.sortingOrder + 2;
                bag = go.transform;
            }
            UpdateBagPosition(actor, body, bag, center, bodySize, sx, sy);
            bag.localScale = new Vector3((bodySize.x * 0.22f / sx) / bagSprite.bounds.size.x,
                (bodySize.y * 0.24f / sy) / bagSprite.bounds.size.y, 1f);
            return new EquipmentBinding
            {
                Actor = actor,
                Body = body,
                Uniform = uniform,
                UniformRenderer = uniform.GetComponent<SpriteRenderer>(),
                Bag = bag,
                BagRenderer = bag.GetComponent<SpriteRenderer>()
            };
        }

        internal static bool IsBindingUsable(EquipmentBinding binding)
        {
            return binding != null && binding.Actor != null && binding.Body != null &&
                binding.Uniform != null && binding.UniformRenderer != null &&
                binding.Bag != null && binding.BagRenderer != null;
        }

        internal static void UpdateCollectorEquipment(EquipmentBinding binding, CollectorState state, bool moving)
        {
            if (!IsBindingUsable(binding)) return;
            GameObject actor = binding.Actor;
            Transform uniform = binding.Uniform;
            Transform bag = binding.Bag;
            SpriteRenderer body = binding.Body;
            if (body.sprite == null) return;
            Vector3 center = actor.transform.InverseTransformPoint(body.bounds.center);
            Vector3 size = body.bounds.size;
            Vector3 scale = actor.transform.lossyScale;
            float sx = Mathf.Max(0.0001f, Mathf.Abs(scale.x));
            float sy = Mathf.Max(0.0001f, Mathf.Abs(scale.y));
            float ppu = body.sprite.pixelsPerUnit;
            Sprite uniformSprite = GetUniformSprite(ppu, SelectUniformFrame(state, moving));
            Sprite bagSprite = GetBagSprite(ppu);
            SpriteRenderer uniformRenderer = binding.UniformRenderer;
            SpriteRenderer bagRenderer = binding.BagRenderer;
            if (uniformRenderer != null && uniformSprite != null)
            {
                if (uniformRenderer.sprite != uniformSprite) uniformRenderer.sprite = uniformSprite;
                uniformRenderer.flipX = body.flipX;
                uniform.localPosition = new Vector3(center.x, center.y, center.z - 0.01f);
                uniform.localScale = new Vector3((size.x * 0.48f / sx) / uniformSprite.bounds.size.x,
                    (size.y * 0.48f / sy) / uniformSprite.bounds.size.y, 1f);
            }
            if (bagRenderer != null && bagSprite != null)
            {
                if (bagRenderer.sprite != bagSprite) bagRenderer.sprite = bagSprite;
                bagRenderer.flipX = body.flipX;
                UpdateBagPosition(actor, body, bag, center, size, sx, sy);
                bag.localScale = new Vector3((size.x * 0.22f / sx) / bagSprite.bounds.size.x,
                    (size.y * 0.24f / sy) / bagSprite.bounds.size.y, 1f);
            }
        }

        private static SpriteRenderer GetCharacterBodyRenderer(GameObject actor)
        {
            SpriteRenderer[] renderers = GetBaseRenderers(actor);
            SpriteRenderer best = null;
            float bestArea = 0f;
            for (int i = 0; i < renderers.Length; i++)
            {
                SpriteRenderer candidate = renderers[i];
                if (candidate == null || !candidate.enabled || candidate.sprite == null) continue;
                Vector3 size = candidate.bounds.size;
                float area = size.x * size.y;
                if (area > bestArea) { best = candidate; bestArea = area; }
            }
            return best;
        }

        private static int SelectUniformFrame(CollectorState state, bool moving)
        {
            if (state == CollectorState.Collecting) return 3;
            if (state == CollectorState.Depositing) return 4;
            if (state == CollectorState.Travelling || state == CollectorState.Returning || state == CollectorState.Retreating)
            {
                if (!moving) return 0;
                return (Mathf.FloorToInt(Time.unscaledTime * 8f) & 1) == 0 ? 1 : 2;
            }
            return 0;
        }

        private static void UpdateBagPosition(GameObject actor, SpriteRenderer body, Transform bag, Vector3 center, Vector3 bodySize, float sx, float sy)
        {
            if (bag == null || body == null) return;
            float direction = body.flipX ? -1f : 1f;
            float x = center.x + direction * bodySize.x * 0.22f / sx;
            float y = center.y - bodySize.y * 0.16f / sy;
            bag.localPosition = new Vector3(x, y, center.z - 0.02f);
        }

        internal static void Cleanup()
        {
            foreach (Sprite sprite in Sprites) if (sprite != null) UnityEngine.Object.Destroy(sprite);
            foreach (Texture2D texture in Textures) if (texture != null) UnityEngine.Object.Destroy(texture);
            Sprites.Clear(); Textures.Clear(); BagSprites.Clear(); UniformSprites.Clear();
        }

        private static Color32[] ReadPixelAsset(string resourceName, out int width, out int height)
        {
            width = 0; height = 0;
            try
            {
                using (Stream stream = typeof(CollectorGraphics).Assembly.GetManifestResourceStream(resourceName))
                {
                    if (stream == null) { WarnAssetFailure("embedded art is missing: " + resourceName); return null; }
                    using (var reader = new StreamReader(stream))
                    {
                        var rows = new List<string>();
                        string line;
                        while ((line = reader.ReadLine()) != null)
                            if (!string.IsNullOrWhiteSpace(line) && !line.StartsWith("#", StringComparison.Ordinal)) rows.Add(line.Trim());
                        if (rows.Count == 0) return null;
                        width = rows[0].Length; height = rows.Count;
                        if (width <= 0 || height <= 0 || (long)width * height > 16384) return null;
                        var pixels = new Color32[width * height];
                        for (int y = 0; y < height; y++)
                        {
                            if (rows[y].Length != width) { WarnAssetFailure("embedded art dimensions are inconsistent: " + resourceName); return null; }
                            for (int x = 0; x < width; x++) pixels[y * width + x] = Palette(rows[y][x]);
                        }
                        return pixels;
                    }
                }
            }
            catch (Exception ex) { WarnAssetFailure("embedded art read failed: " + ex.GetType().Name); return null; }
        }

        private static Color32 Palette(char pixel)
        {
            switch (pixel)
            {
                case 'k': return new Color32(55, 39, 33, 255);
                case 'd': return new Color32(78, 51, 37, 255);
                case 'w': return new Color32(125, 77, 47, 255);
                case 'l': return new Color32(169, 119, 66, 255);
                case 'r': return new Color32(128, 47, 48, 255);
                case 'n': return new Color32(64, 68, 82, 255);
                case 'g': return new Color32(211, 171, 77, 255);
                case 'c': return new Color32(228, 205, 157, 255);
                case 'b': return new Color32(35, 31, 30, 255);
                default: return new Color32(0, 0, 0, 0);
            }
        }

        private static Sprite CreateSprite(Color32[] pixels, int width, int height, Vector2 pivot, float pixelsPerUnit)
        {
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
            texture.filterMode = FilterMode.Point;
            texture.wrapMode = TextureWrapMode.Clamp;
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            Sprite sprite = Sprite.Create(texture, new Rect(0, 0, width, height), pivot, pixelsPerUnit);
            Textures.Add(texture); Sprites.Add(sprite);
            return sprite;
        }

        private static bool Finite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }

        private static void WarnAssetFailure(string reason)
        {
            if (_reportedAssetFailure) return;
            _reportedAssetFailure = true;
            if (Plugin.LogSource != null) Plugin.LogSource.LogWarning("Collector graphics unavailable: " + reason);
        }
    }
}
