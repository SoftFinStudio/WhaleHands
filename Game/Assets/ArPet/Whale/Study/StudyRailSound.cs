// SPDX-License-Identifier: LicenseRef-MITNC-1.0
using UnityEngine;

namespace ArPet.Whale {
    public sealed partial class WhaleStudy {
        AudioSource railBed;
        bool railInside, railPlaying;
        int railAxle;
        float jointRemaining, railEnvelope, nextRailLog;
        static readonly float[] axleGap={ .128f,.475f,.136f,.892f };
        static readonly float[] axleWeight={ .085f,.062f,.069f,.048f };

        void InitRailSound() {
            railBed=gameObject.AddComponent<AudioSource>();
            railBed.playOnAwake=false;
            railBed.loop=true;
            railBed.spatialBlend=railBed.dopplerLevel=railBed.volume=0;
            railBed.priority=205;
            railBed.clip=Resources.Load<AudioClip>("WhaleFoley/RailRoll");
            if (railBed.clip) railBed.clip.LoadAudioData();
        }

        void RefreshRailBed() {
            if (railBed) railBed.volume=railEnvelope*Level(AudioBus.Room);
        }

        // Only the soft carriage resonance loops. Rail joints are separate,
        // spaced by distance; the two pairs of axles slow with the scenery.
        static float CarriageLevel(float speed) => .129f*Mathf.Sqrt(Mathf.Clamp01(speed));

        void TickRailSound(float dt) {
            if (!railBed) return;
            bool changed=railInside!=OnTrain;
            if (changed) {
                railInside=OnTrain;
                railAxle=0;
                jointRemaining=.315f;
                nextRailLog=0;
                var middle=cam.ViewportToWorldPoint(new Vector3(.5f,.5f,.5f));
                PlayFoley(OnTrain?StudyFoley.TrainDepart:StudyFoley.TrainReturn,AudioBus.Room,
                          middle,OnTrain?.188f:.16f,1,.7f);
            }
            if (!OnTrain) {
                if (railPlaying) railBed.Stop();
                railPlaying=false;
                railEnvelope=0;
                railBed.volume=0;
                if (changed) LogRailBed();
                return;
            }
            float speed=Mathf.Clamp01(RailMotion);
            float fade=InTransit && !boarded ? 1-Ease(passageTime/.394f) : 1;
            float quiet=recordRunning ? .69f : 1;
            railEnvelope=CarriageLevel(speed)*fade*quiet;
            railBed.pitch=.78f+.22f*speed;
            RefreshRailBed();
            if (!railPlaying && railBed.clip && (!check || StudyAudioPreview)) {
                railPlaying=true;
                railBed.Play();
            }
            if (StudyAudioPreview && (changed || global>=nextRailLog)) LogRailBed();

            jointRemaining-=Mathf.Max(0,dt)*speed;
            if (jointRemaining>0 || InTransit || speed<.1f) return;
            int axle=railAxle%4;
            var clip=(StudyFoley)((int)StudyFoley.Joint0+(railAxle+railAxle/2+railAxle/5)%3);
            float pitch=.924f+.063f*speed+.015f*((railAxle*3)%5-2);
            float weight=axleWeight[axle]*Mathf.Sqrt(speed)*quiet;
            if (clip==StudyFoley.Joint2) weight*=.81f; // brighter joint above the wheel well
            var below=cam.ViewportToWorldPoint(new Vector3(axle<2?.409f:.598f,.13f,.5f));
            PlayFoley(clip,AudioBus.Room,below,weight,pitch,.074f);
            jointRemaining=Mathf.Max(.048f,jointRemaining+axleGap[axle]);
            railAxle++;
        }

        void LogRailBed() {
            if (!StudyAudioPreview) return;
            Debug.Log($"STUDY_RAIL_AUDIO t={global:F4} volume={railBed.volume:F5} pitch={railBed.pitch:F4}");
            nextRailLog=global+.095f;
        }

        internal void TicketSound(string action, Vector3 at, float amount=1) {
            if (!OnTrain || InTransit || amount<=0) return;
            var gain=Mathf.Clamp01(amount);
            switch (action) {
                case "pickup": ToySound(StudyFoley.TicketPick,at,.185f*gain); break;
                case "rest": ToySound(StudyFoley.TicketRest,at,.189f*gain); break;
                case "stamp": ToySound(StudyFoley.TicketStamp,at,.259f*gain,.938f+.089f*gain); break;
                case "flip": ToySound(StudyFoley.TicketFlip,at,.202f*gain); break;
                case "seal": ToySound(StudyFoley.TicketSeal,at,.204f*gain); break;
            }
        }
    }
}
