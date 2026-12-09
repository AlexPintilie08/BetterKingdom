using System;
using System.Globalization;

namespace BetterKingdom.Collectors.IntegratedShop
{
    internal sealed class IntegratedShopPixelAsset
    {
        private const string AllowedPixels = ".kdwlragbc";
        private readonly char[] _pixels;

        internal int Width { get; }
        internal int Height { get; }

        private IntegratedShopPixelAsset(int width, int height, char[] pixels)
        {
            Width = width;
            Height = height;
            _pixels = pixels;
        }

        internal char PixelAt(int x, int yFromTop)
        {
            return _pixels[yFromTop * Width + x];
        }

        internal static bool TryParse(string text, out IntegratedShopPixelAsset asset, out string error)
        {
            asset = null;
            error = "pixel asset is empty";
            if (string.IsNullOrEmpty(text)) return false;
            string[] lines = text.Replace("\r", string.Empty).Split('\n');
            if (lines.Length < 2) { error = "pixel asset header or rows are missing"; return false; }

            string[] header = lines[0].Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            int width, height;
            if (header.Length != 4 || header[0] != "#" || header[1] != "BKPX" ||
                !int.TryParse(header[2], NumberStyles.None, CultureInfo.InvariantCulture, out width) ||
                !int.TryParse(header[3], NumberStyles.None, CultureInfo.InvariantCulture, out height) ||
                width < 1 || height < 1 || width > 512 || height > 512)
            { error = "pixel asset header is invalid or exceeds 512 by 512"; return false; }

            int rowCount = lines.Length - 1;
            if (rowCount > 0 && lines[lines.Length - 1].Length == 0) rowCount--;
            if (rowCount != height) { error = "pixel asset row count does not match its header"; return false; }

            var pixels = new char[width * height];
            for (int y = 0; y < height; y++)
            {
                string row = lines[y + 1];
                if (row.Length != width) { error = "pixel asset row " + y.ToString(CultureInfo.InvariantCulture) + " has the wrong width"; return false; }
                for (int x = 0; x < width; x++)
                {
                    char pixel = row[x];
                    if (AllowedPixels.IndexOf(pixel) < 0)
                    { error = "pixel asset contains unsupported palette key '" + pixel + "'"; return false; }
                    pixels[y * width + x] = pixel;
                }
            }

            asset = new IntegratedShopPixelAsset(width, height, pixels);
            error = null;
            return true;
        }

        internal IntegratedShopPixelAsset ResizeNearest(int width, int height)
        {
            if (width < 1 || height < 1 || width > 512 || height > 512)
                throw new ArgumentOutOfRangeException("Pixel dimensions must be between 1 and 512.");
            var resized = new char[width * height];
            for (int y = 0; y < height; y++)
            {
                int sourceY = y * Height / height;
                for (int x = 0; x < width; x++)
                {
                    int sourceX = x * Width / width;
                    resized[y * width + x] = PixelAt(sourceX, sourceY);
                }
            }
            return new IntegratedShopPixelAsset(width, height, resized);
        }

    }
}
