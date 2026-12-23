// SPDX-License-Identifier: LicenseRef-MITNC-1.0
using UnityEngine;

namespace ArPet.Whale
{
    /// <summary>
    /// Put this component on the camera of an empty scene. Start the Python
    /// sender separately. No assets, chat, microphone, or character rig needed.
    /// </summary>
    [RequireComponent(typeof(Camera)), DisallowMultipleComponent]
    public sealed class StudyHandPreview : MonoBehaviour
    {
        readonly StudyPaw[] paws = {new StudyPaw {side=0}, new StudyPaw {side=1}};
        WhaleHands hands;
        Camera lens;
        int grabs;
        readonly Color left = new Color(.33f,.86f,.94f);
        readonly Color right = new Color(1f,.72f,.44f);

        void Start()
        {
            lens = GetComponent<Camera>();
            if (GetComponent<WhaleStudy>()) {
                Debug.LogError("Use a separate empty scene for StudyHandPreview.", this);
                enabled=false;
                return;
            }
            transform.position = new Vector3(0,.60f,-.78f);
            transform.LookAt(new Vector3(-.025f,.095f,-.105f));
            lens.orthographic = true;
            lens.orthographicSize = .26f;
            lens.nearClipPlane = .01f;
            lens.clearFlags = CameraClearFlags.SolidColor;
            lens.backgroundColor = new Color(.04f,.07f,.12f);
            if (!TryGetComponent(out hands)) hands = gameObject.AddComponent<WhaleHands>();
            hands.Connect(lens);
        }

        void LateUpdate()
        {
            if (!hands) return;
            float dt = Mathf.Min(.055f,Time.unscaledDeltaTime);
            hands.Tick(dt);
            foreach (var paw in paws) {
                hands.Read(paw,dt);
                if (paw.pressed && !paw.wrapOnly) grabs++;
            }
        }

        Vector2 Point(Vector3 world)
        {
            var p = lens.WorldToScreenPoint(world);
            return new Vector2(p.x,Screen.height-p.y);
        }

        void Line(Vector3 a, Vector3 b, float width)
        {
            var start = Point(a);
            var d = Point(b) - start;
            if (d.sqrMagnitude < .01f) return;
            var matrix = GUI.matrix;
            GUIUtility.RotateAroundPivot(Mathf.Atan2(d.y,d.x)*Mathf.Rad2Deg,start);
            GUI.DrawTexture(new Rect(start.x,start.y-width*.5f,d.magnitude,width),Texture2D.whiteTexture);
            GUI.matrix = matrix;
        }

        void Dot(Vector3 p,float r)
        {
            var at = Point(p);
            GUI.DrawTexture(new Rect(at.x-r,at.y-r,2*r,2*r),Texture2D.whiteTexture,
                ScaleMode.StretchToFill,true,0,Color.white,0,r);
        }

        void OnGUI()
        {
            if (!hands || Event.current.type != EventType.Repaint) return;
            float s = Mathf.Max(.75f,Screen.height/900f);
            var old = GUI.color;
            GUI.color = new Color(.31f,.46f,.60f,.28f);
            for (int k=-6;k<=6;k++) {
                float d=.05f*k;
                Line(new Vector3(d,0,-.34f),new Vector3(d,0,.13f),s);
                Line(new Vector3(-.30f,0,d-.10f),new Vector3(.30f,0,d-.10f),s);
            }
            var label = new GUIStyle(GUI.skin.label) {fontSize=Mathf.RoundToInt(s*21),fontStyle=FontStyle.Bold};
            label.normal.textColor = Color.white;
            GUI.color = Color.white;
            GUI.Label(new Rect(24*s,18*s,Screen.width-40*s,42*s),"WhaleHands    /    Study     +     "+grabs+" pinches",label);
            for (int side=0;side<2;side++) {
                var p = paws[side];
                GUI.color = side==0?left:right;
                string state = !p.tracked?"off":p.wrapOnly?"wrap":p.closed?"pinch":"open";
                GUI.Label(new Rect(24*s+side*190*s,57*s,185*s,40*s),(side==0?"L    ":"R    ")+state,label);
                if(!p.tracked) continue;
                for(int j=1;j<21;j++) Line(p.joints[j%4==1?0:j-1],p.joints[j],3f*s);
                for(int j=0;j<21;j++) Dot(p.joints[j],s*(j%4==0?6.5f:4.5f));
                if(p.closed) { GUI.color=Color.white; Dot(p.pinch,8f*s); }
            }
            GUI.color=old;
        }
    }
}
