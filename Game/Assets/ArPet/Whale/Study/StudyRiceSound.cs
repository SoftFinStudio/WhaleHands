// SPDX-License-Identifier: LicenseRef-MITNC-1.0
using UnityEngine;

namespace ArPet.Whale {
    public sealed partial class WhaleStudy {
        // Call on contact edges only. The existing voice-aware toy bus owns
        // playback, per-clip cooldowns, microphone priority and preview logs.
        internal void RiceSound(string kind, Vector3 pos) {
            if (InTransit || ToyGain<=0) return;
            switch (kind) {
                case "take":
                    PlayFoley(StudyFoley.RiceTake,AudioBus.Toys,pos,.161f,1,.28f);
                    break;
                case "scoop":
                    float pitch=1+.024f*Mathf.Sin(global*14.94f);
                    PlayFoley(StudyFoley.RiceScoop,AudioBus.Toys,pos,.174f,pitch,.177f);
                    break;
                case "hat":
                    PlayFoley(StudyFoley.RiceHat,AudioBus.Toys,pos,.222f,1,.42f);
                    break;
                case "tock":
                    PlayFoley(StudyFoley.RiceHat,AudioBus.Toys,pos,.128f,1.26f,.46f);
                    break;
                case "put":
                    PlayFoley(StudyFoley.RicePut,AudioBus.Toys,pos,.161f,1,.34f);
                    break;
            }
        }
    }
}
