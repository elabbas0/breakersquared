using System;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Breaker.Vehicle
{
    /// <summary>
    /// What the player has chosen in the settings screen: kept in PlayerPrefs, read once when the game starts and put
    /// into effect then and every time a scene loads (a new scene brings a new camera and a new player to set up).
    /// Change a value, then call <see cref="Apply"/> and <see cref="Save"/>.
    /// </summary>
    public static class GameSettings
    {
        /// <summary>0..1. Unity's own audio follows it through the listener; anything that plays outside Unity's mix (FMOD) should read this.</summary>
        public static float MasterVolume = 1f;
        /// <summary>Index into <see cref="QualitySettings.names"/>.</summary>
        public static int Quality;
        /// <summary>Share of the window's resolution the world is rendered at (0.5–1), brought back up by STP. The player's choice, apart from the graphics level.</summary>
        public static float RenderScale = 1f;
        public static bool Fullscreen = true;
        public static bool VSync = true;
        /// <summary>Degrees of view turned per count of mouse movement.</summary>
        public static float MouseSensitivity = 0.12f;
        /// <summary>Vertical field of view of the player's camera (degrees).</summary>
        public static float FieldOfView = 70f;

        /// <summary>Raised after <see cref="Apply"/>, for anything that keeps its own copy of a setting.</summary>
        public static event Action Changed;

        private static bool _loaded;

        /// <summary>Numbers on screen are written one way on every machine ("1.2 KM", never "1,2 KM").</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void OneWayOfWritingNumbers()
        {
            System.Globalization.CultureInfo plain = System.Globalization.CultureInfo.InvariantCulture;
            System.Globalization.CultureInfo.DefaultThreadCurrentCulture = plain;
            System.Globalization.CultureInfo.CurrentCulture = plain;
        }

        /// <summary>Scene name of the map last played from the menu ("" if none).</summary>
        public static string LastMap
        {
            get => PlayerPrefs.GetString("menu.last_map", "");
            set { PlayerPrefs.SetString("menu.last_map", value ?? ""); PlayerPrefs.Save(); }
        }

        /// <summary>This player's own voice: 0 a man's, 1 a woman's (<see cref="VoiceLines.DriverClip"/>). Kept on this machine.</summary>
        public static int DriverVoice
        {
            get => Mathf.Clamp(PlayerPrefs.GetInt("settings.driver_voice", 0), 0, 1);
            set { PlayerPrefs.SetInt("settings.driver_voice", Mathf.Clamp(value, 0, 1)); PlayerPrefs.Save(); }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Boot()
        {
            _loaded = false;
            Load();
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void FirstScene() => Apply();

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode) => Apply();

        public static void Load()
        {
            if (_loaded) return;
            _loaded = true;
            // What has never been chosen stays as the machine has it now.
            MasterVolume = Mathf.Clamp01(PlayerPrefs.GetFloat("settings.volume", 1f));
            // Never chosen: start at a level this machine can carry (by the memory on its graphics card), not at whatever the build shipped with.
            int levels = Mathf.Max(1, QualitySettings.names.Length);
            // The levels are found by name: the list runs from the richest (High Fidelity, 0) down to Performant.
            // Integrated graphics report shared memory, so they are judged by that too.
            int Named(string n, int otherwise) { int i = RenderBudget.QualityIndex(n); return i >= 0 ? i : otherwise; }
            bool integrated = SystemInfo.graphicsDeviceName.IndexOf("Intel", StringComparison.OrdinalIgnoreCase) >= 0 && SystemInfo.graphicsDeviceName.IndexOf("Arc A", StringComparison.OrdinalIgnoreCase) < 0;
            int fit = !PlayerPrefs.HasKey("settings.quality") && !Application.isEditor
                ? (integrated || SystemInfo.graphicsMemorySize < 3500 ? Named("Performant", levels - 1) : SystemInfo.graphicsMemorySize < 7000 ? Named("Balanced", 0) : Named("High", 0))
                : QualitySettings.GetQualityLevel();
            Quality = Mathf.Clamp(PlayerPrefs.GetInt("settings.quality", fit), 0, levels - 1);
            RenderScale = Mathf.Clamp(PlayerPrefs.GetFloat("settings.render_scale", 1f), 0.5f, 1f);
            Fullscreen = PlayerPrefs.GetInt("settings.fullscreen", Screen.fullScreen ? 1 : 0) == 1;
            VSync = PlayerPrefs.GetInt("settings.vsync", QualitySettings.vSyncCount > 0 ? 1 : 0) == 1;
            MouseSensitivity = Mathf.Clamp(PlayerPrefs.GetFloat("settings.mouse", 0.12f), 0.02f, 0.4f);
            FieldOfView = Mathf.Clamp(PlayerPrefs.GetFloat("settings.fov", 70f), 50f, 100f);
        }

        public static void Save()
        {
            PlayerPrefs.SetFloat("settings.volume", MasterVolume);
            PlayerPrefs.SetInt("settings.quality", Quality);
            PlayerPrefs.SetFloat("settings.render_scale", RenderScale);
            PlayerPrefs.SetInt("settings.fullscreen", Fullscreen ? 1 : 0);
            PlayerPrefs.SetInt("settings.vsync", VSync ? 1 : 0);
            PlayerPrefs.SetFloat("settings.mouse", MouseSensitivity);
            PlayerPrefs.SetFloat("settings.fov", FieldOfView);
            PlayerPrefs.Save();
        }

        /// <summary>Put every setting into effect, on whatever is in the scene now.</summary>
        public static void Apply()
        {
            Load();
            AudioListener.volume = MasterVolume;

            int levels = QualitySettings.names.Length;
            if (levels > 0 && QualitySettings.GetQualityLevel() != Mathf.Clamp(Quality, 0, levels - 1))
                QualitySettings.SetQualityLevel(Mathf.Clamp(Quality, 0, levels - 1), true);
            QualitySettings.vSyncCount = VSync ? 1 : 0;        // after the level: changing level brings that level's own vsync with it
            RenderBudget.Apply();

#if !UNITY_EDITOR
            // In the editor the game view is not a window of ours to resize.
            if (Screen.fullScreen != Fullscreen)
                Screen.fullScreenMode = Fullscreen ? FullScreenMode.FullScreenWindow : FullScreenMode.Windowed;
#endif

            foreach (PlayerRig rig in UnityEngine.Object.FindObjectsByType<PlayerRig>(FindObjectsSortMode.None))
            {
                rig.MouseSensitivity = MouseSensitivity;
                if (rig.View != null) rig.View.fieldOfView = FieldOfView;
            }
            foreach (FirstPersonCamera cam in UnityEngine.Object.FindObjectsByType<FirstPersonCamera>(FindObjectsSortMode.None))
                cam.MouseSensitivity = MouseSensitivity;

            Changed?.Invoke();
        }
    }
}
