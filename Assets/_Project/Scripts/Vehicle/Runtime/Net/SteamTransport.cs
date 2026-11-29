#if BREAKER_STEAM
using System;
using System.Runtime.InteropServices;
using Steamworks;
using UnityEngine;

namespace Breaker.Net
{
    /// <summary>
    /// Two players over Steam: a friends-only lobby of two to find each other, then Steam's networking messages to
    /// talk (peer-to-peer where it can, Steam's relays where it cannot; no ports to open, no addresses to type).
    /// Host: <see cref="Host"/> then <see cref="Invite"/>. Guest: accept the invite in Steam; the game joins by itself.
    /// Needs the Steam client running and a <c>steam_appid.txt</c> beside the executable (480 = Valve's test app).
    /// </summary>
    public sealed class SteamTransport : INetTransport
    {
        private static bool _steamUp;
        private static Callback<GameLobbyJoinRequested_t> _joinRequested;
        /// <summary>Set when the player accepts an invite; the session picks it up and joins.</summary>
        public static ulong PendingInviteLobby;

        private CSteamID _lobby, _peerId;
        private SteamNetworkingIdentity _peer;
        private readonly CallResult<LobbyCreated_t> _created;
        private readonly CallResult<LobbyEnter_t> _entered;
        private readonly Callback<LobbyChatUpdate_t> _chat;
        private readonly Callback<SteamNetworkingMessagesSessionRequest_t> _sessionRequest;
        private readonly Callback<SteamNetworkingMessagesSessionFailed_t> _sessionFailed;
        private readonly IntPtr[] _inbox = new IntPtr[32];
        private byte[] _scratch = new byte[2048];

        public bool IsHost { get; }
        public bool Connected { get; private set; }
        public string Status { get; private set; }
        public string PeerName { get; private set; } = "";
        public bool HasLobby => _lobby.IsValid();

        /// <summary>Start Steam once. False (with the reason in <paramref name="why"/>) if Steam is not running.</summary>
        public static bool EnsureSteam(out string why)
        {
            why = "";
            if (_steamUp) return true;
            try
            {
                if (!SteamAPI.Init()) { why = "Steam is not running, or steam_appid.txt is missing"; return false; }
            }
            catch (DllNotFoundException) { why = "steam_api library not found"; return false; }
            _steamUp = true;
            _joinRequested = Callback<GameLobbyJoinRequested_t>.Create(r => PendingInviteLobby = r.m_steamIDLobby.m_SteamID);
            string[] args = Environment.GetCommandLineArgs();           // launched from an invite while the game was closed
            for (int i = 0; i + 1 < args.Length; i++)
                if (args[i] == "+connect_lobby" && ulong.TryParse(args[i + 1], out ulong id)) PendingInviteLobby = id;
            return true;
        }

        public static void PumpIdle() { if (_steamUp) SteamAPI.RunCallbacks(); }
        public static void ShutdownSteam() { if (_steamUp) { SteamAPI.Shutdown(); _steamUp = false; } }
        public static string LocalName => _steamUp ? SteamFriends.GetPersonaName() : "";

        public static SteamTransport Host()
        {
            var t = new SteamTransport(true) { Status = "Creating a Steam lobby" };
            t._created.Set(SteamMatchmaking.CreateLobby(ELobbyType.k_ELobbyTypeFriendsOnly, 2));
            return t;
        }

        public static SteamTransport Join(ulong lobbyId)
        {
            var t = new SteamTransport(false) { Status = "Joining the lobby" };
            t._entered.Set(SteamMatchmaking.JoinLobby(new CSteamID(lobbyId)));
            return t;
        }

        private SteamTransport(bool host)
        {
            IsHost = host;
            _created = CallResult<LobbyCreated_t>.Create(OnCreated);
            _entered = CallResult<LobbyEnter_t>.Create(OnEntered);
            _chat = Callback<LobbyChatUpdate_t>.Create(OnChat);
            _sessionRequest = Callback<SteamNetworkingMessagesSessionRequest_t>.Create(r =>
            {
                SteamNetworkingIdentity who = r.m_identityRemote;
                // Only the other member of our lobby may talk to us.
                if (_lobby.IsValid() && InLobby(who.GetSteamID())) SteamNetworkingMessages.AcceptSessionWithUser(ref who);
            });
            _sessionFailed = Callback<SteamNetworkingMessagesSessionFailed_t>.Create(f => { if (Connected) { Connected = false; Status = "Lost the connection to " + PeerName; } });
        }

