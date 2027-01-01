// SPDX-License-Identifier: MIT
// Settings, profiles and backups as JSON files in %LOCALAPPDATA%\RK71Studio (or the folder in RK71_HOME).
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace Rk71
{
    public sealed class AppSettings
    {
        public bool Dark = true;
        public bool CloseToTray = true;
        public bool WriteAccepted;
        public bool SlotsLearned;
        /// <summary>Key name to table index, when it differs from the default or was learned.</summary>
        public Dictionary<string, int> Slots = new Dictionary<string, int>();
        public List<string> MacroNames = new List<string>();
        public SoftSettings Soft = new SoftSettings();

        public void Repair()
        {
            Slots = Slots ?? new Dictionary<string, int>(); MacroNames = MacroNames ?? new List<string>(); Soft = Soft ?? new SoftSettings();
            Soft.Repair();
            foreach (string k in new List<string>(Slots.Keys)) if (Layout.Find(k) == null || Slots[k] < 0 || Slots[k] >= Lighting.Leds) Slots.Remove(k);
        }

        public int SlotOf(PhysicalKey k) { int s; return Slots.TryGetValue(k.Id, out s) ? s : k.DefaultSlot; }
        /// <summary>The Esc light may be at 1 or 19 until the keys are learned, and nothing else uses 19.</summary>
        public int[] LightsOf(PhysicalKey k) { return k.Id == "Esc" && !SlotsLearned ? new[] { 1, 19 } : new[] { SlotOf(k) }; }
    }

    /// <summary>A profile or a backup: the keyboard's tables, and optionally the PC functions.</summary>
    public sealed class Snapshot
    {
        public string App = "RK71 Studio";
        public int Version = 1;
        public string Name = "", Created = "";
        /// <summary>Table id to base64.</summary>
        public Dictionary<string, string> Tables = new Dictionary<string, string>();
        public List<string> MacroNames = new List<string>();
        public SoftSettings Soft;

        public byte[] Get(Table t)
        {
            string s; if (Tables == null || !Tables.TryGetValue(t.Id, out s)) return null;
            byte[] d;
            try { d = Convert.FromBase64String(s); } catch (FormatException) { throw new KeyboardException("The file is damaged (" + t.Title + ")."); }
            string bad = t.Problem(d);
            if (bad != null) throw new KeyboardException("The file is damaged (" + t.Title + ": " + bad + ").");
            return d;
        }
    }

    public sealed class Store
    {
        public readonly string Folder, Profiles, Backups;
        readonly string settingsFile, pendingFile;

        public Store()
        {
            string home = Environment.GetEnvironmentVariable("RK71_HOME");
            Folder = string.IsNullOrEmpty(home) ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RK71Studio") : home;
            Profiles = Path.Combine(Folder, "profiles"); Backups = Path.Combine(Folder, "backups");
            settingsFile = Path.Combine(Folder, "settings.json"); pendingFile = Path.Combine(Folder, "restore-keys.json");
            Directory.CreateDirectory(Profiles); Directory.CreateDirectory(Backups);
        }

        static JavaScriptSerializer Json() { JavaScriptSerializer j = new JavaScriptSerializer(); j.MaxJsonLength = 16 * 1024 * 1024; return j; }

        static void Save(string file, object o)
        {
            string tmp = file + ".tmp";
            File.WriteAllText(tmp, Json().Serialize(o), new UTF8Encoding(false));
            if (File.Exists(file)) File.Replace(tmp, file, null); else File.Move(tmp, file);
        }

        static T Read<T>(string file) where T : class
        {
            string text = File.ReadAllText(file);
            // Depending on what is wrong with the file, this throws several types, including plain Exception.
            try { return Json().Deserialize<T>(text); }
            catch (Exception) { return null; }
        }

        public AppSettings LoadSettings()
        {
            AppSettings s = File.Exists(settingsFile) ? Read<AppSettings>(settingsFile) : null;
            if (s == null && File.Exists(settingsFile)) File.Copy(settingsFile, settingsFile + ".damaged", true);
            s = s ?? new AppSettings(); s.Repair(); return s;
        }

        public void SaveSettings(AppSettings s) { Save(settingsFile, s); }

        static string Safe(string name)
        {
            StringBuilder b = new StringBuilder();
            foreach (char c in name.Trim()) b.Append(Array.IndexOf(Path.GetInvalidFileNameChars(), c) >= 0 ? '_' : c);
            string s = b.ToString().Trim('.', ' ');
            return s.Length == 0 ? "profile" : s.Length > 80 ? s.Substring(0, 80) : s;
        }

        public string SaveProfile(Snapshot s) { string f = Path.Combine(Profiles, Safe(s.Name) + ".json"); Save(f, s); return f; }
        public void Export(string file, Snapshot s) { Save(file, s); }
        public bool ProfileExists(string name) { return File.Exists(Path.Combine(Profiles, Safe(name) + ".json")); }

        public string SaveBackup(Snapshot s)
        {
            string f = Path.Combine(Backups, DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss-fff") + ".json"); Save(f, s);
            // The oldest backup is the state before this app changed anything, so it is always kept.
            List<string> all = List(Backups);
            for (int i = 30; i < all.Count - 1; i++) File.Delete(all[i]);
            return f;
        }

        public static Snapshot Load(string file)
        {
            Snapshot s = Read<Snapshot>(file);
            bool any = false; if (s != null && s.Tables != null) foreach (Table t in Table.Config) any |= s.Tables.ContainsKey(t.Id);
            if (!any || s.App != "RK71 Studio") throw new KeyboardException("This is not an RK71 Studio file.");
            if (s.Soft != null) s.Soft.Repair();
            return s;
        }

        /// <summary>Newest first.</summary>
        public static List<string> List(string folder)
        {
            List<string> f = new List<string>(Directory.GetFiles(folder, "*.json"));
            f.Sort(delegate(string a, string b) { return File.GetLastWriteTimeUtc(b).CompareTo(File.GetLastWriteTimeUtc(a)); });
            return f;
        }

        // While keys are being learned the keyboard holds a temporary layer. If that is cut short, this file brings the real one back.
        public void SetPendingRestore(byte[] baseLayer)
        {
            if (baseLayer == null) { File.Delete(pendingFile); return; }
            Snapshot s = new Snapshot(); s.Tables[Table.Base.Id] = Convert.ToBase64String(baseLayer); Save(pendingFile, s);
        }
        public byte[] PendingRestore() { return File.Exists(pendingFile) ? Load(pendingFile).Get(Table.Base) : null; }
    }
}
