using System;
using System.Collections.Generic;
using UnityEngine;

namespace BetterKingdom.Collectors
{
    internal static class PixelTextRenderer
    {
        private static readonly Color32 Ink = new Color32(235, 216, 169, 255);
        private static readonly Color32 Shadow = new Color32(24, 20, 17, 225);
        private sealed class TextTextureCache
        {
            internal Texture2D Texture;
            internal string Text;
            internal int Scale;
            internal int Width;
        }

        private static readonly TextTextureCache Village = new TextTextureCache();
        private static readonly TextTextureCache Bank = new TextTextureCache();
        private static readonly TextTextureCache Currency = new TextTextureCache();
        private static readonly TextTextureCache Gems = new TextTextureCache();
        private static readonly TextTextureCache Automation = new TextTextureCache();
        private static readonly TextTextureCache Recruitment = new TextTextureCache();
        private static readonly TextTextureCache Bakery = new TextTextureCache();
        private static readonly TextTextureCache KingdomTitle = new TextTextureCache();
        private static readonly TextTextureCache EconomyTitle = new TextTextureCache();
        private static Texture2D _panelPixel;
        private static Color32[] _pixelBuffer;
        private static readonly Texture2D[] DayClockTextures = new Texture2D[3];
        private static readonly string[] DayClockTexts = new string[3];
        private static readonly int[] DayClockScales = new int[3];
        private static readonly int[] DayClockWidths = new int[3];
        private static readonly int[] DayClockAlignments = new int[3];
        private static readonly List<PixelLine> PixelLineLayouts = new List<PixelLine>(32);
        private static Rect _dayClockBlockDestination;
        private static float _preparedOpacity = 0.9f;
        private static readonly HashSet<string> ReportedFailures = new HashSet<string>(StringComparer.Ordinal);
        private static GUIStyle _textureStyle;

        internal static Texture2D VillageTexture(string text, int fontSize, int maximumWidth = HudLayoutRules.VillageHudWidth)
        {
            return GetTexture(Village, text, HudLayoutRules.PixelScale(fontSize), maximumWidth, "VillageHUD font");
        }

        internal static Texture2D BankTexture(string text, int fontSize, int maximumWidth)
        {
            return GetTexture(Bank, text, HudLayoutRules.PixelScale(fontSize), maximumWidth, "VillageHUD bank line");
        }

        internal static Texture2D CurrencyTexture(string text, int fontSize, int maximumWidth)
        {
            return GetTexture(Currency, text, HudLayoutRules.CurrencyPixelScale(fontSize), maximumWidth, "VillageHUD currency line");
        }

        internal static Texture2D GemsTexture(string text, int fontSize, int maximumWidth)
        {
            return GetTexture(Gems, text, HudLayoutRules.CurrencyPixelScale(fontSize), maximumWidth, "VillageHUD gems line");
        }

        internal static Texture2D AutomationTexture(string text, int fontSize, int maximumWidth)
        {
            return GetTexture(Automation, text, HudLayoutRules.CurrencyPixelScale(fontSize), maximumWidth, "VillageHUD automation line");
        }

        internal static Texture2D RecruitmentTexture(string text, int fontSize, int maximumWidth)
        {
            return GetTexture(Recruitment, text, HudLayoutRules.CurrencyPixelScale(fontSize), maximumWidth, "VillageHUD recruitment line");
        }

        internal static Texture2D BakeryTexture(string text, int fontSize, int maximumWidth)
        {
            return GetTexture(Bakery, text, HudLayoutRules.CurrencyPixelScale(fontSize), maximumWidth, "VillageHUD Bakery line");
        }

        internal static Texture2D SectionTitleTexture(string text, int fontSize, int maximumWidth, bool economy)
        {
            return GetTexture(economy ? EconomyTitle : KingdomTitle, text,
                HudLayoutRules.PixelScale(fontSize), maximumWidth, economy ? "VillageHUD economy title" : "VillageHUD kingdom title");
        }

