// SPDX-License-Identifier: LicenseRef-MITNC-1.0
using UnityEngine;

namespace ArPet {
    // Physics samples are collected only while a toy is held. Use actual
    // travel for the throw, and independent wrist motion to reject movement
    // due to an object rolling in the grip, a collision or a pose adjustment.
    internal sealed class ThrowHistory {
        const int Capacity=32;
        readonly Vector3[] body=new Vector3[Capacity],wrist=new Vector3[Capacity];
        Vector3 previous,previousWrist;
        int count;
        float step;
        internal void Reset(Vector3 position){previous=position;count=0;}
        internal void Add(Vector3 position,Vector3 hand,float dt){
            step=dt;
            int i=count%Capacity;
            body[i]=Vector3.ClampMagnitude((position-previous)/dt,3);
            wrist[i]=count==0?Vector3.zero:Vector3.ClampMagnitude((hand-previousWrist)/dt,4);
            previous=position;previousWrist=hand;count++;
        }
        int At(int age)=>(count-1-age)%Capacity;
        internal Vector3 Estimate(bool freeSpace){
            if(count<=2)return Vector3.zero;
            Vector3 v=Vector3.zero;
            float sum=0;
            for(int i=0;i<Mathf.Min(count,8);i++){
                float weight=1f-.075f*i;
                v+=body[At(i)]*weight;sum+=weight;
            }
            v/=sum;
            if(v.magnitude<.115f)v*=.32f;
            if(!freeSpace||v.y<-.18f)return v;
            // Recover a 67 ms stroke preceding finger separation. Both
            // halves must move along the same line. Let the evidence expire
            // if the hand stopped, came back, or started placing the toy.
            Vector3 best=v;
            int available=Mathf.Min(count,Capacity);
            for(int age=0;age+8<=available&&age*step<.13f;age++){
                Vector3 early=Vector3.zero,late=Vector3.zero,travel=Vector3.zero;
                for(int k=0;k<8;k++){
                    int j=At(age+k);
                    if(k<4)late+=body[j];else early+=body[j];
                    travel+=wrist[j];
                }
                Vector3 motion=(early+late)*.125f;
                float speed=motion.magnitude;
                if(speed<.48f||speed<=best.magnitude||motion.y<-.14f)continue;
                Vector3 dir=motion/speed;
                if(Vector3.Dot(early,dir)<1.9f*speed||Vector3.Dot(late,dir)<1.9f*speed||
                   Vector3.Dot(travel,dir)<3.6f*speed||Vector3.Dot(v,dir)<-.035f)continue;
                // A return stroke can itself have ended before release. Catch
                // it in the intervening samples, even when v is already zero.
                float backtrack=0;
                for(int k=0;k<age;k++)backtrack+=Mathf.Min(0,Vector3.Dot(dir,body[At(k)]))*step;
                if(backtrack<-.006f)continue;
                float confidence=Mathf.InverseLerp(.48f,.85f,speed)*Mathf.InverseLerp(.13f,.070f,age*step);
                var estimate=Vector3.Lerp(v,motion,confidence);
                if(estimate.sqrMagnitude>best.sqrMagnitude)best=estimate;
            }
            return best;
        }
    }
}
