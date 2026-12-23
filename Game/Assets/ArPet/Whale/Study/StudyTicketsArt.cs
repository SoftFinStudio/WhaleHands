// SPDX-License-Identifier: LicenseRef-MITNC-1.0
using System.Collections.Generic;
using UnityEngine;
using static ArPet.DeskArt;

namespace ArPet.Whale {
    public sealed partial class StudyTickets {
        readonly List<Material> finishes=new();
        readonly Transform[] medals=new Transform[3],cards=new Transform[3],imprints=new Transform[3];
        readonly Transform[] lid=new Transform[3],ticks=new Transform[3],sparks=new Transform[5];
        readonly Material[] enamel=new Material[3];
        static readonly int PaintId=Shader.PropertyToID("_BaseColor");
        Transform seal,aim,resetMark,shadow;
        Material lettering,focus;
        Color amber,teal,ivory,red,unseen;
        Material Coat(string hex,int kind=0){
            var m=new Material(Resources.Load<Shader>("WhaleStudy/StudyToy")){name="Railway "+hex};
            m.SetColor(PaintId,Dye(hex));m.SetFloat("_Kind",kind);finishes.Add(m);
            return m;
        }
        void BuildDesk(){
            amber=Dye("FFBE48");teal=Dye("5CA9AA");ivory=Dye("FFE3AF");red=Dye("CF6F47");unseen=Dye("C4B99C");
            var wood=Coat("784332",1);var darkWood=Coat("4A302B",1);var chestnut=Coat("994E30",2);
            var trim=Coat("D79544");var gleam=Coat("FFE29B");var shadowGold=Coat("AA6B36");
            var felt=Coat("195258");var deep=Coat("183939");var ink=Coat("372F38");
            var paper=Coat(Parchment);var edges=Coat("CA9963");
            lettering=Coat("FFFFFF",5);focus=Coat("5CA9AA");
            var desk=Node(transform,"Brass-bound walnut");
            Slab(desk,0,4.7f,0,155,8,83,7,darkWood,2);
            Slab(desk,0,6.6f,0,156,1.42f,84,6,trim,.58f);
            Slab(desk,0,9.55f,0,157,5.6f,85,6.6f,wood,1.8f);
            Slab(desk,0,11.73f,0,151,1.95f,79,5.5f,shadowGold);
            Slab(desk,0,12.27f,0,149,1.68f,77,5.1f,felt);
            foreach(int x in new[]{-72,72})foreach(int z in new[]{-35,34})
                Disc(desk,x,13.3f,z,1.32f,.62f,gleam);
            // A stack of ticket blanks over a darker leather mat.
            Slab(desk,-21,13.56f,-13.8f,95,1.2f,48.9f,3,deep);
            Slab(desk,-21,14.07f,-14,89.6f,.68f,43.7f,2.4f,edges);
            Slab(desk,-21,14.45f,-14,89.8f,.26f,43.8f,2.4f,Coat("E0BD88"));
            var liner=new Print();
            var muted=Dye("AB764C");
            foreach(int side in new[]{-1,1}){
                liner.Block(muted,0,side*17,74,.7f);
                liner.Block(muted,side*18.5f,0,16,.67f);
                liner.Circle(muted,side*27,0,1.55f,0,14);
            }
            liner.Engine(muted,Dye("E0BD88"));
            liner.Make(desk,lettering,"Embossed leather").localPosition=V(-21,14.63f,-14);
            Slab(desk,-21,14.08f,10,90,1.6f,2.9f,1.2f,ink);
            Slab(desk,-21,15.08f,11.25f,91,1.38f,1.25f,.5f,trim);
            // Three enamel route badges backed by a hinged brass rail.
            Slab(desk,-23.5f,17.4f,24.9f,101,9.4f,24.4f,4.6f,darkWood);
            var rail=Node(desk,"Destinations",-23.5f,26.8f,26).Tilt(-45);
            Slab(rail,0,0,0,101,6,34,5.8f,trim);
            Slab(rail,0,2.7f,0,98,1.8f,31.4f,4.85f,deep);
            Slab(rail,0,3.6f,0,86,.65f,1.84f,.78f,trim);
            foreach(int side in new[]{-1,1}){
                Disc(rail,side*45.4f,3.8f,0,1.25f,.66f,gleam);
                Slab(rail,side*45.4f,4.2f,0,1.46f,.29f,.32f,.15f,shadowGold).Tilt(0,24);
            }
            for(int i=0;i<3;i++){
                float x=(i-1)*29.5f;
                Disc(rail,x,4,0,13,2.15f,shadowGold);
                Disc(rail,x,5,0,12.5f,1.66f,trim);
                medals[i]=Node(transform,Stations[i]);
                medals[i].SetPositionAndRotation(rail.TransformPoint(V(x,5.86f,0)),rail.rotation);
                Disc(medals[i],0,0,0,11.3f,1.84f,enamel[i]=Coat(Parchment));
                var symbol=new Print();
                symbol.Icon(i,Dye(Inks[i]),Dye(Parchment),0,0,1.02f);
                symbol.Make(medals[i],lettering,"Enamel").localPosition=V(0,.96f,0);
                var tick=ticks[i]=Node(medals[i],"Checked",8.9f,1,-8.25f);
                Disc(tick,0,0,0,4.8f,1.55f,trim);
                var check=new Print();
                check.Line(Dye(Dark),-2.7f,.45f,-.6f,-1.8f,1.4f);
                check.Line(Dye(Dark),-.96f,-1.99f,2.8f,1.95f,1.4f);
                check.Make(tick,lettering,"Check").localPosition=V(0,1,0);
                cards[i]=Node(transform,"Printed ticket · "+Stations[i]);
                PaperLeaf(cards[i],paper);Postcard(cards[i],i);
            }
            var socket=Node(desk,"Stamp well",Dock.x*1000,0,Dock.z*1000);
            Disc(socket,0,13.78f,0,19.15f,2.34f,trim);
            Disc(socket,0,15.03f,0,17.45f,1.49f,ink);
            Disc(socket,0,15.52f,0,15.48f,.78f,deep);
            // Brass nameplate and a pair of rails behind the handle.
            Slab(desk,53,13.5f,21,32,1.55f,20,4.3f,trim);
            Slab(desk,53,14.35f,21,29,1.22f,17,3.2f,deep);
            var badge=new Print();
            badge.Engine(amber,Dye(Dark));
            badge.Make(desk,lettering,"Engine").localPosition=V(53,15,21);
            BatchDesk(desk,transform);

            seal=Node(transform,"Stamp");
            var handle=Node(seal,"Turned handle");
            Disc(handle,0,1.84f,0,13.28f,3.68f,ink);
            Disc(handle,0,4.3f,0,14.8f,3.56f,trim);
            Disc(handle,0,6.32f,0,14.12f,1.46f,gleam);
            Turn(handle,0,0,0,chestnut,0,6,13.2f,6,13.95f,6.85f,13.95f,10.4f,
                13.2f,11.5f,11.1f,12.6f,8.45f,13.16f,7.34f,14.2f,0,14.2f);
            Turn(handle,0,0,0,trim,0,13,8.33f,13,8.64f,13.9f,8.45f,15.7f,7.38f,16.7f,6.7f,18.2f,0,18.2f);
            Disc(handle,0,17,0,7.97f,1.3f,gleam);
            Turn(handle,0,0,0,chestnut,0,17,6.8f,17,6.45f,18.4f,6.2f,20.8f,6.54f,23.4f,
                7.2f,25.4f,8.78f,27.5f,10.7f,29.33f,12,31.3f,13.2f,33.9f,13.65f,36.6f,
                13.3f,39.2f,12,41.2f,10.67f,42.4f,8.71f,43.22f,0,43.22f);
            Disc(handle,0,42.88f,0,10.55f,2.14f,trim);
            Disc(handle,0,43.86f,0,9.26f,1.15f,paper);
            BatchDesk(handle,seal);
            for(int i=0;i<3;i++){
                var art=new Print();
                art.Icon(i,Dye(Inks[i]),Dye(Parchment),0,0,.91f);
                lid[i]=art.Make(seal,lettering,"Die plate");
                lid[i].localPosition=V(0,44.57f,0);
            }
            resetMark=Node(seal,"Collect again",0,44.5f,0);
            Disc(resetMark,0,.35f,0,9.6f,1.18f,trim);
            var arrow=new Print();
            var navy=Dye("3B3847");
            for(int j=0;j<24;j++){
                float t1=(-.22f+j*.066f)*Mathf.PI,t2=t1+.073f*Mathf.PI;
                arrow.Line(navy,5.56f*Mathf.Cos(t1),5.56f*Mathf.Sin(t1),
                    5.56f*Mathf.Cos(t2),5.56f*Mathf.Sin(t2),1.8f);
            }
            arrow.Tri(navy,new(-3,-2.16f),new(-2.5f,-8),new(2.5f,-5.11f));
            arrow.Make(resetMark,lettering,"Repeat arrow").localPosition=V(0,1.14f,0);
            aim=Node(transform,"Aim");
            Loop(aim,0,0,0,14.1f,.79f,focus);
            shadow=Loop(transform,0,0,0,11.62f,.55f,focus);
            for(int i=0;i<5;i++)sparks[i]=Star(transform,0,0,0,i%2==0?3.9f:2.8f,i%2==0?gleam:trim);
        }
        // Only the handle, cards, lamps and route badges must move or change
        // colour. Merge the rest by finish without retaining duplicate meshes.
        static void BatchDesk(Transform root,Transform parent){
            var pieces=new Dictionary<Material,List<CombineInstance>>();
            var allocated=new List<Mesh>();
            foreach(var f in root.GetComponentsInChildren<MeshFilter>()){
                var mat=f.GetComponent<Renderer>().sharedMaterial;
                if(!pieces.TryGetValue(mat,out var parts)){
                    parts=new List<CombineInstance>();pieces.Add(mat,parts);
                }
                parts.Add(new CombineInstance{mesh=f.sharedMesh,transform=parent.worldToLocalMatrix*f.transform.localToWorldMatrix});
                allocated.Add(f.sharedMesh);
            }
            foreach(var entry in pieces){
                var combined=new Mesh{name="Ticket desk"};
                combined.CombineMeshes(entry.Value.ToArray(),true,true);
                Part(parent,combined,entry.Key);
            }
            root.gameObject.SetActive(false);Destroy(root.gameObject);
            foreach(var mesh in allocated)Destroy(mesh);
        }
        void ReleaseDesk(){
            foreach(var m in finishes)if(m)Destroy(m);
            foreach(var f in GetComponentsInChildren<MeshFilter>(true))if(f.sharedMesh)Destroy(f.sharedMesh);
        }
        static void ShowPart(Transform part,bool visible){
            if(part.gameObject.activeSelf!=visible)part.gameObject.SetActive(visible);
        }
        void PresentDesk(float dt,bool instant){
            float target=hand!=null&&hand.held==CardGrip?1:0;
            view=instant?target:Mathf.MoveTowards(view,target,dt*3.45f);
            float raise=Smooth(view);
            bool turn=state==Phase.Turn;
            float bend=turn?Smooth(age/.405f):0;
            float slip=turn?Smooth((age-.315f)/.29f):0;
            for(int i=0;i<3;i++){
                var card=cards[i];
                bool current=Card==i;
                ShowPart(card,current||turn&&next==i);
                ShowPart(imprints[i],i<Count);
                imprints[i].localPosition=prints[i]+V(0,.18f,0);
                if(current&&turn){
                    var pivot=V(0,0,22);
                    var rot=Quaternion.Euler(86*bend,0,0);
                    card.localRotation=rot;
                    card.localPosition=FlatCard+pivot-rot*pivot-Vector3.up*(slip*.048f);
                    if(slip>.97f)ShowPart(card,false);
                }else{
                    card.localPosition=FlatCard+(current?V(0,61,-6)*raise:V(0,-1.14f,0)*(1-slip));
                    card.localRotation=Quaternion.Euler(current?-49*raise:0,0,0);
                    card.localScale=Vector3.one*(1+(current?.22f*raise:0));
                }
                bool done=i<Count;
                ShowPart(ticks[i],done);
                enamel[i].SetColor(PaintId,done?ivory:current?
                    Color.Lerp(amber,ivory,.46f+.36f*Mathf.Sin(clock*4)):unseen);
                ShowPart(lid[i],Count<3&&i==Card);
            }
            bool retry=Count==3;
            ShowPart(resetMark,retry);
            seal.localPosition=foot;
            float lean=state==Phase.Return?Mathf.Sin(Mathf.PI*age/.37f):0;
            seal.localRotation=Quaternion.Euler(0,0,-10*lean);
            bool guide=!retry&&!turn&&(state==Phase.Ready||Holding||state==Phase.Return);
            ShowPart(aim,guide);ShowPart(shadow,Holding);
            if(guide){
                var m=FlatCard+Marks[Card];
                bool lined=Holding&&lifted&&Gap(foot,m)<=AimRadius;
                focus.SetColor(PaintId,lined?amber:MissAge<.44f?red:teal);
                aim.localPosition=m+V(0,.39f,0);
                aim.localScale=Vector3.one*(lined?1.19f:1+.044f*Mathf.Sin(clock*5));
                var p=foot;p.y=PaperY+.51f;shadow.localPosition=p;
                shadow.localScale=new Vector3(1,.22f,1);
            }
            for(int i=0;i<sparks.Length;i++){
                float t=(HitAge-.026f*i)/.73f;
                bool show=t>=0&&t<=1;
                ShowPart(sparks[i],show);
                if(!show)continue;
                float angle=(i*.2f+.07f)*Mathf.PI*2;
                float r=18+13*t;
                sparks[i].localPosition=imprint+V(r*Mathf.Cos(angle),4+33*t-12*t*t,r*Mathf.Sin(angle));
                sparks[i].rotation=room.cam.transform.rotation*Quaternion.Euler(0,0,t*90+i*48);
                sparks[i].localScale=Vector3.one*Mathf.Sin(Mathf.PI*t);
            }
        }
    }
}
