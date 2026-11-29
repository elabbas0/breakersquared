using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using UnityEngine;

namespace Breaker.Net
{
    /// <summary>
    /// Direct UDP between two machines (or two copies of the game on one). No Steam needed: this is the transport
    /// for testing on one PC, where Steam cannot run two accounts, and for a LAN. Host listens on a port; the guest
    /// sends to the host's address. Reliable messages carry a sequence number and are re-sent until acknowledged.
    /// </summary>
    public sealed class UdpTransport : INetTransport
    {
        private const byte KHello = 0xA1, KWelcome = 0xA2, KUnreliable = 0xA3, KReliable = 0xA4, KAck = 0xA5;

        private readonly UdpClient _socket;
        private IPEndPoint _peer;
        private readonly byte[] _out = new byte[1300];
        private float _lastHeard, _lastHello;
        private ushort _nextSend = 1, _nextDeliver = 1;
        private readonly List<(ushort seq, byte[] data, float sent)> _pending = new List<(ushort, byte[], float)>();
        private readonly Dictionary<ushort, byte[]> _early = new Dictionary<ushort, byte[]>();

        public bool IsHost { get; }
        public bool Connected { get; private set; }
        public string Status { get; private set; }
        public string PeerName => _peer != null ? _peer.Address.ToString() : "";

        public static UdpTransport Host(int port)
        {
            return new UdpTransport(new UdpClient(port), null, true) { Status = $"Hosting on port {port}: waiting for the other player" };
        }

        public static UdpTransport Join(string address, int port)
        {
            IPAddress ip = IPAddress.TryParse(address, out IPAddress parsed) ? parsed : Dns.GetHostAddresses(address)[0];
            return new UdpTransport(new UdpClient(0), new IPEndPoint(ip, port), false) { Status = $"Calling {address}:{port}" };
        }

        private UdpTransport(UdpClient socket, IPEndPoint peer, bool host)
        {
            _socket = socket;
            _socket.Client.Blocking = false;
            _peer = peer;
            IsHost = host;
            _lastHeard = Time.unscaledTime;
        }

        private void Raw(byte kind, ushort seq, byte[] data, int length)
        {
            if (_peer == null) return;
            _out[0] = kind; _out[1] = (byte)seq; _out[2] = (byte)(seq >> 8);
            if (length > 0) Array.Copy(data, 0, _out, 3, length);
            try { _socket.Send(_out, 3 + length, _peer); } catch (SocketException) { }
        }

        public void Send(byte[] data, int length, bool reliable)
        {
            if (!Connected) return;
            if (!reliable) { Raw(KUnreliable, 0, data, length); return; }
            var copy = new byte[length];
            Array.Copy(data, copy, length);
            ushort seq = _nextSend++;
            if (_nextSend == 0) _nextSend = 1;
            _pending.Add((seq, copy, Time.unscaledTime));
            Raw(KReliable, seq, copy, length);
        }

        public void Poll(Action<byte[], int> onMessage)
        {
            float now = Time.unscaledTime;
            if (!IsHost && !Connected && now - _lastHello > 0.4f) { Raw(KHello, 0, null, 0); _lastHello = now; }

            while (_socket.Available > 0)
            {
                IPEndPoint from = null;
                byte[] p;
                try { p = _socket.Receive(ref from); } catch (SocketException) { break; }
                if (p.Length < 3) continue;
                if (_peer != null && Connected && !from.Equals(_peer)) continue;     // a third machine: not our game
                ushort seq = (ushort)(p[1] | (p[2] << 8));
                _lastHeard = now;
                switch (p[0])
                {
                    case KHello:
                        if (!IsHost) break;
                        _peer = from;
                        Raw(KWelcome, 0, null, 0);
                        if (!Connected) { Connected = true; Status = "Connected to " + from.Address; }
                        break;
                    case KWelcome:
                        if (IsHost || Connected) break;
                        Connected = true;
                        Status = "Connected to " + _peer.Address;
                        break;
                    case KUnreliable:
                        if (Connected) onMessage(Slice(p), p.Length - 3);
                        break;
                    case KAck:
                        _pending.RemoveAll(m => m.seq == seq);
                        break;
                    case KReliable:
                        Raw(KAck, seq, null, 0);
                        if (seq == _nextDeliver) { Deliver(Slice(p), onMessage); }
                        else if ((ushort)(seq - _nextDeliver) < 512 && !_early.ContainsKey(seq)) _early[seq] = Slice(p);   // arrived ahead of an earlier one
                        break;
                }
            }

            for (int i = 0; i < _pending.Count; i++)                       // say it again until it is heard
            {
                if (now - _pending[i].sent < 0.12f) continue;
                Raw(KReliable, _pending[i].seq, _pending[i].data, _pending[i].data.Length);
                _pending[i] = (_pending[i].seq, _pending[i].data, now);
            }
            if (Connected && now - _lastHeard > 8f) { Connected = false; Status = "The other player stopped answering"; }
        }

        private void Deliver(byte[] data, Action<byte[], int> onMessage)
        {
            onMessage(data, data.Length);
            _nextDeliver++;
            if (_nextDeliver == 0) _nextDeliver = 1;
            while (_early.TryGetValue(_nextDeliver, out byte[] next))
            {
                _early.Remove(_nextDeliver);
                onMessage(next, next.Length);
                _nextDeliver++;
                if (_nextDeliver == 0) _nextDeliver = 1;
            }
        }

        private static byte[] Slice(byte[] p)
        {
            var d = new byte[p.Length - 3];
            Array.Copy(p, 3, d, 0, d.Length);
            return d;
        }

        public void Shutdown()
        {
            Connected = false;
            try { _socket.Close(); } catch (SocketException) { }
        }
    }
}
