// SPDX-License-Identifier: LicenseRef-MITNC-1.0
using UnityEngine;

namespace ArPet.Whale {
 public sealed partial class WhaleStudy {
    // A point mass on a fixed length link, in the translating frame of the
    // pickup point. Its direction and tangential speed live in world space:
    // rotating the camera or turning the character never pumps the swing.
    struct HeldSwing {
        Vector3 pivot,filteredSpeed,tangent;
        public Vector3 Down {get; private set;}
        float length,drag;
        const float MaxAngle=43f*Mathf.Deg2Rad;

        public void Rebase(Vector3 point){
            // New tracking origin after an occlusion. Preserve the old arc
            // without treating the gap between measurements as a tug.
            pivot=point;
            filteredSpeed=Vector3.zero;
        }
        public void Reset(Vector3 point,float gripHeight){
            Rebase(point);
            tangent=Vector3.zero;
            Down=Vector3.down;
            // Effective physical pendulum length includes spread of mass
            // around the centre of the head, not just the short torso.
            length=Mathf.Clamp(.052f+.47f*gripHeight,.076f,.126f);
            drag=.46f*Mathf.Sqrt(Gravity/length);
        }
        public Quaternion Step(Vector3 point,float dt,float air){
            if(dt<=0)return Quaternion.FromToRotation(Vector3.down,Down);
            var measured=Vector3.ClampMagnitude((point-pivot)/dt,1.18f);
            pivot=point;
            // Reject high frequency tracker noise only in the inertial input.
            // Delta velocity is the impulse. Steady travel exerts no force.
            var impulse=(measured-filteredSpeed)*(1-Mathf.Exp(-dt*32f));
            filteredSpeed+=impulse;
            impulse.y*=.34f;
            if(air<=0){
                Down=Vector3.down;tangent=Vector3.zero;
                return Quaternion.identity;
            }
            int count=Mathf.Max(1,Mathf.CeilToInt(dt*180));
            float h=dt/count;
            var drive=Vector3.down*(Gravity*h)-impulse*(air/count);
            float attenuation=Mathf.Exp(-h*(drag+12*(1-air)));
            var down=Down;
            for(int j=0;j<count;j++){
                tangent=Vector3.ProjectOnPlane(tangent+drive,down)*attenuation;
                down=(down+tangent*(h/length)).normalized;
                if(-down.y<Mathf.Cos(MaxAngle)){
                    var axis=Vector3.Cross(Vector3.down,down).normalized;
                    down=Quaternion.AngleAxis(MaxAngle*Mathf.Rad2Deg,axis)*Vector3.down;
                    // Suppress only the outward radial speed at the limit.
                    var outward=Vector3.Cross(axis,down);
                    tangent-=outward*Mathf.Max(0,Vector3.Dot(outward,tangent));
                }
                tangent=Vector3.ProjectOnPlane(tangent,down);
            }
            Down=down;
            return Quaternion.Slerp(Quaternion.identity,Quaternion.FromToRotation(Vector3.down,down),air);
        }
    }
    HeldSwing hanging;
 }
}
