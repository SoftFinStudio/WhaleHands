// SPDX-License-Identifier: LicenseRef-MITNC-1.0
using UnityEngine;
using static ArPet.Whale.WhaleRig;
namespace ArPet.Whale {
    public sealed partial class WhaleStudy {
        // Coordinates follow loft.py. The floor route stops outside the
        // joinery, and the airborne segment clears its lip before sitting.
        static readonly Vector3 WindowEdge = new(-.259f,.00045f,-.074f);
        static readonly Vector3 WindowSeat = new(-.343f,.0523f,-.075f);
        static readonly Quaternion WindowFace = Quaternion.Euler(0,-70,0);
        static readonly Vector3 DeckCenter = new(-.0247f,.0899f,.2571f);
        static readonly Vector3 Spindle = new(-.0331f,.0941f,.2567f);
        static readonly Vector3 ArmPivot = new(-.0001f,.0986f,.271f);
        static readonly Vector3 ClockCenter = new(.1486f,.2314f,.2736f);
        // Generic three-beat timing. Supply a tempo for your own audio.
        [Min(1f)] public float recordBeatsPerMinute = 80f;
        float RecordMeasure(float seconds) => seconds * recordBeatsPerMinute / 180f;
        const float NeedleTime = .81f;
        const float WindowJump = .683f;
        Transform label,needle,hourHand,minuteHand,secondHand,windowHem;
        Vector3 windowChestRest;
        AudioSource recordSource;
        bool recordRunning,recordStarted,recordDance,leavePerch;
        bool checkRecordOutput;
        enum DeckTouch { Clear, Raised, Down }
        readonly DeckTouch[] deckTouch=new DeckTouch[2];
        float recordAge,armAmount,spinRate,recordAngle,danceMix,windowBlend;
        float eyeRest,roomNext,patWake;
        bool AtWindow=>mode==Mode.ToWindow||mode==Mode.WindowHop||mode==Mode.Doze||
                       mode==Mode.WindowDown||mode==Mode.FromWindow;
        bool RoomAvailable=>!InTransit&&!RiceBusy&&!Occupied&&owner<0&&!command&&!voice.Busy&&!typing&&!panel&&!drawerOpen&&
                            !help&&!StudyListening&&!(hands&&hands.Calibrating);
        static bool Within(Vector3 p,Vector3 center,Vector3 extents){
            p-=center;
            return Mathf.Abs(p.x)<=extents.x&&Mathf.Abs(p.y)<=extents.y&&Mathf.Abs(p.z)<=extents.z;
        }
        void BindDeck(Transform room){
            label=room.Find("Record label");needle=room.Find("Needle");
            hourHand=room.Find("Hour");minuteHand=room.Find("Minute");secondHand=room.Find("Second");
        }
        void InitRoomLife(){
            // The live parts are separate meshes. Their vertices are in room
            // space, so no translations or rotations accumulate over time.
            if(!studyRoom)studyRoom=GameObject.Find("The little study").transform;
            if(!studyMonitor)studyMonitor=display;
            BindDeck(studyRoom);
            windowHem=root.Find("Hem");
            windowChestRest=rig.chest.localPosition;
            recordSource=gameObject.AddComponent<AudioSource>();
            recordSource.playOnAwake=false;recordSource.spatialBlend=0;
            recordSource.dopplerLevel=0;recordSource.priority=159;
            recordSource.clip=Resources.Load<AudioClip>("WhaleStudy/Record");
            // Autoplay is room music. Only an explicit restart invites a dance.
            recordSource.loop=true;
            recordSource.volume=0;
            recordRunning=recordSource.clip!=null;
            checkRecordOutput=StudyAudioPreview&&Flag("-studyDeckTest");
            if(!label||!needle||!hourHand||!minuteHand||!secondHand||!recordSource.clip)
                Debug.LogError("STUDY_ROOM incomplete turntable, clock or sound. Rebuild the study scene.");
        }
        // The manual orbit always belongs to the player. Only the look-at
        // point follows her to the window, with no hand-frame rotation.
        Vector3 RoomFocus(Vector3 target,float dt,ref float amount){
            float goal=AtWindow&&mode!=Mode.FromWindow?1:0;
            windowBlend=dt<=0?goal:Mathf.MoveTowards(windowBlend,goal,dt/.84f);
            if(windowBlend<=0)return target;
            float w=Ease(windowBlend);
            amount=Mathf.Lerp(amount,dt<=0?1:1-Mathf.Exp(-dt*6.1f),w);
            float wide=Ease((lens-.7f)/.81f);
            var follow=pos+new Vector3(.027f*wide,.083f,-.011f*wide);
            return Vector3.Lerp(target,follow,w*(1-.64f*wide));
        }
        bool UseFurniture(Vector2 pixel){
            if(!RoomAvailable)return false;
            if(RayNear(pixel,DeckCenter,.033f)){
                SwitchRecord();return true;
            }
            if(RayNear(pixel,new Vector3(-.363f,.073f,-.072f),.052f)||
               RayNear(pixel,new Vector3(-.362f,.084f,.009f),.038f)){
                ToggleWindow();return true;
            }
            return false;
        }
        // A horizontal pass or the first frame after tracking returns is not
        // a press. Keep a fingertip latched if the same hand then pinches.
        bool PressDeck(StudyPaw paw){
            ref var touch=ref deckTouch[paw.side];
            Vector3 p=paw.index-DeckCenter;
            float h=paw.index.y-Spindle.y;
            bool over=Mathf.Abs(p.x)<=.042f&&Mathf.Abs(p.z)<=.033f;
            bool pinch=paw.pressed&&!paw.wrapOnly&&Within(paw.pinch,DeckCenter,new Vector3(.042f,.024f,.033f));
            if(touch==DeckTouch.Down){
                if(!paw.closed&&(h>.022f||Mathf.Abs(p.x)>.054f||Mathf.Abs(p.z)>.045f))
                    touch=DeckTouch.Clear;
                else {
                    if(pinch)paw.pressed=false;
                    return pinch;
                }
            }
            bool lowered=false;
            if(paw.continuous&&!paw.closed&&over){
                if(h>=.019f)touch=DeckTouch.Raised;
                else if(touch==DeckTouch.Raised&&h<=.008f){
                    lowered=h>=-.016f&&paw.oldIndex.y>paw.index.y&&
                        (paw.index-paw.oldIndex).sqrMagnitude<.046f*.046f;
                    touch=DeckTouch.Clear;
                }
            }else touch=DeckTouch.Clear;
            if(!pinch&&!lowered)return false;
            touch=DeckTouch.Down;
            paw.pressed=false;
            if(global>=roomNext)SwitchRecord();
            return true;
        }
        bool UseFurniture(StudyPaw paw,float dt){
            if(!RoomAvailable){deckTouch[paw.side]=DeckTouch.Clear;return false;}
            if(PressDeck(paw))return true;
            if(global<roomNext)return false;
            if(paw.pressed&&!paw.wrapOnly){
                if(Within(paw.pinch,new Vector3(-.365f,.075f,-.083f),new Vector3(.045f,.029f,.129f))||
                   mode==Mode.Doze&&NearBody(paw.pinch)){
                    paw.pressed=false;ToggleWindow();return true;
                }
            }
            // A gentle touch on the crown wakes her without starting a
            // recording. Lost packets and a hand parked below the sill do not.
            if(mode==Mode.Doze&&age>.76f&&paw.continuous&&!paw.closed){
                Vector3 crown=PetHead+Vector3.up*.033f;
                if((paw.index-crown).sqrMagnitude<.027f*.027f||(paw.palm-crown).sqrMagnitude<.033f*.033f){
                    if((patWake+=dt)>.14f){WakeAtWindow();return true;}
                }
            }
            return false;
        }
        void ResetRoomLife(bool clearDeck=false){
            if(AtWindow)rig.chest.localPosition=windowChestRest;
            leavePerch=recordDance=false;
            danceMix=eyeRest=patWake=0;
            deckTouch[0]=deckTouch[1]=DeckTouch.Clear;
            // Only isolated input replays need an empty deck. Preserve the
            // player's choice and the playback cursor on R and room changes.
            if(clearDeck){
                recordRunning=recordStarted=false;
                recordAge=armAmount=spinRate=0;
                if(recordSource)recordSource.Stop();
            }
            roomNext=global+.16f;
        }
        void SwitchRecord(){
            if(global<roomNext||!recordSource||!recordSource.clip)return;
            if(!RoomAvailable){Hint("忙碌中",1.7f);return;}
            roomNext=global+.35f;
            recordRunning=!recordRunning;
            recordDance=recordRunning;
            if(recordRunning){
                Share("vinyl");
                if(recordSource.isPlaying)recordSource.Stop();
                recordStarted=false;recordAge=0;
                Hint("唱片机",3.1f);
            }
            RoomSwitch(recordRunning,DeckCenter);
        }
        static void RotatePart(Transform part,Vector3 pivot,Quaternion turn){
            if(part)part.SetLocalPositionAndRotation(pivot-turn*pivot,turn);
        }
        void TickRoomLife(float dt){
            Shader.SetGlobalFloat("_StudySeconds",global);
            double now=check?36628d+global:System.DateTime.Now.TimeOfDay.TotalSeconds;
            // Viewed from the open side, a positive Z rotation moves the top
            // to the left, so the clock hands turn through negative angles.
            RotatePart(hourHand,ClockCenter,Quaternion.AngleAxis(-(float)(now%43200)/120,Vector3.forward));
            RotatePart(minuteHand,ClockCenter,Quaternion.AngleAxis(-(float)(now%3600)*.1f,Vector3.forward));
            RotatePart(secondHand,ClockCenter,Quaternion.AngleAxis(-Mathf.Floor((float)(now%60))*6,Vector3.forward));
            if(mode!=Mode.Doze||paws[0].tracked==false&&paws[1].tracked==false)patWake=0;
            else patWake=Mathf.Max(0,patWake-dt*.22f);
            if(recordRunning){
                float before=recordAge;
                recordAge+=dt;
                if(recordAge>=NeedleTime&&!recordStarted){
                    recordStarted=true;
                    if(!check||StudyAudioPreview){
                        recordSource.volume=0;
                        recordSource.Play();
                        if(StudyAudioPreview)Debug.Log($"STUDY_RECORD t={global:F4} begin");
                    }
                }
                // In the live player, keep the dance on the actual playback
                // cursor even after a frame hitch. Replays use a fixed clock.
                if((!check||checkRecordOutput)&&recordStarted&&recordSource.isPlaying)
                    recordAge=NeedleTime+recordSource.timeSamples/(float)recordSource.clip.frequency;
                // The audio source wraps on the DSP clock. Never stop, seek or
                // play a switch click at the seam. Mirror it on the replay clock.
                if(recordStarted){
                    float length=recordSource.clip.length;
                    if(recordAge>=NeedleTime+length)
                        recordAge=NeedleTime+Mathf.Repeat(recordAge-NeedleTime,length);
                    if(before>NeedleTime+length*.5f&&recordAge<before-.5f)
                        recordDance=false;
                }
            }
            armAmount=Mathf.MoveTowards(armAmount,recordRunning?1:0,dt/NeedleTime);
            spinRate=Mathf.MoveTowards(spinRate,recordRunning?1:0,dt*(recordRunning?2.1f:.95f));
            recordAngle=Mathf.Repeat(recordAngle+200f*dt*spinRate,360);
            float playing=Mathf.Max(0,recordAge-NeedleTime);
            float groove=recordSource&&recordSource.clip?Mathf.Clamp01(playing/recordSource.clip.length):0;
            // Return the arm over the final pedal decay, before the next bar.
            float rewind=recordRunning&&recordStarted?
                Ease(Mathf.InverseLerp(.98f,1f,groove)):0;
            float swivel=(15.65f+21.2f*groove*(1-rewind))*Ease((armAmount-.105f)/.73f);
            float raise=.0031f*Ease(armAmount/.14f)*(1-Ease((armAmount-.816f)/.184f));
            RotatePart(label,Spindle,Quaternion.AngleAxis(recordAngle,Vector3.up));
            raise+=.0029f*Mathf.Sin(rewind*Mathf.PI);
            RotatePart(needle,ArmPivot,Quaternion.AngleAxis(swivel,Vector3.up));
            if(needle)needle.localPosition+=Vector3.up*raise;
            Shader.SetGlobalFloat("_StudyRecord",armAmount);
            if(recordSource){
                // Silence the record immediately during speech or breath capture.
                float gain=MusicGain;
                float tail=Ease((armAmount-.38f)/.62f);
                float goal=.45f*gain*tail;
                recordSource.volume=gain<=0?0:Mathf.MoveTowards(recordSource.volume,goal,(goal>recordSource.volume?1.05f:2.35f)*dt);
                if(!recordRunning&&armAmount<=0&&recordStarted){
                    recordSource.Stop();recordStarted=false;recordAge=0;
                }
            }
            bool free=recordDance&&recordRunning&&recordStarted&&CanPlay&&mode==Mode.Idle&&
                      !nearHand.HasValue&&!Occupied&&reaction==null;
            danceMix=Mathf.MoveTowards(danceMix,free?1:0,dt*MotionRate*(free?1.8f:4.6f));
            if(mode==Mode.Idle&&!Occupied&&reaction==null&&danceMix>.0001f){
                // Use the configured tempo for the record. Ease
                // into the dance at pet speed without drifting off the music.
                RecordPose(playing,Ease(danceMix));
                if(free)roamWait=Mathf.Max(roamWait,4.8f);
            }
        }

