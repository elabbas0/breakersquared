using System.Net;
using System.Net.Sockets;
using UnityEngine;

namespace Breaker.Net
{
    /// <summary>
    /// What the player chose in the main menu, carried into the map that is about to load: play alone, host a crew
    /// of so many, or join someone at an address. <see cref="NetSession"/> reads it once when the map starts and
    /// acts on it, so there is no lobby screen: hosting loads the map at once and the host waits in the world.
    /// </summary>
    public static class SessionPlan
    {
        public enum Kind { Solo, Host, Join }

        public static Kind What = Kind.Solo;
        /// <summary>How many players the host expects, themselves included (2..4).</summary>
        public static int Crew = 2;
        public static string Address = "";

        /// <summary>The address last joined, kept between sessions.</summary>
        public static string LastAddress
        {
            get => PlayerPrefs.GetString("net.last_address", "");
            set { PlayerPrefs.SetString("net.last_address", value ?? ""); PlayerPrefs.Save(); }
        }

        public static void Solo() { What = Kind.Solo; }
        public static void Host(int crew) { What = Kind.Host; Crew = Mathf.Clamp(crew, 2, 4); }
        public static void Join(string address) { What = Kind.Join; Address = (address ?? "").Trim(); LastAddress = Address; }

        /// <summary>This machine's address on the local network, for the host to read out to whoever is joining ("" if it has none).</summary>
        public static string LocalAddress()
        {
            try
            {
                foreach (IPAddress a in Dns.GetHostAddresses(Dns.GetHostName()))
                    if (a.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(a)) return a.ToString();
            }
            catch (System.Exception) { }
            return "";
        }
    }

    /// <summary>
    /// A line of speech shown at the bottom of the screen: the driver muttering to themselves, later the voice on
    /// the phone. One at a time; a new one replaces the old.
    /// </summary>
    public static class Subtitle
    {
        public static string Text { get; private set; } = "";
        /// <summary>Who says it (shown before the line in their colour), or "" for the player's own voice.</summary>
        public static string Speaker { get; private set; } = "";
        public static float Until { get; private set; }
        public static bool Showing => Time.unscaledTime < Until && Text.Length > 0;
        private static int _last = -1;

        /// <summary>Show a line. It stays <paramref name="seconds"/>, and never less than 1.5 s or 15 characters a second to read.</summary>
        public static void Say(string text, float seconds = 3.5f, string speaker = null)
        {
            Text = text ?? "";
            Speaker = speaker ?? "";
            Until = Time.unscaledTime + Mathf.Max(seconds, 1.5f, Text.Length / 15f);
        }

        /// <summary>One of several ways of saying the same thing, never the same one twice running.</summary>
        public static void SayOneOf(string[] lines, float seconds = 3.5f)
        {
            if (lines == null || lines.Length == 0) return;
            int pick = Random.Range(0, lines.Length);
            if (pick == _last && lines.Length > 1) pick = (pick + 1) % lines.Length;
            _last = pick;
            Say(lines[pick], seconds);
        }
    }
}
