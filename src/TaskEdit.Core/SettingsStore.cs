using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using Newtonsoft.Json;

namespace TaskEdit.Core
{
    public sealed class LoadResult
    {
        public AppSettings Settings { get; set; } = AppSettings.CreateDefault();
        public bool CameFromBackup { get; set; }
        public bool CameFromLegacy { get; set; }
        public bool UsedDefaults { get; set; }
        public string Note { get; set; } = "";
    }

    /// <summary>
    /// The only place settings are read or written. Writes are atomic (temp file, then replace with a
    /// backup), so killing the process mid-write can never leave a half file, and a corrupt file falls
    /// back to the .bak copy instead of silently resetting everything.
    /// </summary>
    public static class SettingsStore
    {
        public const int CurrentSchema = 1;
        private static readonly JsonSerializerSettings Json = new JsonSerializerSettings
        {
            Formatting = Formatting.Indented,
            NullValueHandling = NullValueHandling.Include,
            ObjectCreationHandling = ObjectCreationHandling.Replace
        };

        public static string DefaultDirectory()
            => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "TaskEdit");

        public static string DefaultPath() => Path.Combine(DefaultDirectory(), "settings.json");
        public static string LegacyPath() => Path.Combine(DefaultDirectory(), "config.json");

        public static LoadResult Load(string path)
        {
            var result = new LoadResult();
            var bak = path + ".bak";
            var notes = new List<string>();

            if (!File.Exists(path) && File.Exists(LegacyPath()))
            {
                string why;
                var migrated = TryMigrateLegacy(out why);
                if (migrated != null)
                {
                    result.Settings = migrated;
                    result.CameFromLegacy = true;
                    notes.Add("imported your settings from the old config.json (" + why + ")");
                    try { Save(path, migrated); notes.Add("old settings written to the new file"); }
                    catch (Exception ex) { notes.Add("could not write the new file yet: " + ex.Message); }
                    result.Note = string.Join("; ", notes.ToArray());
                    return result;
                }
                notes.Add("old config.json could not be read (" + why + "), starting from defaults");
            }

            if (File.Exists(path))
            {
                string why1;
                var parsed = TryRead(path, out why1);
                if (parsed != null)
                {
                    result.Settings = Normalize(parsed);
                    notes.Add("loaded " + path);
                    result.Note = string.Join("; ", notes.ToArray());
                    return result;
                }
                notes.Add("settings.json unreadable: " + why1);
                if (File.Exists(bak))
                {
                    string why2;
                    var backup = TryRead(bak, out why2);
                    if (backup != null)
                    {
                        result.Settings = Normalize(backup);
                        result.CameFromBackup = true;
                        notes.Add("recovered from settings.json.bak");
                        result.Note = string.Join("; ", notes.ToArray());
                        return result;
                    }
                    notes.Add("backup unreadable: " + why2);
                }
            }

            result.Settings = AppSettings.CreateDefault();
            result.UsedDefaults = true;
            notes.Add("using defaults");
            result.Note = string.Join("; ", notes.ToArray());
            return result;
        }

        private static AppSettings TryRead(string path, out string why)
        {
            why = "";
            try
            {
                var text = File.ReadAllText(path);
                if (string.IsNullOrWhiteSpace(text)) { why = "file is empty"; return null; }
                var s = JsonConvert.DeserializeObject<AppSettings>(text, Json);
                if (s == null) { why = "file held no settings object"; return null; }
                return s;
            }
            catch (Exception ex) { why = ex.GetType().Name + ": " + ex.Message; return null; }
        }

        private static AppSettings Normalize(AppSettings s)
        {
            if (s.Profiles == null) s.Profiles = new Dictionary<string, BarSettings>(StringComparer.OrdinalIgnoreCase);
            if (s.Profiles.Count == 0) s.Profiles["Default"] = new BarSettings();
            foreach (var key in new List<string>(s.Profiles.Keys))
                if (s.Profiles[key] == null) s.Profiles[key] = new BarSettings();
            if (string.IsNullOrEmpty(s.ActiveProfile) || !s.Profiles.ContainsKey(s.ActiveProfile))
                s.ActiveProfile = FirstKey(s.Profiles);
            s.SchemaVersion = CurrentSchema;
            return s;
        }

        private static string FirstKey(Dictionary<string, BarSettings> d)
        {
            foreach (var k in d.Keys) return k;
            return "Default";
        }

        /// <summary>Atomic save: write a temp file, flush it to disk, then swap it in keeping the previous file as .bak.</summary>
        public static void Save(string path, AppSettings settings)
        {
            var dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            var tmp = path + ".tmp";
            var text = JsonConvert.SerializeObject(settings, Json);

            Exception last = null;
            for (int attempt = 0; attempt < 3; attempt++)
            {
                try
                {
                    using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
                    using (var w = new StreamWriter(fs))
                    {
                        w.Write(text);
                        w.Flush();
                        fs.Flush(true);
                    }
                    if (File.Exists(path)) File.Replace(tmp, path, path + ".bak", true);
                    else File.Move(tmp, path);
                    return;
                }
                catch (IOException ex) { last = ex; Thread.Sleep(60); }
                catch (UnauthorizedAccessException ex) { last = ex; Thread.Sleep(60); }
            }
            if (last != null) throw new IOException("could not save settings to " + path + ": " + last.Message, last);
        }

        private static AppSettings TryMigrateLegacy(out string why)
        {
            why = "";
            try
            {
                var text = File.ReadAllText(LegacyPath());
                var migrated = LegacyMigration.MigrateV2(text);
                if (migrated == null) { why = "no usable profiles in the old file"; return null; }
                why = migrated.Profiles.Count + " profile(s)";
                return migrated;
            }
            catch (Exception ex) { why = ex.GetType().Name + ": " + ex.Message; return null; }
        }
    }
}
