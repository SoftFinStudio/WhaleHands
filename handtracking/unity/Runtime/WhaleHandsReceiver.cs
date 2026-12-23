// SPDX-License-Identifier: LicenseRef-MITNC-1.0
using System;
using System.Net;
using System.Net.Sockets;
using System.Text;
using UnityEngine;

namespace WhaleHands
{
    /// <summary>Loopback-only v1 UDP receiver. All events run on Unity's main thread.</summary>
    [DefaultExecutionOrder(-100)]
    [DisallowMultipleComponent]
    public sealed class WhaleHandsReceiver : MonoBehaviour
    {
        [Range(1, 65535)] public int port = 19761;
        [Range(.05f, 1f)] public float timeout = .25f;

        public TrackedHand Left { get; } = new TrackedHand();
        public TrackedHand Right { get; } = new TrackedHand();
        public bool Listening => socket != null;
        public bool Connected { get; private set; }
        public long Sequence { get; private set; } = -1;
        public double SampleTime { get; private set; }
        public int Rejected { get; private set; }

        /// <summary>Fired for each accepted packet, including frames with zero hands.</summary>
        public event Action FrameReceived;
        /// <summary>Fired before a new stream replaces an active one, or on loss of input.</summary>
        public event Action StreamLost;

        const int MaxBytes = 16384;
        readonly byte[] bytes = new byte[MaxBytes + 1];
        readonly UTF8Encoding utf8 = new UTF8Encoding(false, true);
        Socket socket;
        int sourcePort;
        double lastFrame;

        void OnEnable()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            Debug.LogError("WhaleHands requires desktop UDP sockets.", this);
            enabled = false;
#else
            try
            {
                socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
                socket.Blocking = false;
                socket.ExclusiveAddressUse = true;
                socket.Bind(new IPEndPoint(IPAddress.Loopback, Mathf.Clamp(port, 1, 65535)));
            }
            catch (SocketException error)
            {
                Debug.LogError($"WhaleHands cannot bind 127.0.0.1:{port} ({error.SocketErrorCode}).", this);
                enabled = false;
            }
#endif
        }

        void OnDisable()
        {
            socket?.Dispose();
            socket = null;
            Disconnect();
        }

        void Disconnect()
        {
            if (!Connected) return;
            Connected = false;
            Sequence = -1;
            SampleTime = 0;
            Left.Assign(null);
            Right.Assign(null);
            StreamLost?.Invoke();
        }

        void Update()
        {
            var now = Time.realtimeSinceStartupAsDouble;
            if (Connected && now - lastFrame >= Mathf.Max(.05f, timeout)) Disconnect();
            // Do not block a game frame, even if the sender is faster than the display.
            for (int packet = 0; packet < 32 && socket != null; packet++)
            {
                EndPoint from = new IPEndPoint(IPAddress.Loopback, 0);
                int n;
                try
                {
                    if (!socket.Poll(0, SelectMode.SelectRead)) break;
                    n = socket.ReceiveFrom(bytes, ref from);
                }
                catch (SocketException error)
                {
                    if (error.SocketErrorCode == SocketError.MessageSize) { Rejected++; continue; }
                    if (error.SocketErrorCode != SocketError.WouldBlock)
                    {
                        Debug.LogWarning($"WhaleHands receive error ({error.SocketErrorCode}).", this);
                        enabled = false;
                    }
                    break;
                }
                var source = (IPEndPoint)from;
                if (n < 2 || n > MaxBytes || !IPAddress.IsLoopback(source.Address) ||
                    !AcceptPacket(n, source.Port, now)) Rejected++;
            }
        }

        bool AcceptPacket(int n, int sender, double now)
        {
            PosePacket packet;
            try { packet = JsonUtility.FromJson<PosePacket>(utf8.GetString(bytes, 0, n)); }
            catch (ArgumentException) { return false; }
            if (packet == null || !packet.Unpack(out var left, out var right)) return false;
            // A restarted sender can retain its port. Require both counters to
            // rewind to the beginning, not just one packet arriving out of order.
            if (Connected && (sourcePort != sender ||
                packet.seq <= 1 && Sequence > 1 && packet.t < .2 && SampleTime - packet.t > .25))
                Disconnect();
            if (!Listening || packet.seq <= Sequence || packet.t < SampleTime) return false;

            Left.Assign(left);
            Right.Assign(right);
            sourcePort = sender;
            lastFrame = now;
            SampleTime = packet.t;
            Sequence = packet.seq;
            Connected = true;
            FrameReceived?.Invoke();
            return true;
        }
    }
}
