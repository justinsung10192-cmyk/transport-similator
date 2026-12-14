using KaohsiungSim.Core;
using KaohsiungSim.Routes;
using UnityEngine;

namespace KaohsiungSim.NPC
{
    /// <summary>
    /// NPC 乘客：狀態機 + 滿意度 + 文字氣泡反應。
    /// 候車招手、上下車走動、急煞抱怨、平穩道謝（氣泡文字由 NpcManager 觸發）。
    /// 模型為程序生成簡易人形（身體圓柱+頭+招手臂），精細化階段再升級。
    /// </summary>
    public enum NpcState { Waiting, Waving, Boarding, Riding, Alighting, Leaving }

    /// <summary>乘客個性：影響步速、耐心、反應台詞與滿意度敏感度。</summary>
    public enum NpcPersonality { Commuter, Student, Elder, Tourist }

    public class NpcAgent : MonoBehaviour
    {
        public NpcState State { get; private set; }
        public float Satisfaction { get; private set; }
        public int BoardStopIndex = -1;
        public int AlightStopIndex = -1;
        /// <summary>v14 票種（建立時依個性+種子決定，下車依里程扣款）。</summary>
        public TicketKind Ticket { get; private set; }
        public NpcPersonality Personality { get; private set; }
        /// <summary>候車耐心（秒），過站未停/久候時消耗，耗盡離開。</summary>
        public float Patience { get; private set; }
        public bool GaveUp { get; private set; }

        Transform armPivot;
        Transform leftArmPivot, legLPivot, legRPivot;
        float walkPhase;
        TextMesh bubble;
        GameObject bubbleGo;
        float bubbleTimer;
        Vector3 walkTarget;
        bool hasWalkTarget;
        float bobPhase;
        System.Action<NpcAgent> onArrived;

        static readonly Color[] Clothes =
        {
            new Color(0.30f, 0.45f, 0.75f), new Color(0.80f, 0.35f, 0.35f),
            new Color(0.35f, 0.65f, 0.40f), new Color(0.90f, 0.75f, 0.30f),
            new Color(0.55f, 0.40f, 0.70f), new Color(0.85f, 0.85f, 0.85f),
            new Color(0.25f, 0.25f, 0.30f), new Color(0.90f, 0.55f, 0.65f),
        };

        public static NpcAgent Create(Transform parent, Vector3 position, int seed)
        {
            var go = new GameObject("NPC");
            go.transform.SetParent(parent, false);
            go.transform.position = position;
            var agent = go.AddComponent<NpcAgent>();
            agent.Personality = (NpcPersonality)(Mathf.Abs(seed) % 4);
            agent.Patience = agent.Personality == NpcPersonality.Elder ? 240f
                : agent.Personality == NpcPersonality.Student ? 150f
                : agent.Personality == NpcPersonality.Tourist ? 300f : 200f;
            agent.Ticket = PickTicket(agent.Personality, seed);
            agent.BuildModel(seed);
            agent.Satisfaction = 80f;
            agent.State = NpcState.Waiting;
            return agent;
        }

        /// <summary>票種分布（遊戲近似，非實際乘客統計）：
        /// 長者多敬老扣點/半票、學生多學生票，其餘依種子分布。</summary>
        static TicketKind PickTicket(NpcPersonality personality, int seed)
        {
            int r = ((seed * 37 + 11) & int.MaxValue) % 100;
            if (personality == NpcPersonality.Elder)
                return r < 70 ? TicketKind.SeniorPoints
                     : r < 90 ? TicketKind.Half : TicketKind.Pass;
            if (personality == NpcPersonality.Student)
                return r < 75 ? TicketKind.Student
                     : r < 90 ? TicketKind.Pass : TicketKind.Qr;
            if (r < 55) return TicketKind.Full;
            if (r < 65) return TicketKind.Half;
            if (r < 80) return TicketKind.Pass;
            if (r < 92) return TicketKind.Qr;
            return TicketKind.Locked;
        }

