// SPDX-License-Identifier: LicenseRef-MITNC-1.0
using UnityEngine;

namespace ArPet.Whale {
    // Positions here use the same metre scale as the tracked finger bones and the room.
    public sealed class StudyFeeding : MonoBehaviour {
        const string SaveKey = "WhaleHands.Source.Affection.v1";
        const string SatietyKey = "WhaleHands.Source.Satiety.v1";
        const int StartValue = 30;
        const float Floor = .00162f;
        const float TrayZ = -.233f;
        const float Left = -.106f;
        const float Spacing = .054f;

        sealed class SnackState {
            public string id;
            public readonly Transform[] crumbs = new Transform[4];
            public Transform item;
            public Vector3 rest;
            public StudyPaw holder;
            public float lost, near, time;
            public bool tasted;
            public Vector3 from;
            public enum State { Ready, Held, Eating, Refill, Return }
            public State phase;
        }
        sealed class Heart {
            public Transform icon;
            public float age, drift, size;
            public bool crown;
            public Vector3 source;
        }
        readonly SnackState[] snacks = new SnackState[4];
        readonly Heart[] hearts = new Heart[12];
        readonly float[] reach = new float[2];
        static readonly int[] Thresholds = { 0, 15, 40, 65, 90, 100 };
        static readonly string[] Stages = { "初见", "熟悉", "亲近", "信赖", "挚友" };
        static readonly Vector3 TrayCenter = new Vector3(Left + Spacing * 1.5f, Floor, TrayZ);
        readonly Transform[] sparkles = new Transform[9];
        Transform tray;
        float trayReveal, stageEnd, sparkleEnd;
        Vector3 sparkleSource;
        bool milestone;

        public bool TrayOpen { get; private set; }
        internal bool AtLips {
            get {
                if (!TrayOpen) return false;
                foreach (var snack in snacks) {
                    if (snack.phase == SnackState.State.Eating ||
                        snack.phase == SnackState.State.Held && snack.near > 0) return true;
                }
                return false;
            }
        }
        public int StageIndex {
            get {
                int i = Stages.Length - 1;
                while (i > 0 && points < Thresholds[i]) i--;
                return i;
            }
        }
        public string StageName => Stages[StageIndex];
        public int NextStage => Thresholds[StageIndex + 1];
        public float StageProgress => Mathf.InverseLerp(Thresholds[StageIndex], NextStage, points);
        const float StageSeconds = 1.55f / WhaleStudy.MotionRate;
        public float StageUp01 => Mathf.Clamp01((stageEnd - clock) / StageSeconds);

        WhaleStudy room;
        TeaService visuals;
        int nextHeart, points = StartValue;
        float clock, nextPet, nextPlay, nextFeed, nextHurt, saveAfter;
        bool dirty;
        internal readonly StudySatiety stomach = new StudySatiety();
        internal float EatenAt { get; private set; } = -10;
        internal int LastGain { get; private set; }
        public int Satiety => stomach.Value;
        public string SatietyName => stomach.Name;
        bool saveProgress, paused;
        double snapshotAt;
        static long Utc => System.DateTimeOffset.UtcNow.ToUnixTimeSeconds();

        internal int Taste(string id) {
            LastGain = stomach.Eat(id);
            EatenAt = Time.unscaledTime;
            // Coalesce the three rice bites into one disk flush after the meal.
            // OnDisable and pause still commit any interrupted dinner.
            if (saveProgress && LastGain > 0) { dirty = true; saveAfter = clock + 1.5f; }
            return LastGain;
        }
        internal bool BeforeSnack {
            get {
                foreach (var item in snacks)
                    if (item.phase == SnackState.State.Eating && !item.tasted) return true;
                return false;
            }
        }
        public int Affection => points;
        public float Affection01 => points * .01f;
        public Vector3 Snack => snacks[0].item.position;

