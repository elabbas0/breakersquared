using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Breaker.EditorTools
{
    /// <summary>
    /// Lets the long jobs of this project be started from outside the editor, by a file: write one word into
    /// <c>Library/BreakerCommand.txt</c> and the open editor does it and writes how it went into
    /// <c>Library/BreakerCommand.result</c>. For scripts and tools that prepare a build without anyone clicking
    /// through the menus.
    /// <para>Commands: <c>rebuild-demo</c> (generate the demo map again, without asking: anything changed by hand
    /// in that scene is lost), <c>rebuild-menu</c> (the main menu scene), <c>build-demo</c> (the demo player).</para>
    /// Nothing happens while the game is playing or scripts are compiling; the command waits.
    /// </summary>
    [InitializeOnLoad]
    public static class EditorRemote
    {
        private const string CommandPath = "Library/BreakerCommand.txt", ResultPath = "Library/BreakerCommand.result";
        private static double _nextLook;

        static EditorRemote()
        {
            EditorApplication.update += Look;
        }

        private static void Look()
        {
            if (EditorApplication.timeSinceStartup < _nextLook) return;
            _nextLook = EditorApplication.timeSinceStartup + 1.0;
            if (!File.Exists(CommandPath) || EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling) return;
            string command;
            try { command = File.ReadAllText(CommandPath).Trim(); File.Delete(CommandPath); }
            catch (IOException) { return; }             // still being written: next time
            string result;
            try
            {
                switch (command)
                {
                    case "rebuild-demo":
                        result = HaulerTestSceneBuilder.BuildWorld("Demo", 44, false, true) ? "ok" : "failed: the demo map could not be built (see the Console)";
                        break;
                    case "rebuild-menu":
                        MenuSceneBuilder.Build();
                        result = "ok";
                        break;
                    case "build-demo":
                        string problem = CiBuild.BuildDemo("build/Demo/breaker2.exe");
                        result = problem == null ? "ok" : "failed: " + problem;
                        break;
                    default:
                        result = "failed: unknown command '" + command + "'";
                        break;
                }
            }
            catch (Exception e)
            {
                result = "failed: " + e.Message;
                Debug.LogException(e);
            }
            File.WriteAllText(ResultPath, $"{command}: {result}\n{DateTime.Now:yyyy-MM-dd HH:mm:ss}\n");
            Debug.Log($"[breaker²] remote command '{command}': {result}");
        }
    }
}
