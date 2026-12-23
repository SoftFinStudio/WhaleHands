// SPDX-License-Identifier: LicenseRef-MITNC-1.0
using System;
using System.IO;
using System.Text;
using System.Collections.Generic;
using UnityEngine;

namespace ArPet {
[Serializable]
internal sealed class BreathProfile {
    internal const int Rate=16000;
    internal static string Folder=>Path.Combine(Application.persistentDataPath,"WhaleHandsBreath");
    internal static string Active=>Path.Combine(Folder,"active.json");
    public int version=1;
    public float gate,soft,strong;
    public string session;
    public bool wind;
    internal bool Valid=>version==1&&gate>=.0005f&&soft>gate*1.2f&&strong>=soft*1.18f&&strong<=1;
    internal float Map(float rms){
        if(rms<soft)return Mathf.Lerp(.13f,.37f,Mathf.InverseLerp(gate,soft,rms));
        if(rms<strong)return Mathf.Lerp(.37f,.84f,Mathf.InverseLerp(soft,strong,rms));
        return Mathf.Lerp(.84f,1,Mathf.InverseLerp(strong,strong*1.40f,rms));
    }
    internal static BreathProfile Load(){
        try{
            if(File.Exists(Active)){
                var p=JsonUtility.FromJson<BreathProfile>(File.ReadAllText(Active));
                if(p!=null&&p.Valid)return p;
            }
        }catch(Exception e){Debug.LogWarning("Breath calibration unavailable "+e.Message);}
        return null;
    }
}
}
