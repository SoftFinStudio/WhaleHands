// SPDX-License-Identifier: LicenseRef-MITNC-1.0
using UnityEngine;

namespace ArPet {
    // Shared dynamic toy. A ring consists of a closed chain of round-ended
    // segments. The centre is empty, including for contact and picking.
    internal sealed class Toy : MonoBehaviour {
        internal Rigidbody Body;
        internal Collider[] Cols;
        internal HoldStyle[] Styles;
        internal bool Mug;
        internal PlayHand Owner;
        internal Vector3 Home;
        internal Quaternion HomeRotation;
        internal bool Ring;
        internal int Seated=-1;
        internal float Dwell;
        internal int Candidate=-1;
        internal Transform SoftShell;
        readonly ThrowHistory stroke=new ThrowHistory();
        float silence;
        internal float AirTime;
        internal void Init(bool ring,float mass,HoldStyle style=HoldStyle.Free){
            Ring=ring;Home=transform.position;HomeRotation=transform.rotation;
            if(ring){
                const int count=20;
                for(int i=0;i<count;i++){
                    float a=Mathf.PI*2*i/count;
                    var part=DeskArt.Node(transform,"Arc",44.45f*Mathf.Cos(a),0,44.45f*Mathf.Sin(a));
                    part.localRotation=Quaternion.Euler(0,-a*Mathf.Rad2Deg,0);
                    var c=part.gameObject.AddComponent<CapsuleCollider>();
                    c.direction=2;c.height=.0321f;c.radius=.009f;
                }
            }
            Cols=GetComponentsInChildren<Collider>();
            Mug=style==HoldStyle.Side;
            Styles=new HoldStyle[Cols.Length];
            for(int i=0;i<Cols.Length;i++){
                var binding=Cols[i].GetComponentInParent<GripSite>();
                Styles[i]=binding!=null?binding.Style:ring?HoldStyle.Ring:style;
            }
            var mat=new PhysicsMaterial("Soft vinyl"){
                staticFriction=.54f,dynamicFriction=.39f,bounciness=Mug?.038f:ring?.09f:.39f
            };
            foreach(var c in Cols){c.contactOffset=.0007f;c.sharedMaterial=mat;}
            Body=gameObject.AddComponent<Rigidbody>(); Body.mass=mass;
            Body.interpolation=RigidbodyInterpolation.Interpolate;
            Body.collisionDetectionMode=CollisionDetectionMode.ContinuousDynamic;
            Body.maxDepenetrationVelocity=.68f;Body.maxAngularVelocity=21;
            Body.linearDamping=.16f;Body.angularDamping=1.6f;
            Body.solverIterations=10; Body.solverVelocityIterations=5;
            Body.sleepThreshold=.0016f;
            silence=Time.time+.45f;
        }
        public void HomeNow(){
            if(Owner!=null)Owner.Reset();
            Body.position=Home;Body.rotation=HomeRotation;
            Body.linearVelocity=Vector3.zero;Body.angularVelocity=Vector3.zero;Body.useGravity=true;
            AirTime=Dwell=0;Seated=Candidate=-1;silence=Time.time+.26f;
        }
        internal void ClearTravel(){stroke.Reset(Body.position);releaseSpeed=releaseSpin=Vector3.zero;}
        public void Begin(){
            AirTime=0;ClearTravel();Body.useGravity=false;
            Body.linearVelocity=Vector3.zero;Body.angularVelocity=Vector3.zero;Body.WakeUp();
            Seated=Candidate=-1;Dwell=0;
        }
        public void Record(float dt,Vector3 wrist)=>stroke.Add(Body.position,wrist,dt);
        Vector3 releaseSpeed,releaseSpin;
        public float ThrowSpeed=>releaseSpeed.magnitude;
        public void SaveThrow(){
            Vector3 v=stroke.Estimate(Body.position.y>Home.y+.025f);
            releaseSpeed=Vector3.ClampMagnitude(v,2.65f);
            releaseSpin=Vector3.ClampMagnitude(Body.angularVelocity,7f);
        }
        public void LetGo(bool toss){
            Body.useGravity=true;
            AirTime=toss&&ThrowSpeed>.42f?.45f:0;
            Body.linearVelocity=toss?releaseSpeed:Vector3.zero;
            Body.angularVelocity=toss?releaseSpin:Vector3.zero;
        }
        void OnCollisionEnter(Collision collision){
            if((Styles.Length>0&&Styles[0]==HoldStyle.Gel)||Owner!=null||Time.time<silence||collision.relativeVelocity.sqrMagnitude<.115f)return;
            silence=Time.time+.12f;
            DeskSound.PlayClick(Ring?.84f:1.22f);
        }
        void Update(){
            if(SoftShell!=null){
                float squeeze=Owner==null?0:.14f;
                SoftShell.localScale=Vector3.Lerp(SoftShell.localScale,new Vector3(1-squeeze,1+squeeze*.5f,1+squeeze*.5f),1-Mathf.Exp(-Time.deltaTime*24));
            }
        }
    }
}