        internal static void DrawDayClockLabel(int cacheSlot, Rect labelRect, string text, GUIStyle style)
        {
            try
            {
                if (cacheSlot < 0 || cacheSlot >= DayClockTextures.Length) return;
                int fontSize = style == null ? 20 : style.fontSize;
                int scale = HudLayoutRules.PixelScale(fontSize);
                TextAnchor alignment = style == null ? TextAnchor.LowerRight : style.alignment;
                int width = (int)labelRect.width;
                if (DayClockTextures[cacheSlot] == null || !MatchesDayClock(cacheSlot, text, scale, width, (int)alignment))
                {
                    if (!TryReplaceTexture(DayClockTextures[cacheSlot], text, scale,
                        width, "DayClock label " + cacheSlot, out Texture2D updated)) return;
                    DayClockTextures[cacheSlot] = updated;
                    RememberDayClock(cacheSlot, text, scale, width, (int)alignment);
                }
                Texture2D texture = DayClockTextures[cacheSlot];
                if (texture == null) return;

                int horizontal = ((int)alignment) % 3;
                int vertical = ((int)alignment) / 3;
                float x = labelRect.x + (horizontal == 1 ? (labelRect.width - texture.width) * 0.5f :
                    horizontal == 2 ? labelRect.width - texture.width : 0f);
                float y = labelRect.y + (vertical == 1 ? (labelRect.height - texture.height) * 0.5f :
                    vertical == 2 ? labelRect.height - texture.height : 0f);
                DrawTexture(new Rect(x, y, texture.width, texture.height), texture, Color.white);
            }
            catch (Exception ex) { ReportFailure("DayClock label " + cacheSlot, "pixel text draw skipped", ex); }
        }

        internal static void DrawDayClockBlock()
        {
            try
            {
                const int cacheSlot = 0;
                Texture2D texture = DayClockTextures[cacheSlot];
                if (texture == null) return;
                DrawTexture(_dayClockBlockDestination, texture, Color.white);
            }
            catch (Exception ex) { ReportFailure("integrated DayClock", "pixel text draw skipped", ex); }
        }

        internal static void PrepareDayClockBlock(string text, int fontSize, Rect bounds)
        {
            try
            {
                PrepareTextureStyle();
                const int cacheSlot = 0;
                int scale = HudLayoutRules.PixelScale(fontSize);
                int maximumWidth = Math.Max(1, (int)bounds.width);
                if (DayClockTextures[cacheSlot] == null || !MatchesDayClock(cacheSlot, text, scale, maximumWidth, -1))
                {
                    if (!TryReplaceTexture(DayClockTextures[cacheSlot], text, scale,
                        maximumWidth, "integrated DayClock", out Texture2D updated)) return;
                    DayClockTextures[cacheSlot] = updated;
                    RememberDayClock(cacheSlot, text, scale, maximumWidth, -1);
                }
                Texture2D texture = DayClockTextures[cacheSlot];
                if (texture != null)
                    _dayClockBlockDestination = new Rect(bounds.x + bounds.width - texture.width,
                        bounds.y + bounds.height - texture.height, texture.width, texture.height);
            }
            catch (Exception ex) { ReportFailure("integrated DayClock", "pixel text preparation skipped", ex); }
        }

        internal static bool DrawVillageLabel(float x, float y, string text, int fontSize, int maximumWidth)
        {
            try
            {
                Texture2D texture = VillageTexture(text, fontSize, maximumWidth);
                if (texture != null) DrawTexture(new Rect(x, y, texture.width, texture.height), texture, Color.white);
                return texture != null;
            }
            catch (Exception ex)
            {
                ReportFailure("VillageHUD", "pixel text draw skipped", ex);
                return false;
            }
        }

        internal static void DrawTextureLabel(float x, float y, Texture2D texture)
        { DrawTextureLabelTint(x, y, texture, Color.white); }

        internal static void DrawTextureLabelTint(float x, float y, Texture2D texture, Color tint)
        { DrawTextureLabelTintScaled(x, y, texture, tint, 1f); }

        internal static void DrawTextureLabelTintScaled(float x, float y, Texture2D texture, Color tint, float scale)
        {
            try
            {
                if (texture == null) return;
                float safeScale = float.IsNaN(scale) || float.IsInfinity(scale) ? 1f : Mathf.Clamp(scale, 0.5f, 2f);
                DrawTexture(new Rect(x, y, texture.width * safeScale, texture.height * safeScale), texture, tint);
            }
            catch (Exception ex) { ReportFailure("VillageHUD money", "pixel text draw skipped", ex); }
        }

