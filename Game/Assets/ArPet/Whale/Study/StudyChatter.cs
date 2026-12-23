// SPDX-License-Identifier: LicenseRef-MITNC-1.0
using UnityEngine;

namespace ArPet.Whale {
    // One little utterance per new page. The bank is entirely synthetic
    // (tools/whale_murmur.py). The line only guides the rhythm and contour.
    internal sealed class StudyChatter {
        internal const int Rate=24000, Slot=4800, Count=24;
        readonly float[] bank;
        readonly float[] mix=new float[Rate*2];
        internal StudyChatter(){
            var source=Resources.Load<AudioClip>("WhaleVoice/Murmur");
            if(!source||source.frequency!=Rate||source.channels!=1||source.samples!=Slot*Count)return;
            var samples=new float[Slot*Count];
            if(source.GetData(samples,0))bank=samples;
        }
        internal bool Ready=>bank!=null;
        // Use a private deterministic sequence. Speech must not change play,
        // idle animation or toy randomness. Each response varies its pickup.
        internal float[] Phrase(string text,int turn,bool next,bool comfort,bool found){
            if(!Ready||string.IsNullOrEmpty(text))return null;
            int n=0,split=0,rest=84;
            bool ask=false,excited=false;
            uint seed=unchecked(7793u+(uint)turn*709u);
            foreach(char c in text){
                if(c=='？'||c=='?')ask=true;
                if(c=='！'||c=='!')excited=true;
                if(c=='…')rest=237;
                if(n>0&&split==0&&"，、。？！；：,:;.?!…\n".IndexOf(c)>=0){
                    split=n;
                    if("。？！.!?\n".IndexOf(c)>=0)rest=Mathf.Max(rest,146);
                }
                if(char.IsLetterOrDigit(c)||char.IsHighSurrogate(c)){
                    seed=unchecked((seed^c)*16777619u);
                    n++;
                }
            }
            if(n==0)return null;
            int Pick(int max){
                seed=unchecked(1664525u*seed+1013904223u);
                return (int)((seed>>8)%(uint)max);
            }
            int count=next?Mathf.Clamp(n,1,3):n<=2?n+1:n<=5?4:n<=9?5:n<=15?7:9;
            int breath=count<5?count:split==0?count/2:
                Mathf.Clamp(Mathf.RoundToInt(count*split/(float)n),2,count-2);
            System.Array.Clear(mix,0,mix.Length);
            int head=(comfort?125:next?65:85)*24,end=0,previous=-1;
            for(int i=0;i<count;i++){
                bool first=i==0,final=i+1==count;
                if(i==breath)head+=rest*24;
                int note=Pick(23);
                if(first)note=comfort?23:found?11:next?Pick(9):Pick(6);
                if(final)note=ask?5:excited||found?14:Pick(3)==0?23:Pick(2)==0?4:22;
                if(note==previous&&!final)note=(note+7)%23;
                if(!final&&i+2==count&&ask&&note==5)note=6;
                previous=note;
                int start=note*Slot;
                float arc=i<breath?(float)i/Mathf.Max(1,breath-1):(float)(i-breath)/Mathf.Max(1,count-breath-1);
                float rate=.995f+.103f*Mathf.Sin(arc*Mathf.PI)+.012f*(Pick(9)-4);
                if(comfort)rate-=.037f;
                if(excited||found)rate+=.036f;
                if(final)rate=ask?1.09f:excited?1.017f:.911f;
                float amp=(final?.81f:first?.94f:.83f+.023f*Pick(8))*(i>=breath?.91f:1);
                // The soft releases may overlap the next onset by a few ms.
                // Bake the gesture into one clip, independent of frame rate.
                int len=Mathf.Min(mix.Length-head,(int)((Slot-1)/rate));
                for(int j=0;j<len;j++){
                    float at=j*rate;
                    int k=(int)at;
                    mix[head+j]+=amp*Mathf.LerpUnclamped(bank[start+k],bank[start+k+1],at-k);
                }
                end=Mathf.Max(end,head+len);
                int gap=118+Pick(28)+(comfort?13:0);
                if(first&&comfort)gap=217;
                if(i+1==breath)gap+=41;
                head+=gap*24;
            }
            var samples=new float[end];
            System.Array.Copy(mix,samples,end);
            return samples;
        }
    }

    public sealed partial class WhaleStudy {
        StudyChatter chatter;
        AudioClip utterance;
        int spokenUnits,turnNumber,chatterPlays;
        bool playOnReveal;
        void StopChatter(){
            playOnReveal=false;
            if(!utterance)return;
            if(sound&&sound.clip==utterance){
                sound.Stop();
                sound.clip=null;
                previewVoiceEnd=-1;
            }
            Destroy(utterance);
            utterance=null;
        }
        void MarkPageVoice(bool fresh){
            StopChatter();
            int through=0;
            for(int i=0;i<=pageIndex;i++)through+=PageUnits(bubblePages[i]);
            playOnReveal=fresh&&!bubbleError&&through>spokenUnits;
            spokenUnits=Mathf.Max(spokenUnits,through);
        }
        void AcknowledgeSearch(){
            if(!check&&!Application.isFocused||Level(AudioBus.Whale)<=0||chatter==null||
               panel||typing||help||drawerOpen||EditingCard||InTransit||owner>=0)return;
            // A quiet two-note nod before walking off, distinct from the answer.
            PlayChatter(chatter.Phrase("嗯。",turnNumber,false,false,false),.175f,false);
        }
        void RevealPageVoice(){
            if(!playOnReveal||Event.current.type!=EventType.Repaint)return;
            playOnReveal=false;
            if(!check&&!Application.isFocused||Level(AudioBus.Whale)<=0||chatter==null)return;
            bool next=pageIndex>0;
            var pcm=chatter.Phrase(bubblePages[pageIndex],turnNumber,next,deskCue=="space",bubbleSearch);
            PlayChatter(pcm,next?.183f:.244f,true);
        }
        void PlayChatter(float[] pcm,float gain,bool answer){
            StopChatter();
            if(pcm==null)return;
            var clip=AudioClip.Create("Whale syllables",pcm.Length,1,StudyChatter.Rate,false);
            if(!clip||!clip.SetData(pcm,0)){if(clip)Destroy(clip);return;}
            sound.Stop();
            sound.clip=utterance=clip;
            sound.pitch=1;
            SetWhaleVolume(gain);
            sound.Play();
            if(answer)chatterPlays++;
        }
    }
}
