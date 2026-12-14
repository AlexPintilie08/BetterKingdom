using System;
using System.Collections.Generic;
using System.Text;

namespace BetterKingdom.Collectors
{
    internal struct HudPanelBounds
    {
        internal readonly float X;
        internal readonly float Y;
        internal readonly float Width;
        internal readonly float Height;

        internal HudPanelBounds(float x, float y, float width, float height)
        { X = x; Y = y; Width = width; Height = height; }

        internal float Right { get { return X + Width; } }
        internal float Bottom { get { return Y + Height; } }
    }

    internal static class HudLayoutRules
    {
        internal const int VillageHudWidth = 720;
        internal const int VillageHudOriginalHeight = 135;
        internal const int SteamCounterClearance = 48;
        internal const int DayClockRightInset = 410;
        internal const int DayClockBottomInset = 70;
        internal const int DayClockWidth = 400;
        internal const int DayClockHeight = 60;
        internal const int GlyphWidth = 5;
        internal const int GlyphHeight = 7;
        internal const int GlyphSpacing = 1;
        internal const int LineSpacing = 3;
        internal const float CurrencyRefreshSeconds = 0.2f;
        internal const float BankRefreshSeconds = 0.5f;
        // Currency stays on its 0.2-second path. Population, assignment and wall
        // snapshots are display-only and do not need to rescan the native registries
        // at AutoBuy's 0.5-second planning cadence.
        internal const float PopulationRefreshSeconds = 1f;
        internal const float FarmRefreshSeconds = 1f;
        internal const float SceneObjectDiscoverySeconds = 1.5f;
        private static readonly Dictionary<char, string[]> Glyphs = BuildGlyphs();

        internal static HudPanelBounds DayClock(int screenWidth, int screenHeight)
        {
            return new HudPanelBounds(screenWidth - DayClockRightInset,
                screenHeight - DayClockBottomInset, DayClockWidth, DayClockHeight);
        }

        internal static HudPanelBounds VillageHud(int x, int y, int width, int height)
        { return new HudPanelBounds(x, y, width, height); }

        internal static int MoneyHudMaximumWidth(int screenWidth, int leftInset = 12)
        {
            int safeWidth = Math.Max(1, screenWidth - Math.Max(0, leftInset) - 12);
            int spaceBeforeClock = screenWidth - DayClockRightInset - Math.Max(0, leftInset) - 12;
            return spaceBeforeClock >= 160 ? Math.Min(560, spaceBeforeClock) : safeWidth;
        }

        internal static bool TryPlaceMoneyHud(int contentWidth, int contentHeight, int screenWidth,
            int screenHeight, out int x, out int y)
        {
            const int leftInset = 12;
            const int bottomInset = 18;
            const int clockGap = 12;
            x = leftInset;
            y = Math.Max(0, screenHeight - bottomInset - Math.Max(0, contentHeight));
            if (contentWidth <= 0 || contentHeight <= 0 || contentWidth > screenWidth - leftInset ||
                contentHeight > screenHeight) return false;

            HudPanelBounds money = new HudPanelBounds(x, y, contentWidth, contentHeight);
            HudPanelBounds clock = DayClock(screenWidth, screenHeight);
            if (!Overlaps(money, clock)) return true;

            y = (int)clock.Y - contentHeight - clockGap;
            if (y < 0) return false;
            money = new HudPanelBounds(x, y, contentWidth, contentHeight);
            return !Overlaps(money, clock) && money.Bottom <= screenHeight;
        }

        internal static void ClampVillageHudOrigin(int desiredX, int desiredY, int contentWidth,
            int contentHeight, int screenWidth, int screenHeight, out int x, out int y)
        {
            int maxX = Math.Max(0, screenWidth - Math.Max(0, contentWidth));
            int maxY = Math.Max(0, screenHeight - Math.Max(0, contentHeight));
            int minY = Math.Min(SteamCounterClearance, maxY);
            x = Math.Max(0, Math.Min(maxX, desiredX));
            y = Math.Max(minY, Math.Min(maxY, desiredY));
        }

