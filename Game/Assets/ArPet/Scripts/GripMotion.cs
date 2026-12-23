// SPDX-License-Identifier: LicenseRef-MITNC-1.0
using UnityEngine;
using static ArPet.DeskArt;

namespace ArPet {
    // The pose is chosen once, in the object's coordinate system. It does not
    // change as fingers move across other sites during the same grasp.
    internal sealed class GripMotion {
        internal static readonly Vector3 StemSocket=V(1.9f,-9,1.6f);
        internal HoldStyle Style {get; private set;}
        internal Toy Subject {get; private set;}
        internal float Weight {get; private set;}
        internal Vector3 Anchor=>worldAnchor;
        internal Quaternion Frame=>worldFrame;
        internal bool Bound=>Subject!=null;
        Vector3 localAnchor,worldAnchor,localContact,localAxis;
        internal Vector3 ContactCentre { get; private set; }
        internal Vector3 ContactAxis { get; private set; }
        internal float PadRadius { get; private set; }
        internal bool Precision { get; private set; }
        internal Grasp Fingers { get; private set; }
        internal float Index { get; private set; }
        internal float Middle { get; private set; }
        internal void UpdateFingers(Grasp fingers){
            if(Precision&&fingers!=Grasp.Wrap)Fingers=fingers;
        }
        internal Vector3 OppositionPoint(Vector3[] pts){
            var pad=Vector3.Lerp(pts[8],pts[12],Middle/Mathf.Max(.01f,Index+Middle));
            return (pts[4]+pad)*.5f;
        }
        Quaternion localFrame,worldFrame;
        float blend,releaseTime=.038f;

        internal void Bind(Pickup site,Vector3 handBase,bool left,Grasp fingers,Vector3[] pts){
            Subject=site.Toy;Style=site.Style;
            Transform tr=Subject.transform;
            var p=tr.InverseTransformPoint(site.Touch);
            Vector3 hand=tr.InverseTransformPoint(handBase);
            Vector3 approach=Vector3.ProjectOnPlane(p-hand,Vector3.up);
            if(approach.sqrMagnitude<.000025f)approach=Vector3.forward;
            approach.Normalize();
            localAnchor=p;
            localFrame=Quaternion.identity;
            if(Style==HoldStyle.Mitten){
                localAnchor=MittenGrip.Socket;
            }else if(Style==HoldStyle.BubbleWand){
                localAnchor=WandGrip.Socket;
            }else if(Style==HoldStyle.Dandelion){
                localAnchor=StemSocket;
            }else if(Style==HoldStyle.Handle){
                localAnchor=Subject.Mug?V(59,35,0):p;
                // The smaller of the two paths through the loop.
                localFrame=Quaternion.LookRotation(approach.z<-.35f?Vector3.back:Vector3.forward,Vector3.right);
            }else if(Style==HoldStyle.Base){
                localAnchor=Vector3.zero;
                localFrame=Quaternion.LookRotation(approach,Vector3.up);
            }else if(Style==HoldStyle.Side){
                var radial=Vector3.ProjectOnPlane(p,Vector3.up).normalized;
                if(radial.sqrMagnitude<.5f)radial=Vector3.right;
                // The palm approaches tangentially with its heel outside the
                // cylinder. Keep it in the sector reachable from this wrist.
                var bearing=Vector3.ProjectOnPlane(hand,Vector3.up);
                if(bearing.sqrMagnitude<.0004f)bearing=-approach;
                var natural=Quaternion.AngleAxis(left?67:-67,Vector3.up)*bearing.normalized;
                radial=Vector3.RotateTowards(natural,radial,.144f,0);
                localAnchor=radial*.032f+Vector3.up*Mathf.Clamp(p.y,.027f,.043f);
                localFrame=Quaternion.LookRotation(Vector3.Cross(radial,Vector3.up),radial);
            }else if(Style==HoldStyle.Ring){
                var outDir=Vector3.ProjectOnPlane(p,Vector3.up).normalized;
                localAnchor=outDir*.045f;
                localFrame=Quaternion.LookRotation(Vector3.Cross(Vector3.up,outDir),Vector3.up);
            }else localAnchor=tr.InverseTransformPoint(Subject.Body.worldCenterOfMass);
            Precision=fingers!=Grasp.Wrap&&Style!=HoldStyle.Mitten;
            Fingers=fingers;
            Index=fingers==Grasp.Middle?0:1;
            Middle=fingers==Grasp.Middle||fingers==Grasp.Tripod?1:0;
            // A precision grasp uses the touched part and the line between
            // the user's pads. The full-hand frame stays available for wraps.
            localAxis=tr.InverseTransformDirection(FingerGrip.Opposing(pts,fingers)-pts[4]).normalized;
            localContact=localAnchor;
            PadRadius=Style==HoldStyle.Dandelion?.0035f:Style==HoldStyle.BubbleWand?.0065f:Style==HoldStyle.Gel?.017f:.023f;
            if(Style==HoldStyle.Ring){
                PadRadius=.013f;
                Vector3 across=Vector3.ProjectOnPlane(localAxis,localFrame*Vector3.forward);
                if(across.sqrMagnitude>.15f)localAxis=across.normalized;
            }else if(Style==HoldStyle.Handle){
                Vector3 origin=V(39,35,0);
                var radial=Vector3.ProjectOnPlane(p-origin,Vector3.forward).normalized;
                localContact=Subject.Mug?origin+radial*.020f:p;
                PadRadius=.0105f;
            }else if(Style==HoldStyle.Side||Style==HoldStyle.Base){
                localContact=p;
                PadRadius=.010f;
            }
            if(localAxis.sqrMagnitude<.5f)localAxis=tr.InverseTransformDirection(left?Vector3.left:Vector3.right);
            blend=0;
            Follow();
        }
        void Follow(){
            Transform tr=Subject.transform;
            ContactCentre=tr.TransformPoint(localContact);
            ContactAxis=tr.TransformDirection(localAxis);
            worldAnchor=tr.TransformPoint(localAnchor);
            worldFrame=tr.rotation*localFrame;
        }
        internal void Advance(float dt){
            if(Bound){
                Follow();
                Index=Mathf.MoveTowards(Index,Fingers==Grasp.Middle?0:1,dt/.065f);
                Middle=Mathf.MoveTowards(Middle,Fingers==Grasp.Middle||Fingers==Grasp.Tripod?1:0,dt/.065f);
            }
            blend=Mathf.MoveTowards(blend,Bound?1:0,dt/(Bound?.098f:releaseTime));
            Weight=Mathf.SmoothStep(0,1,blend);
        }
        internal void Release(bool quick){
            if(Bound)Follow();
            Subject=null;
            releaseTime=quick?.022f:.038f;
        }
        internal void Clear(){Subject=null;Weight=blend=0;Style=HoldStyle.Free;}
    }
}
