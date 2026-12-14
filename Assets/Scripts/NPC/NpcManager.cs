using System.Collections.Generic;
using KaohsiungSim.Core;
using KaohsiungSim.Routes;
using UnityEngine;

namespace KaohsiungSim.NPC
{
    /// <summary>
    /// NPC 乘客管理：下一站與後續站預生成候車乘客（確定性偽隨機，依站序種子）、
    /// 車輛接近時招手、開門上下車、車上乘客反應（急煞抱怨/平穩道謝/按鈴下車）。
    /// 車上乘客不顯示模型，反應以車門上方「乘客心聲」氣泡呈現。
    /// 與載具解耦：App 每幀傳入車輛位置/車門位置/車門狀態。
    /// </summary>
    /// <summary>v14 下車乘客紀錄（上車站+票種），供里程計費。</summary>
    public struct AlightedTrip
    {
        public int BoardStopIndex;
        public TicketKind Ticket;
    }

    public class NpcManager : MonoBehaviour
    {
        public int PassengerCount { get { return riders.Count; } }
        /// <summary>久候放棄搭車人數（結算用）。</summary>
        public int GaveUpCount { get; private set; }
        /// <summary>過站未停次數（結算用）。</summary>
        public int MissedStopCount { get; private set; }
        public bool BellRequested { get; private set; }

        RouteDirection direction;
        TransportMode mode;
        readonly Dictionary<int, List<NpcAgent>> waitingByStop =
            new Dictionary<int, List<NpcAgent>>();
        readonly List<NpcAgent> riders = new List<NpcAgent>();
        readonly List<NpcAgent> leaving = new List<NpcAgent>();
        TextMesh riderBubble;
        GameObject riderBubbleGo;
        float riderBubbleTimer;
        int bellForStop = -1;
        float satisfactionSum;
        int satisfactionSamples;

        static readonly string[] HarshLines = { "急煞啦！", "小心一點啦！", "站不穩了！" };
        static readonly string[] ThanksLines = { "謝謝司機", "辛苦了", "開得很穩，謝謝" };
        static readonly string[] BoardLines = { "謝謝", "刷卡了", "早安" };

        public void Initialize(RouteDirection dir, TransportMode transportMode)
        {
            direction = dir;
            mode = transportMode;
            // 車上乘客心聲氣泡
            riderBubbleGo = new GameObject("RiderBubble");
            riderBubble = riderBubbleGo.AddComponent<TextMesh>();
            riderBubble.font = SimMaterials.UiFont;
            riderBubble.fontSize = 64;
            riderBubble.characterSize = 0.07f;
            riderBubble.anchor = TextAnchor.MiddleCenter;
            riderBubble.alignment = TextAlignment.Center;
            riderBubble.color = new Color(1f, 0.95f, 0.75f);
            var renderer = riderBubbleGo.GetComponent<MeshRenderer>();
            if (renderer != null && riderBubble.font != null)
                renderer.sharedMaterial = SimMaterials.TextMaterial; // v30 深度測試，氣泡不穿牆
            if (renderer != null)
                renderer.shadowCastingMode =
                    UnityEngine.Rendering.ShadowCastingMode.Off;
            riderBubbleGo.SetActive(false);
        }

        /// <summary>確保目標站起往後 3 站有候車乘客（起站 index 0 亦可上車）。</summary>
        public void EnsureWaiting(int fromStopIndex)
        {
            for (int i = Mathf.Max(0, fromStopIndex);
                 i < Mathf.Min(direction.Stops.Count, fromStopIndex + 3); i++)
            {
                if (waitingByStop.ContainsKey(i)) continue;
                var list = new List<NpcAgent>();
                int count = WaitingCountFor(i);
                StopInfo stop = direction.Stops[i];
                Vector3 pathPos, forward;
                direction.PointAtDistance(stop.PathDistance, out pathPos, out forward);
                Vector3 side = new Vector3(forward.z, 0f, -forward.x);
                for (int k = 0; k < count; k++)
                {
                    Vector3 pos = stop.Position
                                  + side * (mode == TransportMode.Metro ? 3.2f : 1.2f)
                                  + forward * ((k - count * 0.5f) * 1.1f);
                    pos.y = 0f;
                    NpcAgent npc = NpcAgent.Create(transform, pos, i * 31 + k * 7 + 3);
                    npc.BoardStopIndex = i;
                    npc.AlightStopIndex = PickAlightStop(i, k);
                    npc.FaceToward(pathPos);
                    list.Add(npc);
                }
                waitingByStop[i] = list;
            }
        }

