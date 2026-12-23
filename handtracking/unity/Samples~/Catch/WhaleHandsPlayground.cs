// SPDX-License-Identifier: LicenseRef-MITNC-1.0
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace WhaleHands.Samples
{
    /// <summary>Add to an empty GameObject in an empty 3D scene and press Play.</summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(WhaleHandsReceiver))]
    public sealed class WhaleHandsPlayground : MonoBehaviour
    {
        public int Owner { get; private set; } = -1;  // -1 free, 0 left, 1 right
        public Vector3 BallPosition => ball.localPosition;

        const float Radius = .028f;
        static readonly Vector3 Home = new Vector3(.09f, Radius, 0);
        static readonly Color LeftInk = new Color32(10, 122, 114, 255);
        static readonly Color RightInk = new Color32(67, 94, 202, 255);
        static readonly Color Ink = new Color32(15, 45, 63, 255);
        static readonly int[] Bones = {
            0,1, 1,2, 2,3, 3,4,   0,5, 5,6, 6,7, 7,8,
            5,9, 9,10, 10,11, 11,12,   9,13, 13,14, 14,15, 15,16,
            13,17, 17,18, 18,19, 19,20, 0,17
        };

        WhaleHandsReceiver input;
        Transform stage, ball, shadow;
        readonly Transform[] hands = new Transform[2];
        readonly Transform[,] dots = new Transform[2, 21];
        readonly Transform[,] bones = new Transform[2, Bones.Length / 2];
        readonly bool[] armed = new bool[2];
        readonly List<Material> materials = new List<Material>();
        Shader surface;
        Camera view;
        Vector3 offset, velocity;
        double lastSample;
        float resting;
        bool returning;

        void Awake()
        {
            input = GetComponent<WhaleHandsReceiver>();
            stage = Node(transform, "WhaleHands sample");
            view = Node(stage, "Overview").gameObject.AddComponent<Camera>();
            view.clearFlags = CameraClearFlags.SolidColor;
            view.backgroundColor = new Color32(224, 237, 237, 255);
            view.depth = 5;
            view.nearClipPlane = .01f;
            view.farClipPlane = 5;
            UpdateLens();
            view.transform.localPosition = new Vector3(0, .5f, -.61f);
            view.transform.localRotation = Quaternion.LookRotation(new Vector3(0, -.465f, .61f));
            surface = Resources.Load<Shader>("WhaleHandsPlayground");
            if (!surface)
            {
                Debug.LogError("Import Catch including its Resources folder.", this);
                enabled = false;
                return;
            }

            var sea = Paint(LeftInk);
            var iris = Paint(RightInk);
            var porcelain = Paint(new Color32(244, 243, 225, 255));
            var slate = Paint(new Color32(144, 183, 175, 255));
            var coral = Paint(new Color32(239, 97, 53, 255));
            var edge = Paint(new Color32(28, 72, 78, 255));
            Make(PrimitiveType.Cube, stage, "Desk", edge, new Vector3(0, -.016f, 0), new Vector3(.68f, .022f, .38f));
            Make(PrimitiveType.Cube, stage, "Surface", porcelain, new Vector3(0, -.003f, 0), new Vector3(.67f, .006f, .37f));
            // Each intersection is five centimetres from its neighbour.
            for (int i = -6; i <= 6; i++)
                Make(PrimitiveType.Cube, stage, "Grid X", slate, new Vector3(.05f * i, 0, 0), new Vector3(.0006f, .0003f, .3f));
            for (int i = -3; i <= 3; i++)
                Make(PrimitiveType.Cube, stage, "Grid Z", slate, new Vector3(0, 0, .05f * i), new Vector3(.60f, .0003f, .0006f));
            Ring(stage, new Vector3(Home.x, .0003f, 0), .047f, .002f, sea);
            shadow = Make(PrimitiveType.Cylinder, stage, "Shadow", slate, Vector3.zero, Vector3.one);
            ball = Node(stage, "Ball");
            Make(PrimitiveType.Sphere, ball, "Shell", coral, Vector3.zero, Vector3.one * (2 * Radius));
            var band = Node(ball, "Band");
            band.localRotation = Quaternion.Euler(20, 0, 26);
            Ring(band, Vector3.zero, Radius, .0043f, porcelain);
            Ring(band, Vector3.up * .006f, Radius - .0006f, .0014f, porcelain);

            for (int side = 0; side < 2; side++)
            {
                var tint = side == 0 ? sea : iris;
                var root = hands[side] = Node(stage, side == 0 ? "Left" : "Right");
                for (int j = 0; j < 21; j++)
                {
                    bool tip = j == 4 || j == 8;
                    dots[side, j] = Make(PrimitiveType.Sphere, root, "Joint " + j, tip ? coral : tint,
                        Vector3.zero, Vector3.one * (tip ? .013f : .010f));
                }
                for (int j = 0; j < Bones.Length / 2; j++)
                    bones[side, j] = Make(PrimitiveType.Cylinder, root, "Bone " + j, tint, Vector3.zero, Vector3.one);
                root.gameObject.SetActive(false);
            }
            ResetBall();
        }

        static Transform Node(Transform parent, string label)
        {
            var child = new GameObject(label).transform;
            child.SetParent(parent, false);
            return child;
        }

        Material Paint(Color color)
        {
            var paint = new Material(surface) { color = color };
            materials.Add(paint);
            return paint;
        }

        static Transform Make(PrimitiveType shape, Transform parent, string label, Material material,
            Vector3 position, Vector3 size)
        {
            var obj = GameObject.CreatePrimitive(shape);
            obj.name = label;
            obj.transform.SetParent(parent, false);
            obj.transform.localPosition = position;
            obj.transform.localScale = size;
            obj.GetComponent<Collider>().enabled = false;
            var mesh = obj.GetComponent<MeshRenderer>();
            mesh.sharedMaterial = material;
            mesh.shadowCastingMode = ShadowCastingMode.Off;
            return obj.transform;
        }

        static void Ring(Transform parent, Vector3 center, float radius, float width, Material paint)
        {
            var line = Node(parent, "Ring").gameObject.AddComponent<LineRenderer>();
            line.useWorldSpace = false;
            line.loop = true;
            line.positionCount = 72;
            line.widthMultiplier = width;
            line.sharedMaterial = paint;
            line.generateLightingData = true;
            for (int i = 0; i < line.positionCount; i++)
            {
                float a = i * 2 * Mathf.PI / line.positionCount;
                line.SetPosition(i, center + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * radius);
            }
        }

        void OnEnable()
        {
            stage.gameObject.SetActive(true);
            input.FrameReceived += ReadHands;
            input.StreamLost += LetGo;
        }

        void OnDisable()
        {
            input.FrameReceived -= ReadHands;
            input.StreamLost -= LetGo;
            LetGo();
            stage.gameObject.SetActive(false);
        }

        void OnDestroy()
        {
            foreach (var m in materials) if (m) Destroy(m);
            if (stage) Destroy(stage.gameObject);
        }

        void LetGo()
        {
            Owner = -1;
            velocity = Vector3.zero;
            for (int i = 0; i < 2; i++)
            {
                armed[i] = false;
                if (hands[i]) hands[i].gameObject.SetActive(false);
            }
        }

        void DrawHand(int side, TrackedHand hand)
        {
            hands[side].gameObject.SetActive(hand.Present);
            if (!hand.Present) return;
            for (int j = 0; j < TrackedHand.JointCount; j++) dots[side, j].localPosition = hand[j];
            for (int j = 0; j < Bones.Length; j += 2)
            {
                var a = hand[Bones[j]];
                var b = hand[Bones[j + 1]];
                var bone = bones[side, j / 2];
                var delta = b - a;
                bone.localPosition = (a + b) * .5f;
                if (delta.sqrMagnitude > 1e-10f)
                    bone.localRotation = Quaternion.FromToRotation(Vector3.up, delta);
                bone.localScale = new Vector3(.005f, delta.magnitude * .5f, .005f);
            }
        }

        void ReadHands()
        {
            ReadHand(0, input.Left);
            ReadHand(1, input.Right);
        }

        void ReadHand(int side, TrackedHand hand)
        {
            DrawHand(side, hand);
            if (!hand.CanInteract)
            {
                armed[side] = false;
                if (Owner == side) { Owner = -1; velocity = Vector3.zero; }
                return;
            }
            if (!hand.Pinching)
            {
                armed[side] = true;
                if (Owner == side) Owner = -1;
                return;
            }
            // Require an open-to-closed transition after loss or re-entry.
            var point = hand.PinchPoint;
            if (Owner < 0 && armed[side] && Vector3.Distance(ball.localPosition, point) < .056f)
            {
                Owner = side;
                offset = ball.localPosition - point;
                lastSample = input.SampleTime;
                returning = false;
                resting = 0;
                velocity = Vector3.zero;
            }
            armed[side] = false;
            if (Owner != side) return;
            var next = Limit(point + offset);
            var dt = (float)(input.SampleTime - lastSample);
            if (dt > .0001f && dt < .15f)
            {
                var v = (next - ball.localPosition) / dt;
                velocity = Vector3.Lerp(velocity, Vector3.ClampMagnitude(v, 1f), 1 - Mathf.Exp(-dt * 29));
            }
            else velocity = Vector3.zero;
            lastSample = input.SampleTime;
            ball.localPosition = next;
        }

        public void ResetBall()
        {
            Owner = -1;
            armed[0] = armed[1] = false;
            returning = false;
            resting = 0;
            ball.localPosition = Home;
            velocity = Vector3.zero;
            UpdateShadow();
        }

        static Vector3 Limit(Vector3 v) => new Vector3(
            Mathf.Clamp(v.x, -.30f, .30f), Mathf.Clamp(v.y, Radius, .33f), Mathf.Clamp(v.z, -.15f, .15f));

        void UpdateLens()
        {
            view.fieldOfView = 2 * Mathf.Rad2Deg * Mathf.Atan(.385f * Mathf.Max(1, 1.55f / view.aspect));
        }

        void Update()
        {
            UpdateLens();
            if (Owner < 0)
            {
                float dt = Mathf.Min(.06f, Time.unscaledDeltaTime);
                int steps = Mathf.Max(1, Mathf.CeilToInt(dt * 120));
                for (int i = 0; i < steps; i++) FreeBall(dt / steps);
            }
            UpdateShadow();
        }

        void FreeBall(float dt)
        {
            var before = ball.localPosition;
            if (returning)
            {
                ball.localPosition = Vector3.MoveTowards(before, Home, dt * .4f);
                if (ball.localPosition == Home) returning = false;
            }
            else
            {
                velocity.y -= 9.81f * dt;
                var next = before + dt * velocity;
                var p = Limit(next);
                if (p.x != next.x) velocity.x *= -.52f;
                if (p.z != next.z) velocity.z *= -.52f;
                if (next.y < Radius)
                {
                    velocity.y = velocity.y < -.29f ? -.36f * velocity.y : 0;
                    velocity = Vector3.MoveTowards(velocity, Vector3.up * velocity.y, dt * 1.9f);
                }
                ball.localPosition = p;
                if (p.y <= Radius && velocity.sqrMagnitude < .00001f)
                {
                    resting += dt;
                    if (resting > .52f && p != Home) { returning = true; velocity = Vector3.zero; }
                }
                else resting = 0;
            }
            var d = ball.localPosition - before;
            d.y = 0;
            if (d.sqrMagnitude > 1e-12f) ball.localRotation =
                Quaternion.AngleAxis(d.magnitude / Radius * Mathf.Rad2Deg, Vector3.Cross(Vector3.up, d)) * ball.localRotation;
        }

        void UpdateShadow()
        {
            var p = ball.localPosition;
            shadow.localPosition = new Vector3(p.x, .0006f, p.z);
            float size = Mathf.Lerp(.056f, .032f, Mathf.InverseLerp(Radius, .2f, p.y));
            shadow.localScale = new Vector3(size, .0001f, size);
        }

        GUIStyle title, text;
        static string Status(TrackedHand hand) => !hand.Present ? "—" : !hand.CanInteract ?
            "HOLD" : hand.Pinching ? "PINCH" : "OPEN";

        void OnGUI()
        {
            if (title == null)
            {
                title = new GUIStyle(GUI.skin.label) { fontSize = 28, fontStyle = FontStyle.Bold };
                text = new GUIStyle(GUI.skin.label) { fontSize = 16, fontStyle = FontStyle.Bold };
            }
            var oldMatrix = GUI.matrix;
            float scale = Mathf.Min(Screen.width / 1080f, Screen.height / 660f);
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1));
            float w = Screen.width / scale, h = Screen.height / scale;
            title.normal.textColor = Ink;
            text.normal.textColor = Ink;
            GUI.Label(new Rect(30, 18, 240, 45), "WhaleHands", title);
            GUI.Label(new Rect(32, 59, 480, 32), !input.Listening ? "UDP unavailable" :
                !input.Connected ? "Waiting for UDP  /  " + input.port :
                Owner < 0 ? "Pinch the ball to lift it" : "Open your hand to release", text);
            text.normal.textColor = LeftInk;
            GUI.Label(new Rect(w - 302, 32, 154, 32), "L   " + Status(input.Left), text);
            text.normal.textColor = RightInk;
            GUI.Label(new Rect(w - 161, 32, 144, 32), "R   " + Status(input.Right), text);
            text.normal.textColor = Ink;
            GUI.Label(new Rect(30, h - 58, 340, 32), "Desk grid    /    5 cm", text);
            if (GUI.Button(new Rect(w - 151, h - 62, 120, 35), "Reset ball")) ResetBall();
            GUI.matrix = oldMatrix;
        }
    }
}
