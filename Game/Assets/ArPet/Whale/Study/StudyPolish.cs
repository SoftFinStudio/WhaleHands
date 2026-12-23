// SPDX-License-Identifier: LicenseRef-MITNC-1.0
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace ArPet.Whale {
    public static class StudyPolish {
        // Project the sole rather than the ankle. When a foot rolls, the
        // contact follows the lower of the heel and the toe into the carpet.
        static Vector4 Sole(Transform foot) {
            Vector3 heel=foot.TransformPoint(0,-.00745f,.00737f);
            Vector3 toe=foot.TransformPoint(0,-.0067f,-.010f);
            Vector3 center=Vector3.Lerp(heel,toe,Mathf.Clamp(.5f+43*(heel.y-toe.y),.12f,.85f));
            return new Vector4(center.x,Mathf.Min(heel.y,toe.y),center.z,1);
        }
        public static void ShoeShadows(WhaleRig rig) {
            Shader.SetGlobalVector("_StudySoleL",Sole(rig.footA));
            Shader.SetGlobalVector("_StudySoleR",Sole(rig.footB));
            Shader.SetGlobalVector("_StudyHip",rig.chest.position-Vector3.up*.027f);
        }

        // Only the study enables this stack. There is no frame history, camera
        // jitter, scaled render target or extra frame of hand prediction.
        public static void Apply(Camera cam, WhaleRig rig) {
            cam.allowMSAA = true;
            var data = cam.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = true;
            data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            data.antialiasingQuality = AntialiasingQuality.Medium;
            if (!rig || rig.GetComponent<StudySurfaceSet>()) return;
            // The PC renderer defaults to SampleSceneProfile. Its Neutral
            // tonemapper compresses already graded Cycles highlights twice.
            // Isolate just this camera from that grading and its vignette.
            var light = new GameObject("Study print colours") { layer = 31 };
            light.transform.SetParent(cam.transform, false);
            var volume = light.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = 100;
            volume.profile.Add<Tonemapping>().mode.Override(TonemappingMode.None);
            volume.profile.Add<Bloom>().intensity.Override(0);
            volume.profile.Add<Vignette>().intensity.Override(0);
            volume.profile.Add<MotionBlur>().intensity.Override(0);
            data.volumeLayerMask |= 1 << light.layer;
            var shader = Resources.Load<Shader>("WhaleStudy/StudyCel");
            if (!shader || !shader.isSupported) {
                Debug.LogWarning("Study surface shader unavailable, retaining the original porcelain.");
                return;
            }
            rig.gameObject.AddComponent<StudySurfaceSet>().Prepare(rig, shader);
        }
    }

    // The original shared print atlases have no mip levels. Build a filtered
    // copy once on the GPU. Keep the shared materials, rig and clips untouched.
    internal sealed class StudySurfaceSet : MonoBehaviour {
        readonly Dictionary<Material, Material> materials = new();
        RenderTexture silk, eyes;
        static RenderTexture Filter(Texture src, string label, Material combine = null) {
            var rt = new RenderTexture(src.width / 2, src.height / 2, 0,
                    RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear) {
                name = label,
                wrapMode = src.wrapMode,
                filterMode = FilterMode.Trilinear,
                useMipMap = true,
                autoGenerateMips = false,
                anisoLevel = 4,
                mipMapBias = -.23f
            };
            rt.Create();
            var old = RenderTexture.active;
            try {
                if (combine) Graphics.Blit(src, rt, combine, combine.FindPass("StudyExpressions"));
                else Graphics.Blit(src, rt);
                rt.GenerateMips();
            } finally {
                RenderTexture.active = old;
            }
            return rt;
        }
        internal void Prepare(WhaleRig rig, Shader shader) {
            foreach (var r in rig.GetComponentsInChildren<SkinnedMeshRenderer>(true)) {
                Material source = r.sharedMaterial;
                if (!source || source.shader.name != "ArPet/Whale/Cel") continue;
                if (!materials.TryGetValue(source, out Material study)) {
                    study = new Material(source) { shader = shader, name = "Study " + source.name };
                    materials.Add(source, study);
                    if (!silk) silk = Filter(source.GetTexture("_Silk"), "Filtered embroidery");
                    if (!eyes) eyes = Filter(source.GetTexture("_Eyes"), "Filtered expressions", study);
                    study.SetTexture("_Silk", silk);
                    study.SetTexture("_Features", eyes);
                }
                r.sharedMaterial = study;
            }
            Debug.Log($"STUDY_POLISH materials={materials.Count} SMAA=Medium atlas={eyes?.width}x{eyes?.height}");
        }
        void OnDestroy() {
            foreach (Material m in materials.Values) Destroy(m);
            if (eyes) { eyes.Release(); Destroy(eyes); }
            if (silk) { silk.Release(); Destroy(silk); }
        }
    }
}
