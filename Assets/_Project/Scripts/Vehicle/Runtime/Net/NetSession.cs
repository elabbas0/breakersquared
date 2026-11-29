using System.Collections.Generic;
using Breaker.Vehicle;
using UnityEngine;

namespace Breaker.Net
{
    /// <summary>
    /// The two-player session: opens the link (Steam or direct), puts each player on a random spawn point, decides
    /// who sits where, and passes player and truck state back and forth. Peer 0 is the host and has the last word
    /// on seats; each truck is simulated authoritatively by whoever drives it (see <see cref="NetVehicle"/>).
    /// Without a link everything works as single player. F1 shows the menu.
    /// </summary>
    [DefaultExecutionOrder(-80)]
    public sealed class NetSession : MonoBehaviour
    {
        public static NetSession Instance { get; private set; }

        public PlayerRig Player;
        public Transform[] SpawnPoints = new Transform[0];
        public NetVehicle[] Vehicles = new NetVehicle[0];
        public int LanPort = 27777;
        [Tooltip("Player and truck updates per second.")]
        public float SendRate = 20f;

        private INetTransport _link;
        private readonly NetWriter _w = new NetWriter();
        private bool _wasConnected, _menu = true, _welcomed;
        private float _sendTimer;
        private string _joinAddress = "127.0.0.1", _note = "";
        private int _mySpawn = -1;

        // the other player
        private Transform _avatar;
        private Vector3 _avatarPos;
        private float _avatarYaw;
        private int _avatarVehicle = -1, _avatarSeat;
        public string PeerName { get; private set; } = "";

        public bool Online => _link != null && _link.Connected;
        public bool IsHost => _link == null || _link.IsHost;
        public int LocalPeer => IsHost ? 0 : 1;

        private void Awake()
        {
            Instance = this;
            if (Vehicles.Length == 0) Vehicles = FindObjectsByType<NetVehicle>(FindObjectsSortMode.None);
            System.Array.Sort(Vehicles, (a, b) => a.Id.CompareTo(b.Id));
            if (Player == null) Player = FindFirstObjectByType<PlayerRig>();
        }

        private void Start()
        {
            _mySpawn = SpawnPoints.Length > 0 ? Random.Range(0, SpawnPoints.Length) : -1;     // alone: anywhere
            PlaceLocalPlayer(_mySpawn);
        }

        private void OnDestroy()
        {
            Leave();
#if BREAKER_STEAM
            SteamTransport.ShutdownSteam();
#endif
            if (Instance == this) Instance = null;
        }

        private void PlaceLocalPlayer(int spawn)
        {
            if (Player == null || spawn < 0 || spawn >= SpawnPoints.Length || SpawnPoints[spawn] == null) return;
            Player.Teleport(SpawnPoints[spawn].position, SpawnPoints[spawn].eulerAngles.y);
        }

        public NetVehicle VehicleById(int id)
        {
            for (int i = 0; i < Vehicles.Length; i++) if (Vehicles[i] != null && Vehicles[i].Id == id) return Vehicles[i];
            return null;
        }

        // ------------------------------------------------------------------------------------------------ seats
        /// <summary>The local player asks to take or leave a seat (0 = driver, 1 = passenger).</summary>
        public void RequestSeat(NetVehicle v, int seat, bool enter)
        {
            if (v == null) return;
            if (!Online || IsHost)
            {
                if (Decide(v, seat, enter, LocalPeer) && Online) SendSeatTable();
            }
            else _link.Send(_w.Begin(NetMsg.SeatRequest).Byte((byte)v.Id).Byte((byte)seat).Bool(enter).Buffer, _w.Length, true);
        }

        /// <summary>Host rule: a seat can be taken if it is empty; one player holds one seat.</summary>
        private bool Decide(NetVehicle v, int seat, bool enter, int peer)
        {
            if (!enter)
            {
                if (v.PeerIn(seat) != peer) return false;
                v.SetSeat(seat, -1);
                return true;
            }
            if (v.PeerIn(seat) >= 0) return false;
            foreach (NetVehicle other in Vehicles)
                for (int s = 0; s < 2; s++)
                    if (other != null && other.PeerIn(s) == peer) other.SetSeat(s, -1);
            v.SetSeat(seat, peer);
            return true;
        }

        private void SendSeatTable()
        {
            _w.Begin(NetMsg.SeatTable).Byte((byte)Vehicles.Length);
            foreach (NetVehicle v in Vehicles) _w.Byte((byte)v.Id).SByte(v.DriverPeer).SByte(v.PassengerPeer);
            _link.Send(_w.Buffer, _w.Length, true);
        }

        // ------------------------------------------------------------------------------------------------ link
        private void Open(INetTransport link)
        {
            Leave();
            _link = link;
            _welcomed = false;
            _note = "";
        }

        public void Leave()
        {
            if (_link == null) return;
            if (_link.Connected) _link.Send(_w.Begin(NetMsg.Bye).Buffer, _w.Length, true);
            bool wasGuest = !_link.IsHost;
            _link.Shutdown();
            _link = null;
            PeerLeft(wasGuest);
        }