        void RecordPose(float seconds,float w){
            float measure=RecordMeasure(seconds);
            float beats=measure*3;
            float pulse=beats*Mathf.PI*2;
            float tide=Mathf.Sin(pulse/6);
            float lift=.5f-.5f*Mathf.Cos(pulse);
            // Phrase changes have a two-beat crossfade. Keep both soles
            // planted by solving for the original ankle after the knee bend.
            // Two statements of the melody. A quieter sway between them,
            // and a single bow on the last chord, never on the repeat.
            float phrase=Mathf.Repeat(measure,39);
            float middle=Ease((phrase-4)/.8f)*(1-Ease((phrase-34)/1.2f));
            float high=Ease((phrase-21)/.85f)*(1-Ease((phrase-28)/1.15f));
            float bow=Ease((measure-76.55f)/.58f)*(1-Ease((measure-77.63f)/.37f));
            float together=.68f*w*(1-bow)*(1-Ease((measure-76.6f)/.68f));
            ReadTake("Lilt",Mathf.Repeat(measure*.5f,1));
            BlendTake(.71f*together,.43f*together,.72f*together);
            if(middle>0){
                ReadTake("Groove",Mathf.Repeat(measure,1));
                BlendTake(.64f*middle*together,.48f*middle*together,.82f*middle*together);
            }
            if(high>0){
                ReadTake("SkipBeat",Mathf.Repeat(beats,1));
                BlendTake(.52f*high*together,.41f*high*together,.79f*high*together);
                float twist=Ease((phrase-23)/.8f)*Ease((26-phrase)/.86f)*together;
                if(twist>0){
                    ReadTake("Twirl",Mathf.Repeat(beats*.5f,1));
                    BlendTake(.71f*twist,.54f*twist,.65f*twist);
                }
            }
            float bend=together*(4.4f+4.9f*high)*lift;
            Vector3 ankle=rig.footA.position;
            for(int i=0;i<2;i++){
                thigh[i].localRotation*=Quaternion.AngleAxis(bend,Vector3.right);
                shin[i].localRotation*=Quaternion.AngleAxis(-2*bend,Vector3.right);
                (i==0?rig.footA:rig.footB).localRotation*=Quaternion.AngleAxis(bend,Vector3.right);
            }
            root.position+=ankle-rig.footA.position;
            rig.chest.localRotation*=Quaternion.Euler(1.5f*lift*together,4.1f*tide*together,6*tide*together);
            rig.head.localRotation*=Quaternion.Euler(5.5f*lift*together,3*tide*together,-3.2f*tide*together);
            fringe.localRotation*=Quaternion.Euler(-4*lift*together,0,-5*tide*together);
            tail.localRotation*=Quaternion.Euler(-4*lift*together,17*together*Mathf.Sin(pulse/3-.32f),0);
            tailTip.localRotation*=Quaternion.Euler(13*together*Mathf.Sin(pulse/3-.92f),0,0);
            if(bow>0){
                ReadTake("Bow",Mathf.InverseLerp(76.55f,78f,measure));
                BlendTake(.87f*w*bow,.73f*w*bow,.82f*w*bow);
            }
            if(w>.6f&&(bow>.29f||Mathf.Repeat(measure,4)>.83f&&Mathf.Repeat(measure,4)<1.6f))
                Mood(bow>.55f?9:1);
        }

