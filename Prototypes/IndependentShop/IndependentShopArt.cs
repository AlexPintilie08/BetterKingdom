using System;
using System.IO;
using System.Reflection;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace BetterKingdom.Collectors.IndependentShop
{
    internal sealed class IndependentShopVisual
    {
        internal Sprite Sprite;
        internal Texture2D Texture;
        internal Sprite BagSprite;
        internal Texture2D BagTexture;
        internal Material Material;
        internal Vector2 WorldUnitsPerPixel;
        internal Vector2 WorldSize;
        internal Vector2 NativeTransformScale;
        internal float PixelsPerUnit;
        internal int PixelWidth;
        internal int PixelHeight;
        internal int SortingLayerId;
        internal int SortingOrder;
        internal int GameObjectLayer;
        internal int TemplateSpriteId;
        internal bool FlipX;
        internal bool FlipY;
    }

    internal static class IndependentShopArt
    {
        private const string ShopResourceName = "BetterKingdom.Collectors.Assets.collector-shop.png";
        private const string BagResourceName = "BetterKingdom.Collectors.Assets.collector-bag.png";
        private static IndependentShopVisual _cached;

        internal static bool TryCreate(GameObject nativeTemplate, out IndependentShopVisual visual, out string error)
        {
            visual = null;
            error = "native biome template is unavailable";
            if (nativeTemplate == null) return false;

            SpriteRenderer[] renderers = nativeTemplate.GetComponentsInChildren<SpriteRenderer>(true);
            SpriteRenderer anchor = null;
            Bounds bounds = new Bounds();
            bool found = false;
            float largestArea = 0f;
            for (int i = 0; i < renderers.Length; i++)
            {
                SpriteRenderer renderer = renderers[i];
                if (renderer == null || renderer.sprite == null || !renderer.enabled ||
                    !IsVisibleTemplateNode(renderer.transform, nativeTemplate.transform)) continue;
                Bounds current = renderer.bounds;
                if (!Finite(current.min.x) || !Finite(current.max.x) || !Finite(current.min.y) || !Finite(current.max.y) ||
                    current.size.x <= 0f || current.size.y <= 0f) continue;
                if (!found) { bounds = current; found = true; }
                else bounds.Encapsulate(current);
                float area = current.size.x * current.size.y;
                if (area > largestArea) { largestArea = area; anchor = renderer; }
            }
            if (!found || anchor == null || anchor.sprite.rect.width <= 0f || anchor.sprite.rect.height <= 0f)
            { error = "native biome template has no measurable visible sprite"; return false; }

            int templateSpriteId = anchor.sprite.GetInstanceID();
            if (_cached != null && _cached.Sprite != null && _cached.BagSprite != null && _cached.TemplateSpriteId == templateSpriteId)
            { visual = _cached; error = null; return true; }
            Cleanup();

            float ppu = anchor.sprite.pixelsPerUnit;
            Vector3 nativeScale = anchor.transform.lossyScale;
            float nativeScaleX = Mathf.Abs(nativeScale.x);
            float nativeScaleY = Mathf.Abs(nativeScale.y);
            float worldPerPixelX = nativeScaleX / ppu;
            float worldPerPixelY = nativeScaleY / ppu;
            if (!Finite(ppu) || ppu <= 0f || !Finite(worldPerPixelX) || !Finite(worldPerPixelY) ||
                worldPerPixelX <= 0f || worldPerPixelY <= 0f)
            { error = "native sprite pixel scale is invalid"; return false; }

            int pixelWidth = Mathf.RoundToInt(bounds.size.x / worldPerPixelX);
            int pixelHeight = Mathf.RoundToInt(bounds.size.y / worldPerPixelY);
            if (pixelWidth < 1 || pixelHeight < 1 || pixelWidth > 512 || pixelHeight > 512)
            { error = "native shop footprint is outside the supported 1..512 pixel range"; return false; }

            Texture2D shopTexture = null;
            Sprite shopSprite = null;
            Texture2D bagTexture = null;
            Sprite bagSprite = null;
            try
            {
                if (!TryLoadSprite(ShopResourceName, pixelWidth, pixelHeight, ppu,
                    new Vector2(0.5f, 0f), true, out shopTexture, out shopSprite, out error)) return false;
                if (!TryLoadSprite(BagResourceName, 0, 0, ppu,
                    new Vector2(0.5f, 0.5f), false, out bagTexture, out bagSprite, out error))
                {
                    if (shopSprite != null) UnityEngine.Object.Destroy(shopSprite);
                    if (shopTexture != null) UnityEngine.Object.Destroy(shopTexture);
                    return false;
                }

                _cached = new IndependentShopVisual
                {
                    Sprite = shopSprite,
                    Texture = shopTexture,
                    BagSprite = bagSprite,
                    BagTexture = bagTexture,
                    Material = anchor.sharedMaterial,
                    WorldUnitsPerPixel = new Vector2(worldPerPixelX, worldPerPixelY),
                    WorldSize = bounds.size,
                    NativeTransformScale = new Vector2(nativeScale.x, nativeScale.y),
                    PixelsPerUnit = ppu,
                    PixelWidth = pixelWidth,
                    PixelHeight = pixelHeight,
                    SortingLayerId = anchor.sortingLayerID,
                    SortingOrder = anchor.sortingOrder,
                    GameObjectLayer = anchor.gameObject.layer,
                    TemplateSpriteId = templateSpriteId,
                    FlipX = anchor.flipX,
                    FlipY = anchor.flipY
                };
                visual = _cached;
                error = null;
                return true;
            }
            catch (Exception ex)
            {
                if (bagSprite != null) UnityEngine.Object.Destroy(bagSprite);
                if (bagTexture != null) UnityEngine.Object.Destroy(bagTexture);
                if (shopSprite != null) UnityEngine.Object.Destroy(shopSprite);
                if (shopTexture != null) UnityEngine.Object.Destroy(shopTexture);
                error = "Unity PNG sprite construction failed: " + ex.GetType().Name + ": " + ex.Message;
                return false;
            }
        }

        internal static void Cleanup()
        {
            if (_cached != null)
            {
                if (_cached.Sprite != null) UnityEngine.Object.Destroy(_cached.Sprite);
                if (_cached.Texture != null) UnityEngine.Object.Destroy(_cached.Texture);
                if (_cached.BagSprite != null) UnityEngine.Object.Destroy(_cached.BagSprite);
                if (_cached.BagTexture != null) UnityEngine.Object.Destroy(_cached.BagTexture);
            }
            _cached = null;
        }

        private static bool TryLoadSprite(string resourceName, int targetWidth, int targetHeight, float ppu,
            Vector2 pivot, bool fitToCanvas, out Texture2D outputTexture, out Sprite sprite, out string error)
        {
            outputTexture = null;
            sprite = null;
            error = "embedded transparent PNG is missing: " + resourceName;
            byte[] pngBytes;
            try
            {
                using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(resourceName))
                {
                    if (stream == null) return false;
                    using (var buffer = new MemoryStream())
                    {
                        stream.CopyTo(buffer);
                        pngBytes = buffer.ToArray();
                    }
                }
            }
            catch (Exception ex)
            {
                error = "embedded PNG read failed for " + resourceName + ": " + ex.GetType().Name;
                return false;
            }

            Texture2D sourceTexture = null;
            try
            {
                sourceTexture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                sourceTexture.filterMode = FilterMode.Point;
                sourceTexture.wrapMode = TextureWrapMode.Clamp;
                if (!ImageConversion.LoadImage(sourceTexture, new Il2CppStructArray<byte>(pngBytes), false))
                { error = "Unity could not decode the embedded RGBA PNG: " + resourceName; return false; }
                sourceTexture.filterMode = FilterMode.Point;
                sourceTexture.wrapMode = TextureWrapMode.Clamp;

                int sourceWidth = sourceTexture.width;
                int sourceHeight = sourceTexture.height;
                if (sourceWidth < 1 || sourceHeight < 1 || (long)sourceWidth * sourceHeight > 262144)
                { error = "embedded PNG dimensions are invalid or exceed the safe pixel limit: " + resourceName; return false; }
                if (!fitToCanvas)
                {
                    targetWidth = sourceWidth;
                    targetHeight = sourceHeight;
                }
                if (targetWidth < 1 || targetHeight < 1 || targetWidth > 512 || targetHeight > 512 || !Finite(ppu) || ppu <= 0f)
                { error = "native sprite target dimensions or PPU are invalid for " + resourceName; return false; }

                Il2CppStructArray<Color32> wrappedPixels = sourceTexture.GetPixels32();
                if (wrappedPixels == null || wrappedPixels.Length != sourceWidth * sourceHeight)
                { error = "Unity returned incomplete PNG pixels for " + resourceName; return false; }
                var sourcePixels = new Color32[sourceWidth * sourceHeight];
                wrappedPixels.CopyTo(sourcePixels, 0);

                int drawWidth = sourceWidth;
                int drawHeight = sourceHeight;
                int offsetX = 0;
                int offsetY = 0;
                if (fitToCanvas)
                {
                    double scale = Math.Min(targetWidth / (double)sourceWidth, targetHeight / (double)sourceHeight);
                    drawWidth = Math.Max(1, Math.Min(targetWidth, (int)Math.Floor(sourceWidth * scale + 0.5)));
                    drawHeight = Math.Max(1, Math.Min(targetHeight, (int)Math.Floor(sourceHeight * scale + 0.5)));
                    offsetX = (targetWidth - drawWidth) / 2;
                    offsetY = targetHeight - drawHeight;
                }

                var canvasPixels = new Color32[targetWidth * targetHeight];
                for (int y = 0; y < drawHeight; y++)
                {
                    int sourceY = Math.Min(sourceHeight - 1, (int)((y + 0.5f) * sourceHeight / drawHeight));
                    for (int x = 0; x < drawWidth; x++)
                    {
                        int sourceX = Math.Min(sourceWidth - 1, (int)((x + 0.5f) * sourceWidth / drawWidth));
                        canvasPixels[(offsetY + y) * targetWidth + offsetX + x] = sourcePixels[sourceY * sourceWidth + sourceX];
                    }
                }

                outputTexture = new Texture2D(targetWidth, targetHeight, TextureFormat.RGBA32, false);
                outputTexture.filterMode = FilterMode.Point;
                outputTexture.wrapMode = TextureWrapMode.Clamp;
                outputTexture.SetPixels32(canvasPixels);
                outputTexture.Apply(false, true);
                sprite = Sprite.Create(outputTexture, new Rect(0f, 0f, targetWidth, targetHeight), pivot, ppu);
                if (sprite == null) throw new InvalidOperationException("Unity did not create a Sprite");
                error = null;
                return true;
            }
            catch (Exception ex)
            {
                if (sprite != null) UnityEngine.Object.Destroy(sprite);
                if (outputTexture != null) UnityEngine.Object.Destroy(outputTexture);
                outputTexture = null;
                sprite = null;
                error = "Unity PNG loading failed for " + resourceName + ": " + ex.GetType().Name + ": " + ex.Message;
                return false;
            }
            finally
            {
                if (sourceTexture != null) UnityEngine.Object.Destroy(sourceTexture);
            }
        }

        private static bool IsVisibleTemplateNode(Transform node, Transform root)
        {
            for (Transform current = node; current != null; current = current.parent)
            {
                if (!current.gameObject.activeSelf) return false;
                if (current == root) return true;
            }
            return false;
        }

        private static bool Finite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }
    }
}