        /// <summary>
        /// v56 候車窗口清理：只保留目標站前一站起的候車者。
        /// 先前過站未停的候車者永遠留在 waitingByStop（僅靠
        /// 耐心耗盡離開），長路線會累積整條路線的乘客模型
        /// 在場景中渲染/更新。被清理者視同放棄搭車計入
        /// 結算（漏站當下已由 OnMissedStop 提示抱怨）。
        /// 目標站索引單調前進（RouteTracker），不回退。
        /// </summary>
        void PruneWaitingBehind(int targetStopIndex)
        {
            int keepFrom = targetStopIndex - 1;
            List<int> stale = null;
            foreach (KeyValuePair<int, List<NpcAgent>> kv in waitingByStop)
            {
                if (kv.Key >= keepFrom) continue;
                if (stale == null) stale = new List<int>();
                stale.Add(kv.Key);
            }
            if (stale == null) return;
            foreach (int stopIndex in stale)
            {
                foreach (NpcAgent npc in waitingByStop[stopIndex])
                {
                    GaveUpCount++;
                    RecordSatisfaction(npc.Satisfaction);
                    Destroy(npc.gameObject);
                }
                waitingByStop.Remove(stopIndex);
            }
        }

        int WaitingCountFor(int stopIndex)
        {
            // 確定性偽隨機：同站每次相同人數；終點站不上車
            if (stopIndex >= direction.Stops.Count - 1) return 0;
            int hash = (stopIndex * 2654435761u).GetHashCode();
            int baseCount = mode == TransportMode.Metro ? 4 : 1;
            int range = mode == TransportMode.Metro ? 7 : 4;
            return baseCount + (hash & int.MaxValue) % range;
        }

        int PickAlightStop(int boardIndex, int k)
        {
            int remaining = direction.Stops.Count - 1 - boardIndex;
            if (remaining <= 0) return direction.Stops.Count - 1;
            int offset = 1 + ((boardIndex * 17 + k * 13) & int.MaxValue) % remaining;
            return boardIndex + offset;
        }

        /// <summary>每幀更新：招手判定、氣泡跟隨、按鈴。</summary>
        public void Tick(Vector3 vehiclePos, Vector3 doorPos, int targetStopIndex,
            float distanceToTarget, bool doorsOpen)
        {
            PruneWaitingBehind(targetStopIndex);
            EnsureWaiting(Mathf.Max(0, targetStopIndex - 1));
            // 目標站候車者：車輛 70m 內接近時招手（公車需招手才停的情境提示）
            List<NpcAgent> waiting;
            if (waitingByStop.TryGetValue(targetStopIndex, out waiting))
            {
                bool approaching = distanceToTarget < 70f && distanceToTarget > 4f && !doorsOpen;
                foreach (NpcAgent npc in waiting)
                {
                    if (npc.State == NpcState.Waiting || npc.State == NpcState.Waving)
                    {
                        npc.SetState(approaching ? NpcState.Waving : NpcState.Waiting);
                        npc.FaceToward(vehiclePos);
                    }
                }
            }
            if (riderBubbleTimer > 0f)
            {
                riderBubbleTimer -= Time.deltaTime;
                riderBubbleGo.transform.position = doorPos + Vector3.up * 3.4f;
                if (Camera.main != null)
                    riderBubbleGo.transform.rotation = Camera.main.transform.rotation;
                if (riderBubbleTimer <= 0f) riderBubbleGo.SetActive(false);
            }
            // 候車耐心：久候放棄（氣泡+離開），車輛接近時耐心消耗變慢
            foreach (KeyValuePair<int, List<NpcAgent>> kv in waitingByStop)
            {
                for (int i = kv.Value.Count - 1; i >= 0; i--)
                {
                    NpcAgent npc = kv.Value[i];
                    bool near = kv.Key == targetStopIndex && distanceToTarget < 120f;
                    if (!npc.TickPatience(Time.deltaTime, near)) continue;
                    kv.Value.RemoveAt(i);
                    GaveUpCount++;
                    RecordSatisfaction(npc.Satisfaction);
                    npc.ShowBubble(npc.PersonalityLine("giveup"), 3f);
                    npc.SetState(NpcState.Leaving);
                    Vector3 away = npc.transform.position
                        + (npc.transform.position - vehiclePos).normalized * 16f;
                    away.y = 0f;
                    leaving.Add(npc);
                    npc.WalkTo(away, n2 =>
                    {
                        leaving.Remove(n2);
                        Destroy(n2.gameObject);
                    });
                }
            }
            // 車廂擁擠反應（公車 25 人/捷運 60 人以上，偶爾抱怨）
            int capacity = mode == TransportMode.Metro ? 60 : 25;
            if (riders.Count > capacity && Random.value < Time.deltaTime * 0.05f)
                ShowRiderBubble("好擠喔，往裡面走一點");
            // 按鈴：有乘客要在目標站下車且距離 < 250m
            if (!BellRequested && bellForStop != targetStopIndex)
            {
                foreach (NpcAgent rider in riders)
                {
                    if (rider.AlightStopIndex == targetStopIndex && distanceToTarget < 250f)
                    {
                        BellRequested = true;
                        bellForStop = targetStopIndex;
                        ShowRiderBubble("下一站下車，謝謝");
                        break;
                    }
                }
            }
        }

