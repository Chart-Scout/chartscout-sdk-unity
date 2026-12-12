using System.Collections.Generic;
using UnityEngine;

namespace ChartScoutSdk
{
    /// <summary>
    /// Collects the SDK's messages and prints them from the main thread on the next frame. The SDK never logs
    /// while it holds its own lock or from inside Unity's log callback.
    /// </summary>
    internal sealed class UnityLog : ILog
    {
        const string Prefix = "[ChartScout] ";
        const int MaxWaiting = 100;

        readonly bool debug;
        readonly object gate = new object();
        readonly List<KeyValuePair<bool, string>> waiting = new List<KeyValuePair<bool, string>>();

        public UnityLog(bool debug) { this.debug = debug; }

        public void Info(string message)
        {
            if (debug) Add(false, message);
        }

        public void Warn(string message)
        {
            Add(true, message);
        }

        void Add(bool warning, string message)
        {
            lock (gate)
            {
                if (waiting.Count < MaxWaiting) waiting.Add(new KeyValuePair<bool, string>(warning, message));
            }
        }

        /// <summary>Main thread.</summary>
        public void Flush()
        {
            KeyValuePair<bool, string>[] messages;
            lock (gate)
            {
                if (waiting.Count == 0) return;
                messages = waiting.ToArray();
                waiting.Clear();
            }
            foreach (var m in messages)
            {
                if (m.Key) Debug.LogWarning(Prefix + m.Value);
                else Debug.Log(Prefix + m.Value);
            }
        }
    }
}