        internal static void DrawPreparedTexture(Rect destination, Texture2D texture, Color tint)
        { DrawTexture(destination, texture, tint); }

        internal static void DrawPanel(Rect bounds)
        {
            if (bounds.width <= 0f || bounds.height <= 0f) return;
            try
            {
                if (_panelPixel == null) return;

                Color previousColor = GUI.color;
                try
                {
                    GUI.color = new Color(0.10f, 0.085f, 0.065f, previousColor.a * _preparedOpacity * 0.72f);
                    GUI.DrawTexture(bounds, _panelPixel, ScaleMode.StretchToFill, true);
                }
                finally { GUI.color = previousColor; }
            }
            catch (Exception ex) { ReportFailure("VillageHUD panel", "pixel panel draw skipped", ex); }
        }

        internal static void PrepareRenderResources()
        {
            try
            {
                PrepareTextureStyle();
                if (_panelPixel != null) return;
                _panelPixel = new Texture2D(1, 1, TextureFormat.RGBA32, false);
                _panelPixel.name = "Better Kingdom HUD panel pixel";
                _panelPixel.hideFlags = HideFlags.HideAndDontSave;
                _panelPixel.filterMode = FilterMode.Point;
                _panelPixel.SetPixel(0, 0, Color.white);
                _panelPixel.Apply(false, true);
            }
            catch (Exception ex)
            {
                DestroyTexture(_panelPixel);
                _panelPixel = null;
                ReportFailure("VillageHUD", "render resource preparation skipped", ex);
            }
        }

        private static void PrepareTextureStyle()
        {
            _preparedOpacity = Plugin.VillageHudOpacity == null
                ? 0.9f : Mathf.Clamp(Plugin.VillageHudOpacity.Value, 0.25f, 1f);
            if (_textureStyle != null) return;
            _textureStyle = new GUIStyle(GUIStyle.none);
            _textureStyle.imagePosition = ImagePosition.ImageOnly;
            _textureStyle.alignment = TextAnchor.UpperLeft;
            _textureStyle.padding = new RectOffset(0, 0, 0, 0);
            _textureStyle.border = new RectOffset(0, 0, 0, 0);
            _textureStyle.stretchWidth = false;
            _textureStyle.stretchHeight = false;
        }

        internal static void Cleanup()
        {
            ClearTextCache(Village);
            ClearTextCache(Bank);
            ClearTextCache(Currency);
            ClearTextCache(Gems);
            ClearTextCache(Automation);
            ClearTextCache(Recruitment);
            ClearTextCache(Bakery);
            ClearTextCache(KingdomTitle);
            ClearTextCache(EconomyTitle);
            DestroyTexture(_panelPixel);
            _panelPixel = null;
            _pixelBuffer = null;
            CleanupDayClockTextures();
            _textureStyle = null;
            ReportedFailures.Clear();
        }

        internal static void CleanupDayClockTextures()
        {
            for (int i = 0; i < DayClockTextures.Length; i++)
            {
                DestroyTexture(DayClockTextures[i]);
                DayClockTextures[i] = null;
                DayClockTexts[i] = null;
                DayClockScales[i] = 0;
                DayClockWidths[i] = 0;
                DayClockAlignments[i] = 0;
            }
            _dayClockBlockDestination = default(Rect);
        }

        internal static void CleanupVillageTextures()
        {
            ClearTextCache(Village);
            ClearTextCache(Bank);
            ClearTextCache(Currency);
            ClearTextCache(Gems);
            ClearTextCache(Automation);
            ClearTextCache(Recruitment);
            ClearTextCache(Bakery);
            ClearTextCache(KingdomTitle);
            ClearTextCache(EconomyTitle);
            DestroyTexture(_panelPixel);
            _panelPixel = null;
        }

        private static Texture2D GetTexture(TextTextureCache cache, string text, int scale, int maximumWidth, string owner)
        {
            int width = Math.Max(1, maximumWidth);
            if (cache.Texture == null || !Matches(cache.Text, cache.Scale, cache.Width, text, scale, width))
            {
                if (TryReplaceTexture(cache.Texture, text, scale, width, owner, out Texture2D updated))
                {
                    cache.Texture = updated;
                    cache.Text = text;
                    cache.Scale = scale;
                    cache.Width = width;
                }
            }
            return cache.Texture;
        }

