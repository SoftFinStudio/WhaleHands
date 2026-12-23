// SPDX-License-Identifier: LicenseRef-MITNC-1.0
using System;
namespace ArPet {
    // Host applications may provide their own UI clips.
    public static class DeskSound {
        public static bool Muted { get; set; }
        public static event Action<string,float> Requested;
        static void Play(string cue,float pitch) { if(!Muted) Requested?.Invoke(cue,pitch); }
        internal static void PlayPullChainSwitch(bool on) => Play(on?"on":"off",1f);
        internal static void PlayClick(float pitch=1f) => Play("click",pitch);
        internal static void PlayChime(float pitch=1f) => Play("chime",pitch);
    }
}