        internal static bool Overlaps(HudPanelBounds first, HudPanelBounds second)
        {
            return first.X < second.Right && first.Right > second.X &&
                first.Y < second.Bottom && first.Bottom > second.Y;
        }

        internal static int PixelScale(int fontSize)
        {
            if (fontSize <= 0) return 2;
            return Math.Max(1, Math.Min(4, (int)Math.Round(fontSize / 9.0,
                MidpointRounding.AwayFromZero)));
        }

        internal static int CurrencyPixelScale(int fontSize)
        { return Math.Min(5, PixelScale(fontSize) + 1); }

        internal static int FitVillageFontSize(int requestedFontSize, int maximumWidth, int screenHeight, string text)
        {
            int size = Math.Max(1, Math.Min(36, requestedFontSize));
            int minimumSize = Math.Min(8, size);
            int availableHeight = Math.Max(0, screenHeight - SteamCounterClearance - 16);
            while (size > minimumSize)
            {
                int scale = PixelScale(size);
                int lines = CountWrappedLines(text, maximumWidth, scale);
                if (MeasureHeight(lines, scale) <= availableHeight) break;
                size--;
            }
            return size;
        }

        // The fit check runs whenever HUD text changes. Count wrapped rows in place so
        // a wallet/bank update does not allocate split arrays, word arrays, Lists, or
        // temporary StringBuilders before the cached pixel texture is refreshed.
        internal static int CountWrappedLines(string text, int maximumWidth, int scale)
        {
            text = text ?? string.Empty;
            int maxCharacters = Math.Max(1, Math.Max(1, maximumWidth) /
                ((GlyphWidth + GlyphSpacing) * Math.Max(1, scale)));
            int count = 0;
            int lineStart = 0;
            for (int i = 0; i <= text.Length; i++)
            {
                if (i < text.Length && text[i] != '\n') continue;
                int lineEnd = i;
                while (lineEnd > lineStart && text[lineEnd - 1] == '\r') lineEnd--;
                count += CountWrappedRange(text, lineStart, lineEnd, maxCharacters);
                lineStart = i + 1;
            }
            return count;
        }

        private static int CountWrappedRange(string text, int start, int end, int maxCharacters)
        {
            if (end - start <= maxCharacters) return 1;
            int rows = 0;
            int currentWidth = 0;
            int cursor = start;
            bool foundWord = false;
            while (cursor < end)
            {
                while (cursor < end && text[cursor] == ' ') cursor++;
                if (cursor >= end) break;
                int wordStart = cursor;
                while (cursor < end && text[cursor] != ' ') cursor++;
                int wordLength = cursor - wordStart;
                foundWord = true;
                if (wordLength > maxCharacters)
                {
                    if (currentWidth > 0) { rows++; currentWidth = 0; }
                    rows += (wordLength + maxCharacters - 1) / maxCharacters;
                }
                else if (currentWidth == 0) currentWidth = wordLength;
                else if (currentWidth + 1 + wordLength > maxCharacters)
                { rows++; currentWidth = wordLength; }
                else currentWidth += 1 + wordLength;
            }
            if (currentWidth > 0) rows++;
            else if (!foundWord) rows++;
            return rows;
        }

        internal static bool TryValidateWorkerCounts(int registered, int observed, int busy, out int free)
        {
            free = 0;
            if (registered < 0 || observed != registered || busy < 0 || busy > registered) return false;
            free = registered - busy;
            return true;
        }

        internal static bool TryValidateSideCounts(int registered, int observed, int left, int right)
        { return registered >= 0 && observed == registered && left >= 0 && right >= 0 && left + right == registered; }

        internal static bool TryResolveArcherDistribution(int registered, int left, int right, int knightAttached,
            out int unresolved)
        {
            unresolved = 0;
            if (registered < 0 || left < 0 || right < 0 || knightAttached < 0) return false;
            long confirmed = (long)left + right + knightAttached;
            if (confirmed > registered) return false;
            unresolved = registered - (int)confirmed;
            return true;
        }

