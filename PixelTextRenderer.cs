using System;
using System.Collections.Generic;
using UnityEngine;

namespace BetterKingdom.Collectors
{
    internal static class PixelTextRenderer
    {
        private static readonly Color32 Ink = new Color32(235, 216, 169, 255);
        private static readonly Color32 Shadow = new Color32(24, 20, 17, 225);
        private static Texture2D _villageTexture;
        private static Texture2D _bankTexture;
        private static Texture2D _currencyTexture;
        private static Texture2D _panelPixel;
        private static readonly Texture2D[] DayClockTextures = new Texture2D[3];
        private static string _villageText;
        private static string _bankText;
        private static string _currencyText;
        private static int _villageScale, _villageWidth;
        private static int _bankScale, _bankWidth;
        private static int _currencyScale, _currencyWidth;
        private static readonly string[] DayClockTexts = new string[3];
        private static readonly int[] DayClockScales = new int[3];
        private static readonly int[] DayClockWidths = new int[3];
        private static readonly int[] DayClockAlignments = new int[3];
        private static readonly HashSet<string> ReportedFailures = new HashSet<string>(StringComparer.Ordinal);
        private static GUIStyle _textureStyle;

        internal static Texture2D VillageTexture(string text, int fontSize, int maximumWidth = HudLayoutRules.VillageHudWidth)
        {
            int scale = HudLayoutRules.PixelScale(fontSize);
            int width = Math.Max(1, maximumWidth);
            if (_villageTexture == null || !Matches(_villageText, _villageScale, _villageWidth, text, scale, width))
            {
                _villageTexture = ReplaceTexture(_villageTexture, text, scale, width, "VillageHUD font");
                _villageText = text;
                _villageScale = scale;
                _villageWidth = width;
            }
            return _villageTexture;
        }

        internal static Texture2D BankTexture(string text, int fontSize, int maximumWidth)
        {
            int scale = HudLayoutRules.PixelScale(fontSize);
            int width = Math.Max(1, maximumWidth);
            if (_bankTexture == null || !Matches(_bankText, _bankScale, _bankWidth, text, scale, width))
            {
                _bankTexture = ReplaceTexture(_bankTexture, text, scale, width, "VillageHUD bank line");
                _bankText = text;
                _bankScale = scale;
                _bankWidth = width;
            }
            return _bankTexture;
        }

        internal static Texture2D CurrencyTexture(string text, int fontSize, int maximumWidth)
        {
            int scale = HudLayoutRules.CurrencyPixelScale(fontSize);
            int width = Math.Max(1, maximumWidth);
            if (_currencyTexture == null || !Matches(_currencyText, _currencyScale, _currencyWidth, text, scale, width))
            {
                _currencyTexture = ReplaceTexture(_currencyTexture, text, scale, width, "VillageHUD currency line");
                _currencyText = text;
                _currencyScale = scale;
                _currencyWidth = width;
            }
            return _currencyTexture;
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
                    DayClockTextures[cacheSlot] = ReplaceTexture(DayClockTextures[cacheSlot], text, scale,
                        width, "DayClock label " + cacheSlot);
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
                DrawTexture(new Rect(x, y, texture.width, texture.height), texture);
            }
            catch (Exception ex) { ReportFailure("DayClock label " + cacheSlot, "pixel text draw skipped", ex); }
        }

        internal static void DrawDayClockBlock(string text, int fontSize, Rect bounds)
        {
            try
            {
                const int cacheSlot = 0;
                int scale = HudLayoutRules.PixelScale(fontSize);
                int maximumWidth = Math.Max(1, (int)bounds.width);
                if (DayClockTextures[cacheSlot] == null || !MatchesDayClock(cacheSlot, text, scale, maximumWidth, -1))
                {
                    DayClockTextures[cacheSlot] = ReplaceTexture(DayClockTextures[cacheSlot], text, scale,
                        maximumWidth, "integrated DayClock");
                    RememberDayClock(cacheSlot, text, scale, maximumWidth, -1);
                }
                Texture2D texture = DayClockTextures[cacheSlot];
                if (texture == null) return;
                float x = bounds.x + bounds.width - texture.width;
                float y = bounds.y + bounds.height - texture.height;
                DrawTexture(new Rect(x, y, texture.width, texture.height), texture);
            }
            catch (Exception ex) { ReportFailure("integrated DayClock", "pixel text draw skipped", ex); }
        }

