// SPDX-License-Identifier: LicenseRef-MITNC-1.0
using UnityEngine;
using static ArPet.DeskArt;

namespace ArPet {
    internal static class WandGrip {
        internal static readonly Vector3 Socket=V(-33,0,0);
        // Capture once at pickup. Local X points along the handle, local Y
        // is the blowing direction through the film, away from the player.
        internal static Quaternion AtPickup(Transform view,bool left){
            const float lift=20*Mathf.Deg2Rad;
            Vector3 shaft=view.right*((left?1:-1)*Mathf.Cos(lift))+view.up*Mathf.Sin(lift);
            return Quaternion.LookRotation(Vector3.Cross(shaft,view.forward),view.forward);
        }

        // A tilted loop can skim the solution without laying the shaft flat.
        // Use the low point of the circular wire, never rotate it to fit.
        internal static bool TouchesWater(Transform loop,Vector3 surface){
            Vector3 edge=Vector3.ProjectOnPlane(Vector3.down,loop.up);
            Vector3 d=loop.position-surface;
            if(edge.sqrMagnitude>.00001f)d+=.018f*edge.normalized;
            return d.x*d.x+d.z*d.z<.061f*.061f&&d.y<=.004f&&d.y>=-.039f;
        }
    }
}
