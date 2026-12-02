using System;
using System.Text;
using UnityEngine;

namespace Breaker.Net
{
    /// <summary>Message kinds. One byte at the front of every packet.</summary>
    public enum NetMsg : byte
    {
        Hello = 1,          // client → host: I am here (reliable)
        Welcome = 2,        // host → client: your spawn point, the seat table (reliable)
        Player = 3,         // both ways, unreliable: where my player is
        Vehicle = 4,        // owner → other, unreliable: one truck's state
        SeatRequest = 5,    // client → host, reliable: I want in / out
        SeatTable = 6,      // host → client, reliable: who sits where
        Bye = 7,
        Voice = 9,          // both ways, unreliable: a piece of speech (channel, count, μ-law bytes)
        Crew = 8,           // host → client, reliable: how many are expected and whether the work has begun
    }

    /// <summary>Little-endian writer over a reusable buffer. No allocations per message.</summary>
    public sealed class NetWriter
    {
        public readonly byte[] Buffer = new byte[1200];
        public int Length;

        public NetWriter Begin(NetMsg kind) { Length = 0; Byte((byte)kind); return this; }
        public NetWriter Byte(byte v) { Buffer[Length++] = v; return this; }
        public NetWriter SByte(int v) { Buffer[Length++] = unchecked((byte)(sbyte)Mathf.Clamp(v, -128, 127)); return this; }
        public NetWriter Bool(bool v) => Byte(v ? (byte)1 : (byte)0);
        public NetWriter UShort(int v) { Buffer[Length++] = (byte)v; Buffer[Length++] = (byte)(v >> 8); return this; }
        public NetWriter Int(int v) { for (int i = 0; i < 4; i++) Buffer[Length++] = (byte)(v >> (8 * i)); return this; }

        public NetWriter Float(float v) => Int(BitConverter.SingleToInt32Bits(v));
        /// <summary>A value in −1..1 in one byte.</summary>
        public NetWriter Unit(float v) => SByte(Mathf.RoundToInt(Mathf.Clamp(v, -1f, 1f) * 127f));
        public NetWriter Vec(Vector3 v) => Float(v.x).Float(v.y).Float(v.z);
        public NetWriter Quat(Quaternion q) => Float(q.x).Float(q.y).Float(q.z).Float(q.w);

        public NetWriter Text(string s)
        {
            byte[] b = Encoding.UTF8.GetBytes(s ?? "");
            int n = Mathf.Min(b.Length, 60);
            Byte((byte)n);
            Array.Copy(b, 0, Buffer, Length, n);
            Length += n;
            return this;
        }
    }

    /// <summary>Reader for one received packet. Reading past the end sets <see cref="Bad"/> instead of throwing.</summary>
    public struct NetReader
    {
        private readonly byte[] _b;
        private readonly int _end;
        private int _p;
        public bool Bad;

        public NetReader(byte[] buffer, int length) { _b = buffer; _end = length; _p = 0; Bad = false; }
        private bool Need(int n) { if (_p + n > _end) { Bad = true; return false; } return true; }
        public byte Byte() => Need(1) ? _b[_p++] : (byte)0;
        public int SByte() => Need(1) ? (sbyte)_b[_p++] : 0;
        public bool Bool() => Byte() != 0;
        public int UShort() { if (!Need(2)) return 0; int v = _b[_p] | (_b[_p + 1] << 8); _p += 2; return v; }
        public int Int() { if (!Need(4)) return 0; int v = _b[_p] | (_b[_p + 1] << 8) | (_b[_p + 2] << 16) | (_b[_p + 3] << 24); _p += 4; return v; }
        public float Float() => BitConverter.Int32BitsToSingle(Int());
        public float Unit() => SByte() / 127f;
        public Vector3 Vec() => new Vector3(Float(), Float(), Float());
        public Quaternion Quat() => new Quaternion(Float(), Float(), Float(), Float());

        public string Text()
        {
            int n = Byte();
            if (!Need(n)) return "";
            string s = Encoding.UTF8.GetString(_b, _p, n);
            _p += n;
            return s;
        }
    }

    /// <summary>
    /// A link to exactly one other player. Peer 0 is the host, peer 1 the guest. Reliable messages arrive once and
    /// in order; unreliable ones may be lost. Implementations: <see cref="UdpTransport"/> (direct, for one PC or a
    /// LAN) and SteamTransport (Steam lobby + Steam's peer-to-peer relay).
    /// </summary>
    public interface INetTransport
    {
        bool IsHost { get; }
        /// <summary>True once the other player is there.</summary>
        bool Connected { get; }
        /// <summary>One line for the menu: what the link is doing.</summary>
        string Status { get; }
        string PeerName { get; }
        void Send(byte[] data, int length, bool reliable);
        /// <summary>Pump the link; <paramref name="onMessage"/> is called for every packet that arrived.</summary>
        void Poll(Action<byte[], int> onMessage);
        void Shutdown();
    }
}
