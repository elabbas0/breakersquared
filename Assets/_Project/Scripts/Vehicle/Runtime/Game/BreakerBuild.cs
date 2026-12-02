using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using UnityEngine;

namespace Breaker.Vehicle
{
    /// <summary>
    /// What kind of build this is. A <b>demo</b> build (define <c>BREAKER_DEMO</c>) is what players get: no
    /// developer keys, nothing on screen that is not part of the game. A <b>developer</b> build has them: the outside
    /// camera on TAB, the weather on F6, the truck reset on F5 and Backspace, the network panel on F1. The editor is
    /// a developer build unless it is set to compile as the demo; a player is one only with <c>BREAKER_DEV</c>.
    /// <para>Code asks <see cref="Dev"/> before it reads a developer key. Being a constant, the compiler drops what
    /// it guards from a demo build altogether.</para>
    /// </summary>
    public static class BreakerBuild
    {
#if BREAKER_DEV || (UNITY_EDITOR && !BREAKER_DEMO)
        public const bool Dev = true;
#else
        public const bool Dev = false;
#endif
#if BREAKER_DEMO
        public const bool Demo = true;
#else
        public const bool Demo = false;
#endif

        /// <summary>The version as shown in the corner of the menus: "0.1.0 demo", "0.1.0 dev".</summary>
        public static string Version => Application.version + (Demo ? " demo" : Dev ? " dev" : "");
    }

    /// <summary>
    /// The game's own log. Everything Unity reports (messages, warnings, errors with their stack) is also written to
    /// a file the player can find and send: <c>%LOCALAPPDATA%\breaker2\breaker.log</c> (the last run is kept beside
    /// it as <c>breaker-prev.log</c>). <see cref="Dev"/> is for notes that only matter while developing (which key
    /// does what, what a system has just decided): calls to it are left out of a demo build entirely.
    /// </summary>
    public static class BreakerLog
    {
        private static StreamWriter _file;
        private static readonly object Gate = new object();

        /// <summary>Where the log is written ("" if it could not be opened).</summary>
        public static string Path { get; private set; } = "";

        [Conditional("BREAKER_DEV"), Conditional("UNITY_EDITOR")]
        public static void Dev(string message, UnityEngine.Object about = null) => UnityEngine.Debug.Log(message, about);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Open()
        {
            if (Application.isEditor) return;          // the editor has its console
            try
            {
                string dir = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "breaker2");
                Directory.CreateDirectory(dir);
                string path = System.IO.Path.Combine(dir, "breaker.log"), prev = System.IO.Path.Combine(dir, "breaker-prev.log");
                if (File.Exists(path)) { File.Delete(prev); File.Move(path, prev); }
                _file = new StreamWriter(path, false, new UTF8Encoding(false)) { AutoFlush = true };
                Path = path;
                _file.WriteLine($"breaker² {BreakerBuild.Version}   {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
                _file.WriteLine($"{SystemInfo.operatingSystem}   {SystemInfo.processorType}   {SystemInfo.systemMemorySize} MB");
                _file.WriteLine($"{SystemInfo.graphicsDeviceName}   {SystemInfo.graphicsMemorySize} MB   {SystemInfo.graphicsDeviceVersion}");
                _file.WriteLine();
                Application.logMessageReceivedThreaded -= Write;
                Application.logMessageReceivedThreaded += Write;
                Application.quitting += Close;
            }
            catch (Exception)
            {
                _file = null;                           // a game that cannot write its log still runs
            }
        }

        private static void Write(string message, string stack, LogType type)
        {
            if (_file == null) return;
            lock (Gate)
            {
                try
                {
                    _file.Write(DateTime.Now.ToString("HH:mm:ss.fff "));
                    _file.Write(type == LogType.Log ? "    " : type == LogType.Warning ? "WARN " : "ERR  ");
                    _file.WriteLine(message);
                    if (type != LogType.Log && type != LogType.Warning && !string.IsNullOrEmpty(stack)) _file.WriteLine(stack.TrimEnd());
                }
                catch (Exception) { }
            }
        }

        private static void Close()
        {
            lock (Gate)
            {
                try { _file?.Dispose(); } catch (Exception) { }
                _file = null;
            }
        }
    }
}
