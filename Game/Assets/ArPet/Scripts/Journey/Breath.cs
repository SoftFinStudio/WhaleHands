// SPDX-License-Identifier: LicenseRef-MITNC-1.0
using UnityEngine;
using UnityEngine.InputSystem;
namespace ArPet {
internal sealed partial class Journey {
    bool mic;
    AudioClip air;
    readonly float[] buffer=new float[512];
    float[] channels;
    float breath,micWait;
    int lastPos;
    internal void Blow()=>breath=.11f;
    readonly BreathMeter airflow=new();
    // Only ambient-relative, sustained, unvoiced microphone input feeds the
    // soap film. The train and dandelion retain their accessibility controls.
    internal sealed class BreathMeter {
        float floor=.003f,calibration=.36f,duration,quiet;
        internal float pressure;
        internal BreathProfile profile;
        internal void Reset(){
            pressure=duration=quiet=0;calibration=.36f;floor=.003f;
        }
        internal void Read(float[] samples,float dt){
            float mean=0;
            foreach(float s in samples)mean+=s;
            mean/=samples.Length;
            float sum=0,max=0,diff=0,prev=0;
            int crosses=0;
            for(int i=0;i<samples.Length;i++){
                float s=samples[i]-mean;
                max=Mathf.Max(max,Mathf.Abs(s));sum+=s*s;
                if(i>0){if(prev*s<0)crosses++;diff+=(s-prev)*(s-prev);}
                prev=s;
            }
            float rms=Mathf.Sqrt(sum/samples.Length);
            if(calibration>0){
                calibration-=dt;
                floor=Mathf.Lerp(floor,Mathf.Min(.021f,rms),Mathf.Min(.7f,dt*16));return;
            }
            float gate=profile==null?Mathf.Max(.008f,floor*2.45f):Mathf.Max(profile.gate,floor*2.15f);
            // Reject impulsive knocks, tonal input, speech periodicity and DC.
            bool wind=profile!=null&&profile.wind;
            bool noise=rms>gate&&(wind?
                max<rms*5&&crosses>=3&&crosses<=42&&diff>.00065f*sum&&diff<.035f*sum:
                max<rms*6.6f&&crosses>=9&&crosses<285&&diff>.005f*sum);
            if(noise){
                // A 32 ms gust has few zero crossings. Reject repeating
                // hum by testing longer periods, without mistaking the
                // short-range correlation of a smooth gust for voicing.
                int endLag=wind?338:212;
                for(int lag=wind?44:32;lag<=endLag;lag+=2){
                    float corr=0,x=0,y=0;
                    for(int j=lag;j<samples.Length;j+=2){
                        float a=samples[j]-mean,b=samples[j-lag]-mean;
                        corr+=a*b;x+=a*a;y+=b*b;
                    }
                    if(corr>0&&corr*corr>(wind?.71f:.245f)*x*y){noise=false;break;}
                }
            }
            if(!noise&&rms<gate)floor=Mathf.Lerp(floor,rms,Mathf.Min(1,dt*.84f));
            if(noise){duration+=dt;quiet=0;}
            else if((quiet+=dt)>.045f)duration=0;
            float level=0;
            if(noise&&duration>=.072f)
                level=profile!=null?profile.Map(rms):Mathf.Lerp(.13f,1,Mathf.InverseLerp(gate,.087f+gate,rms));
            float response=level>pressure?26:wind&&level>0?11:34;
            pressure=Mathf.Lerp(pressure,level,1-Mathf.Exp(-dt*response));
            if(pressure<.012f)pressure=0;
        }
    }
    internal static bool ReadMono(AudioClip source,int pos,float[] mono,float[] scratch=null){
        if(source.channels==1)return source.GetData(mono,pos);
        int count=mono.Length*source.channels;
        if(scratch==null||scratch.Length!=count)scratch=new float[count];
        if(!source.GetData(scratch,pos))return false;
        for(int i=0;i<mono.Length;i++)mono[i]=scratch[i*source.channels];
        return true;
    }
    void ToggleMic(){
        if(mic){StopMic();Tell("麦克风已关闭");return;}
        try{
            airflow.profile=BreathProfile.Load();
            if(Microphone.devices.Length>0)air=Microphone.Start(null,true,1,BreathProfile.Rate);
            channels=air&&air.channels>1?new float[buffer.Length*air.channels]:null;
            mic=air!=null;micWait=0;lastPos=-1;airflow.Reset();
        }catch(System.Exception){StopMic();}
        Tell(mic?(airflow.profile==null?"麦克风已开，稍等半秒再吹气":"已载入吹气校准，稍等半秒再吹气"):Page==1?"麦克风不可用，泡泡棒需要麦克风":"麦克风不可用，可按空格哈气");
    }
    void StopMic(){
        if(air){
            try{Microphone.End(null);}catch(System.Exception){}
            Object.Destroy(air);
        }
        mic=false;air=null;breath=0;airflow.Reset();
    }
    void MeterSample(float[] pcm,float dt){
        airflow.Read(pcm,dt);
        if(Page==2&&airflow.pressure>.045f)breath=.128f;
    }
    void ReadBreath(float dt){
        breath-=dt;
        if(Keyboard.current?.spaceKey.isPressed==true)Blow();
        if(!mic)return;
        try{
            int end=Microphone.GetPosition(null);
            micWait+=dt;
            if(micWait>.075f)airflow.pressure=0;
            if(micWait>2){StopMic();Tell("麦克风暂时不可用");return;}
            if(end<=0||end==lastPos)return;
            int stride=lastPos<0?buffer.Length:(end-lastPos+air.samples)%air.samples;
            if(stride<128)return;
            lastPos=end;micWait=0;
            if(!ReadMono(air,(end+air.samples-buffer.Length)%air.samples,buffer,channels)){airflow.Reset();return;}
            MeterSample(buffer,Mathf.Min(.045f,stride/(float)air.frequency));
        }catch(System.Exception){StopMic();Tell("麦克风暂时不可用");}
    }
}
}
