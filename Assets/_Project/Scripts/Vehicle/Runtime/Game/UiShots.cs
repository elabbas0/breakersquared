using System.Collections;
using System.IO;
using Breaker.Net;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Breaker.Vehicle
{
    /// <summary>
    /// The interface's screenshot run (design/quick-specs/ui-overhaul-2026-12-07.md): started with
    /// <c>-uishots &lt;folder&gt;</c>, the built game walks through every screen of the UI system: the main menu,
    /// each settings tab, loading, the HUD on foot, with news, a save and a call line, driving, the pause menu and
    /// its question, the day's card, the passed-out cards and the ending, writes a PNG of each into the folder, then
    /// quits. It only looks: nothing in it is reached without the flag.
    /// </summary>
    public sealed class UiShots : MonoBehaviour
    {
        private string _dir;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Boot()
        {
            string dir = Arg("-uishots");
            if (string.IsNullOrEmpty(dir)) return;
            var go = new GameObject("UiShots");
            DontDestroyOnLoad(go);
            go.AddComponent<UiShots>()._dir = dir;
        }

        private static string Arg(string flag)
        {
            string[] a = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < a.Length - 1; i++) if (a[i] == flag) return a[i + 1];
            return null;
        }

        private static IEnumerator Wait(float seconds)
        {
            float until = Time.realtimeSinceStartup + seconds;
            while (Time.realtimeSinceStartup < until) yield return null;
        }

        private IEnumerator Shot(string name)
        {
            yield return new WaitForEndOfFrame();
            string path = Path.Combine(_dir, $"ui-{name}.png");
            // The screen-capture module is not in the build: read the finished frame back instead.
            var tex = new Texture2D(Screen.width, Screen.height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0f, 0f, Screen.width, Screen.height), 0, 0);
            tex.Apply();
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Destroy(tex);
            Debug.Log("[breaker²] UISHOT " + path);
            yield return null;
            yield return null;
        }

        private IEnumerator Start()
        {
            Directory.CreateDirectory(_dir);
            Screen.SetResolution(1920, 1080, FullScreenMode.Windowed);
            yield return Wait(4f);

            // ---- the main menu and its settings
            MainMenu menu = FindFirstObjectByType<MainMenu>();
            if (menu != null)
            {
                menu.Shot("main");
                yield return Wait(1f);
                yield return Shot("main-menu");
                for (int tab = 0; tab < MenuUi.Tabs.Length; tab++)
                {
                    menu.Shot("settings", tab);
                    yield return Wait(0.5f);
                    yield return Shot("settings-" + MenuUi.Tabs[tab].Substring(4));
                }
                menu.Shot("play");
                yield return null;
                yield return Shot("loading");
            }
            else SceneManager.LoadScene("Map_Demo");

            // ---- in the game: on foot, once the title has gone
            float waited = 0f;
            while (FindFirstObjectByType<PlayerRig>() == null && waited < 60f) { waited += Time.unscaledDeltaTime; yield return null; }
            yield return Wait(14f);
            yield return Shot("hud-foot");

            News.Post(News.Kind.Money, "PAID", "TIMBER → SAWMILL   +420", 6f);
            News.Post(News.Kind.Job, "JOB", "DIESEL DRUMS → THE VILLAGE", 6f);
            News.Post(News.Kind.Found, "FOUND", "THE QUARRY", 6f);
            GameSave.Flush();
            Subtitle.Say("The bridge is out past the ford. Bring the section from the sawmill.", 8f, "Marta");
            if (PlayerNeeds.Instance != null) PlayerNeeds.Instance.Body.Thirst = 0.22f;
            yield return Wait(0.8f);
            yield return Shot("hud-news");

            // ---- driving
            PlayerRig rig = FindFirstObjectByType<PlayerRig>();
            var all = new System.Collections.Generic.List<NetVehicle>(FindObjectsByType<NetVehicle>(FindObjectsSortMode.None));
            all.Sort((x, y) => string.CompareOrdinal(x.name, y.name));
            NetVehicle truck = all.Find(v => v.Seat(0) != null);
            if (rig != null && truck != null)
            {
                bool gear = UiTheme.ScreenGear;
                UiTheme.ScreenGear = true;
                CrewKeys.Take(truck);
                rig.Teleport(truck.Seat(0).position - truck.transform.right * 1.9f - Vector3.up * 1.2f, truck.transform.eulerAngles.y);
                yield return null;
                rig.Enter(truck, 0);
                yield return Wait(4f);
                yield return Shot("hud-drive");
                UiTheme.ScreenGear = gear;
            }

            // ---- the pause menu
            PauseMenu pause = FindFirstObjectByType<PauseMenu>();
            if (pause != null)
            {
                pause.Shot("open");
                yield return Wait(0.6f);
                yield return Shot("pause");
                pause.Shot("leave");
                yield return Wait(0.4f);
                yield return Shot("pause-leave");
                pause.Shot("close");
                yield return Wait(0.5f);
            }

            // ---- the day's card
            DayResults.Show("DAY ONE  ·  THE VILLAGE IS CUT OFF", new[]
            {
                ("THE VILLAGE HAS ITS BRIDGE", true), ("NO MORE THAN ONE RECOVERY", true), ("NO RECOVERY, INSIDE 11 HOURS", false),
            }, new[] { ("TIME ON THE JOB", "11 H 12 M"), ("RECOVERIES PAID FOR", "1"), ("DRIVERS LOST", "0") }, ("EARNED", "1,840"));
            yield return Wait(3f);
            yield return Shot("day-results");
            DayResults card = FindFirstObjectByType<DayResults>();
            if (card != null) Destroy(card.gameObject);
            yield return Wait(0.5f);

            // ---- passed out
            if (rig != null && rig.Seated) { rig.Leave(); yield return Wait(1f); }
            if (PlayerCondition.Instance != null)
            {
                PlayerCondition.Instance.FaintForTest("out.cold");
                yield return Wait(1f);
                yield return Shot("not-conscious");
                yield return Wait(7f);
                yield return Shot("passed-out");
            }

            // ---- the ending
            DemoEnding.Play();
            yield return Wait(8f);
            yield return Shot("ending");
            yield return Wait(1f);
            Application.Quit();
        }
    }
}
