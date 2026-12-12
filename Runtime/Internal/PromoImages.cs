using System;
using System.Collections;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using UnityEngine;
using UnityEngine.Networking;

namespace ChartScoutSdk
{
    /// <summary>
    /// Loads promo images: from the device when kept there, else downloaded and then kept, in a folder under
    /// Application.temporaryCachePath (the system may clear it; the images are then downloaded again). An image
    /// address never changes what it serves (its v parameter changes instead), so a kept file is good for as long as
    /// it is there.
    /// </summary>
    internal static class PromoImages
    {
        const int TimeoutSeconds = 30;
        /// <summary>Kept images; past that, the oldest go.</summary>
        public const int MaxKept = 50;

        /// <summary>
        /// The scale to load when the app doesn't give one, from the screen's shorter side in pixels: 1440 or more
        /// gives 4 (tablets, large and 4K screens, headsets), 640 or more gives 2 (phones, HD screens), else 1.
        /// </summary>
        public static int ScaleForScreen(int width, int height)
        {
            int shorter = Math.Min(width, height);
            return shorter >= 1440 ? 4 : shorter >= 640 ? 2 : 1;
        }

        /// <summary>The kept file's name for an image address: the first 32 hex digits of its SHA-256.</summary>
        public static string FileName(string url)
        {
            byte[] hash;
            using (var sha = SHA256.Create()) hash = sha.ComputeHash(Encoding.UTF8.GetBytes(url));
            var sb = new StringBuilder(32);
            for (int i = 0; i < 16; i++) sb.Append(hash[i].ToString("x2", System.Globalization.CultureInfo.InvariantCulture));
            return sb.ToString();
        }

        /// <summary>
        /// Main thread, as a coroutine. Calls done once with the texture, or null when there is none. folder is where
        /// images are kept, or null to keep none (WebGL, where the browser keeps them).
        /// </summary>
        public static IEnumerator Load(string url, string folder, Action<Texture2D> done)
        {
            Texture2D texture = null;
            string path = null;
            bool kept = false;
            try
            {
                if (folder != null)
                {
                    path = Path.Combine(folder, FileName(url));
                    kept = File.Exists(path);
                }
            }
            catch (Exception)
            {
                path = null;
            }

            // First what is kept on the device (read without blocking, through a file address), then the network.
            for (int attempt = kept ? 0 : 1; attempt < 2 && texture == null; attempt++)
            {
                bool fromDevice = attempt == 0;
                UnityWebRequest request = null;
                UnityWebRequestAsyncOperation operation = null;
                try
                {
                    request = UnityWebRequestTexture.GetTexture(fromDevice ? new Uri(path).AbsoluteUri : url);
                    request.timeout = TimeoutSeconds;
                    operation = request.SendWebRequest();
                }
                catch (Exception)
                {
                    operation = null;
                }

                if (operation != null)
                {
                    DateTime started = DateTime.UtcNow;
                    while (!operation.isDone)
                    {
                        double waited = (DateTime.UtcNow - started).TotalSeconds;
                        if (waited > TimeoutSeconds + 1 || waited < 0)
                        {
                            try { request.Abort(); } catch (Exception) { }
                            break;
                        }
                        yield return null;
                    }
                }

                byte[] bytes = null;
                try
                {
                    if (operation != null && operation.isDone && request.result == UnityWebRequest.Result.Success)
                    {
                        texture = DownloadHandlerTexture.GetContent(request);
                        if (texture != null)
                        {
                            texture.wrapMode = TextureWrapMode.Clamp; // no bleeding at the edges in UI
                            if (!fromDevice && path != null) bytes = request.downloadHandler.data;
                        }
                    }
                }
                catch (Exception)
                {
                    texture = null;
                }
                finally
                {
                    if (request != null) request.Dispose();
                }

                if (fromDevice && texture == null) Delete(path); // unreadable: download it again
                if (bytes != null && bytes.Length > 0) KeepLater(folder, path, bytes);
            }

            try
            {
                done(texture);
            }
            catch (Exception e)
            {
                // The app's own callback failed: shown (and reported) like any other exception.
                Debug.LogException(e);
            }
        }

        /// <summary>Writes the image off the main thread: to a .tmp file first, then renamed, so it is never half there.</summary>
        static void KeepLater(string folder, string path, byte[] bytes)
        {
            try
            {
                ThreadPool.QueueUserWorkItem(_ => Keep(folder, path, bytes));
            }
            catch (Exception)
            {
                // Not kept; downloaded again next time.
            }
        }

        static void Keep(string folder, string path, byte[] bytes)
        {
            string tmp = path + "." + Guid.NewGuid().ToString("N").Substring(0, 8) + ".tmp";
            try
            {
                Directory.CreateDirectory(folder);
                File.WriteAllBytes(tmp, bytes);
                if (File.Exists(path)) File.Delete(tmp); // the same image, kept meanwhile
                else File.Move(tmp, path);
                Prune(folder);
            }
            catch (Exception)
            {
                Delete(tmp);
            }
        }

        /// <summary>At most MaxKept images, the most recently written kept; .tmp files left by an ended app go after a day.</summary>
        static void Prune(string folder)
        {
            var images = new System.Collections.Generic.List<FileInfo>();
            foreach (var file in new DirectoryInfo(folder).GetFiles())
            {
                if (file.Name.IndexOf('.') < 0) images.Add(file);
                else if (file.Name.EndsWith(".tmp", StringComparison.Ordinal) && DateTime.UtcNow - file.LastWriteTimeUtc > TimeSpan.FromDays(1))
                    Delete(file.FullName);
            }
            if (images.Count <= MaxKept) return;
            images.Sort((a, b) => a.LastWriteTimeUtc.CompareTo(b.LastWriteTimeUtc));
            for (int i = 0; i < images.Count - MaxKept; i++) Delete(images[i].FullName);
        }

        static void Delete(string path)
        {
            try
            {
                if (path != null && File.Exists(path)) File.Delete(path);
            }
            catch (Exception)
            {
                // Left for next time.
            }
        }
    }
}
