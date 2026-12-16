// Just enough of UnityEngine for the SDK's Runtime sources to compile outside Unity. Names and signatures
// follow Unity 2021.3; behaviour is minimal and only what the tests need.
using System;
using System.Collections;

namespace UnityEngine.XR
{
    public static class XRSettings
    {
        public static bool isDeviceActive { get; set; }
    }
}

namespace UnityEngine
{
    public enum RuntimePlatform
    {
        OSXEditor = 0,
        OSXPlayer = 1,
        WindowsPlayer = 2,
        WindowsEditor = 7,
        IPhonePlayer = 8,
        Android = 11,
        LinuxPlayer = 13,
        LinuxEditor = 16,
        WebGLPlayer = 17,
        WSAPlayerX86 = 18,
        WSAPlayerX64 = 19,
        WSAPlayerARM = 20,
        PS4 = 25,
        XboxOne = 27,
        tvOS = 31,
        Switch = 32,
    }

    public enum LogType { Error = 0, Assert = 1, Warning = 2, Log = 3, Exception = 4 }

    [Flags]
    public enum HideFlags
    {
        None = 0,
        HideInHierarchy = 1,
        HideInInspector = 2,
        DontSaveInEditor = 4,
        NotEditable = 8,
        DontSaveInBuild = 16,
        DontUnloadUnusedAsset = 32,
        DontSave = 52,
        HideAndDontSave = 61,
    }

    public static class Application
    {
        public delegate void LogCallback(string condition, string stackTrace, LogType type);

        public static event LogCallback logMessageReceivedThreaded;

        public static bool isPlaying { get; set; } = true;
        public static bool isEditor { get; set; }
        public static RuntimePlatform platform { get; set; } = RuntimePlatform.WindowsPlayer;
        public static string version { get; set; } = "1.0";
        public static string persistentDataPath { get; set; } = "";
        public static string temporaryCachePath { get; set; } = "";

        /// <summary>Test helper: what Unity does when something is logged.</summary>
        public static void RaiseLog(string condition, string stackTrace, LogType type)
        {
            var handler = logMessageReceivedThreaded;
            if (handler != null) handler(condition, stackTrace, type);
        }
    }

    public enum DeviceType { Unknown = 0, Handheld = 1, Console = 2, Desktop = 3 }

    public static class SystemInfo
    {
        public const string unsupportedIdentifier = "n/a";
        public static DeviceType deviceType { get; set; } = DeviceType.Desktop;
        public static string deviceModel { get; set; } = "Stub PC";
        public static string operatingSystem { get; set; } = "Windows 11  (10.0.22631) 64bit";
    }

    public static class Screen
    {
        public static int width { get; set; } = 1920;
        public static int height { get; set; } = 1080;
        public static float dpi { get; set; } = 96;
    }

    public enum TextureWrapMode { Repeat = 0, Clamp = 1, Mirror = 2, MirrorOnce = 3 }

    public class Texture : Object
    {
        public TextureWrapMode wrapMode { get; set; }
        public virtual int width { get; set; }
        public virtual int height { get; set; }
    }

    public sealed class Texture2D : Texture
    {
        public Texture2D(int width, int height) { this.width = width; this.height = height; }
    }

    public static class Time
    {
        public static float realtimeSinceStartup { get { return 0f; } }
    }

    public static class Debug
    {
        public static void Log(object message) { Console.WriteLine(message); }
        public static void LogWarning(object message) { Console.WriteLine("Warning: " + message); }
        public static void LogException(Exception exception) { Application.RaiseLog(exception.GetType().Name + ": " + exception.Message, exception.StackTrace ?? "", LogType.Exception); }
    }

    public static class StackTraceUtility
    {
        public static string ExtractStackTrace() { return Environment.StackTrace; }
    }

    /// <summary>Unity's own type of this name: here so a clash with an SDK type fails the stub build too.</summary>
    public sealed class CrashReport { }

    [AttributeUsage(AttributeTargets.Class)]
    public sealed class AddComponentMenu : Attribute
    {
        public AddComponentMenu(string menuName) { }
    }

    public class Object
    {
        public HideFlags hideFlags { get; set; }
        public string name { get; set; }
        public static void DontDestroyOnLoad(Object target) { }
        public static void Destroy(Object obj) { }
    }

    public class YieldInstruction { }

    public sealed class Coroutine : YieldInstruction { }

    public class AsyncOperation : YieldInstruction
    {
        public bool isDone { get; set; }
    }

    public sealed class GameObject : Object
    {
        public GameObject(string name) { this.name = name; }

        public T AddComponent<T>() where T : Component, new()
        {
            var component = new T();
            component.gameObject = this;
            return component;
        }
    }

    public class Component : Object
    {
        public GameObject gameObject { get; internal set; }
    }

    public class Behaviour : Component
    {
        public bool enabled { get; set; } = true;
    }

    public class MonoBehaviour : Behaviour
    {
        public Coroutine StartCoroutine(IEnumerator routine)
        {
            while (routine.MoveNext()) { }
            return new Coroutine();
        }
    }
}

namespace UnityEngine.Networking
{
    public class UploadHandler : IDisposable
    {
        public string contentType { get; set; }
        public void Dispose() { }
    }

    public sealed class UploadHandlerRaw : UploadHandler
    {
        public UploadHandlerRaw(byte[] data) { }
    }

    public class DownloadHandler : IDisposable
    {
        public string text { get { return null; } }
        public byte[] data { get { return null; } }
        public void Dispose() { }
    }

    public sealed class DownloadHandlerBuffer : DownloadHandler { }

    public sealed class DownloadHandlerTexture : DownloadHandler
    {
        public static Texture2D GetContent(UnityWebRequest www) { throw new InvalidOperationException("no texture in the stubs"); }
    }

    public static class UnityWebRequestTexture
    {
        public static UnityWebRequest GetTexture(string uri) { return new UnityWebRequest(uri, "GET"); }
        public static UnityWebRequest GetTexture(string uri, bool nonReadable) { return new UnityWebRequest(uri, "GET"); }
    }

    public sealed class UnityWebRequestAsyncOperation : AsyncOperation { }

    public class UnityWebRequest : IDisposable
    {
        public const string kHttpVerbPOST = "POST";

        public enum Result { InProgress, Success, ConnectionError, ProtocolError, DataProcessingError }

        public UnityWebRequest(string url, string method) { }

        public UploadHandler uploadHandler { get; set; }
        public DownloadHandler downloadHandler { get; set; }
        public int timeout { get; set; }
        public long responseCode { get { return 0; } }
        public Result result { get { return Result.ConnectionError; } }

        public void SetRequestHeader(string name, string value) { }
        public UnityWebRequestAsyncOperation SendWebRequest() { return new UnityWebRequestAsyncOperation { isDone = true }; }
        public void Abort() { }
        public void Dispose() { }
    }
}
