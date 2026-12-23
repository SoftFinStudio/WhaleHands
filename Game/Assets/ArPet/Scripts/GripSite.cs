// SPDX-License-Identifier: LicenseRef-MITNC-1.0
using UnityEngine;
namespace ArPet {
    internal enum HoldStyle { Free, Ring, Ball, Block, Handle, Side, Base, Mitten, BubbleWand, Dandelion, Gel }

    // Attach a site to a group of solid colliders, in object space. Nothing
    // here runs on Update and these sites don't add any invisible trigger boxes.
    internal sealed class GripSite : MonoBehaviour {
        internal HoldStyle Style;
        internal void Set(HoldStyle style){Style=style;}
    }

    internal struct Pickup {
        internal Toy Toy;
        internal HoldStyle Style;
        internal Vector3 Touch, Point;
        internal float Distance;
        internal bool Wrap;
    }
}
