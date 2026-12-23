// SPDX-License-Identifier: LicenseRef-MITNC-1.0
using System;
using UnityEngine;

namespace WhaleHands
{
    /// <summary>A live view of one hand. Coordinates are in desk-space metres.</summary>
    public sealed class TrackedHand
    {
        public const int JointCount = 21;
        public const int Wrist = 0, ThumbTip = 4, IndexTip = 8;
        readonly Vector3[] joints = new Vector3[JointCount];

        public bool Present { get; private set; }
        public bool Coasting { get; private set; }
        public bool Pinching { get; private set; }
        public float Score { get; private set; }
        public bool CanInteract => Present && !Coasting && Score > 0;
        public Vector3 this[int joint] => joints[joint];
        public Vector3 PinchPoint => (joints[ThumbTip] + joints[IndexTip]) * .5f;

        internal void Assign(HandPacket hand)
        {
            Present = hand != null;
            if (!Present)
            {
                Coasting = Pinching = false;
                Score = 0;
                Array.Clear(joints, 0, joints.Length);
                return;
            }
            Score = hand.score;
            Coasting = hand.coast;
            Pinching = CanInteract && hand.pinch;
            var v = hand.joints;
            for (int i = 0, j = 0; i < JointCount; i++, j += 3)
                joints[i] = new Vector3(v[j], v[j + 1], v[j + 2]);
        }
    }

    // Restrict the wire model to named fields, primitive arrays and up to two hands.
    [Serializable]
    internal sealed class HandPacket
    {
        public string side;
        public bool coast, pinch;
        public float score;
        public float[] joints;

        public bool Valid()
        {
            if (!(score >= 0 && score <= 1) || joints == null || joints.Length != 63)
                return false;
            foreach (var value in joints)
                if (!(value >= -10 && value <= 10)) return false;
            return true;
        }
    }

    [Serializable]
    internal sealed class PosePacket
    {
        public int v;
        public long seq;
        public double t;
        public HandPacket[] hands;

        public bool Unpack(out HandPacket left, out HandPacket right)
        {
            left = right = null;
            if (v != 1 || seq < 0 || !(t >= 0) || double.IsInfinity(t) ||
                hands == null || hands.Length > 2) return false;
            foreach (var hand in hands)
            {
                if (hand == null || !hand.Valid()) return false;
                if (hand.side == "Left" && left == null) left = hand;
                else if (hand.side == "Right" && right == null) right = hand;
                else return false;
            }
            return true;
        }
    }
}