        private static bool TryReplaceTexture(Texture2D previous, string text, int scale, int maximumWidth,
            string owner, out Texture2D texture)
        {
            texture = previous;
            try
            {
                string source = text ?? string.Empty;
                List<PixelLine> lines = PixelLineLayouts;
                lines.Clear();
                int maxCharacters = Math.Max(1, Math.Max(1, maximumWidth) /
                    ((HudLayoutRules.GlyphWidth + HudLayoutRules.GlyphSpacing) * Math.Max(1, scale)));
                int width = 1;
                int height = 0;
                int lineStart = 0;
                for (int i = 0; i <= source.Length; i++)
                {
                    if (i < source.Length && source[i] != '\n') continue;
                    int lineEnd = i;
                    while (lineEnd > lineStart && source[lineEnd - 1] == '\r') lineEnd--;
                    AppendWrappedLine(source, lineStart, lineEnd, maxCharacters, scale, lines);
                    lineStart = i + 1;
                }
                for (int i = 0; i < lines.Count; i++)
                {
                    PixelLine line = lines[i];
                    width = Math.Max(width, HudLayoutRules.MeasureWidth(line.Length, line.Scale));
                    if (height > 0) height += HudLayoutRules.LineSpacing * scale;
                    height += HudLayoutRules.GlyphHeight * scale;
                }
                height = Math.Max(1, height);
                int pixelCount = checked(width * height);
                if (_pixelBuffer == null || _pixelBuffer.Length != pixelCount)
                    _pixelBuffer = new Color32[pixelCount];
                Array.Clear(_pixelBuffer, 0, _pixelBuffer.Length);

                int lineTop = height;
                for (int lineIndex = 0; lineIndex < lines.Count; lineIndex++)
                {
                    PixelLine layout = lines[lineIndex];
                    for (int charIndex = 0; charIndex < layout.Length; charIndex++)
                    {
                        char value = layout.Source[layout.Start + charIndex];
                        if (!HudLayoutRules.TryGetGlyph(value, out string[] glyph) &&
                            !HudLayoutRules.TryGetGlyph('?', out glyph)) continue;
                        int originX = charIndex * (HudLayoutRules.GlyphWidth + HudLayoutRules.GlyphSpacing) * layout.Scale;
                        for (int row = 0; row < HudLayoutRules.GlyphHeight; row++)
                        {
                            int originY = lineTop - (row + 1) * layout.Scale;
                            for (int column = 0; column < HudLayoutRules.GlyphWidth; column++)
                            {
                                if (glyph[row][column] != '1') continue;
                                PutBlock(_pixelBuffer, width, height, originX + column * layout.Scale + 1,
                                    originY - 1, layout.Scale, Shadow);
                                PutBlock(_pixelBuffer, width, height, originX + column * layout.Scale,
                                    originY, layout.Scale, Ink);
                            }
                        }
                    }
                    lineTop -= HudLayoutRules.GlyphHeight * layout.Scale;
                    if (lineIndex + 1 < lines.Count) lineTop -= HudLayoutRules.LineSpacing * scale;
                }

                bool reuse = previous != null && previous.width == width && previous.height == height;
                Texture2D updated = reuse ? previous : new Texture2D(width, height, TextureFormat.RGBA32, false);
                try
                {
                    if (!reuse)
                    {
                        updated.name = "Better Kingdom " + owner;
                        updated.hideFlags = HideFlags.HideAndDontSave;
                        updated.filterMode = FilterMode.Point;
                        updated.wrapMode = TextureWrapMode.Clamp;
                    }
                    updated.SetPixels32(_pixelBuffer);
                    updated.Apply(false, false);
                }
                catch
                {
                    if (!reuse) DestroyTexture(updated);
                    throw;
                }
                if (!reuse) DestroyTexture(previous);
                texture = updated;
                RuntimePerformanceDiagnostics.RecordHudTextureRegeneration();
                return true;
            }
            catch (Exception ex)
            {
                ReportFailure(owner, "pixel font texture creation skipped", ex);
                return false;
            }
        }

