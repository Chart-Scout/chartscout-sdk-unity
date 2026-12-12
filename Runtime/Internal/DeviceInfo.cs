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
    }
}
