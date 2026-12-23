// SPDX-License-Identifier: LicenseRef-MITNC-1.0
using UnityEngine;

namespace ArPet {
    internal enum Grasp { Index, Middle, Tripod, Wrap }

    // Distances use the measured joints before clamping fingers to the desk.
    // Test object proximity later with the same smoothed points as the pads.
    internal readonly struct FingerGrip {
        readonly float index, middle;
        readonly bool valid;
        internal readonly float Curl,Gap,RestingMiddle;
        internal readonly Grasp Kind;
        internal readonly bool Closed, Open, Relaxed, Wide, CloseEnough, IndexReady;
        internal FingerGrip(Vector3[] raw,float pinch,float restingMiddle=0,bool canPrime=false) {
            float span=Vector3.Distance(raw[0],raw[9]);
            valid=span>.052f&&span<.135f&&Vector3.Distance(raw[5],raw[17])>.031f;
            float scale=valid?Mathf.Clamp(span/.085f,.92f,1.08f):1;
            // A partial skeleton can still carry a valid index pinch scalar.
            index=valid?Vector3.Distance(raw[4],raw[8])/scale:.052f-.036f*pinch;
            middle=valid?Vector3.Distance(raw[4],raw[12])/scale:1;
            float spread=valid?Vector3.Distance(raw[8],raw[12])/scale:1;
            Curl=PlayHand.Curl(raw);
            // Establish an index-only start only BEFORE a gesture: an extended
            // index and a nearby, resting middle are not a middle pinch.
            // Re-enable the middle as soon as it deliberately approaches.
            if(canPrime&&restingMiddle==0&&valid&&index>=.050f&&middle>=.031f&&middle<.043f&&
               Vector3.Distance(raw[0],raw[8])>1.56f*span&&Curl<.40f)
                restingMiddle=middle;
            RestingMiddle=valid&&middle>=.030f&&middle>=restingMiddle-.006f&&
                          middle<.046f&&Curl<.65f?restingMiddle:0;
            bool indexOnly=RestingMiddle>0;
            float closest=indexOnly?index:Mathf.Min(index,middle);
            Gap=closest;
            bool tripod=!indexOnly&&spread<=.046f&&index<=.048f&&middle<=.049f&&closest<=.043f;
            bool fingers=pinch>=.535f||closest<=.0365f||tripod;
            bool enclosing=Curl>=.69f;
            bool fist=enclosing&&Curl>.83f&&
                Vector3.Distance(raw[16],raw[0])<span*1.17f&&
                Vector3.Distance(raw[20],raw[0])<span*1.15f;
            Kind=(fist||enclosing&&!fingers)?Grasp.Wrap:tripod?Grasp.Tripod:
                !indexOnly&&middle+.003f<index?Grasp.Middle:Grasp.Index;
            Closed=fingers||enclosing;
            CloseEnough=closest<.046f;
            // The index can open and close while the middle finger rests
            // beside the thumb. Do not require a full-hand spread to rearm.
            IndexReady=valid&&index>=.050f&&middle>=.0375f&&Curl<.50f&&!Closed;
            Open=closest>.043f&&Curl<.40f||IndexReady;
            // Also used for partial skeletons where only the pinch scalar is available.
            Relaxed=closest>=.050f&&Curl<=.36f&&pinch<=.185f;
            Wide=closest>=.051f&&Curl<.27f&&pinch<.09f;
        }

        // Entering the tripod range on the way out of a pinch should not
        // replace the original contact unless the new pad actually closes.
        internal bool Tightens(FingerGrip hold) =>
            valid && Closed && (!hold.valid || Kind==Grasp.Wrap || hold.Kind==Grasp.Wrap ||
                Gap<hold.Gap || (index<=.0365f && hold.index>.038f) ||
                (middle<=.0365f && hold.middle>.038f));

        // Use the measured grasp, not the fingers posed on the object. A
        // resting finger may stay bent, but must not be closing to take over.
        static bool Separated(float pad,float other,float start,float otherStart) =>
            pad>=.0435f && pad-start>=(pad>=.047f?.010f:.014f) &&
            (other>=.050f || other>=otherStart-.008f);

        // Two successive, independent movements away from the object.
        // Only count this after the normal opening test passes.
        internal bool Spreading(FingerGrip before,FingerGrip last) =>
            valid&&last.valid&&before.valid&&last.Curl<.63f&&Curl<.52f&&
            last.Gap>=.030f&&last.Gap-before.Gap>=.004f&&
            Gap>=.044f&&Gap-last.Gap>=.006f;

        internal bool OpensFrom(FingerGrip hold,out bool clear){
            clear=Wide;
            if(Relaxed)return true;
            if(!valid||Closed||Curl>.60f)return false;
            if(IndexReady&&hold.valid&&hold.Kind!=Grasp.Middle&&hold.Kind!=Grasp.Wrap&&
               hold.index<=.0365f&&index-hold.index>=.016f&&middle>=hold.middle-.007f){
                clear=true;
                return true;
            }
            if(Gap<.039f)return false;
            if(Gap>=.050f){clear=true;return true;}
            if(!hold.valid||hold.Kind==Grasp.Wrap)return false;
            bool byIndex=hold.Kind!=Grasp.Middle&&Separated(index,middle,hold.index,hold.middle);
            bool byMiddle=hold.Kind!=Grasp.Index&&Separated(middle,index,hold.middle,hold.index);
            clear=(byIndex&&index>=.050f)||(byMiddle&&middle>=.050f);
            return byIndex||byMiddle;
        }

        internal static Vector3 Opposing(Vector3[] p,Grasp kind) =>
            kind==Grasp.Tripod?(p[8]+p[12])*.5f:kind==Grasp.Middle?p[12]:p[8];

        internal static Vector3 Centre(Vector3[] p,Grasp kind) =>
            kind==Grasp.Wrap?(p[4]+p[8]+p[12]+p[16]+p[9])*.2f:
            (p[4]+Opposing(p,kind))*.5f;
    }
}
