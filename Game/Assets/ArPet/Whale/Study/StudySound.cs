// SPDX-License-Identifier: LicenseRef-MITNC-1.0
using UnityEngine;

namespace ArPet.Whale {
    // Names match the CC0, pre-edited one-shots in WhaleFoley. Never use the
    // global listener to scale this room or change volume in another scene.
    internal enum StudyFoley {
        Board0, Board1, Board2, Rug0, Rug1, Rug2, Settle, Cloth, BoardKey,
        LatchOn, LatchOff, Felt, Wood, China, Spring, Button, Page,
        TicketPick, TicketRest, TicketStamp, TicketFlip, TicketSeal,
        Joint0, Joint1, Joint2, TrainDepart, TrainReturn,
        GiftTake, GiftBite, GiftSip, GiftBlock,
        RiceTake, RiceScoop, RiceHat, RicePut
    }

    public sealed partial class WhaleStudy {
        enum AudioBus { Whale, Toys, Room, Interface, Music }
        static readonly string[] busNames = { "大肥鱼", "玩具", "房间", "界面", "音乐" };
        static readonly int[] audioDefaults = { 100, 78, 58, 54, 72 };
        const string AudioKey = "WhaleHands.Source.Sound.v1.";
        readonly int[] levels = (int[])audioDefaults.Clone();
        const int FoleyCount = (int)StudyFoley.RicePut + 1;
        readonly AudioClip[] foley = new AudioClip[FoleyCount];
        readonly float[] availableAt = new float[FoleyCount];
        readonly AudioSource[] players = new AudioSource[7];
        readonly AudioBus[] channels = new AudioBus[7];
        readonly float[] amplitudes = new float[7];
        readonly bool[] raisedSoles = new bool[2];
        bool muted, audioDirty, audioReady, lastTray, lastGuide;
        bool StudyAudioPreview { get; set; }
        float saveAudioAt, whaleLevel = 1, duck = 1, previousStep = -1, lastButton = -1;
        float recordingTime, recordingStart = -1;
        float previewVoiceEnd = -1;
        const float VoiceBed = .84f, RecoverPerSecond = .8f;
        int stepCount, keyCount, previousKit = -1;
        Mode soundMode;

        void InitStudySound() {
            StudyAudioPreview = check && Flag("-studyAudioPreview");
            if (!check) {
                muted = PlayerPrefs.GetInt(AudioKey + "Muted", 0) != 0;
                for (int i = 0; i < levels.Length; i++)
                    levels[i] = Mathf.Clamp(PlayerPrefs.GetInt(AudioKey + (AudioBus)i, audioDefaults[i]), 0, 100);
            }
            for (int i = 0; i < foley.Length; i++) {
                var clip = foley[i] = Resources.Load<AudioClip>("WhaleFoley/" + (StudyFoley)i);
                if (clip) clip.LoadAudioData();
            }
            for (int i = 0; i < players.Length; i++) {
                var source = players[i] = gameObject.AddComponent<AudioSource>();
                source.playOnAwake = false;
                source.spatialBlend = source.dopplerLevel = 0;
                source.priority = 180;
            }
            InitRailSound();
            if (!check || StudyAudioPreview) chatter = new StudyChatter();
            sound.priority = 60;
            audioReady = true;
        }

        void SaveStudySound() {
            if (check || !audioDirty) return;
            PlayerPrefs.SetInt(AudioKey + "Muted", muted ? 1 : 0);
            for (int i = 0; i < levels.Length; i++)
                PlayerPrefs.SetInt(AudioKey + (AudioBus)i, levels[i]);
            PlayerPrefs.Save();
            audioDirty = false;
        }

        void SoundChanged() {
            if (!check) {
                audioDirty = true;
                saveAudioAt = Time.unscaledTime + .6f;
            }
            RefreshStudyVolume();
        }

        void ToggleMute() {
            muted = !muted;
            SoundChanged();
            if (!drawerOpen && !help && !panel && !typing && !voice.Busy && !voice.Recording)
                Hint(muted ? "已静音" : "声音已恢复", 1.8f);
        }

        readonly System.Collections.Generic.List<AudioSource> kitInputs=new(12);

        // Called before the room's existing recorder opens. A held toy normally
        // blocks a lift; also release a lingering blow detector if pickup and
        // release happened in the same update. Never stop a voice recording.
        internal bool PrepareStudyMicrophone() {
            if (check || !audioReady || !voice || voice.Recording || voice.Busy) return false;
            if (bubbles && bubbles.Listening) bubbles.StopBreath();
            if (garden && garden.Listening) garden.StopBreath();
            if (StudyListening) return false;
            SilenceStudySources();
            return true;
        }

