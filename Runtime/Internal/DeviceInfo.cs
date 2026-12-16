using System;
using UnityEngine;

namespace ChartScoutSdk
{
    /// <summary>The protocol's platform, OS version and model, from what Unity reports.</summary>
    internal static class DeviceInfo
    {
        public static string Platform(RuntimePlatform platform, string deviceModel)
        {
            switch (platform)
            {
                case RuntimePlatform.IPhonePlayer: return "ios";
                case RuntimePlatform.Android: return IsQuest(deviceModel) ? "quest" : "android";
                case RuntimePlatform.WindowsPlayer:
                case RuntimePlatform.WindowsEditor: return "windows";
                case RuntimePlatform.OSXPlayer:
                case RuntimePlatform.OSXEditor: return "mac";
                case RuntimePlatform.LinuxPlayer:
                case RuntimePlatform.LinuxEditor: return "linux";
                case RuntimePlatform.WebGLPlayer: return "webgl";
            }
            // Universal Windows apps; by name so the enum's members in other Unity versions don't matter.
            if (platform.ToString().StartsWith("WSAPlayer", StringComparison.Ordinal)) return "windows";
            return "other";
        }

        /// <summary>Meta Quest headsets run Android but are their own platform.</summary>
        public static bool IsQuest(string deviceModel)
        {
            return !string.IsNullOrEmpty(deviceModel)
                   && (deviceModel.IndexOf("Quest", StringComparison.OrdinalIgnoreCase) >= 0
                       || deviceModel.IndexOf("Oculus", StringComparison.OrdinalIgnoreCase) >= 0);
        }

        /// <summary>
        /// The protocol's type of device, sent for every app (the model isn't, for kids-safe ones). shortSideDp: the
        /// screen's shorter side in Android's density-independent pixels, 0 when unknown; 600 or more is a tablet.
        /// </summary>
        public static string Type(string platform, string deviceModel, bool desktop, bool headset, float shortSideDp)
        {
            string model = deviceModel ?? "";
            if (platform == "quest") return "headset";
            if (platform == "windows" || platform == "mac" || platform == "linux") return "computer";
            if (model.StartsWith("AppleTV", StringComparison.OrdinalIgnoreCase)) return "tv";
            if (platform == "ios") return model.StartsWith("iPad", StringComparison.OrdinalIgnoreCase) ? "tablet" : "phone";
            if (platform == "android")
            {
                if (headset) return "headset";
                // Fire TV ("Amazon AFTKRT"); other Android TVs don't say so in their model.
                if (model.StartsWith("Amazon AFT", StringComparison.OrdinalIgnoreCase)) return "tv";
                if (shortSideDp <= 0) return "other";
                return shortSideDp >= 600 ? "tablet" : "phone";
            }
            return desktop ? "computer" : "other";
        }

        /// <summary>The screen's shorter side in density-independent pixels (160 to the inch); 0 when Unity doesn't know the density.</summary>
        public static float ShortSideDp(int width, int height, float dpi)
        {
            return dpi > 0 ? Math.Min(width, height) / (dpi / 160f) : 0;
        }

        public static string Model(string deviceModel)
        {
            if (string.IsNullOrEmpty(deviceModel)) return null;
            string model = deviceModel.Trim();
            if (model.Length == 0 || model == "n/a" || model == SystemInfo.unsupportedIdentifier) return null;
            return Text.Truncate(model, Text.MaxModel);
        }

        /// <summary>Mobile apps go to the background on pause; elsewhere (desktop, WebGL) losing focus counts too.</summary>
        public static bool FocusLossIsBackground(string platform)
        {
            return platform != "ios" && platform != "android" && platform != "quest";
        }

        /// <summary>An XR headset is in use (a PC VR app's headset is running): window focus then means nothing.</summary>
        public static bool XrHeadsetActive()
        {
            try
            {
                return UnityEngine.XR.XRSettings.isDeviceActive;
            }
            catch (System.Exception)
            {
                return false;
            }
        }

        /// <summary>The protocol's stores.</summary>
        public static readonly string[] Stores = { "appstore", "googleplay", "amazon", "samsung", "meta", "steam", "other" };

        /// <summary>Where a build for this platform is sold unless the app says otherwise.</summary>
        public static string DefaultStore(string platform)
        {
            switch (platform)
            {
                case "ios":
                case "mac": return "appstore";
                case "android": return "googleplay";
                case "quest": return "meta";
                default: return "other";
            }
        }

        /// <summary>
        /// The store sent on every request: the app's own choice (any case, spaces trimmed) when it is one of the
        /// protocol's, else the platform's default. unknown is set when the app gave a value that isn't a store.
        /// </summary>
        public static string Store(string requested, string platform, out bool unknown)
        {
            unknown = false;
            if (!string.IsNullOrWhiteSpace(requested))
            {
                string store = requested.Trim().ToLowerInvariant();
                if (Array.IndexOf(Stores, store) >= 0) return store;
                unknown = true;
            }
            return DefaultStore(platform);
        }

        /// <summary>
        /// In the Editor, the platform of the active build target (Unity defines UNITY_ANDROID and the like for it),
        /// so Play mode asks for the promos of the store being built for. Null for other targets.
        /// </summary>
        public static string EditorBuildTarget()
        {
#if UNITY_ANDROID
            return "android";
#elif UNITY_IOS
            return "ios";
#elif UNITY_STANDALONE_OSX
            return "mac";
#else
            return null;
#endif
        }
    }
}
