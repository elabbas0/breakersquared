using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using NUnit.Framework;

namespace Breaker.Tests
{
    /// <summary>
    /// Rules a release build has to keep, checked by reading the game's own source. They fail the moment someone
    /// adds a developer key to the player's hands or reads a key by name instead of through <c>Controls</c>.
    /// </summary>
    public sealed class ReleaseRulesTests
    {
        private static string Runtime()
        {
            // Run from anywhere inside the repository (Unity's test runner, or dotnet test in CI).
            string dir = Directory.GetCurrentDirectory();
            for (int up = 0; up < 8 && dir != null; up++)
            {
                string at = Path.Combine(dir, "Assets", "_Project", "Scripts", "Vehicle", "Runtime");
                if (Directory.Exists(at)) return at;
                dir = Path.GetDirectoryName(dir);
            }
            // CI compiles the tests from a temp folder: it says where the checkout is.
            string workspace = System.Environment.GetEnvironmentVariable("GITHUB_WORKSPACE");
            return workspace != null ? Path.Combine(workspace, "Assets", "_Project", "Scripts", "Vehicle", "Runtime") : null;
        }

        private static IEnumerable<(string file, int line, string text)> Lines()
        {
            string root = Runtime();
            Assert.That(root != null && Directory.Exists(root), "the game's runtime sources were not found from " + Directory.GetCurrentDirectory());
            foreach (string path in Directory.GetFiles(root, "*.cs", SearchOption.AllDirectories))
            {
                string[] lines = File.ReadAllLines(path);
                for (int i = 0; i < lines.Length; i++)
                {
                    string t = lines[i].TrimStart();
                    if (t.StartsWith("//")) continue;
                    yield return (path.Substring(root.Length + 1).Replace('\\', '/'), i + 1, lines[i]);
                }
            }
        }

        [Test]
        public void Developer_keys_are_read_only_in_developer_builds()
        {
            // Function keys, TAB, Backspace and the clock keys are developer tools.
            var devKey = new Regex(@"\.(f\d+Key|tabKey|backspaceKey|leftBracketKey|rightBracketKey|backslashKey|quoteKey)\b");
            var guarded = new HashSet<string> { "Environment/TimeOfDay.cs" };       // takes no keyboard at all unless BreakerBuild.Dev
            var broken = new List<string>();
            foreach ((string file, int line, string text) in Lines())
                if (devKey.IsMatch(text) && !text.Contains("BreakerBuild.Dev") && !guarded.Contains(file))
                    broken.Add($"{file}:{line}");
            Assert.That(broken, Is.Empty, "developer keys read without BreakerBuild.Dev: " + string.Join(", ", broken));
        }

        [Test]
        public void The_clock_keys_are_behind_the_developer_switch()
        {
            string root = Runtime();
            string clock = File.ReadAllText(Path.Combine(root, "Environment", "TimeOfDay.cs"));
            Assert.That(clock.Contains("BreakerBuild.Dev ? Keyboard.current : null"), "TimeOfDay must take the keyboard only in developer builds");
        }

        [Test]
        public void Game_keys_go_through_Controls()
        {
            // Letters, digits, space, shift and alt are the player's to move: they must be read as Controls, not by name.
            var gameKey = new Regex(@"\b(kb|Keyboard\.current)\.([a-z]Key|digit\dKey|spaceKey|leftShiftKey|leftAltKey|commaKey|periodKey|pageUpKey|pageDownKey)\b");
            // The scout car of the first test scene keeps its own fixed keys: it is not in the demo.
            var exempt = new HashSet<string> { "Input/VehicleInputSource.cs", "Camera/FirstPersonCamera.cs" };
            var broken = new List<string>();
            foreach ((string file, int line, string text) in Lines())
                if (gameKey.IsMatch(text) && !exempt.Contains(file) && !file.StartsWith("Game/Menu") && file != "Game/MainMenu.cs" && file != "Game/PauseMenu.cs")
                    broken.Add($"{file}:{line}");
            Assert.That(broken, Is.Empty, "keys read by name instead of through Controls: " + string.Join(", ", broken));
        }
    }
}