        void ToggleWindow(){
            if(global<roomNext)return;
            if(AtWindow){WakeAtWindow();return;}
            if(!RoomAvailable||!CanPlay){Hint("忙碌中");return;}
            roomNext=global+.38f;
            eyeRest=patWake=0;leavePerch=windowShopping=approaching=false;
            nearHand=null;gaze=Vector3.zero;reaction=null;
            invitationTime=0;
            destination=WindowEdge;
            moveTime=Mathf.Max(.15f,Vector3.Distance(pos,destination)/.084f);
            Enter(Mode.ToWindow);

        }
        void WakeAtWindow(){
            if(!AtWindow||mode==Mode.FromWindow||mode==Mode.WindowDown)return;
            if(mode==Mode.ToWindow){
                Enter(Mode.Idle);roamWait=8;windowShopping=false;roomNext=global+.35f;
                return;
            }
            if(leavePerch)return;
            roomNext=global+.38f;leavePerch=true;Share("wake");
            if(mode==Mode.Doze&&age>.5f&&!StudyListening)Say("curious",.41f);
        }
        void StepWindow(float dt){
            if(mode==Mode.ToWindow||mode==Mode.FromWindow){
                bool away=mode==Mode.FromWindow;
                float walkProgress=Mathf.Clamp01(age/moveTime);
                var direction=destination-origin;direction.y=0;
                var travel=direction.sqrMagnitude>.00002f?Quaternion.LookRotation(-direction):initial;
                facing=Quaternion.Slerp(initial,travel,Ease(age/.302f));
                if(away)facing=Quaternion.Slerp(facing,Face,Ease((walkProgress-.73f)/.27f));
                pos=Vector3.Lerp(origin,destination,walkProgress);pos.y=FloorHeight(pos);
                rig.transform.SetPositionAndRotation(pos,facing);
                float blend=Ease(Mathf.Min(age,moveTime-age)/.181f);
                rig.Sample(Trot,Mathf.Repeat(age*1.14f,rig.clips[Trot].length),Drop,0,1-blend);
                Mood(away&&age<.68f?1:0);
                if(walkProgress>=1){
                    if(away){roamWait=14;Enter(Mode.Idle);leavePerch=false;}
                    else Enter(Mode.WindowHop);
                }
                return;
            }
            if(mode==Mode.Doze){
                if(age>36)leavePerch=true;
                float tired=leavePerch?0:Ease((age-1.69f)/1.72f);
                eyeRest=Mathf.MoveTowards(eyeRest,tired,dt*(leavePerch?2.1f:.89f));
                SitAtWindow(1,eyeRest,0);
                if(leavePerch&&eyeRest<=0&&age>.28f){Enter(Mode.WindowDown);RoomRustle(WindowSeat);}
                return;
            }
            bool leaving=mode==Mode.WindowDown;
            float clock=Mathf.Clamp01(age/WindowJump);
            float u=leaving?1-clock:clock;
            float passage=Ease((u-.143f)/.857f);
            var ground=leaving?WindowEdge:origin;
            pos=Vector3.Lerp(ground,WindowSeat,passage);
            pos.y+=.062f*4*passage*(1-passage);
            var front=leaving?Quaternion.LookRotation(WindowEdge-Home):initial;
            facing=Quaternion.Slerp(front,WindowFace,Ease(passage*1.24f));
            rig.transform.SetPositionAndRotation(pos,facing);
            float sit=Ease((u-.324f)/.626f);
            SitAtWindow(sit,0,Mathf.Sin(passage*Mathf.PI));
            if(clock>=1){
                if(!leaving){
                    pos=WindowSeat;facing=WindowFace;RoomRustle(pos);
                    Enter(Mode.Doze);
                }else{
                    pos=WindowEdge;pos.y=FloorHeight(pos);
                    destination=Home;moveTime=Vector3.Distance(pos,Home)/.084f;
                    Enter(Mode.FromWindow);
                }
            }
        }