        void BuildModel(int seed)
        {
            Color clothes = Clothes[Mathf.Abs(seed) % Clothes.Length];
            Color skin = new Color(0.92f, 0.76f, 0.62f);

            var body = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            body.name = "Body";
            body.transform.SetParent(transform, false);
            body.transform.localPosition = new Vector3(0f, 0.75f, 0f);
            body.transform.localScale = new Vector3(0.42f, 0.75f, 0.42f);
            DestroyCollider(body);
            body.GetComponent<MeshRenderer>().sharedMaterial = SimMaterials.Get(clothes);

            var head = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            head.name = "Head";
            head.transform.SetParent(transform, false);
            head.transform.localPosition = new Vector3(0f, 1.72f, 0f);
            head.transform.localScale = new Vector3(0.34f, 0.38f, 0.34f);
            DestroyCollider(head);
            head.GetComponent<MeshRenderer>().sharedMaterial = SimMaterials.Get(skin);

            if (Personality == NpcPersonality.Student)
            {
                var pack = GameObject.CreatePrimitive(PrimitiveType.Cube);
                pack.transform.SetParent(transform, false);
                pack.transform.localPosition = new Vector3(0f, 1.05f, -0.30f);
                pack.transform.localScale = new Vector3(0.36f, 0.5f, 0.18f);
                DestroyCollider(pack);
                pack.GetComponent<MeshRenderer>().sharedMaterial =
                    SimMaterials.Get(new Color(0.20f, 0.35f, 0.65f));
            }
            else if (Personality == NpcPersonality.Tourist)
            {
                var hat = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                hat.transform.SetParent(transform, false);
                hat.transform.localPosition = new Vector3(0f, 1.92f, 0f);
                hat.transform.localScale = new Vector3(0.52f, 0.05f, 0.52f);
                DestroyCollider(hat);
                hat.GetComponent<MeshRenderer>().sharedMaterial =
                    SimMaterials.Get(new Color(0.92f, 0.85f, 0.55f));
            }
            else if (Personality == NpcPersonality.Elder)
            {
                var hair = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                hair.transform.SetParent(transform, false);
                hair.transform.localPosition = new Vector3(0f, 1.82f, -0.03f);
                hair.transform.localScale = new Vector3(0.36f, 0.30f, 0.36f);
                DestroyCollider(hair);
                hair.GetComponent<MeshRenderer>().sharedMaterial =
                    SimMaterials.Get(new Color(0.88f, 0.88f, 0.88f));
            }

            // v12 人物細節：雙腿、鞋、左臂、髮型（依 seed）
            // v17 走路動畫：雙腿/左臂改髖/肩樞紐，行走時擺動
            Color pants = new Color(0.22f, 0.24f, 0.32f);
            foreach (float lx in new[] { -0.11f, 0.11f })
            {
                var hip = new GameObject("HipPivot");
                hip.transform.SetParent(transform, false);
                hip.transform.localPosition = new Vector3(lx, 0.56f, 0f);
                if (lx < 0f) legLPivot = hip.transform; else legRPivot = hip.transform;
                var leg = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                leg.transform.SetParent(hip.transform, false);
                leg.transform.localPosition = new Vector3(0f, -0.28f, 0f);
                leg.transform.localScale = new Vector3(0.15f, 0.28f, 0.15f);
                DestroyCollider(leg);
                leg.GetComponent<MeshRenderer>().sharedMaterial = SimMaterials.Get(pants);
                var shoe = GameObject.CreatePrimitive(PrimitiveType.Cube);
                shoe.transform.SetParent(hip.transform, false);
                shoe.transform.localPosition = new Vector3(0f, -0.51f, 0.06f);
                shoe.transform.localScale = new Vector3(0.16f, 0.10f, 0.30f);
                DestroyCollider(shoe);
                shoe.GetComponent<MeshRenderer>().sharedMaterial =
                    SimMaterials.Get(new Color(0.92f, 0.92f, 0.92f));
            }
            var lShoulder = new GameObject("LeftArmPivot");
            lShoulder.transform.SetParent(transform, false);
            lShoulder.transform.localPosition = new Vector3(-0.28f, 1.38f, 0f);
            leftArmPivot = lShoulder.transform;
            var leftArm = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            leftArm.transform.SetParent(lShoulder.transform, false);
            leftArm.transform.localPosition = new Vector3(0f, -0.32f, 0f);
            leftArm.transform.localScale = new Vector3(0.11f, 0.34f, 0.11f);
            DestroyCollider(leftArm);
            leftArm.GetComponent<MeshRenderer>().sharedMaterial = SimMaterials.Get(clothes);
            if (Personality != NpcPersonality.Elder && Personality != NpcPersonality.Tourist)
            {
                var hair = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                hair.transform.SetParent(transform, false);
                hair.transform.localPosition = new Vector3(0f, 1.84f, -0.04f);
                hair.transform.localScale = new Vector3(0.36f, 0.28f, 0.36f);
                DestroyCollider(hair);
                hair.GetComponent<MeshRenderer>().sharedMaterial =
                    SimMaterials.Get(new Color(0.12f, 0.10f, 0.09f));
            }
            // 招手臂（右臂，樞紐在肩膀）
            var pivot = new GameObject("ArmPivot");
            pivot.transform.SetParent(transform, false);
            pivot.transform.localPosition = new Vector3(0.26f, 1.38f, 0f);
            armPivot = pivot.transform;
            var arm = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            arm.name = "Arm";
            arm.transform.SetParent(pivot.transform, false);
            arm.transform.localPosition = new Vector3(0f, -0.32f, 0f);
            arm.transform.localScale = new Vector3(0.11f, 0.34f, 0.11f);
            DestroyCollider(arm);
            arm.GetComponent<MeshRenderer>().sharedMaterial = SimMaterials.Get(clothes);

            // 文字氣泡
            bubbleGo = new GameObject("Bubble");
            bubbleGo.transform.SetParent(transform, false);
            bubbleGo.transform.localPosition = new Vector3(0f, 2.35f, 0f);
            bubble = bubbleGo.AddComponent<TextMesh>();
            bubble.font = SimMaterials.UiFont;
            bubble.fontSize = 64;
            bubble.characterSize = 0.055f;
            bubble.anchor = TextAnchor.MiddleCenter;
            bubble.alignment = TextAlignment.Center;
            bubble.color = Color.white;
            var renderer = bubbleGo.GetComponent<MeshRenderer>();
            if (renderer != null && bubble.font != null)
                renderer.sharedMaterial = SimMaterials.TextMaterial; // v30 深度測試，氣泡不穿牆
            if (renderer != null)
                renderer.shadowCastingMode =
                    UnityEngine.Rendering.ShadowCastingMode.Off;
            bubbleGo.SetActive(false);
            bobPhase = seed * 1.7f;
        }