        internal static bool DrawVillageLabel(float x, float y, string text, int fontSize, int maximumWidth)
        {
            try
            {
                Texture2D texture = VillageTexture(text, fontSize, maximumWidth);
                if (texture != null) DrawTexture(new Rect(x, y, texture.width, texture.height), texture);
                return texture != null;
            }
            catch (Exception ex)
            {
                ReportFailure("VillageHUD", "pixel text draw skipped", ex);
                return false;
            }
        }

        internal static void DrawTextureLabel(float x, float y, Texture2D texture)
        {
            try
            {
                if (texture != null) DrawTexture(new Rect(x, y, texture.width, texture.height), texture);
            }
            catch (Exception ex) { ReportFailure("VillageHUD money", "pixel text draw skipped", ex); }
        }

        internal static void DrawPanel(Rect bounds)
        {
            if (bounds.width <= 0f || bounds.height <= 0f) return;
            try
            {
                if (_panelPixel == null)
                {
                    _panelPixel = new Texture2D(1, 1, TextureFormat.RGBA32, false);
                    _panelPixel.name = "Better Kingdom HUD panel pixel";
                    _panelPixel.hideFlags = HideFlags.HideAndDontSave;
                    _panelPixel.filterMode = FilterMode.Point;
                    _panelPixel.SetPixel(0, 0, Color.white);
                    _panelPixel.Apply(false, true);
                }

                Color previousColor = GUI.color;
                float opacity = Plugin.VillageHudOpacity == null
                    ? 0.9f : Mathf.Clamp(Plugin.VillageHudOpacity.Value, 0.25f, 1f);
                try
                {
                    GUI.color = new Color(0.10f, 0.085f, 0.065f, previousColor.a * opacity * 0.72f);
                    GUI.DrawTexture(bounds, _panelPixel, ScaleMode.StretchToFill, true);
                }
                finally { GUI.color = previousColor; }
            }
            catch (Exception ex) { ReportFailure("VillageHUD panel", "pixel panel draw skipped", ex); }
        }

        internal static void Cleanup()
        {
            DestroyTexture(_villageTexture);
            DestroyTexture(_bankTexture);
            DestroyTexture(_currencyTexture);
            DestroyTexture(_panelPixel);
            _panelPixel = null;
            for (int i = 0; i < DayClockTextures.Length; i++)
            {
                DestroyTexture(DayClockTextures[i]);
                DayClockTextures[i] = null;
                DayClockTexts[i] = null;
                DayClockScales[i] = 0;
                DayClockWidths[i] = 0;
                DayClockAlignments[i] = 0;
            }
            _villageTexture = null;
            _bankTexture = null;
            _currencyTexture = null;
            _villageText = null;
            _bankText = null;
            _currencyText = null;
            _villageScale = _villageWidth = 0;
            _bankScale = _bankWidth = 0;
            _currencyScale = _currencyWidth = 0;
            _textureStyle = null;
            ReportedFailures.Clear();
        }

