using System;
using System.Collections;
using UnityEngine;
using UnityEngine.Networking;

namespace ChartScoutSdk
{
    /// <summary>
    /// The hidden object that hears pause, focus and quit, sends the requests and gives the SDK a moment each
    /// second. Made by ChartScout.Init; lives across scenes.
    /// </summary>
    [AddComponentMenu("")]
    internal sealed class ChartScoutRunner : MonoBehaviour, ITransport
    {
        const int TimeoutSeconds = 15;

        internal Engine Engine;
        internal UnityLog Log;
        internal bool FocusLossIsBackground;
        internal bool IgnoreWindowFocus;
        float nextTick;

        void Update()
        {
            var engine = Engine;
            if (engine == null) return;
            try
            {
                float now = Time.realtimeSinceStartup;
                if (engine.CrashSignal || now >= nextTick)
                {
                    nextTick = now + 1f;
                    engine.Tick();
                }
            }
            catch (Exception e)
            {
                ChartScout.InternalError(e);
            }
            if (Log != null) Log.Flush();
        }

        void OnApplicationPause(bool paused)
        {
            try
            {
                if (Engine == null) return;
                if (paused) Engine.Background();
                else Engine.Foreground();
                if (Log != null) Log.Flush();
            }
            catch (Exception e)
            {
                ChartScout.InternalError(e);
            }
        }

        void OnApplicationFocus(bool focused)
        {
            try
            {
                if (Engine == null || IgnoreWindowFocus) return;
                if (focused) Engine.Foreground();
                // In PC VR the desktop window often never has focus (the player is in the headset), so losing it
                // says nothing while a headset is in use.
                else if (FocusLossIsBackground && !DeviceInfo.XrHeadsetActive()) Engine.Background();
            }
            catch (Exception e)
            {
                ChartScout.InternalError(e);
            }
        }

        void OnApplicationQuit()
        {
            ChartScout.Stopped(this, true);
        }

        void OnDestroy()
        {
            ChartScout.Stopped(this, false);
        }

        public void Post(string url, byte[] body, Action<int, string> done)
        {
            StartCoroutine(PostRoutine(url, body, done));
        }

        /// <summary>Loads a promo image over the next frames; done gets the texture or null.</summary>
        internal void LoadImage(string url, string folder, Action<Texture2D> done)
        {
            StartCoroutine(PromoImages.Load(url, folder, done));
        }

        IEnumerator PostRoutine(string url, byte[] body, Action<int, string> done)
        {
            UnityWebRequest request = null;
            UnityWebRequestAsyncOperation operation = null;
            try
            {
                request = new UnityWebRequest(url, UnityWebRequest.kHttpVerbPOST);
                request.uploadHandler = new UploadHandlerRaw(body) { contentType = "application/json" };
                request.downloadHandler = new DownloadHandlerBuffer();
                request.SetRequestHeader("Content-Type", "application/json");
                request.timeout = TimeoutSeconds;
                operation = request.SendWebRequest();
            }
            catch (Exception)
            {
                operation = null;
            }

            if (operation != null)
            {
                // Our own timeout as well, for platforms where UnityWebRequest.timeout isn't honoured.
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

            int status = 0;
            string text = null;
            try
            {
                if (operation != null && operation.isDone &&
                    (request.result == UnityWebRequest.Result.Success || request.result == UnityWebRequest.Result.ProtocolError))
                {
                    status = (int)request.responseCode;
                    text = request.downloadHandler != null ? request.downloadHandler.text : null;
                }
            }
            catch (Exception)
            {
                status = 0;
            }
            finally
            {
                if (request != null) request.Dispose();
            }

            try
            {
                done(status, text);
            }
            catch (Exception e)
            {
                ChartScout.InternalError(e);
            }
        }
    }
}