        /// <summary>
        /// 車門全開時呼叫：下車乘客走出、上車乘客依序走入。
        /// 回傳 (上車數, 下車數) 供結算與字幕。
        /// </summary>
        public void OnDoorsOpened(int stopIndex, Vector3 doorPos, Vector3 vehicleForward,
            System.Action<int, int, System.Collections.Generic.List<AlightedTrip>,
                          System.Collections.Generic.List<TicketKind>> done)
        {
            BellRequested = false;
            int alighting = 0;
            var alightedTrips = new System.Collections.Generic.List<AlightedTrip>();
            var boardingTickets = new System.Collections.Generic.List<TicketKind>();
            Vector3 side = new Vector3(vehicleForward.z, 0f, -vehicleForward.x);
            for (int i = riders.Count - 1; i >= 0; i--)
            {
                NpcAgent rider = riders[i];
                if (rider.AlightStopIndex != stopIndex
                    && stopIndex < direction.Stops.Count - 1) continue;
                riders.RemoveAt(i);
                alighting++;
                alightedTrips.Add(new AlightedTrip
                {
                    BoardStopIndex = rider.BoardStopIndex,
                    Ticket = rider.Ticket,
                });
                rider.gameObject.SetActive(true);
                rider.transform.position = doorPos;
                rider.SetState(NpcState.Alighting);
                RecordSatisfaction(rider.Satisfaction);
                Vector3 exit = doorPos + side * 4.5f + vehicleForward * (alighting * 0.8f);
                rider.WalkTo(exit, npc =>
                {
                    npc.SetState(NpcState.Leaving);
                    npc.WalkTo(npc.transform.position + side * 14f, n2 =>
                    {
                        leaving.Remove(n2);
                        Destroy(n2.gameObject);
                    });
                });
                leaving.Add(rider);
            }

            int boarding = 0;
            List<NpcAgent> waiting;
            if (waitingByStop.TryGetValue(stopIndex, out waiting))
            {
                waitingByStop.Remove(stopIndex);
                foreach (NpcAgent npc in waiting)
                {
                    boarding++;
                    boardingTickets.Add(npc.Ticket);
                    npc.SetState(NpcState.Boarding);
                    Vector3 queuePos = doorPos + side * (1.2f + boarding * 0.55f);
                    npc.WalkTo(queuePos, n1 =>
                    {
                        n1.WalkTo(doorPos, n2 =>
                        {
                            n2.SetState(NpcState.Riding);
                            n2.gameObject.SetActive(false);
                            riders.Add(n2);
                            if (riders.Count % 3 == 1)
                                ShowRiderBubble(BoardLines[riders.Count % BoardLines.Length]);
                        });
                    });
                }
            }
            if (done != null) done(boarding, alighting, alightedTrips, boardingTickets);
        }

        public void OnHarshBrake()
        {
            if (riders.Count == 0) return;
            foreach (NpcAgent rider in riders) rider.OnHarshBraking();
            ShowRiderBubble(riders[Random.Range(0, riders.Count)]
                .PersonalityLine("harsh"));
        }

        /// <summary>過站未停：候車者抱怨+耐心大減，車上乘客滿意度下降。</summary>
        public void OnMissedStop(int stopIndex)
        {
            MissedStopCount++;
            List<NpcAgent> waiting;
            if (waitingByStop.TryGetValue(stopIndex, out waiting))
            {
                foreach (NpcAgent npc in waiting)
                {
                    npc.ShowBubble(npc.PersonalityLine("missed"), 3.2f);
                    npc.TickPatience(60f, false); // 耐心大減，可能直接放棄
                }
            }
            foreach (NpcAgent rider in riders) rider.OnHarshBraking();
            if (riders.Count > 0)
                ShowRiderBubble("怎麼過站了？我要下車");
        }

        public void OnSmoothArrival()
        {
            if (riders.Count == 0) return;
            foreach (NpcAgent rider in riders) rider.OnSmoothStop();
            if (Random.value < 0.6f)
                ShowRiderBubble(riders[Random.Range(0, riders.Count)]
                    .PersonalityLine("thanks"));
        }

        void ShowRiderBubble(string text)
        {
            if (riderBubble == null) return;
            riderBubble.text = text;
            riderBubbleTimer = 2.8f;
            riderBubbleGo.SetActive(true);
        }

        void RecordSatisfaction(float value)
        {
            satisfactionSum += value;
            satisfactionSamples++;
        }

        /// <summary>平均滿意度（含車上乘客目前值），無樣本回傳 80。</summary>
        public float AverageSatisfaction
        {
            get
            {
                float sum = satisfactionSum;
                int n = satisfactionSamples;
                foreach (NpcAgent rider in riders) { sum += rider.Satisfaction; n++; }
                return n == 0 ? 80f : sum / n;
            }
        }
    }
}