        private bool InLobby(CSteamID who)
        {
            int n = SteamMatchmaking.GetNumLobbyMembers(_lobby);
            for (int i = 0; i < n; i++) if (SteamMatchmaking.GetLobbyMemberByIndex(_lobby, i) == who) return true;
            return false;
        }

        private void OnCreated(LobbyCreated_t r, bool ioFailure)
        {
            if (ioFailure || r.m_eResult != EResult.k_EResultOK) { Status = "Steam could not create a lobby (" + r.m_eResult + ")"; return; }
            _lobby = new CSteamID(r.m_ulSteamIDLobby);
            Status = "Lobby open: invite a friend";
        }

        private void OnEntered(LobbyEnter_t r, bool ioFailure)
        {
            if (ioFailure || r.m_EChatRoomEnterResponse != (uint)EChatRoomEnterResponse.k_EChatRoomEnterResponseSuccess) { Status = "Could not join the lobby"; return; }
            _lobby = new CSteamID(r.m_ulSteamIDLobby);
            SetPeer(SteamMatchmaking.GetLobbyOwner(_lobby));
        }

        private void OnChat(LobbyChatUpdate_t u)
        {
            if (u.m_ulSteamIDLobby != _lobby.m_SteamID) return;
            var who = new CSteamID(u.m_ulSteamIDUserChanged);
            if (who == SteamUser.GetSteamID()) return;
            bool entered = (u.m_rgfChatMemberStateChange & (uint)EChatMemberStateChange.k_EChatMemberStateChangeEntered) != 0;
            if (entered && IsHost && !Connected) SetPeer(who);
            else if (!entered && who == _peerId) { Connected = false; Status = PeerName + " left"; }
        }

        private void SetPeer(CSteamID who)
        {
            _peerId = who;
            _peer = new SteamNetworkingIdentity();
            _peer.SetSteamID(who);
            PeerName = SteamFriends.GetFriendPersonaName(who);
            Connected = true;
            Status = "Playing with " + PeerName;
        }

        public void Invite()
        {
            if (_lobby.IsValid()) SteamFriends.ActivateGameOverlayInviteDialog(_lobby);
        }

        public void Send(byte[] data, int length, bool reliable)
        {
            if (!Connected) return;
            GCHandle pin = GCHandle.Alloc(data, GCHandleType.Pinned);
            try
            {
                int flags = (reliable ? Constants.k_nSteamNetworkingSend_Reliable : Constants.k_nSteamNetworkingSend_UnreliableNoDelay) | Constants.k_nSteamNetworkingSend_AutoRestartBrokenSession;
                SteamNetworkingMessages.SendMessageToUser(ref _peer, pin.AddrOfPinnedObject(), (uint)length, flags, 0);
            }
            finally { pin.Free(); }
        }

        public void Poll(Action<byte[], int> onMessage)
        {
            SteamAPI.RunCallbacks();
            int n;
            while ((n = SteamNetworkingMessages.ReceiveMessagesOnChannel(0, _inbox, _inbox.Length)) > 0)
            {
                for (int i = 0; i < n; i++)
                {
                    SteamNetworkingMessage_t m = SteamNetworkingMessage_t.FromIntPtr(_inbox[i]);
                    bool ours = Connected && m.m_identityPeer.GetSteamID() == _peerId;
                    if (ours && m.m_cbSize > 0)
                    {
                        if (m.m_cbSize > _scratch.Length) _scratch = new byte[m.m_cbSize];
                        Marshal.Copy(m.m_pData, _scratch, 0, m.m_cbSize);
                        onMessage(_scratch, m.m_cbSize);
                    }
                    SteamNetworkingMessage_t.Release(_inbox[i]);
                }
            }
        }

        public void Shutdown()
        {
            if (Connected) SteamNetworkingMessages.CloseSessionWithUser(ref _peer);
            if (_lobby.IsValid()) SteamMatchmaking.LeaveLobby(_lobby);
            Connected = false;
            _chat.Dispose(); _sessionRequest.Dispose(); _sessionFailed.Dispose(); _created.Dispose(); _entered.Dispose();
        }
    }
}
#endif
