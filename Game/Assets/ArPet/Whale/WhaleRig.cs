// SPDX-License-Identifier: LicenseRef-MITNC-1.0
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace ArPet.Whale
{
    [RequireComponent(typeof(Animator))]
    public sealed class WhaleRig : MonoBehaviour
    {
        public AnimationClip[] clips;
        public Transform head, chest, footA, footB, locksA, locksB;
        public SkinnedMeshRenderer face;
        public Vector2[] trajectory;
        [Range(0,11)] public float expression;
        MaterialPropertyBlock paint;
        PlayableGraph graph;
        AnimationMixerPlayable mixer;
        AnimationClipPlayable[] states;
        public const int Walk=0, Trot=2, Sprint=4, Drop=6, Struggle=7, Land=8;

        void Init()
        {
            graph=PlayableGraph.Create("Whale 12");
            graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            mixer=AnimationMixerPlayable.Create(graph,(clips.Length+1));
            var output=AnimationPlayableOutput.Create(graph,"Whale",GetComponent<Animator>());
            output.SetSourcePlayable(mixer);
            states=new AnimationClipPlayable[(clips.Length+1)];
            for(int i=0;i<(clips.Length+1);i++){
                var state=AnimationClipPlayable.Create(graph,clips[i==clips.Length ? Drop : i]);
                state.SetSpeed(0);state.SetApplyFootIK(false);
                graph.Connect(state,0,mixer,i);states[i]=state;
            }
            graph.Play();
        }

        public void Sample(int track,float seconds,int other=-1,float timeB=0,float mixB=0)
        {
            if(!graph.IsValid())Init();
            for(int i=0;i<(clips.Length+1);i++)mixer.SetInputWeight(i,0);
            if(other==track){
                if(track!=Drop)throw new System.ArgumentException("Only the lift-and-drop take supports a second playhead.");
                other=clips.Length;
            }
            states[track].SetTime(seconds);
            mixer.SetInputWeight(track,other<0?1:1-mixB);
            if(other>=0){
                states[other].SetTime(timeB);mixer.SetInputWeight(other,mixB);
            }
            graph.Evaluate(0);
            // Expression atlas IDs must switch discretely rather than crossfading numerically.
            if(other==clips.Length)expression=mixB<.5f ? (seconds<.62f ? 6 : 11) : (timeB>6f ? 0 : 11);
            Paint();
        }
        public void Paint(){
            if(paint==null)paint=new MaterialPropertyBlock();
            paint.SetFloat("_Mood",Mathf.Clamp(Mathf.Round(expression),0,11));
            face.SetPropertyBlock(paint);
        }
        public Vector2 Frame(float f){
            int i=Mathf.Clamp((int)f,0,trajectory.Length-2);
            return Vector2.Lerp(trajectory[i],trajectory[i+1],f-i);
        }
        void OnDisable(){if(graph.IsValid())graph.Destroy();}
    }
}