        static void DestroyCollider(GameObject go)
        {
            var c = go.GetComponent<Collider>();
            if (c != null) Object.Destroy(c);
        }

        public void SetState(NpcState state) { State = state; }

        public void ShowBubble(string text, float seconds = 2.6f)
        {
            if (bubble == null) return;
            bubble.text = text;
            bubbleTimer = seconds;
            bubbleGo.SetActive(true);
        }

        public void WalkTo(Vector3 target, System.Action<NpcAgent> arrived)
        {
            walkTarget = target;
            hasWalkTarget = true;
            onArrived = arrived;
        }

        public void FaceToward(Vector3 worldPos)
        {
            Vector3 dir = worldPos - transform.position;
            dir.y = 0f;
            if (dir.sqrMagnitude > 0.01f)
                transform.rotation = Quaternion.LookRotation(dir.normalized, Vector3.up);
        }

        public void OnHarshBraking()
        {
            float hit = Personality == NpcPersonality.Elder ? 14f
                : Personality == NpcPersonality.Student ? 5f : 8f;
            Satisfaction = Mathf.Max(0f, Satisfaction - hit);
        }

        /// <summary>候車計時：回傳 true 表示耐心耗盡放棄搭車。</summary>
        public bool TickPatience(float dt, bool vehicleNear)
        {
            if (GaveUp || (State != NpcState.Waiting && State != NpcState.Waving))
                return false;
            Patience -= dt * (vehicleNear ? 0.3f : 1f);
            if (Patience > 0f) return false;
            GaveUp = true;
            Satisfaction = Mathf.Max(0f, Satisfaction - 25f);
            return true;
        }

