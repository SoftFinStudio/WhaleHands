// SPDX-License-Identifier: LicenseRef-MITNC-1.0
using UnityEngine;
using static ArPet.DeskArt;
namespace ArPet {
internal sealed partial class Journey {
    AudioSource movingAir,leaves,gardenFoley;
    AudioClip dipNote,popNote,gelPat,gelPeel;
    AudioSource railFoley;
    void GelNote(bool lift){
        if(testing||!railFoley||DeskSound.Muted)return;
        railFoley.panStereo=Mathf.Clamp((slime.Body.position-root.position).x*1.7f,-.65f,.65f);
        railFoley.PlayOneShot(lift?gelPeel:gelPat,lift?.142f:Mathf.Lerp(.135f,.32f,impact*.62f));
    }
    internal bool RailAudioReady=>movingAir&&movingAir.clip&&movingAir.clip.channels==2&&gelPat&&gelPeel;
    AudioClip GardenAudio(string id){
        var clip=Resources.Load<AudioClip>("Journey/Garden/"+id);
        clip.LoadAudioData();return clip;
    }
    AudioSource LoopGarden(string id,float pan){
        var source=Node(root,id).gameObject.AddComponent<AudioSource>();
        source.playOnAwake=false;source.volume=0;source.loop=true;source.panStereo=pan;
        source.clip=GardenAudio(id);
        if(!testing)source.Play();
        return source;
    }
    internal bool GardenAudioReady=>movingAir&&leaves&&movingAir.clip&&leaves.clip&&dipNote&&popNote;
    void WaterSound(bool pop,Vector3 point){
        if(DeskSound.Muted||!gardenFoley||testing)return;
        gardenFoley.panStereo=Mathf.Clamp((point.x-root.position.x)*1.75f,-.6f,.6f);
        gardenFoley.PlayOneShot(pop?popNote:dipNote,pop?.27f:.14f);
    }
    const int TubeCount=5;
    readonly AudioClip[] voices=new AudioClip[TubeCount];
    readonly AudioSource[] resonators=new AudioSource[TubeCount];
    internal bool HasChimeVoices(){
        for(int i=0;i<voices.Length;i++)
            if(!voices[i]||voices[i].frequency<44100||voices[i].length<3||
               voices[i].loadState!=AudioDataLoadState.Loaded)return false;
        return true;
    }
    // One permanent voice per pipe. Play both resonances on the same
    // mixer tick, never select by gesture, direction or impact strength.
    void RingPair(int i,int j,float gain){
        if(DeskSound.Muted)return;
        resonators[i].PlayOneShot(voices[i],gain);
        resonators[j].PlayOneShot(voices[j],gain);
    }
    // Seeded, local synthesis. Only a struck bell, a running stream or a
    // passing railway joint should call attention to the soundscape.
    void Soundscape(){
        if(Page==0||Page==4){
            for(int i=0;i<TubeCount;i++){
                if(!voices[i]){
                    voices[i]=Resources.Load<AudioClip>("Journey/Wind/Air"+i);
                    voices[i].LoadAudioData();
                }
                var voice=resonators[i]=Node(root,"Wind chime "+i).gameObject.AddComponent<AudioSource>();
                voice.playOnAwake=false;
                voice.panStereo=-.34f+Mathf.Cos(PipeAngle(i))*.13f;
                voice.spatialBlend=0;voice.dopplerLevel=0;
            }
        }
        if(Page==1){
            movingAir=LoopGarden("Sprinkle",-.14f);
            leaves=LoopGarden("Balcony",.12f);
            gardenFoley=Node(root,"Dish and bubble").gameObject.AddComponent<AudioSource>();
            dipNote=GardenAudio("Dip");popNote=GardenAudio("Pop");
            return;
        }
        if(Page!=2)return;
        var source=movingAir=Node(root,"Rails").gameObject.AddComponent<AudioSource>();
        source.playOnAwake=false;source.volume=0;source.loop=true;
        source.clip=Resources.Load<AudioClip>("Journey/Rail/Rails");
        railFoley=Node(root,"Jelly").gameObject.AddComponent<AudioSource>();
        railFoley.playOnAwake=false;
        gelPat=Resources.Load<AudioClip>("Journey/Rail/Pat");
        gelPeel=Resources.Load<AudioClip>("Journey/Rail/Peel");
        if(!testing)source.Play();
    }
    void SoundFrame(float dt){
        bool mute=DeskSound.Muted;
        if(Page==0||Page==4){
            foreach(var src in resonators)if(src&&src.mute!=mute)src.mute=mute;
            return;
        }
        if(Page!=1&&Page!=2)return;
        if(!movingAir)return;
        float volume=.26f;
        if(Page==2)railFoley.mute=mute;
        if(Page==1){
            leaves.volume=mute?0:Mathf.MoveTowards(leaves.volume,.052f,dt*.12f);
            gardenFoley.mute=mute;
            volume=Mathf.Max(pouring?Mathf.Lerp(.14f,.34f,tiltFlow):0,tapSpeed*(Filling?.22f:.28f));
            movingAir.panStereo=tapSpeed>.05f?-.4f:Mathf.Clamp((nozzle.position.x-root.position.x)*1.7f,-.55f,.55f);
        }
        movingAir.volume=mute?0:Mathf.MoveTowards(movingAir.volume,volume,dt*1.3f);
    }
}
}