        // Set the current local playback levels, never the player's mix or
        // the system listener. If opening the device fails, the normal bus
        // update immediately reapplies those levels. A sustained recording
        // is kept quiet by StudyListening until the owner releases it.
        void SilenceStudySources() {
            StopChatter();
            sound.Stop();
            sound.volume=0;
            if (railBed) railBed.volume=0;
            if (recordSource) recordSource.volume=0;
            foreach (var source in players) if (source) source.volume=0;
            if (kit<0 || !sets[kit]) return;
            sets[kit].GetComponentsInChildren(false,kitInputs);
            foreach (var source in kitInputs) if (source) source.volume=0;
            kitInputs.Clear();
        }

        // This only reads the current owner of each recorder. No extra query
        // to the microphone, no inference from the hand or the device list.
        bool StudyListening => voice && voice.Recording || bubbles && bubbles.Listening ||
                               garden && garden.Listening;
        bool Audible => audioReady && (!check || StudyAudioPreview) && !muted && !StudyListening;
        float Level(AudioBus bus) => Audible ? levels[(int)bus] * .01f * (bus == AudioBus.Whale ? 1 : duck) : 0;
        public float MusicGain => Level(AudioBus.Music);
        internal float ToyGain => Level(AudioBus.Toys);

        void SetWhaleVolume(float v) {
            whaleLevel = v;
            sound.volume = v * Level(AudioBus.Whale);
            if (sound.volume <= 0 || !sound.clip) return;
            duck = VoiceBed;
            if (StudyAudioPreview) {
                // Offline capture drives the same game clock faster or slower
                // than DSP time. With -noaudio the source may never be playing.
                // Use sample boundaries for both replay and log-only passes.
                previewVoiceEnd = global + sound.clip.samples /
                    (Mathf.Max(1, sound.clip.frequency) * Mathf.Max(.01f, Mathf.Abs(sound.pitch)));
            }
        }

        static float PreviewBed(float now, float end) =>
            Mathf.Clamp(VoiceBed + (now - end) * RecoverPerSecond, VoiceBed, 1);

        void RefreshStudyVolume() {
            if (!audioReady) return;
            bool quiet = !Audible;
            if (quiet || levels[(int)AudioBus.Whale] == 0) {
                StopChatter();
                if (sound.isPlaying) sound.Stop();
                previewVoiceEnd = -1;
            }
            sound.volume = whaleLevel * Level(AudioBus.Whale);
            RefreshRailBed();
            for (int i = 0; i < players.Length; i++) {
                var player = players[i];
                if (!player.isPlaying) continue;
                if (quiet) player.Stop();
                else player.volume = amplitudes[i] * Level(channels[i]);
            }
        }

        // A short material transient never steals the actor's voice or
        // retriggers at the physics substep rate when something is touching.
        static bool ClaimSound(float now, float pause, ref float allowed) {
            if (now < allowed) return false;
            allowed = now + pause;
            return true;
        }

        void PlayFoley(StudyFoley note, AudioBus bus, Vector3 point, float volume, float pitch = 1, float pause = .11f) {
            int index = (int)note;
            float gain = Level(bus);
            if (gain <= 0 || volume <= 0 || !foley[index] || !ClaimSound(global, pause, ref availableAt[index])) return;
            for (int i = 0; i < players.Length; i++) {
                var source = players[i];
                if (source.isPlaying) continue;
                source.clip = foley[index];
                channels[i] = bus;
                amplitudes[i] = Mathf.Clamp01(volume);
                source.volume = amplitudes[i] * gain;
                source.pitch = Mathf.Clamp(pitch, .8f, 1.25f);
                source.panStereo = bus == AudioBus.Interface ? 0 :
                    Mathf.Clamp((cam.WorldToViewportPoint(point).x - .5f) * 1.07f, -.48f, .48f);
                source.Play();
                if (StudyAudioPreview)
                    Debug.Log($"STUDY_AUDIO t={global:F4} clip={note} volume={source.volume:F4} pan={source.panStereo:F3} pitch={source.pitch:F3}");
                return;
            }
        }

        internal void ToySound(StudyFoley note, Vector3 point, float volume = .205f, float pitch = 1) =>
            PlayFoley(note, AudioBus.Toys, point, volume, pitch);

        // Physical contact, separate from any vocal reaction. The small
        // second bite and the swallow are integral parts of the clips.
        internal void GiftSound(string kind, Vector3 at) {
            if (InTransit || StudyListening) return;
            switch (kind) {
                case "take": ToySound(StudyFoley.GiftTake,at,.124f); break;
                case "feed": ToySound(StudyFoley.GiftBite,at,.237f); break;
                case "cup": ToySound(StudyFoley.GiftSip,at,.208f); break;
                case "block": ToySound(StudyFoley.GiftBlock,at,.216f); break;
            }
        }

        void RoomRustle(Vector3 at) => PlayFoley(StudyFoley.Cloth, AudioBus.Room, at, .162f, 1, .45f);

