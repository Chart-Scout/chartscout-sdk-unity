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
