using KaohsiungSim.Core;
using UnityEngine;

namespace KaohsiungSim.NPC
{
    /// <summary>
    /// NPC 乘客：狀態機 + 滿意度 + 文字氣泡反應。
    /// 候車招手、上下車走動、急煞抱怨、平穩道謝（氣泡文字由 NpcManager 觸發）。
    /// 模型為程序生成簡易人形（身體圓柱+頭+招手臂），精細化階段再升級。
    /// </summary>
    public enum NpcState { Waiting, Waving, Boarding, Riding, Alighting, Leaving }

    public class NpcAgent : MonoBehaviour
    {
        public NpcState State { get; private set; }
        public float Satisfaction { get; private set; }
        public int BoardStopIndex = -1;
        public int AlightStopIndex = -1;

        Transform armPivot;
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
            agent.BuildModel(seed);
            agent.Satisfaction = 80f;
            agent.State = NpcState.Waiting;
            return agent;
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
                renderer.sharedMaterial = bubble.font.material;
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
            Satisfaction = Mathf.Max(0f, Satisfaction - 8f);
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
                    float speed = 1.45f;
                    Vector3 next = pos + to.normalized * Mathf.Min(dist, speed * dt);
                    next.y = Mathf.Abs(Mathf.Sin(Time.time * 9f + bobPhase)) * 0.045f; // 走路起伏
                    transform.position = next;
                }
            }
        }
    }
}