        /// <summary>The other player has gone: empty their seats. A guest left alone becomes its own host.</summary>
        private void PeerLeft(bool wasGuest)
        {
            foreach (NetVehicle v in Vehicles)
            {
                if (v == null) continue;
                for (int s = 0; s < 2; s++)
                {
                    int p = v.PeerIn(s);
                    if (wasGuest) v.SetSeat(s, p == 1 ? 0 : -1);       // my seats become peer 0's; the host's empty
                    else if (p == 1) v.SetSeat(s, -1);
                }
            }
            if (_avatar != null) _avatar.gameObject.SetActive(false);
            _wasConnected = false;
            PeerName = "";
        }

        private void Update()
        {
            if (UnityEngine.InputSystem.Keyboard.current != null && UnityEngine.InputSystem.Keyboard.current.f1Key.wasPressedThisFrame) _menu = !_menu;
#if BREAKER_STEAM
            if (_link == null) SteamTransport.PumpIdle();
            if (SteamTransport.PendingInviteLobby != 0)                 // accepted an invite in Steam
            {
                ulong lobby = SteamTransport.PendingInviteLobby;
                SteamTransport.PendingInviteLobby = 0;
                if (SteamTransport.EnsureSteam(out _note)) Open(SteamTransport.Join(lobby));
            }
#endif
            if (_link == null) return;
            _link.Poll(OnMessage);
            if (_link == null) return;                                  // a Bye arrived
            bool connected = _link.Connected;
            if (connected && !_wasConnected)
            {
                PeerName = _link.PeerName;
                if (!IsHost) _link.Send(_w.Begin(NetMsg.Hello).Text(LocalName()).Buffer, _w.Length, true);
            }
            if (!connected && _wasConnected)
            {
                bool wasGuest = !_link.IsHost;
                _note = _link.Status;
                _link.Shutdown();
                _link = null;
                PeerLeft(wasGuest);
                return;
            }
            _wasConnected = connected;
            if (!connected) return;

            _sendTimer += Time.unscaledDeltaTime;
            if (_sendTimer < 1f / Mathf.Max(1f, SendRate)) return;
            _sendTimer = 0f;
            if (Player != null)
            {
                NetVehicle mine = Player.Current;
                _w.Begin(NetMsg.Player).Vec(Player.transform.position).Float(Player.Yaw).SByte(mine != null ? mine.Id : -1).Byte((byte)Player.CurrentSeat);
                _link.Send(_w.Buffer, _w.Length, false);
            }
            foreach (NetVehicle v in Vehicles)
            {
                if (v == null || !v.LocallyOwned || v.Vehicle == null || v.Vehicle.Sim == null || v.Vehicle.Body == null) continue;
                _w.Begin(NetMsg.Vehicle);
                v.Write(_w);
                _link.Send(_w.Buffer, _w.Length, false);
            }
        }

        private static string LocalName()
        {
#if BREAKER_STEAM
            string n = SteamTransport.LocalName;
            if (!string.IsNullOrEmpty(n)) return n;
#endif
            return System.Environment.UserName;
        }

        private void OnMessage(byte[] data, int length)
        {
            var r = new NetReader(data, length);
            switch ((NetMsg)r.Byte())
            {
                case NetMsg.Hello:
                    if (!IsHost) break;
                    PeerName = r.Text();
                    // Put the guest somewhere else than the host, and tell them who sits where.
                    int spawn = SpawnPoints.Length > 1 ? (_mySpawn + Random.Range(1, SpawnPoints.Length)) % SpawnPoints.Length : 0;
                    _link.Send(_w.Begin(NetMsg.Welcome).Byte((byte)spawn).Text(LocalName()).Buffer, _w.Length, true);
                    SendSeatTable();
                    break;
                case NetMsg.Welcome:
                    if (IsHost || _welcomed) break;
                    _welcomed = true;
                    _mySpawn = r.Byte();
                    PeerName = r.Text();
                    foreach (NetVehicle v in Vehicles) { v.DriverPeer = -1; v.PassengerPeer = -1; }      // the host's table follows
                    PlaceLocalPlayer(_mySpawn);
                    break;
                case NetMsg.SeatRequest:
                    if (!IsHost) break;
                    NetVehicle rv = VehicleById(r.Byte());
                    int seat = r.Byte() == 0 ? 0 : 1;
                    bool enter = r.Bool();
                    if (rv != null && !r.Bad) Decide(rv, seat, enter, 1);
                    SendSeatTable();                                   // also the answer to a refused request
                    break;
                case NetMsg.SeatTable:
                    if (IsHost) break;
                    for (int n = r.Byte(); n > 0 && !r.Bad; n--)
                    {
                        NetVehicle tv = VehicleById(r.Byte());
                        int d = Mathf.Clamp(r.SByte(), -1, 1), p = Mathf.Clamp(r.SByte(), -1, 1);
                        if (tv != null && !r.Bad) { tv.DriverPeer = d; tv.PassengerPeer = p; }
                    }
                    break;
                case NetMsg.Vehicle:
                    NetVehicle sv = VehicleById(r.Byte());
                    if (sv != null) sv.Read(ref r);
                    break;
                case NetMsg.Player:
                    _avatarPos = r.Vec();
                    _avatarYaw = r.Float();
                    _avatarVehicle = r.SByte();
                    _avatarSeat = r.Byte() == 0 ? 0 : 1;
                    if (r.Bad) break;
                    if (_avatar == null) MakeAvatar();
                    _avatar.gameObject.SetActive(true);
                    break;
                case NetMsg.Bye:
                    bool wasGuest = !_link.IsHost;
                    _note = PeerName + " left";
                    _link.Shutdown();
                    _link = null;
                    PeerLeft(wasGuest);
                    break;
            }
        }