        public string PersonalityLine(string kind)
        {
            switch (kind)
            {
                case "harsh":
                    return Personality == NpcPersonality.Elder ? "哎唷，站不穩啦"
                        : Personality == NpcPersonality.Student ? "嚇死我了"
                        : Personality == NpcPersonality.Tourist ? "小心一點喔"
                        : "急煞啦！";
                case "missed":
                    return Personality == NpcPersonality.Elder ? "怎麼過站不停…"
                        : Personality == NpcPersonality.Student ? "欸！我招手了欸"
                        : Personality == NpcPersonality.Tourist ? "車怎麼開走了？"
                        : "過站未停！";
                case "giveup":
                    return Personality == NpcPersonality.Elder ? "等太久了，先回家"
                        : "不等了，騎車去";
                case "thanks":
                    return Personality == NpcPersonality.Elder ? "謝謝你喔"
                        : Personality == NpcPersonality.Tourist ? "謝謝，辛苦了"
                        : "謝謝司機";
                default: return "謝謝";
            }
        }

        public void OnSmoothStop()
        {
            Satisfaction = Mathf.Min(100f, Satisfaction + 2f);
        }

        void Update()
        {
            float dt = Time.deltaTime;
            if (bubbleTimer > 0f)
            {
                bubbleTimer -= dt;
                if (bubbleTimer <= 0f && bubbleGo != null) bubbleGo.SetActive(false);
                // 氣泡面向主相機
                if (bubbleGo != null && bubbleGo.activeSelf && Camera.main != null)
                    bubbleGo.transform.rotation = Camera.main.transform.rotation;
            }

            // 招手動畫
            if (armPivot != null)
            {
                if (State == NpcState.Waving)
                {
                    float wave = Mathf.Sin(Time.time * 7f + bobPhase) * 35f;
                    armPivot.localRotation = Quaternion.Euler(0f, 0f, -150f + wave);
                }
                else
                {
                    armPivot.localRotation = Quaternion.Slerp(
                        armPivot.localRotation, Quaternion.identity, dt * 6f);
                }
            }

            if (!hasWalkTarget)
            {
                if (legLPivot != null) legLPivot.localRotation = Quaternion.Slerp(legLPivot.localRotation, Quaternion.identity, dt * 8f);
                if (legRPivot != null) legRPivot.localRotation = Quaternion.Slerp(legRPivot.localRotation, Quaternion.identity, dt * 8f);
                if (leftArmPivot != null) leftArmPivot.localRotation = Quaternion.Slerp(leftArmPivot.localRotation, Quaternion.identity, dt * 8f);
            }
            if (hasWalkTarget)
            {
                Vector3 pos = transform.position;
                Vector3 to = walkTarget - pos;
                to.y = 0f;
                float dist = to.magnitude;
                if (dist < 0.25f)
                {
                    hasWalkTarget = false;
                    transform.position = new Vector3(walkTarget.x, 0f, walkTarget.z);
                    System.Action<NpcAgent> cb = onArrived;
                    onArrived = null;
                    if (cb != null) cb(this);
                }
                else
                {
                    FaceToward(walkTarget);
                    float speed = Personality == NpcPersonality.Elder ? 0.85f
                        : Personality == NpcPersonality.Student ? 1.75f : 1.45f;
                    // v17 走路擺腿/擺臂（左右反相、臂與同側腿反相）
                    walkPhase += dt * speed * 3.4f;
                    float swing = Mathf.Sin(walkPhase) * 30f;
                    if (legLPivot != null) legLPivot.localRotation = Quaternion.Euler(swing, 0f, 0f);
                    if (legRPivot != null) legRPivot.localRotation = Quaternion.Euler(-swing, 0f, 0f);
                    if (leftArmPivot != null) leftArmPivot.localRotation = Quaternion.Euler(-swing * 0.7f, 0f, 0f);
                    if (armPivot != null && State != NpcState.Waving)
                        armPivot.localRotation = Quaternion.Euler(swing * 0.7f, 0f, 0f);
                    Vector3 next = pos + to.normalized * Mathf.Min(dist, speed * dt);
                    next.y = Mathf.Abs(Mathf.Sin(Time.time * 9f + bobPhase)) * 0.045f; // 走路起伏
                    transform.position = next;
                }
            }
        }
    }
}