        private static void AppendWrappedLine(string source, int start, int end, int maxCharacters,
            int scale, List<PixelLine> destination)
        {
            if (end - start <= maxCharacters)
            {
                destination.Add(new PixelLine(source, start, end - start, scale));
                return;
            }

            int cursor = start;
            bool added = false;
            while (cursor < end)
            {
                while (cursor < end && source[cursor] == ' ') cursor++;
                if (cursor >= end) break;

                int candidateEnd = Math.Min(end, cursor + maxCharacters);
                if (candidateEnd < end)
                {
                    int breakAt = -1;
                    for (int i = candidateEnd - 1; i > cursor; i--)
                    {
                        if (source[i] != ' ') continue;
                        breakAt = i;
                        break;
                    }
                    if (breakAt > cursor) candidateEnd = breakAt;
                }

                int visibleEnd = candidateEnd;
                while (visibleEnd > cursor && source[visibleEnd - 1] == ' ') visibleEnd--;
                destination.Add(new PixelLine(source, cursor, visibleEnd - cursor, scale));
                added = true;
                cursor = candidateEnd;
            }

            // Match the native line-height behavior for a long line containing only spaces.
            if (!added) destination.Add(new PixelLine(source, end, 0, scale));
        }

        private static void DrawTexture(Rect destination, Texture2D texture, Color tint)
        {
            if (texture == null) throw new ArgumentNullException(nameof(texture));
            if (_textureStyle == null) return;
            _textureStyle.normal.background = texture;
            _textureStyle.fixedWidth = destination.width;
            _textureStyle.fixedHeight = destination.height;
            Color previousColor = GUI.color;
            try
            {
                GUI.color = new Color(tint.r, tint.g, tint.b, previousColor.a * _preparedOpacity * tint.a);
                GUI.Label(destination, GUIContent.none, _textureStyle);
            }
            finally { GUI.color = previousColor; }
        }

        private static bool Matches(string cachedText, int cachedScale, int cachedWidth,
            string text, int scale, int width)
        {
            return cachedScale == scale && cachedWidth == width &&
                string.Equals(cachedText, text, StringComparison.Ordinal);
        }

        private static void ClearTextCache(TextTextureCache cache)
        {
            if (cache == null) return;
            DestroyTexture(cache.Texture);
            cache.Texture = null;
            cache.Text = null;
            cache.Scale = 0;
            cache.Width = 0;
        }

        private static bool MatchesDayClock(int slot, string text, int scale, int width, int alignment)
        {
            return DayClockScales[slot] == scale && DayClockWidths[slot] == width &&
                DayClockAlignments[slot] == alignment &&
                string.Equals(DayClockTexts[slot], text, StringComparison.Ordinal);
        }

        private static void RememberDayClock(int slot, string text, int scale, int width, int alignment)
        {
            DayClockTexts[slot] = text;
            DayClockScales[slot] = scale;
            DayClockWidths[slot] = width;
            DayClockAlignments[slot] = alignment;
        }

        private static void PutBlock(Color32[] pixels, int width, int height, int x0, int y0, int size, Color32 color)
        {
            for (int y = y0; y < y0 + size; y++)
                for (int x = x0; x < x0 + size; x++)
                    if (x >= 0 && y >= 0 && x < width && y < height) pixels[y * width + x] = color;
        }

        private readonly struct PixelLine
        {
            internal readonly string Source;
            internal readonly int Start;
            internal readonly int Length;
            internal readonly int Scale;
            internal PixelLine(string source, int start, int length, int scale)
            { Source = source; Start = start; Length = length; Scale = scale; }
        }

        private static void DestroyTexture(Texture2D texture)
        {
            try
            {
                if (texture == null) return;
                if (_textureStyle != null && _textureStyle.normal.background == texture)
                    _textureStyle.normal.background = null;
                UnityEngine.Object.Destroy(texture);
            }
            catch { }
        }

        private static void ReportFailure(string context, string action, Exception exception)
        {
            string key = context + ":" + exception.GetType().FullName;
            if (Plugin.LogSource == null || !ReportedFailures.Add(key)) return;
            Plugin.LogSource.LogWarning(context + " " + action + ": " + exception);
        }
    }
}