        void SitAtWindow(float seated,float sleepy,float arc){
            rig.Sample(Drop,0);
            float breath=Mathf.Sin(MotionClock*1.91f), fin=Mathf.Sin(MotionClock*2.35f-.21f);
            // Only the shoulder and wrist motion is taken from the recumbent
            // source. The seated spine and knees support the oversized head.
            float sit=seated*(1-.26f*arc);
            if(seated>0){
                ReadTake("WindowSit",Mathf.Repeat(MotionClock/4,1));
                BlendTake(.56f*sit,.35f*sit,.82f*sit);
            }
            if(arc>.0001f){
                ReadTake(mode==Mode.WindowDown?"Wake":"Perch",Mathf.Clamp01(age/WindowJump));
                BlendTake(.54f*arc,.51f*arc,.74f*arc);
                ReadTake("InAir",Mathf.Clamp01(age/WindowJump));
                BlendTake(.18f*arc,.21f*arc,.33f*arc);
            }
            if(sleepy>0){
                ReadTake("Nap",Mathf.Repeat(MotionClock/4.6f,1));
                BlendTake(.11f*sleepy,.16f*sleepy,.24f*sleepy);
            }
            float sag=seated*sleepy;
            float drift=(.0012f+.00065f*sag)*breath;
            // Drop keys the chest rotation, not its translation. Breathing is
            // an absolute offset, including on the last frame of the descent.
            rig.chest.localPosition=windowChestRest+Vector3.up*(seated*drift);
            rig.chest.localRotation*=Quaternion.Euler(-4*sag,0,4*sag);
            rig.head.localRotation*=Quaternion.Euler(10-18*sag+breath*(1+2*sag),5*fin,-9*sag-2*breath);
            fringe.localRotation*=Quaternion.Euler(8*sag+3*fin,0,5*sag);
            locks.localRotation*=Quaternion.Euler(14*sag,0,6*sag);
            seatContact=seated;
            tail.localPosition=tailRest+Vector3.up*.0049f*seated;
            tail.localRotation*=Quaternion.Euler(-11*seated,(11-7*sag)*fin,0);
            tailTip.localRotation*=Quaternion.Euler(9*breath,0,0);
            if(windowHem)windowHem.localRotation*=Quaternion.Euler(16*seated,0,0);
            for(int i=0;i<2;i++){
                float side=i==0?1:-1;
                float swing=(1-sleepy)*Mathf.Sin(MotionClock*3.68f+side*1.54f);
                thigh[i].localRotation*=Quaternion.Euler(81*seated+22*arc,side*6*seated,0);
                shin[i].localRotation*=Quaternion.Euler((-70+10*swing)*seated-40*arc,0,0);
                var foot=i==0?rig.footA:rig.footB;
                foot.localRotation*=Quaternion.Euler((-7-7*swing)*seated+17*arc,-side*7*seated,0);
                var lap=new Vector3(side*(.006f-.004f*sag),-.0155f,-.017f);
                ReachAcross(i,lap,(.41f+.46f*sag)*sit);
            }
            Mood(sleepy>.51f?9:arc>.3f?2:leavePerch?1:Mathf.Repeat(MotionClock,4.1f)>4?9:0);
        }
    }
}