        private static Texture2D ReplaceTexture(Texture2D previous, string text, int scale, int maximumWidth,
            string owner)
        {
            try
            {
                string[] sourceLines = (text ?? string.Empty).Replace("\r", string.Empty).Split('\n');
                var lines = new List<PixelLine>();
                int width = 1;
                int height = 0;
                for (int i = 0; i < sourceLines.Length; i++)
                {
                    string[] wrapped = HudLayoutRules.WrapLines(sourceLines[i], Math.Max(1, maximumWidth), scale);
                    for (int w = 0; w < wrapped.Length; w++)
                    {
                        lines.Add(new PixelLine(wrapped[w], scale));
                        width = Math.Max(width, HudLayoutRules.MeasureWidth(wrapped[w], scale));
                        if (height > 0) height += HudLayoutRules.LineSpacing * scale;
                        height += HudLayoutRules.GlyphHeight * scale;
                    }
                }
                height = Math.Max(1, height);
                var pixels = new Color32[width * height];
                var clear = new Color32(0, 0, 0, 0);
                for (int i = 0; i < pixels.Length; i++) pixels[i] = clear;

                int lineTop = height;
                for (int lineIndex = 0; lineIndex < lines.Count; lineIndex++)
                {
                    PixelLine layout = lines[lineIndex];
                    string line = layout.Text;
                    for (int charIndex = 0; charIndex < line.Length; charIndex++)
                    {
                        char value = line[charIndex];
                        if (!HudLayoutRules.TryGetGlyph(value, out string[] glyph) &&
                            !HudLayoutRules.TryGetGlyph('?', out glyph)) continue;
                        int originX = charIndex * (HudLayoutRules.GlyphWidth + HudLayoutRules.GlyphSpacing) * layout.Scale;
                        for (int row = 0; row < HudLayoutRules.GlyphHeight; row++)
                        {
                            int originY = lineTop - (row + 1) * layout.Scale;
                            for (int column = 0; column < HudLayoutRules.GlyphWidth; column++)
                            {
                                if (glyph[row][column] != '1') continue;
                                PutBlock(pixels, width, height, originX + column * layout.Scale + 1,
                                    originY - 1, layout.Scale, Shadow);
                                PutBlock(pixels, width, height, originX + column * layout.Scale,
                                    originY, layout.Scale, Ink);
                            }
                        }
                    }
                    lineTop -= HudLayoutRules.GlyphHeight * layout.Scale;
                    if (lineIndex + 1 < lines.Count) lineTop -= HudLayoutRules.LineSpacing * scale;
                }

                var texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
                texture.filterMode = FilterMode.Point;
                texture.wrapMode = TextureWrapMode.Clamp;
                texture.SetPixels32(pixels);
                texture.Apply(false, false);
                DestroyTexture(previous);
                return texture;
            }
            catch (Exception ex)
            {
                ReportFailure(owner, "pixel font texture creation skipped", ex);
                return previous;
            }
        }

        private static void DrawTexture(Rect destination, Texture2D texture)
        {
            if (texture == null) throw new ArgumentNullException(nameof(texture));
            if (_textureStyle == null)
            {
                _textureStyle = new GUIStyle(GUIStyle.none);
                _textureStyle.imagePosition = ImagePosition.ImageOnly;
                _textureStyle.alignment = TextAnchor.UpperLeft;
                _textureStyle.padding = new RectOffset(0, 0, 0, 0);
                _textureStyle.border = new RectOffset(0, 0, 0, 0);
                _textureStyle.stretchWidth = false;
                _textureStyle.stretchHeight = false;
            }
            _textureStyle.normal.background = texture;
            _textureStyle.fixedWidth = destination.width;
            _textureStyle.fixedHeight = destination.height;
            Color previousColor = GUI.color;
            float opacity = Plugin.VillageHudOpacity == null
                ? 0.9f : Mathf.Clamp(Plugin.VillageHudOpacity.Value, 0.25f, 1f);
            try
            {
                GUI.color = new Color(previousColor.r, previousColor.g, previousColor.b,
                    previousColor.a * opacity);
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
            internal readonly string Text;
            internal readonly int Scale;
            internal PixelLine(string text, int scale) { Text = text; Scale = scale; }
        }

        private static void DestroyTexture(Texture2D texture)
        {
            try { if (texture != null) UnityEngine.Object.Destroy(texture); }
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
