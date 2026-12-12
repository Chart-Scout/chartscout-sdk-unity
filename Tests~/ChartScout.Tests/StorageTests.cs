using System;
using System.Collections.Generic;
using System.IO;
using ChartScoutSdk;

namespace ChartScoutTests
{
    static class StorageTests
    {
        const string AppA = "csa_aaaaaaaaaaaaaaaaaaaa";
        const string AppB = "csa_bbbbbbbbbbbbbbbbbbbb";

        static string NewRoot()
        {
            string root = Path.Combine(Path.GetTempPath(), "chartscout-tests-" + Guid.NewGuid().ToString("N"), "ChartScout");
            Directory.CreateDirectory(root);
            return root;
        }

        [Test]
        static void EachAppIdAndDevelopmentRunsHaveTheirOwnFolder()
        {
            string root = NewRoot();
            try
            {
                Check.Equal(Path.Combine(root, AppA), FileStorage.AppFolder(root, AppA, false, null), "real run");
                Check.Equal(Path.Combine(root, AppA, "dev"), FileStorage.AppFolder(root, AppA, true, null), "development run");
                Check.Equal(Path.Combine(root, AppB), FileStorage.AppFolder(root, AppB, false, null), "another app ID");
            }
            finally
            {
                Directory.Delete(Path.GetDirectoryName(root), true);
            }
        }

        [Test]
        static void AnOlderSdksFilesGoToTheFirstRealRunOnly()
        {
            string root = NewRoot();
            try
            {
                File.WriteAllText(Path.Combine(root, Engine.StateFile), "{\"firstDay\":\"2026-01-02\"}");
                File.WriteAllText(Path.Combine(root, Engine.SettingsFile), "{\"settingsRev\":3}");
                var notes = new List<string>();

                // A development run never takes them.
                string dev = FileStorage.AppFolder(root, AppA, true, notes.Add);
                Check.True(!File.Exists(Path.Combine(dev, Engine.StateFile)), "dev run has no state");
                Check.True(File.Exists(Path.Combine(root, Engine.StateFile)), "still in the old place after a dev run");

                // The first real run moves them into its folder, so its players aren't new installs again.
                string a = FileStorage.AppFolder(root, AppA, false, notes.Add);
                Check.Equal("{\"firstDay\":\"2026-01-02\"}", new FileStorage(a).Read(Engine.StateFile), "state moved");
                Check.Equal("{\"settingsRev\":3}", new FileStorage(a).Read(Engine.SettingsFile), "settings moved");
                Check.True(!File.Exists(Path.Combine(root, Engine.StateFile)), "gone from the old place");
                Check.Equal(1, notes.Count, "noted once");

                // An older SDK in another app writes there again: an app ID with its own data doesn't take it,
                // and another app ID's first run does.
                File.WriteAllText(Path.Combine(root, Engine.StateFile), "{\"firstDay\":\"2026-05-06\"}");
                FileStorage.AppFolder(root, AppA, false, notes.Add);
                Check.Equal("{\"firstDay\":\"2026-01-02\"}", new FileStorage(a).Read(Engine.StateFile), "A keeps its own");
                string b = FileStorage.AppFolder(root, AppB, false, notes.Add);
                Check.Equal("{\"firstDay\":\"2026-05-06\"}", new FileStorage(b).Read(Engine.StateFile), "B took what was left");
            }
            finally
            {
                Directory.Delete(Path.GetDirectoryName(root), true);
            }
        }

        [Test]
        static void AHalfWrittenOldFileMovesToo()
        {
            string root = NewRoot();
            try
            {
                // The app ended between removing the old file and renaming the new one: only the .tmp is there.
                File.WriteAllText(Path.Combine(root, Engine.StateFile + ".tmp"), "{\"firstDay\":\"2026-03-04\"}");
                string a = FileStorage.AppFolder(root, AppA, false, null);
                Check.Equal("{\"firstDay\":\"2026-03-04\"}", new FileStorage(a).Read(Engine.StateFile), "moved");
                Check.True(!File.Exists(Path.Combine(root, Engine.StateFile + ".tmp")), "nothing left behind");
            }
            finally
            {
                Directory.Delete(Path.GetDirectoryName(root), true);
            }
        }
    }
}