        // ------------------------------------------------------------------------------------------------ the other player
        private void MakeAvatar()
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            go.name = "OtherPlayer";
            Destroy(go.GetComponent<Collider>());
            go.transform.localScale = new Vector3(0.5f, 0.9f, 0.5f);
            var head = GameObject.CreatePrimitive(PrimitiveType.Cube);          // a visor, so you can see which way they face
            Destroy(head.GetComponent<Collider>());
            head.transform.SetParent(go.transform, false);
            head.transform.localPosition = new Vector3(0f, 0.72f, 0.42f);
            head.transform.localScale = new Vector3(0.7f, 0.16f, 0.3f);
            _avatar = go.transform;
        }

        private void LateUpdate()
        {
            if (_avatar == null || !_avatar.gameObject.activeSelf) return;
            NetVehicle v = _avatarVehicle >= 0 ? VehicleById(_avatarVehicle) : null;
            Transform seat = v != null ? v.Seat(_avatarSeat) : null;
            if (seat != null)
            {
                // Seated: the avatar rides at the seat (the seat marks the eyes, so the body hangs below it).
                _avatar.SetPositionAndRotation(seat.position - seat.up * 0.55f, seat.rotation);
                return;
            }
            float k = 1f - Mathf.Exp(-Time.deltaTime * 12f);
            _avatar.position = Vector3.Lerp(_avatar.position, _avatarPos + Vector3.up * 0.9f, k);
            _avatar.rotation = Quaternion.Slerp(_avatar.rotation, Quaternion.Euler(0f, _avatarYaw, 0f), k);
        }

        // ------------------------------------------------------------------------------------------------ menu
        private void OnGUI()
        {
            if (!_menu) return;
            const float w = 300f;
            GUILayout.BeginArea(new Rect(16f, 16f, w, 330f), GUI.skin.box);
            GUILayout.Label("<b>Two players</b>   (F1 hides this)", new GUIStyle(GUI.skin.label) { richText = true });
            string status = _link != null ? _link.Status : Online ? "" : "Single player";
            GUILayout.Label(status + (string.IsNullOrEmpty(_note) ? "" : "\n" + _note));
            if (_link == null)
            {
#if BREAKER_STEAM
                if (GUILayout.Button("Host with Steam"))
                {
                    if (SteamTransport.EnsureSteam(out _note)) Open(SteamTransport.Host());
                }
                GUILayout.Label("To join over Steam: accept your friend's invite.");
#else
                GUILayout.Label("Steam is not built in (Steamworks.NET package missing).");
#endif
                GUILayout.Space(6f);
                if (GUILayout.Button("Host directly (LAN / same PC)"))
                {
                    try { Open(UdpTransport.Host(LanPort)); } catch (System.Exception e) { _note = e.Message; }
                }
                GUILayout.BeginHorizontal();
                _joinAddress = GUILayout.TextField(_joinAddress, GUILayout.Width(170f));
                if (GUILayout.Button("Join directly"))
                {
                    try { Open(UdpTransport.Join(_joinAddress.Trim(), LanPort)); } catch (System.Exception e) { _note = e.Message; }
                }
                GUILayout.EndHorizontal();
            }
            else
            {
#if BREAKER_STEAM
                if (_link is SteamTransport steam && steam.IsHost && steam.HasLobby && !steam.Connected && GUILayout.Button("Invite a friend")) steam.Invite();
#endif
                if (Online) GUILayout.Label("You are " + (IsHost ? "the host" : "the guest") + (string.IsNullOrEmpty(PeerName) ? "" : ", with " + PeerName));
                if (GUILayout.Button("Leave")) Leave();
            }
            GUILayout.Space(6f);
            foreach (NetVehicle v in Vehicles)
            {
                if (v == null) continue;
                string who(int p) => p < 0 ? "empty" : p == LocalPeer ? "you" : string.IsNullOrEmpty(PeerName) ? "other player" : PeerName;
                GUILayout.Label($"{v.DisplayName}: driver {who(v.DriverPeer)}, passenger {who(v.PassengerPeer)}");
            }
            GUILayout.EndArea();
        }
    }
}