        public void Init(WhaleStudy study) {
            room = study;
            saveProgress = !room.Testing;
            if (saveProgress) {
                points = Mathf.Clamp(PlayerPrefs.GetInt(SaveKey, StartValue), 0, 100);
                stomach.Restore(PlayerPrefs.GetString(SatietyKey, ""), Utc, Time.realtimeSinceStartupAsDouble);
                dirty = true;
                saveAfter = .8f;
            }

            visuals = new TeaService(transform);
            tray = visuals.Tray(TrayCenter);
            for (int i = 0; i < snacks.Length; i++) {
                var item = visuals.Food(i, out float height);
                var rest = new Vector3(Left + i * Spacing, Floor + .0068f + height, TrayZ);
                snacks[i] = new SnackState { id = "food" + i, item = item, rest = rest };
                item.SetParent(tray, false);
                item.localPosition = rest - TrayCenter;
                for (int j = 0; j < snacks[i].crumbs.Length; j++) {
                    var piece = snacks[i].crumbs[j] = visuals.Crumb(i);
                    piece.gameObject.SetActive(false);
                }
            }
            tray.gameObject.SetActive(false);
            for (int i = 0; i < sparkles.Length; i++) {
                sparkles[i] = visuals.Sparkle();
                sparkles[i].gameObject.SetActive(false);
            }
            for (int i = 0; i < hearts.Length; i++) {
                hearts[i] = new Heart { icon = visuals.Heart() };
                hearts[i].icon.gameObject.SetActive(false);
            }
        }

        public void SetTray(bool show) {
            if (show == TrayOpen) return;
            TrayOpen = show;
            reach[0] = reach[1] = 0;
            // Closing the service must not hide mood effects, grant a bite, or
            // instantly refill a plate that was just emptied.
            if (!show) {
                foreach (var food in snacks) {
                    if (food.phase == SnackState.State.Eating) {
                        foreach (var piece in food.crumbs) piece.gameObject.SetActive(false);
                        food.item.gameObject.SetActive(false);
                        food.phase = SnackState.State.Refill;
                        food.time = 0;
                    } else if (food.phase != SnackState.State.Refill) ResetPlate(food);
                }
            }
            PresentTray(0);
        }
        static void ResetPlate(SnackState food) {
            Release(food);
            foreach (var c in food.crumbs) c.gameObject.SetActive(false);
            food.item.gameObject.SetActive(true);
            food.item.localPosition = food.rest - TrayCenter;
            food.item.localRotation = Quaternion.identity;
            food.item.localScale = Vector3.one;
            food.phase = SnackState.State.Ready;
        }
        void PresentTray(float dt) {
            float goal = TrayOpen ? 1 : 0;
            if (trayReveal == goal && tray.gameObject.activeSelf == TrayOpen) return;
            trayReveal = Mathf.MoveTowards(trayReveal, goal, dt / (TrayOpen ? .21f : .16f));
            bool visible = TrayOpen || trayReveal > 0;
            if (tray.gameObject.activeSelf != visible) tray.gameObject.SetActive(visible);
            float t = trayReveal;
            float pop = 1 + (t - 1) * (t - 1) * (2.35f * t - 1);
            tray.localScale = Vector3.one * Mathf.Max(.001f, pop);
            tray.position = TrayCenter + Vector3.up * (.042f * t * (1 - t));
        }

        // Repeated contacts from several joints in one stroke are a single interaction.
        // Feeding has its own cooldown so a pat doesn't cancel the reward for a snack.
        public void Respond(string kind, Vector3 contact, float power01, bool nourishing = true) {
            int delta;
            switch (kind) {
                case "pet":
                    if (clock < nextPet) return;
                    nextPet = clock + 1.55f;
                    delta = 2;
                    break;
                case "rice":
                case "feed":
                    if (clock < nextFeed) return;
                    nextFeed = clock + 1.2f;
                    if (!nourishing) return;
                    delta = kind=="rice" ? 6 : 4;
                    break;
                case "spring":
                case "ticket":
                case "flower":
                case "butterfly":
                case "ball":
                case "ring":
                case "block":
                case "cup":
                case "bubble":
                    if (clock < nextPlay || power01 < .12f) return;
                    nextPlay = clock + 4.8f;
                    delta = 1;
                    break;
                case "punch":
                case "slap":
                    if (clock < nextHurt) return;
                    nextHurt = clock + .9f;
                    nextPet = Mathf.Max(nextPet, clock + .55f);
                    delta = kind == "punch" ? -4 : -5 - Mathf.RoundToInt(Mathf.Clamp01(power01) * 2f);
                    break;
                case "love":
                    FloatHearts(contact, 2);
                    return;
                default:
                    return;
            }
            int before = points, previousStage = StageIndex;
            points = Mathf.Clamp(points + delta, 0, 100);
            if (delta > 0) {
                bool advance = StageIndex > previousStage || (before < 100 && points == 100);
                if (advance) {
                    stageEnd = clock + StageSeconds;
                    FloatHearts(contact, 5, true);
                    Celebrate(true);
                } else {
                    int count = delta >= 4 ? 3 : delta;
                    if (StageIndex >= 2 && kind == "pet") count++;
                    FloatHearts(contact, count);
                    if (StageIndex >= 3 && (kind == "feed" || kind == "rice" || StageIndex == 4) && clock > sparkleEnd)
                        Celebrate(false);
                }
            } else {
                // Don't show hearts while she recoils, even if the other hand
                // just gave her a treat on the preceding frame.
                StopCelebration();
            }
            if (before == points) return;
            if (room.Testing) return;
            PlayerPrefs.SetInt(SaveKey, points);
            dirty = true;
            saveAfter = clock + .7f;
        }
        void Flush() {
            if (!saveProgress || paused) return;
            double now = Time.realtimeSinceStartupAsDouble;
            stomach.Observe(now);
            PlayerPrefs.SetString(SatietyKey, stomach.Save(Utc));
            PlayerPrefs.Save();
            snapshotAt = now + 300;
            dirty = false;
        }
        void OnApplicationPause(bool pause) {
            if (!saveProgress || pause == paused) return;
            if (pause) Flush();
            else stomach.Restore(PlayerPrefs.GetString(SatietyKey, ""), Utc, Time.realtimeSinceStartupAsDouble);
            paused = pause;
        }
        void OnDisable() { Flush(); }
        void OnDestroy() { visuals?.Dispose(); }

