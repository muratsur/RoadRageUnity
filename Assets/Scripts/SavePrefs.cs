using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace RoadRage.UnityRemake
{
    /// PlayerPrefs' API, kept in a file instead of the Windows registry. Steam Cloud can only
    /// sync files, so progress in the registry would stay on one PC.
    ///
    /// The file is save.json in Application.persistentDataPath (on Windows,
    /// %USERPROFILE%\AppData\LocalLow\{company}\{product}). A key the file does not have yet is
    /// read once from PlayerPrefs and copied in, so progress saved before the move carries
    /// over; the registry copy is left as it was.
    public static class SavePrefs
    {
        [Serializable]
        private class Data
        {
            public List<string> intKeys = new();
            public List<int> intValues = new();
            public List<string> floatKeys = new();
            public List<float> floatValues = new();
            public List<string> stringKeys = new();
            public List<string> stringValues = new();
        }

        private static Dictionary<string, int> ints;
        private static Dictionary<string, float> floats;
        private static Dictionary<string, string> strings;
        private static bool dirty;

        public static string FilePath => Path.Combine(Application.persistentDataPath, "save.json");

        public static int GetInt(string key, int defaultValue = 0)
        {
            Load();
            if (ints.TryGetValue(key, out var value)) return value;
            if (!PlayerPrefs.HasKey(key)) return defaultValue;
            value = PlayerPrefs.GetInt(key, defaultValue);
            ints[key] = value;
            dirty = true;
            return value;
        }

        public static float GetFloat(string key, float defaultValue = 0f)
        {
            Load();
            if (floats.TryGetValue(key, out var value)) return value;
            if (!PlayerPrefs.HasKey(key)) return defaultValue;
            value = PlayerPrefs.GetFloat(key, defaultValue);
            floats[key] = value;
            dirty = true;
            return value;
        }

        public static string GetString(string key, string defaultValue = "")
        {
            Load();
            if (strings.TryGetValue(key, out var value)) return value;
            if (!PlayerPrefs.HasKey(key)) return defaultValue;
            value = PlayerPrefs.GetString(key, defaultValue);
            strings[key] = value;
            dirty = true;
            return value;
        }

        public static void SetInt(string key, int value) { Load(); ints[key] = value; dirty = true; }
        public static void SetFloat(string key, float value) { Load(); floats[key] = value; dirty = true; }
        public static void SetString(string key, string value) { Load(); strings[key] = value; dirty = true; }

        public static void DeleteKey(string key)
        {
            Load();
            dirty |= ints.Remove(key) | floats.Remove(key) | strings.Remove(key);
            // Or the next read would copy the old registry value back in.
            if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-nosave") < 0) PlayerPrefs.DeleteKey(key);
        }

        /// Writes the file if anything changed. A crash mid-write leaves the previous file:
        /// the new one is written beside it and swapped in.
        public static void Save()
        {
            if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-nosave") >= 0) return;
            if (!dirty || ints == null) return;
            var data = new Data();
            foreach (var pair in ints) { data.intKeys.Add(pair.Key); data.intValues.Add(pair.Value); }
            foreach (var pair in floats) { data.floatKeys.Add(pair.Key); data.floatValues.Add(pair.Value); }
            foreach (var pair in strings) { data.stringKeys.Add(pair.Key); data.stringValues.Add(pair.Value); }
            try
            {
                var path = FilePath;
                var temp = path + ".tmp";
                File.WriteAllText(temp, JsonUtility.ToJson(data));
                if (File.Exists(path)) File.Replace(temp, path, path + ".bak");
                else File.Move(temp, path);
                dirty = false;
            }
            catch (Exception e)
            {
                Debug.LogError($"RR_SAVE could not write {FilePath}: {e.Message}");
            }
        }

        /// Drops the in-memory copy so the next read comes from disk (self-test only).
        public static void ReloadFromDisk() => ints = null;

        private static void Load()
        {
            if (ints != null) return;
            ints = new Dictionary<string, int>();
            floats = new Dictionary<string, float>();
            strings = new Dictionary<string, string>();
            var data = Read(FilePath) ?? Read(FilePath + ".bak");
            if (data == null) return;
            for (var i = 0; i < data.intKeys.Count && i < data.intValues.Count; i++) ints[data.intKeys[i]] = data.intValues[i];
            for (var i = 0; i < data.floatKeys.Count && i < data.floatValues.Count; i++) floats[data.floatKeys[i]] = data.floatValues[i];
            for (var i = 0; i < data.stringKeys.Count && i < data.stringValues.Count; i++) strings[data.stringKeys[i]] = data.stringValues[i];
        }

        /// Null when the file is missing or unreadable. An unreadable file is kept aside
        /// (.corrupt) rather than overwritten by the next save.
        private static Data Read(string path)
        {
            if (!File.Exists(path)) return null;
            try
            {
                return JsonUtility.FromJson<Data>(File.ReadAllText(path));
            }
            catch (Exception e)
            {
                Debug.LogError($"RR_SAVE {path} unreadable ({e.Message}); kept as {path}.corrupt");
                try { File.Copy(path, path + ".corrupt", true); } catch (Exception) { }
                return null;
            }
        }
    }
}
