using System;
using System.IO;
using System.Text;

namespace ChartScoutSdk
{
    /// <summary>
    /// The SDK's files in a folder under Application.persistentDataPath. Writes go to a .tmp file first and then
    /// replace the old file, so a crash mid-write never leaves half a file. Works on WebGL too.
    /// </summary>
    internal sealed class FileStorage : IStorage
    {
        static readonly Encoding Utf8 = new UTF8Encoding(false);
        readonly string folder;

        public FileStorage(string folder) { this.folder = folder; }

        /// <summary>
        /// The folder for one ChartScout ID: ChartScout/&lt;ChartScout ID&gt;/, or ChartScout/&lt;ChartScout ID&gt;/dev/ for the Editor and
        /// development builds. Apps with the same company and product names share persistentDataPath, and a test run
        /// mustn't use up a real install's "new install" or "active today", so neither shares a folder. SDKs before
        /// 1.1.0 kept everything straight in ChartScout/: the first real run of a ChartScout ID whose folder is still empty
        /// moves those files into it, so its players aren't counted as new installs again. Development runs never
        /// take them. Never throws.
        /// </summary>
        public static string AppFolder(string root, string appId, bool dev, Action<string> note)
        {
            string folder = Path.Combine(root, appId);
            if (dev) return Path.Combine(folder, "dev");
            try
            {
                if (MoveOld(root, folder) && note != null) note("Moved the stored data of an older ChartScout SDK into " + folder + ".");
            }
            catch (Exception e)
            {
                if (note != null) note("Could not move the stored data of an older ChartScout SDK: " + e.Message);
            }
            return folder;
        }

        static bool MoveOld(string root, string folder)
        {
            // Only into an empty folder: once a ChartScout ID has its own data, what's left in the old place is another app's.
            if (Exists(Path.Combine(folder, Engine.StateFile))) return false;
            bool moved = false;
            foreach (var name in new[] { Engine.StateFile, Engine.SettingsFile })
            {
                string old = Path.Combine(root, name);
                string from = File.Exists(old) ? old : File.Exists(old + ".tmp") ? old + ".tmp" : null;
                if (from == null) continue;
                Directory.CreateDirectory(folder);
                string to = Path.Combine(folder, name);
                if (!Exists(to)) File.Move(from, to);
                if (File.Exists(old + ".tmp")) File.Delete(old + ".tmp");
                moved = true;
            }
            return moved;
        }

        static bool Exists(string path) { return File.Exists(path) || File.Exists(path + ".tmp"); }

        public string Read(string name)
        {
            string path = Path.Combine(folder, name);
            if (File.Exists(path)) return File.ReadAllText(path, Utf8);
            // Only the .tmp is there if the app ended between removing the old file and renaming the new one.
            string tmp = path + ".tmp";
            if (File.Exists(tmp)) return File.ReadAllText(tmp, Utf8);
            return null;
        }

        public void Write(string name, string text)
        {
            Directory.CreateDirectory(folder);
            string path = Path.Combine(folder, name);
            string tmp = path + ".tmp";
            File.WriteAllText(tmp, text, Utf8);
            if (File.Exists(path)) File.Delete(path);
            File.Move(tmp, path);
        }
    }
}