        void StopCelebration() {
            foreach (var h in hearts) { h.size = 0; h.icon.gameObject.SetActive(false); }
            foreach (var s in sparkles) s.gameObject.SetActive(false);
            stageEnd = sparkleEnd = 0;
        }
        void Celebrate(bool stageUp) {
            milestone = stageUp;
            sparkleEnd = clock + (stageUp ? 1.55f : .95f);
            sparkleSource = room.PetHead;
        }
        void Twinkle() {
            if (sparkleEnd <= 0) return;
            var camera = room.cam.transform;
            float t = 1 - Mathf.Clamp01((sparkleEnd - clock) / (milestone ? 1.55f : .95f));
            for (int j = 0; j < sparkles.Length; j++) {
                var s = sparkles[j];
                float f = Mathf.Clamp01((t - (j % 3) * .087f) * 1.24f);
                bool active = f > 0 && f < 1 && (milestone || j % 3 == 0);
                if (s.gameObject.activeSelf != active) s.gameObject.SetActive(active);
                if (!active) continue;
                float angle = (j-4) * .46f + .24f * f;
                float radius = .058f + f * .048f;
                Vector3 pos = sparkleSource + camera.right * (radius * Mathf.Sin(angle))
                    + camera.up * (.008f + radius * Mathf.Cos(angle)) - camera.forward * .032f;
                s.SetPositionAndRotation(pos, camera.rotation * Quaternion.Euler(0, 0, j * 23 + f * 97));
                s.localScale = Vector3.one * Mathf.Sin(f * Mathf.PI) * (.77f + .26f * Mathf.Sin(j + f * 14));
            }
            if (t >= 1) sparkleEnd = 0;
        }
        void FloatHearts(Vector3 contact, int count, bool crown = false) {
            Vector3 start = room.PetHead;
            start.y = Mathf.Clamp(contact.y + .002f, start.y + .042f, start.y + .055f);
            Vector3 right = room.cam.transform.right;
            float side = Vector3.Dot(right, contact - start) < 0 ? -1 : 1;
            start += .017f * side * right - .009f * room.cam.transform.forward;
            for (int i = 0; i < count; i++) {
                var heart = hearts[nextHeart++ % hearts.Length];
                heart.icon.gameObject.SetActive(false);
                heart.crown = crown;
                if (crown) {
                    heart.age = -.078f * Mathf.Abs(i - 2);
                    heart.source = room.PetHead + Vector3.up * .041f;
                    heart.drift = (i - 2) * .029f;
                    heart.size = 1.16f - .2f * Mathf.Abs(i-2);
                    continue;
                }
                heart.age = -.126f * i;
                heart.source = start;
                heart.size = (i == 0 ? 1 : i == 1 ? .76f : .57f) * (.9f + StageIndex * .055f);
                heart.drift = side * (i == 0 ? .016f : i == 1 ? -.023f : .043f);
            }
        }
        void AnimateHearts(float dt) {
            Twinkle();
            var camera = room.cam.transform;
            foreach (var heart in hearts) {
                if (heart.size <= 0) continue;
                heart.age += dt;
                float t = heart.age / (heart.crown ? 1.36f : 1.12f);
                if (t < 0) continue;
                if (t >= 1) {
                    heart.icon.gameObject.SetActive(false);
                    heart.size = 0;
                    continue;
                }
                if (!heart.icon.gameObject.activeSelf) heart.icon.gameObject.SetActive(true);
                float wave = Mathf.Sin(8 * t + heart.drift * 120);
                float pop = Mathf.SmoothStep(0, 1, t * 9) * Mathf.SmoothStep(0, 1, (1-t) * 3.8f);
                var p = heart.source + Vector3.up * (.009f + .075f * t)
                    + camera.right * (.004f * wave + heart.drift * (.4f + t));
                if (heart.crown) {
                    float fan = Mathf.SmoothStep(0, 1, t * 2.8f);
                    p = heart.source + camera.right * (heart.drift * fan)
                        + Vector3.up * (.012f + (.049f - Mathf.Abs(heart.drift) * .48f) * fan + .026f * t)
                        - camera.forward * .023f;
                }
                heart.icon.SetPositionAndRotation(p, camera.rotation * Quaternion.Euler(0, wave * 12, -wave * 9));
                heart.icon.localScale = Vector3.one * (pop * heart.size * (1 + .105f * Mathf.Sin(17 * t)));
            }
        }