        internal static bool TryResolveCliffSide(int cliffCount, float cliffX, float kingdomCenter, out string side)
        {
            side = "—";
            if (cliffCount != 1 || float.IsNaN(cliffX) || float.IsInfinity(cliffX) ||
                float.IsNaN(kingdomCenter) || float.IsInfinity(kingdomCenter) || Math.Abs(cliffX - kingdomCenter) <= 0.001f)
                return false;
            side = cliffX < kingdomCenter ? "Left" : "Right";
            return true;
        }

        internal static bool TryClassifyCollectorState(string state, out bool active, out bool returning)
        {
            active = false;
            returning = false;
            switch (state)
            {
                case "Travelling":
                case "Collecting":
                case "InteractingWithPlayer":
                    active = true;
                    return true;
                case "Returning":
                case "Depositing":
                case "Retreating":
                    returning = true;
                    return true;
                case "Waiting":
                    return true;
                default:
                    return false;
            }
        }

        internal static int CountUniqueUnitIds(IEnumerable<int> pikemanIds, IEnumerable<int> ninjaIds)
        {
            var ids = new HashSet<int>();
            if (pikemanIds != null) foreach (int id in pikemanIds) if (id != 0) ids.Add(id);
            if (ninjaIds != null) foreach (int id in ninjaIds) if (id != 0) ids.Add(id);
            return ids.Count;
        }

        internal static bool TryClassifyPendingToolShop(string shopType, bool hasDroppableTool,
            out HudToolCategory category)
        {
            category = HudToolCategory.Other;
            if (!hasDroppableTool || string.IsNullOrEmpty(shopType)) return false;
            switch (shopType)
            {
                case "Bow": category = HudToolCategory.Bow; return true;
                case "Hammer": category = HudToolCategory.Hammer; return true;
                case "Scythe": category = HudToolCategory.Scythe; return true;
                case "PikeLeft":
                case "PikeRight":
                case "Pike_OLDHANDLE": category = HudToolCategory.Pike; return true;
                case "NinjaLeft":
                case "NinjaRight": category = HudToolCategory.Ninja; return true;
                default: category = HudToolCategory.Other; return true;
            }
        }

        internal static bool TryAccumulateCount(ref int total, int amount)
        {
            if (total < 0 || amount < 0) return false;
            try { total = checked(total + amount); return true; }
            catch (OverflowException) { return false; }
        }

        internal static int MeasureWidth(string line, int scale)
        { return string.IsNullOrEmpty(line) ? 0 : line.Length * (GlyphWidth + GlyphSpacing) * Math.Max(1, scale); }

        internal static int MeasureWidth(int characterCount, int scale)
        { return Math.Max(0, characterCount) * (GlyphWidth + GlyphSpacing) * Math.Max(1, scale); }

        internal static int MeasureHeight(int lineCount, int scale)
        {
            if (lineCount <= 0) return 0;
            int pixelScale = Math.Max(1, scale);
            return lineCount * GlyphHeight * pixelScale + (lineCount - 1) * LineSpacing * pixelScale;
        }

        internal static bool TryGetGlyph(char value, out string[] rows)
        { return Glyphs.TryGetValue(value, out rows); }

        internal static string[] WrapLines(string text, int maximumWidth, int scale)
        {
            string normalized = (text ?? string.Empty).Replace("\r", string.Empty);
            string[] sourceLines = normalized.Split('\n');
            var result = new List<string>();
            int maxCharacters = Math.Max(1, maximumWidth / ((GlyphWidth + GlyphSpacing) * Math.Max(1, scale)));
            foreach (string source in sourceLines)
            {
                if (source.Length <= maxCharacters)
                {
                    result.Add(source);
                    continue;
                }

                string[] words = source.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                var current = new StringBuilder();
                for (int wordIndex = 0; wordIndex < words.Length; wordIndex++)
                {
                    string word = words[wordIndex];
                    if (word.Length > maxCharacters)
                    {
                        if (current.Length > 0)
                        {
                            result.Add(current.ToString());
                            current.Clear();
                        }
                        for (int offset = 0; offset < word.Length; offset += maxCharacters)
                            result.Add(word.Substring(offset, Math.Min(maxCharacters, word.Length - offset)));
                        continue;
                    }

                    int appendedWidth = current.Length == 0 ? word.Length : current.Length + 1 + word.Length;
                    if (appendedWidth > maxCharacters)
                    {
                        result.Add(current.ToString());
                        current.Clear();
                    }
                    if (current.Length > 0) current.Append(' ');
                    current.Append(word);
                }
                if (current.Length > 0 || words.Length == 0) result.Add(current.ToString());
            }
            return result.ToArray();
        }

