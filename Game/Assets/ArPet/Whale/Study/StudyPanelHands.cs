// SPDX-License-Identifier: LicenseRef-MITNC-1.0
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ArPet.Whale {
    public sealed partial class WhaleStudy {
        // Only local, reversible controls register a pinch target. Typing,
        // copying text and editing credentials still require deliberate desktop input.
        enum UIKey {
            None, Badge, Toys, Treats, Sound, Book, Close, Store, Tray, Mute, Defaults, Travel, Rice,
            Toy = 20, Chapter = 40, Volume = 50,
            FeelPreset = 60, FeelReset=63, FeelDown=64, FeelBar=74,
            DisplayMode=80, ViewMode=82, FaceMode=84, HandCenter=86
        }

        readonly struct PanelTarget {
            internal readonly UIKey key;
            internal readonly Rect area;
            internal PanelTarget(UIKey key, Rect area) { this.key = key; this.area = area; }
        }

        // The first frame of a recovered pinch is never a click. Acquiring a
        // target requires an open hand to settle on the same control. A little
        // slop is allowed while closing so the curl doesn't shift the target.
        struct PanelFinger {
            internal Vector2 point;
            internal bool visible, blocked;
            internal float dwell;
            bool closed, latched;
            PanelTarget target;
            Vector2 anchor;
            float cooldown, drift;

            internal bool Locked => latched;
            internal void ForgetAim() {
                target=default;
                dwell=drift=0;
                visible=false;
                blocked=latched;
            }
            internal void BlockUntilOpen() {
                this = default;
                closed = latched = blocked = true;
            }

            internal UIKey Step(Vector2 p, bool pinch, float dt, List<PanelTarget> areas) {
                point = p;
                cooldown = Mathf.Max(0, cooldown - dt);
                if (latched || cooldown > 0) {
                    latched = closed = pinch;
                    blocked = true;
                    dwell = 0;
                    target = default;
                    return UIKey.None;
                }

                if (areas.Count == 0) { dwell = drift = 0; target = default; }
                var near = default(PanelTarget);
                for (int i = areas.Count - 1; i >= 0; --i) {
                    if (!areas[i].area.Contains(p)) continue;
                    near = areas[i];
                    break;
                }
                bool edge = pinch && !closed;
                closed = pinch;
                blocked = near.key != UIKey.None;
                if (pinch) {
                    bool armed = edge && dwell >= .155f && target.key != UIKey.None &&
                        Shrink(target.area, -11).Contains(p) && (p - anchor).sqrMagnitude < 46 * 46;
                    dwell = drift = 0;
                    if (armed) {
                        blocked = latched = true;
                        cooldown = .16f;
                        return target.key;
                    }
                    target = default;
                } else {
                    // After a deliberate dwell the final curl can just cross a
                    // border. Preserve that target briefly, without modifying
                    // the tracked joints, or carrying a lock to another panel.
                    if (dwell >= .155f && near.key != target.key && drift + dt < .13f &&
                        Shrink(target.area, -11).Contains(p) && (p - anchor).sqrMagnitude < 46 * 46) {
                        drift += dt;
                        blocked = true;
                        point = new Vector2(Mathf.Clamp(p.x, target.area.xMin+2, target.area.xMax-2),
                                            Mathf.Clamp(p.y, target.area.yMin+2, target.area.yMax-2));
                        return UIKey.None;
                    }
                    drift = 0;
                    if (near.key != target.key || (p - anchor).sqrMagnitude > 35 * 35) {
                        dwell = 0;
                        anchor = p;
                    }
                    target = near;
                    dwell = near.key == UIKey.None ? 0 : Mathf.Min(.22f, dwell + Mathf.Min(.055f, dt));
                }
                return UIKey.None;
            }
        }

        readonly List<PanelTarget> panelTargets = new(24);
        readonly PanelFinger[] panelFingers = new PanelFinger[2];
        UIKey clickedPanel;
        Vector2 clickedPoint;
        int paintedPanel = int.MinValue, handPanel = int.MinValue;
        Vector2Int paintedSize;
        int PanelState => InTransit ? 11 : typing ? 10 : panel ? 9 : help ? 5 + guidePage : drawerOpen ? DrawerId : -1;

        // Re-use the rectangles actually drawn during Repaint. If the panel
        // changed via keyboard or mouse, discard the previous set for a frame.
        void BeginPanelFrame() {
            if (Event.current.type != EventType.Repaint) return;
            panelTargets.Clear();
            paintedPanel = PanelState;
            paintedSize = new Vector2Int(Screen.width,Screen.height);
        }

        // Inset the endpoints so a hand at the edge of its usable range
        // still reaches every corner button without leaving the screen.
        static Vector2 PanelPixel(Vector2 px,float width,float height) =>
            new Vector2(Mathf.Lerp(48, width - 49, px.x / Screen.width),
                        Mathf.Lerp(height - 38, 48, px.y / Screen.height));

        void TrackStudyPanel(float dt) {
            clickedPanel = UIKey.None;
            if (!check && Application.isFocused && !typing && !InTransit && Keyboard.current?.mKey.wasPressedThisFrame == true)
                ToggleMute();
            bool enabled = hands && Application.isFocused && !hands.Calibrating && !typing && !panel &&
                owner < 0 && !Occupied && !ResetItems;
            // Drop hit targets immediately on a layout change, but retain the
            // closing hand's release latch until that hand really opens.
            bool stale=paintedPanel!=PanelState || paintedSize.x!=Screen.width || paintedSize.y!=Screen.height;
            if (stale) panelTargets.Clear();
            // A mouse can change tabs between two input ticks. Even if the
            // new close button occupies exactly the same rectangle, the
            // previous dwell does not authorize a pinch on this page.
            if (stale || handPanel!=PanelState) {
                handPanel=PanelState;
                for(int i=0;i<panelFingers.Length;i++) panelFingers[i].ForgetAim();
            }
            float scale = UiScale, width = Screen.width / scale, height = Screen.height / scale;
            for (int i = 0; i < 2; i++) {
                if (!enabled || !hands.Tracked(i)) { panelFingers[i] = default; continue; }
                if (InTransit) { panelFingers[i].BlockUntilOpen(); continue; }
                if (!StudyMenuInRange(i)) {
                    if (panelFingers[i].Locked && hands.Pinched(i)) panelFingers[i].BlockUntilOpen();
                    else panelFingers[i]=default;
                    continue;
                }
                var p = PanelPixel(StudyMenuPoint(i),width,height);
                ref var finger = ref panelFingers[i];
                finger.visible = help || drawerOpen || p.y < 163 && (p.x < 315 || p.x > width - 615);
                var key = finger.Step(p, hands.Pinched(i), dt, panelTargets);
                if (key == UIKey.None || clickedPanel != UIKey.None) continue;
                clickedPanel = key;
                clickedPoint = p;
            }
        }

        bool PanelHandBusy(int side) =>
            owner < 0 && paws[side].held == null && panelFingers[side].blocked;

        bool HandHot(Rect area) {
            for (int i = 0; i < 2; i++) {
                ref var finger = ref panelFingers[i];
                if (finger.visible && area.Contains(finger.point)) return true;
            }
            return false;
        }

        bool Gesture(Rect area, UIKey key) {
            if (key == UIKey.None || Event.current.type != EventType.Repaint) return false;
            panelTargets.Add(new PanelTarget(key, area));
            if (clickedPanel != key || paintedPanel != PanelState) return false;
            clickedPanel = UIKey.None;
            return true;
        }

        void DrawPanelFingers() {
            if (typing || panel || InTransit || Event.current.type != EventType.Repaint) return;
            foreach (var finger in panelFingers) {
                if (!finger.visible) continue;
                float fill = Mathf.Clamp01(finger.dwell / .155f);
                float radius = finger.blocked ? 10 : 7;
                var p = finger.point;
                var disc = new Rect(p.x - radius, p.y - radius, 2 * radius, 2 * radius);
                Paint(disc, Ink, radius);
                Paint(Shrink(disc, 2), Milk, radius - 2);
                float dot = 2 + fill * 5;
                Paint(new Rect(p.x - dot, p.y - dot, 2 * dot, 2 * dot), fill >= 1 ? Gold : Blue, dot);
            }
        }
    }
}