        void RoomSwitch(bool on, Vector3 at) =>
            PlayFoley(on ? StudyFoley.LatchOn : StudyFoley.LatchOff, AudioBus.Room, at, .188f);

        void PanelSound(bool turnPage = false) {
            if (!ClaimSound(global, .145f, ref lastButton)) return;
            PlayFoley(turnPage ? StudyFoley.Page : StudyFoley.Button, AudioBus.Interface, default, turnPage ? .158f : .154f);
        }

        // Take the lower of toe and heel, using the same local points as the
        // contact shadow. The two small thresholds reject rocking on one sole.
        static bool SoleTouch(float clearance, ref bool airborne, bool strolling = false) {
            // The walk lifts by just under 3 mm and eases in slowly. The
            // faster gaits pass through 1 mm within the sample's attack.
            if (clearance > .0021f) airborne = true;
            if (clearance > (strolling ? .00024f : .00114f) || !airborne) return false;
            airborne = false;
            return true;
        }

        void WalkFoley(int side, Transform foot) {
            var heel = foot.TransformPoint(0, -.00745f, .00737f);
            var toe = foot.TransformPoint(0, -.0067f, -.010f);
            var contact = heel.y < toe.y ? heel : toe;
            // When straddling the rug edge, the animated sole uses the rig's
            // floor; the surface under this particular shoe sets the timbre.
            float floor = FloorHeight(contact);
            bool stroll = mode == Mode.Walk && !approaching;
            if (!SoleTouch(contact.y - rig.transform.position.y, ref raisedSoles[side], stroll) || global - previousStep < .115f) return;
            previousStep = global;
            bool cloth = floor > .001f;
            int variant = (stepCount + stepCount / 4) % 3;
            var note = (StudyFoley)((int)(cloth ? StudyFoley.Rug0 : StudyFoley.Board0) + variant);
            float pitch = 1 + .022f * ((stepCount * 3) % 5 - 2);
            stepCount++;
            PlayFoley(note, AudioBus.Room, contact, (cloth ? .118f : .156f) * (mode == Mode.Walk ? .81f : 1), pitch, .105f);
        }

        void TickStudySound(float dt) {
            if (!audioReady) return;
            if (audioDirty && Time.unscaledTime >= saveAudioAt) SaveStudySound();
            if (!voice.Recording) recordingStart = -1;
            else if (recordingStart < 0) recordingStart = Time.unscaledTime;
            recordingTime = recordingStart < 0 ? 0 : Mathf.Min(30, Time.unscaledTime - recordingStart);
            if (StudyListening) duck = 0;
            else if (StudyAudioPreview && previewVoiceEnd >= 0 && levels[(int)AudioBus.Whale] > 0)
                duck = PreviewBed(global, previewVoiceEnd);
            else if (!StudyAudioPreview && sound.isPlaying && levels[(int)AudioBus.Whale] > 0) duck = VoiceBed;
            else duck = Mathf.MoveTowards(duck, 1, Mathf.Max(0, dt) * RecoverPerSecond);
            RefreshStudyVolume();
            TickRailSound(dt);

            if (RunningForBall || mode == Mode.Walk || mode == Mode.Run || mode == Mode.Return ||
                mode == Mode.ToWindow || mode == Mode.FromWindow) {
                WalkFoley(0, rig.footA);
                WalkFoley(1, rig.footB);
            } else raisedSoles[0] = raisedSoles[1] = false;
            if ((soundMode == Mode.Air || soundMode == Mode.Held) && (mode == Mode.Fall || mode == Mode.Settle))
                PlayFoley(mode == Mode.Fall ? StudyFoley.Settle : StudyFoley.Rug1, AudioBus.Room, pos,
                          mode == Mode.Fall ? .285f : .105f);
            if (soundMode == Mode.Hop && mode != Mode.Hop) RoomRustle(pos);
            if (soundMode == Mode.WindowDown && mode == Mode.FromWindow)
                PlayFoley(StudyFoley.Board1, AudioBus.Room, pos, .141f);
            soundMode = mode;

            // Use the very same key edge that lowered the hand.
            if (mode == Mode.Desk && voice.State == "working" && boardClick>=0) {
                PlayFoley(StudyFoley.BoardKey, AudioBus.Room, boardTarget[boardClick], .105f,
                    .96f + .025f * (keyCount++ % 4), .09f);
            }
            if (food && lastTray != food.TrayOpen) {
                lastTray = food.TrayOpen;
                ToySound(StudyFoley.China, food.Snack, lastTray ? .12f : .083f, lastTray ? 1 : .91f);
            }
            if (lastGuide != help) { lastGuide = help; PanelSound(true); }
            if (kit != previousKit) { previousKit = kit; PanelSound(); }
        }
    }
}