        private static Dictionary<char, string[]> BuildGlyphs()
        {
            return new Dictionary<char, string[]>
            {
                ['A'] = new[] { "01110", "10001", "10001", "11111", "10001", "10001", "10001" },
                ['B'] = new[] { "11110", "10001", "10001", "11110", "10001", "10001", "11110" },
                ['C'] = new[] { "01111", "10000", "10000", "10000", "10000", "10000", "01111" },
                ['D'] = new[] { "11110", "10001", "10001", "10001", "10001", "10001", "11110" },
                ['E'] = new[] { "11111", "10000", "10000", "11110", "10000", "10000", "11111" },
                ['F'] = new[] { "11111", "10000", "10000", "11110", "10000", "10000", "10000" },
                ['G'] = new[] { "01111", "10000", "10000", "10111", "10001", "10001", "01110" },
                ['H'] = new[] { "10001", "10001", "10001", "11111", "10001", "10001", "10001" },
                ['I'] = new[] { "01110", "00100", "00100", "00100", "00100", "00100", "01110" },
                ['J'] = new[] { "00111", "00010", "00010", "00010", "10010", "10010", "01100" },
                ['K'] = new[] { "10001", "10010", "10100", "11000", "10100", "10010", "10001" },
                ['L'] = new[] { "10000", "10000", "10000", "10000", "10000", "10000", "11111" },
                ['M'] = new[] { "10001", "11011", "10101", "10101", "10001", "10001", "10001" },
                ['N'] = new[] { "10001", "11001", "11001", "10101", "10011", "10011", "10001" },
                ['O'] = new[] { "01110", "10001", "10001", "10001", "10001", "10001", "01110" },
                ['P'] = new[] { "11110", "10001", "10001", "11110", "10000", "10000", "10000" },
                ['Q'] = new[] { "01110", "10001", "10001", "10001", "10101", "10010", "01101" },
                ['R'] = new[] { "11110", "10001", "10001", "11110", "10100", "10010", "10001" },
                ['S'] = new[] { "01111", "10000", "10000", "01110", "00001", "00001", "11110" },
                ['T'] = new[] { "11111", "00100", "00100", "00100", "00100", "00100", "00100" },
                ['U'] = new[] { "10001", "10001", "10001", "10001", "10001", "10001", "01110" },
                ['V'] = new[] { "10001", "10001", "10001", "10001", "10001", "01010", "00100" },
                ['W'] = new[] { "10001", "10001", "10001", "10101", "10101", "10101", "01010" },
                ['X'] = new[] { "10001", "10001", "01010", "00100", "01010", "10001", "10001" },
                ['Y'] = new[] { "10001", "10001", "01010", "00100", "00100", "00100", "00100" },
                ['Z'] = new[] { "11111", "00001", "00010", "00100", "01000", "10000", "11111" },
                ['a'] = new[] { "00000", "00000", "01110", "00001", "01111", "10001", "01111" },
                ['b'] = new[] { "10000", "10000", "10110", "11001", "10001", "10001", "11110" },
                ['c'] = new[] { "00000", "00000", "01111", "10000", "10000", "10000", "01111" },
                ['d'] = new[] { "00001", "00001", "01101", "10011", "10001", "10001", "01111" },
                ['e'] = new[] { "00000", "00000", "01110", "10001", "11111", "10000", "01110" },
                ['f'] = new[] { "00110", "01000", "11100", "01000", "01000", "01000", "01000" },
                ['g'] = new[] { "00000", "01111", "10001", "10001", "01111", "00001", "11110" },
                ['h'] = new[] { "10000", "10000", "10110", "11001", "10001", "10001", "10001" },
                ['i'] = new[] { "00100", "00000", "01100", "00100", "00100", "00100", "01110" },
                ['j'] = new[] { "00010", "00000", "00110", "00010", "00010", "10010", "01100" },
                ['k'] = new[] { "10000", "10000", "10010", "10100", "11000", "10100", "10010" },
                ['l'] = new[] { "01100", "00100", "00100", "00100", "00100", "00100", "01110" },
                ['m'] = new[] { "00000", "00000", "11010", "10101", "10101", "10101", "10101" },
                ['n'] = new[] { "00000", "00000", "10110", "11001", "10001", "10001", "10001" },
                ['o'] = new[] { "00000", "00000", "01110", "10001", "10001", "10001", "01110" },
                ['p'] = new[] { "00000", "11110", "10001", "10001", "11110", "10000", "10000" },
                ['q'] = new[] { "00000", "01111", "10001", "10001", "01111", "00001", "00001" },
                ['r'] = new[] { "00000", "00000", "10110", "11001", "10000", "10000", "10000" },
                ['s'] = new[] { "00000", "00000", "01111", "10000", "01110", "00001", "11110" },
                ['t'] = new[] { "01000", "01000", "11100", "01000", "01000", "01001", "00110" },
                ['u'] = new[] { "00000", "00000", "10001", "10001", "10001", "10011", "01101" },
                ['v'] = new[] { "00000", "00000", "10001", "10001", "10001", "01010", "00100" },
                ['w'] = new[] { "00000", "00000", "10001", "10001", "10101", "10101", "01010" },
                ['x'] = new[] { "00000", "00000", "10001", "01010", "00100", "01010", "10001" },
                ['y'] = new[] { "00000", "10001", "10001", "10001", "01111", "00001", "11110" },
                ['z'] = new[] { "00000", "00000", "11111", "00010", "00100", "01000", "11111" },
                [':'] = new[] { "00000", "00100", "00100", "00000", "00100", "00100", "00000" },
                [' '] = new[] { "00000", "00000", "00000", "00000", "00000", "00000", "00000" },
                ['·'] = new[] { "00000", "00000", "00000", "00100", "00000", "00000", "00000" },
                ['-'] = new[] { "00000", "00000", "00000", "11111", "00000", "00000", "00000" },
                ['—'] = new[] { "00000", "00000", "00000", "11111", "00000", "00000", "00000" },
                [','] = new[] { "00000", "00000", "00000", "00000", "00110", "00100", "01000" },
                ['|'] = new[] { "00100", "00100", "00100", "00100", "00100", "00100", "00100" },
                ['/'] = new[] { "00001", "00010", "00010", "00100", "01000", "01000", "10000" },
                ['('] = new[] { "00010", "00100", "01000", "01000", "01000", "00100", "00010" },
                [')'] = new[] { "01000", "00100", "00010", "00010", "00010", "00100", "01000" },
                ['.'] = new[] { "00000", "00000", "00000", "00000", "00000", "00110", "00110" },
                ['?'] = new[] { "01110", "10001", "00001", "00010", "00100", "00000", "00100" },
                ['0'] = new[] { "01110", "10001", "10011", "10101", "11001", "10001", "01110" },
                ['1'] = new[] { "00100", "01100", "00100", "00100", "00100", "00100", "01110" },
                ['2'] = new[] { "01110", "10001", "00001", "00010", "00100", "01000", "11111" },
                ['3'] = new[] { "11110", "00001", "00001", "01110", "00001", "00001", "11110" },
                ['4'] = new[] { "00010", "00110", "01010", "10010", "11111", "00010", "00010" },
                ['5'] = new[] { "11111", "10000", "10000", "11110", "00001", "00001", "11110" },
                ['6'] = new[] { "01110", "10000", "10000", "11110", "10001", "10001", "01110" },
                ['7'] = new[] { "11111", "00001", "00010", "00100", "01000", "01000", "01000" },
                ['8'] = new[] { "01110", "10001", "10001", "01110", "10001", "10001", "01110" },
                ['9'] = new[] { "01110", "10001", "10001", "01111", "00001", "00001", "01110" }
            };
        }
    }

    internal enum HudToolCategory
    {
        Bow,
        Hammer,
        Scythe,
        Pike,
        Ninja,
        Other
    }
}
