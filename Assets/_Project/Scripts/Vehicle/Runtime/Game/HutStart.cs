using UnityEngine;
using UnityEngine.SceneManagement;

namespace Breaker.Vehicle
{
    /// <summary>
    /// How a day starts: sitting on the bench at one's place in the hut, a mug of tea in the hand, free to look
    /// round. The mug comes up for a sip now and then. A walk key stands up. See
    /// <c>design/ux/morning-at-the-table.md</c>.
    /// <para>Made at run time when a map with a hut loads. The seat is the bench in front of where the player was
    /// put down (the map builder stands everyone 1.25 m back from the table's middle, facing it; the bench is at 0.74 m).</para>
    /// </summary>
    public sealed class HutStart : MonoBehaviour
    {
        /// <summary>From the standing place to the middle of the bench, and how high the eyes are above the floor when sitting on it.</summary>
        private const float ToBench = 0.51f, SeatedEyes = 1.20f;

        private PlayerRig _rig;
        private Transform _seat;
        private float _wait = 0.2f, _nextSip = 4f;
        private bool _sat, _cup;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            Make();
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode) => Make();

        private static void Make()
        {
            if (FindFirstObjectByType<HutStart>() != null) return;
            if (FindFirstObjectByType<HutComforts>() == null || FindFirstObjectByType<PlayerRig>() == null) return;
            new GameObject("Morning in the hut").AddComponent<HutStart>();
        }

        private void Update()
        {
            if (_rig == null) _rig = FindFirstObjectByType<PlayerRig>();
            if (_rig == null) return;
            if (!_sat)
            {
                // A moment after the map is up, so that everyone has been put at their place.
                _wait -= Time.deltaTime;
                if (_wait > 0f) return;
                _sat = true;
                HutComforts hut = FindFirstObjectByType<HutComforts>();
                Vector3 stand = _rig.transform.position;
                if (hut == null || _rig.Seated || (stand - hut.transform.position).sqrMagnitude > 5f * 5f) { Destroy(gameObject); return; }
                Quaternion facing = Quaternion.Euler(0f, _rig.transform.eulerAngles.y, 0f);
                _seat = new GameObject("Seat").transform;
                _seat.SetParent(transform, false);
                Vector3 floor = new Vector3(stand.x, hut.transform.position.y + 0.01f, stand.z);
                _seat.SetPositionAndRotation(floor + facing * Vector3.forward * ToBench + Vector3.up * SeatedEyes, facing);
                _rig.SitDown(_seat, SeatedEyes, stand);
                HeldCup.Ensure().Hold(true);
                _cup = true;
                return;
            }
            if (!_rig.Perched)
            {
                // Up from the table: the mug stays there, and this has done its work.
                if (_cup && HeldCup.Instance != null) HeldCup.Instance.Hold(false);
                Destroy(gameObject);
                return;
            }
            _nextSip -= Time.deltaTime;
            if (_nextSip <= 0f && !_rig.Rising && HeldCup.Instance != null && HeldCup.Instance.InHand && !HeldCup.Instance.Sipping)
            {
                _nextSip = Random.Range(9f, 16f);
                HeldCup.Instance.Sip();
            }
        }
    }
}