        public void Tick(float dt) {
            clock += dt;
            if (saveProgress && !paused) {
                double now = Time.realtimeSinceStartupAsDouble;
                stomach.Observe(now);
                if (dirty ? clock >= saveAfter : now >= snapshotAt) Flush();
            }
            if (room.ResetItems) {
                foreach (var food in snacks) ResetPlate(food);
                StopCelebration();
                reach[0] = reach[1] = 0;
                return;
            }
            AnimateHearts(dt);
            PresentTray(dt);
            if (TrayOpen && trayReveal >= 1) ReadTrayInput(dt);
            foreach (var food in snacks) Advance(food, dt);
        }
        void ReadTrayInput(float dt) {
            foreach (var hand in room.paws) {
                // A pinch may start just above a small fruit. Give the tracked
                // fingers a short approach, but never re-grab without reopening.
                int side = hand.side;
                if (!hand.tracked || !hand.closed || hand.held != null || !hand.Picking) { reach[side] = 0; continue; }
                if (hand.pressed) reach[side] = .11f;
                if (reach[side] <= 0) continue;
                TryTake(hand);
                reach[side] = hand.held != null || hand.mouse ? 0 : reach[side] - dt;
            }
        }

        void TryTake(StudyPaw hand) {
            SnackState choice = null;
            float range = hand.mouse ? .026f : .039f;
            foreach (var food in snacks) {
                if (food.phase != SnackState.State.Ready) continue;
                float d = Vector3.Distance(hand.pinch, food.rest);
                if (hand.mouse) {
                    // A click on the raised top of a pudding projects past the plate on the floor.
                    var ray = room.cam.ScreenPointToRay(room.cam.WorldToScreenPoint(hand.pinch));
                    d = Vector3.Cross(ray.direction, food.rest - ray.origin).magnitude;
                }
                if (d >= range) continue;
                range = d;
                choice = food;
            }
            if (choice == null) return;
            choice.holder = hand;
            hand.held = choice.id;
            choice.phase = SnackState.State.Held;
            room.GiftSound("take",choice.item.position);
            choice.lost = choice.time = choice.near = 0;
        }
        static void Release(SnackState food) {
            if (food.holder != null && food.holder.held == food.id) food.holder.held = null;
            food.holder = null;
            food.from = food.item.position;
            food.time = 0;
        }
        // The full-size portions read clearly on the tray. Near her lips they
        // compress to a bite so she can still look over the food as she eats.
        static float Portion(float distance) => Mathf.Lerp(.54f,1,Mathf.SmoothStep(0,1,(distance-.032f)/.071f));
        void Carry(SnackState food, float dt) {
            var hand = food.holder;
            food.lost = hand.tracked ? 0 : food.lost + dt;
            if (food.lost > 0 && food.lost < .19f && hand.held == food.id) return;
            bool drop = !hand.tracked || hand.held != food.id || hand.released || !hand.closed;
            if (hand.tracked) {
                var anchor = hand.pinch;
                anchor.y = Mathf.Max(anchor.y, food.rest.y);
                food.item.position = Vector3.Lerp(food.item.position, anchor, 1 - Mathf.Exp(-dt * 48));
                food.item.localScale=Vector3.one*Portion(Vector3.Distance(food.item.position,room.Mouth));
                var lean = Vector3.ClampMagnitude(hand.velocity, .45f) * 26;
                food.item.rotation = Quaternion.Euler(lean.z, 0, -lean.x);
            }
            bool inRange = room.CanPlay && !room.RiceAtLips && !room.TakingSip && !BeforeSnack
                && hand.tracked && hand.held == food.id && clock >= nextFeed
                && Vector3.Distance(room.Mouth, food.item.position) < (food.near > 0 ? .045f : .036f);
            food.near = inRange ? food.near + dt : 0;
            // A deliberate short hold or opening the fingers by the mouth offers the snack.
            if (inRange && (drop || food.near >= .105f)) {
                Release(food);
                food.phase = SnackState.State.Eating;
                food.tasted = false;
                room.Feedback("feed", room.Mouth, hand.velocity, 1);
            } else if (drop) {
                Release(food);
                food.phase = SnackState.State.Return;
            }
        }
        internal void AlignBite() {
            if (!TrayOpen) return;
            foreach (var snack in snacks) {
                if (snack.phase != SnackState.State.Eating) continue;
                float t = Mathf.Clamp01(snack.time / .46f);
                var lip = room.LipSurface;
                snack.item.position = Vector3.Lerp(snack.from, lip, Mathf.SmoothStep(0, 1, t * 1.8f));
                Nibble(snack, t, lip);
            }
        }
        void Nibble(SnackState food, float t, Vector3 lip) {
            var camera = room.cam.transform;
            for (int j = 0; j < food.crumbs.Length; j++) {
                var crumb = food.crumbs[j];
                float f = Mathf.Clamp01((t - .14f - (j / 2) * .36f - (j % 2) * .045f) * 2.25f);
                bool visible = f > 0 && f < 1;
                if (crumb.gameObject.activeSelf != visible) crumb.gameObject.SetActive(visible);
                if (!visible) continue;
                float side = (j % 2 == 0 ? -1 : 1) * (.014f + .003f * j);
                crumb.position = lip - camera.forward * .006f
                    + camera.right * ((.2f + f) * side)
                    + Vector3.up * (f * (.011f + .002f * j - .031f * f));
                crumb.localScale = Vector3.one * Mathf.Sin(f * Mathf.PI);
                crumb.rotation = camera.rotation * Quaternion.Euler(0, j * 33, f * 125);
            }
        }
        void Advance(SnackState food, float dt) {
            if (food.phase == SnackState.State.Ready) return;
            // Only a bite already accepted follows the mouth animation.
            food.time += food.phase == SnackState.State.Eating ? dt * WhaleStudy.MotionRate : dt;
            var item = food.item;
            float t;
            switch (food.phase) {
                case SnackState.State.Held:
                    Carry(food, dt);
                    break;
                case SnackState.State.Eating:
                    t = Mathf.Clamp01(food.time / .46f);
                    // At 56% the snack has reached the ink of her mouth. A
                    // cancelled offer before this point never earns a bite.
                    if (t >= .56f && !food.tasted) {
                        food.tasted = true;
                        room.FinishSnack(food.id);
                    }
                    float bite = 1 - .43f * Mathf.SmoothStep(0, 1, (t - .14f) * 5)
                                   - .57f * Mathf.SmoothStep(0, 1, (t - .56f) * 2.3f);
                    item.localScale = new Vector3(1, 1 - .19f * Mathf.Sin(t * 4 * Mathf.PI), 1) * Mathf.Max(.001f, .54f*bite);
                    if (t >= 1) {
                        foreach (var piece in food.crumbs) piece.gameObject.SetActive(false);
                        item.gameObject.SetActive(false);
                        food.phase = SnackState.State.Refill;
                        food.time = 0;
                    }
                    break;
                case SnackState.State.Refill:
                    if (food.time < 3.5f) break;
                    item.gameObject.SetActive(true);
                    item.localPosition = food.rest - TrayCenter;
                    item.localRotation = Quaternion.identity;
                    t = Mathf.Clamp01((food.time - 3.5f) / .34f);
                    item.localScale = Vector3.one * Mathf.Max(.001f, 1 + Mathf.Pow(t-1, 2) * (2.5f*t - 1));
                    if (t >= 1) food.phase = SnackState.State.Ready;
                    break;
                case SnackState.State.Return:
                    // Return unoffered food to its plate, even after a camera dropout.
                    t = Mathf.Clamp01(food.time / .48f);
                    item.position = Vector3.Lerp(food.from, food.rest, Mathf.SmoothStep(0, 1, t))
                        + Vector3.up * (.026f * Mathf.Sin(Mathf.PI * t));
                    item.localScale=Vector3.one*Portion(Vector3.Distance(item.position,room.Mouth));
                    item.rotation = Quaternion.Slerp(item.rotation, Quaternion.identity, t);
                    if (t >= 1) food.phase = SnackState.State.Ready;
                    break;
            }
        }
    }
}
