// SPDX-License-Identifier: LicenseRef-MITNC-1.0
using System;
using System.IO;
using System.Net;
using System.Text;
using System.Collections;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace ArPet.Whale {
 public sealed class StudyVoice:MonoBehaviour {
    [Serializable] public sealed class Job {
        public string state="",text="",result="",error="",category="",sources="";
        public bool asr,searched;
    }
    internal StudyChatSettings Settings {get;private set;}
    readonly StudyDeepSeek client=new();
    public Job job=new();
    public string State=>job.state;
    public bool Busy=>State=="recognizing"||State=="thinking"||State=="pending"||State=="working";
    public bool Ready=>Settings!=null&&!string.IsNullOrWhiteSpace(Settings.Key);
    public bool CanListen=>Ready&&transcriber;
    public bool Recording=>mic;
    public float Level{get;private set;}
    public string Notice{get;private set;}
    public float NoticeUntil{get;private set;}
    string token,context="",lastEvent="";
    bool transcriber,preview;
    AudioClip mic;
    string device;
    float began;
    readonly float[] peak=new float[256];
    CancellationTokenSource turn;
    void Awake(){
        string[] args=Environment.GetCommandLineArgs();
        preview=Array.IndexOf(args,"-studyCheck")>=0||Array.IndexOf(args,"-studyUI")>=0||Array.IndexOf(args,"-studyDisplayCheck")>=0;
        Settings=new StudyChatSettings(preview);
        Settings.Changed+=Clear;
        if(!preview)token=Environment.GetEnvironmentVariable("WHALE_VOICE_TOKEN");
    }
    IEnumerator Start(){
        if(string.IsNullOrEmpty(token))yield break;
        var t=Task.Run(()=>LocalSpeech(null,token));
        while(!t.IsCompleted)yield return null;
        if(t.Status==TaskStatus.RanToCompletion){
            var health=Decode(t.Result);
            transcriber=health!=null&&health.asr&&health.state=="ready";
        }
    }
    internal bool SpeechAvailable=>transcriber;
    internal void Describe(bool train,int bond,bool hat,int satiety,string ev=""){
        if(!Settings.IncludeRoom)return;
        string activity=ev switch {
            "space"=>"刚往旁边挪了挪","fall"=>"刚摔坐了一下","vinyl"=>"刚放了唱片",
            "poke"=>"刚被轻轻戳了戳","eat" or "feed"=>"刚吃了点心","rice" or "rice_eat"=>"刚吃了米饭",
            "pat"=>"刚被摸了摸头","basin"=>"刚戴上了铁盆","off"=>"刚把铁盆放下","stamp"=>"刚盖了一枚车票章",
            "snack"=>"刚吃了点心","butterfly"=>"刚看见蝴蝶","wake"=>"刚从窗边睡醒",
            "cup"=>"刚喝了水","ball"=>"刚和你玩过球","train"=>"刚搭上列车",_=>null
        };
        if(activity!=null)lastEvent=activity;
        context="你在"+(train?"黄昏列车":"海边书房")+"，饱食度 "+satiety+"/100，好感度 "+bond+"/100"
            +(hat?"，头上戴着空铁盆":"")+"。"+lastEvent;
    }
    internal void Clear(){
        turn?.Cancel();
        client.Clear();
        context=lastEvent="";
        job=new Job();
    }
    void OnDisable(){End(false);turn?.Cancel();}
    void OnDestroy(){Settings?.Dispose();}
    public void Message(string text,float seconds=3f){Notice=text;NoticeUntil=Time.unscaledTime+seconds;}
    public void Begin(){
        if(!CanListen||Busy||mic)return;
        try{
            var devices=Microphone.devices;
            if(devices.Length==0){Message("未找到麦克风");return;}
            device=null;
            mic=Microphone.Start(device,false,30,16000);
            began=Time.unscaledTime;Level=0;
            if(!mic)Message("未能开启麦克风");
        }catch(Exception){Message("麦克风不可用");}
    }
    void Update(){
        if(!mic)return;
        int offset=Microphone.GetPosition(device);
        if(Time.unscaledTime-began>29.8f){End(false);Message("超过 30 秒，录音已取消");return;}
        if(offset>peak.Length){
            mic.GetData(peak,offset-peak.Length);
            float m=0;
            foreach(float f in peak)m=Mathf.Max(m,Mathf.Abs(f));
            Level=Mathf.Max(Level*.88f,Mathf.Clamp01(m*6));
        }
    }
    static byte[] Wav(AudioClip clip,int n){
        float[] data=new float[n*clip.channels];clip.GetData(data,0);
        int count=(int)((long)n*16000/clip.frequency);
        using var stream=new MemoryStream(44+count*2);
        using var writer=new BinaryWriter(stream);
        writer.Write(Encoding.ASCII.GetBytes("RIFF"));writer.Write(36+count*2);
        writer.Write(Encoding.ASCII.GetBytes("WAVEfmt "));writer.Write(16);
        writer.Write((short)1);writer.Write((short)1);writer.Write(16000);writer.Write(32000);
        writer.Write((short)2);writer.Write((short)16);
        writer.Write(Encoding.ASCII.GetBytes("data"));writer.Write(count*2);
        for(int i=0;i<count;i++){
            int j=(int)((long)i*clip.frequency/16000)*clip.channels;
            float a=0;for(int c=0;c<clip.channels;c++)a+=data[j+c];
            writer.Write((short)(Mathf.Clamp(a/clip.channels,-1,1)*32767));
        }
        return stream.ToArray();
    }
    public void End(bool submit){
        if(!mic)return;
        var clip=mic;
        try{
            int n=Microphone.GetPosition(device);
            Microphone.End(device);
            mic=null;
            if(submit&&n>clip.frequency*.32f)Submit("/voice",Wav(clip,n));
        }catch(Exception){Message("这次没听清。");}
        finally{mic=null;Destroy(clip);}
    }
    // Only a mono WAV goes to the optional loopback recognizer. The DeepSeek
    // credential never crosses the bridge, and no voice bytes leave the PC.
    static string LocalSpeech(byte[] data,string key){
        var r=(HttpWebRequest)WebRequest.Create("http://127.0.0.1:17866"+(data==null?"/health":"/voice"));
        r.Proxy=null;r.AllowAutoRedirect=false;r.KeepAlive=false;
        r.Timeout=r.ReadWriteTimeout=data==null?8000:60000;
        r.Headers["X-Whale-Token"]=key;
        if(data!=null){
            r.Method="POST";r.ContentType="audio/wav";r.ContentLength=data.Length;
            using var input=r.GetRequestStream();input.Write(data,0,data.Length);
        }
        using var response=r.GetResponse();
        using var reader=new StreamReader(response.GetResponseStream(),Encoding.UTF8);
        var buffer=new char[16385];int n=reader.ReadBlock(buffer,0,buffer.Length);
        return n<buffer.Length?new string(buffer,0,n):null;
    }
    static Job Decode(string text){
        try{return string.IsNullOrEmpty(text)?null:JsonUtility.FromJson<Job>(text);}
        catch(ArgumentException){return null;}
    }
    public void Text(string text){
        if(!preview&&Ready&&!Recording&&!Busy&&!string.IsNullOrWhiteSpace(text))
            StartCoroutine(Chat(text.Trim(),null,null));
    }
    public void Submit(string path,byte[] data){
        if(path=="/voice"&&!preview&&CanListen&&!Recording&&!Busy&&data!=null)
            StartCoroutine(Chat(null,data,null));
    }
    public void AtDesk(){if(State=="pending")job.state="working";}
    // An isolated fixture exercises both routes, without dialing a provider.
    internal void CheckReply(string text,StudyDeepSeek.Answer answer){
        if(preview&&!Busy&&answer!=null)StartCoroutine(Chat(text,null,answer));
    }
    IEnumerator Chat(string text,byte[] wav,StudyDeepSeek.Answer sample){
        var current=job=new Job{state=wav==null?"thinking":"recognizing",text=text??""};
        NoticeUntil=-1;
        using var cancel=new CancellationTokenSource();
        turn=cancel;
        try{
            if(wav!=null){
                var t=Task.Run(()=>LocalSpeech(wav,token));
                while(!t.IsCompleted&&current==job)yield return null;
                if(current!=job)yield break;
                var parsed=t.Status==TaskStatus.RanToCompletion?Decode(t.Result):null;
                wav=null;
                if(parsed?.state=="empty"){current.state="empty";yield break;}
                if(parsed?.state!="done"||string.IsNullOrWhiteSpace(parsed.text)){
                    current.error="刚才没听清。";current.state="error";yield break;
                }
                current.text=text=parsed.text.Trim();current.state="thinking";
            }
            string key=Settings.Key;
            if(sample==null&&(text.Length>4000||text.Contains("\0")||System.Text.RegularExpressions.Regex.IsMatch(text,@"(?i)sk-[a-z0-9_-]{12,}")||(!string.IsNullOrEmpty(key)&&text.Contains(key)))){
                current.error="消息太长或包含密钥，请修改后再发。";current.state="error";yield break;
            }
            string persona=Settings.Persona+"\n本机日期为"+DateTime.Now.ToString("yyyy-MM-dd")+"。不要推测所在城市。";
            if(Settings.IncludeRoom&&context.Length>0)persona+="\n仅供参考，别主动报数值。"+context;
            bool web=Settings.Web;
            if(!web)persona+="\n本次关闭联网。请勿声称查过网页。";
            int search=0;
            var task=sample!=null?Task.FromResult(sample):Task.Run(()=>client.Reply(key,persona,text,web,
                ()=>Interlocked.Exchange(ref search,1),cancel.Token));
            yield return null;
            while(current==job&&!task.IsCompleted&&Volatile.Read(ref search)==0)yield return null;
            if(current!=job)yield break;
            // The provider may finish before the walk starts. Keep the answer
            // private until she has actually sat down and tapped the keys.
            if(Volatile.Read(ref search)!=0||task.Status==TaskStatus.RanToCompletion&&task.Result.searched){
                current.searched=true;current.state="pending";
                while(current==job&&State=="pending")yield return null;
                if(current!=job)yield break;
                float seated=Time.unscaledTime;
                while(current==job&&(!task.IsCompleted||Time.unscaledTime-seated<.88f))yield return null;
            }
            if(current!=job)yield break;
            var a=task.Status==TaskStatus.RanToCompletion?task.Result:null;
            if(a==null||!string.IsNullOrEmpty(a.error)||string.IsNullOrWhiteSpace(a.text)){
                current.error=string.IsNullOrWhiteSpace(a?.error)?"我没收到完整的回答。稍后再试吧。":a.error;
                current.state="error";
            }else{
                current.result=a.text.Trim();current.sources=a.sources??"";current.state="done";
            }
        }finally{if(turn==cancel)turn=null;}
    }
 }
}
