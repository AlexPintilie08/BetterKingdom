using System;
using System.Globalization;
using System.IO;
using System.Reflection;

namespace BetterKingdom.Collectors
{
    internal static class LegacyModSettings
    {
        internal static string ReadValue(string directory, string fileName, string section, string key, string fallback)
        {
            try
            {
                string path = Path.Combine(directory ?? string.Empty, fileName ?? string.Empty);
                if (!File.Exists(path)) return fallback;
                bool inSection = false;
                foreach (string raw in File.ReadAllLines(path))
                {
                    string line = raw == null ? string.Empty : raw.Trim();
                    if (line.Length == 0 || line[0] == '#' || line[0] == ';') continue;
                    if (line[0] == '[' && line[line.Length - 1] == ']')
                    {
                        inSection = string.Equals(line.Substring(1, line.Length - 2).Trim(), section,
                            StringComparison.OrdinalIgnoreCase);
                        continue;
                    }
                    if (!inSection) continue;
                    int equals = line.IndexOf('=');
                    if (equals <= 0 || !string.Equals(line.Substring(0, equals).Trim(), key,
                        StringComparison.OrdinalIgnoreCase)) continue;
                    string value = line.Substring(equals + 1).Trim();
                    int comment = value.IndexOf('#');
                    if (comment >= 0) value = value.Substring(0, comment).Trim();
                    return value;
                }
            }
            catch { }
            return fallback;
        }

        internal static bool ReadBoolean(string directory, string fileName, string section, string key, bool fallback)
        {
            string value = ReadValue(directory, fileName, section, key, fallback ? "true" : "false");
            return bool.TryParse(value, out bool parsed) ? parsed : fallback;
        }

        internal static int ReadInteger(string directory, string fileName, string section, string key, int fallback)
        {
            string value = ReadValue(directory, fileName, section, key, fallback.ToString(CultureInfo.InvariantCulture));
            return int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed) ? parsed : fallback;
        }

        internal static float ReadSingle(string directory, string fileName, string section, string key, float fallback)
        {
            string value = ReadValue(directory, fileName, section, key, fallback.ToString(CultureInfo.InvariantCulture));
            return float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out float parsed) &&
                !float.IsNaN(parsed) && !float.IsInfinity(parsed) ? parsed : fallback;
        }

        internal static bool IsAssemblyLoaded(params string[] assemblyNames)
        {
            if (assemblyNames == null || assemblyNames.Length == 0) return false;
            try
            {
                Assembly[] loaded = AppDomain.CurrentDomain.GetAssemblies();
                for (int i = 0; i < loaded.Length; i++)
                {
                    string name = loaded[i].GetName().Name;
                    if (string.IsNullOrEmpty(name)) continue;
                    for (int j = 0; j < assemblyNames.Length; j++)
                        if (string.Equals(name, assemblyNames[j], StringComparison.OrdinalIgnoreCase)) return true;
                }
            }
            catch { }
            return false;
        }
    }
}
