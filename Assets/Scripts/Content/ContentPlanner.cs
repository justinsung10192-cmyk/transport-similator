using System;
using System.Collections.Generic;

namespace KaohsiungSim.Content
{
    /// <summary>內容包更新規劃結果：下載清單（依賴在前）+ 每包判定紀錄。</summary>
    public sealed class ContentPlanResult
    {
        public readonly List<ContentPack> Downloads = new List<ContentPack>();
        public readonly List<string> Decisions = new List<string>();
    }

    /// <summary>
    /// 內容包/DLC 更新規劃純邏輯（無 UnityEngine 依賴，可獨立驗證，v43）。
    /// 取代 ContentRegistry 內舊 PlanUpdate 的問題：Dictionary 迭代順序不確定、
    /// 缺依賴靜默忽略、付費包未驗權益就排下載、最低程式版/無效包無原因跳過。
    /// 規則：
    /// - 遠端目錄同 id 重複：取版本最高者（同版以 url/sha 字典序定版，結果與輸入順序無關）。
    /// - 下載順序為拓撲排序（依賴先於被依賴者），根與依賴皆以 id 字典序走訪，完全確定性。
    /// - 父包已最新仍檢查依賴：本機缺依賴（狀態損壞）時照樣補下依賴包。
    /// - 依賴不在遠端目錄但本機已安裝：視為已滿足；兩者皆無：BLOCKED missing-dependency。
    /// - 循環依賴、付費未授權、程式版過舊、無連結/sha256 格式錯誤/大小異常：
    ///   該包與其被依賴者一律 BLOCKED 並記錄原因，絕不排入下載。
    /// - 內建包（BuiltIn）隨 APK 出貨：SKIP built-in，視為已滿足。
    /// </summary>
    public static class ContentPlanner
    {
        enum State { Visiting, Done }

        public static ContentPlanResult Plan(
            IEnumerable<ContentPack> remoteCatalog,
            IDictionary<string, int> installedVersions,
            int appVersionCode,
            ICollection<string> entitlements)
        {
            var result = new ContentPlanResult();
            var remote = Dedupe(remoteCatalog, result.Decisions);
            var entitled = entitlements == null
                ? new HashSet<string>()
                : new HashSet<string>(entitlements);
            var states = new Dictionary<string, State>();
            var satisfied = new Dictionary<string, bool>();
            var stack = new List<string>();

            var roots = new List<string>(remote.Keys);
            roots.Sort(StringComparer.Ordinal);
            foreach (string id in roots)
                Visit(id, remote, installedVersions, appVersionCode,
                    entitled, states, satisfied, stack, result);
            return result;
        }

        static Dictionary<string, ContentPack> Dedupe(
            IEnumerable<ContentPack> catalog, List<string> decisions)
        {
            var remote = new Dictionary<string, ContentPack>();
            if (catalog == null) return remote;
            foreach (var p in catalog)
            {
                if (p == null || string.IsNullOrEmpty(p.Id))
                {
                    decisions.Add("(no-id) BLOCKED invalid-id");
                    continue;
                }
                ContentPack old;
                if (!remote.TryGetValue(p.Id, out old))
                {
                    remote[p.Id] = p;
                    continue;
                }
                ContentPack keep = CompareCandidate(p, old) > 0 ? p : old;
                ContentPack drop = keep == p ? old : p;
                remote[p.Id] = keep;
                decisions.Add(p.Id + " v" + drop.Version
                    + " SKIP duplicate (kept v" + keep.Version + ")");
            }
            return remote;
        }

        static int CompareCandidate(ContentPack a, ContentPack b)
        {
            int c = a.Version.CompareTo(b.Version);
            if (c != 0) return c;
            c = string.CompareOrdinal(a.DownloadUrl ?? "", b.DownloadUrl ?? "");
            if (c != 0) return c;
            return string.CompareOrdinal(a.Sha256 ?? "", b.Sha256 ?? "");
        }

        /// <summary>回傳該包是否「已滿足」（本機可用或已排入下載）。</summary>
        static bool Visit(string id,
            Dictionary<string, ContentPack> remote,
            IDictionary<string, int> installed,
            int appVersionCode, HashSet<string> entitled,
            Dictionary<string, State> states,
            Dictionary<string, bool> satisfied,
            List<string> stack, ContentPlanResult result)
        {
            State st;
            if (states.TryGetValue(id, out st))
            {
                if (st == State.Done) return satisfied[id];
                // 循環：stack 中 id 起的整圈標記為不滿足，原因在此記錄一次
                int from = stack.IndexOf(id);
                var cycle = new List<string>();
                for (int i = from; i < stack.Count; i++) cycle.Add(stack[i]);
                result.Decisions.Add(id + " BLOCKED dependency-cycle: "
                    + string.Join(" -> ", cycle.ToArray()) + " -> " + id);
                foreach (string member in cycle) satisfied[member] = false;
                return false;
            }

            ContentPack pack = remote[id];
            states[id] = State.Visiting;
            stack.Add(id);

            bool depsOk = true;
            string blockedBy = null;
            if (pack.Dependencies != null)
            {
                var deps = new List<string>(pack.Dependencies);
                deps.Sort(StringComparer.Ordinal);
                foreach (string dep in deps)
                {
                    if (string.IsNullOrEmpty(dep) || dep == id && !remote.ContainsKey(dep))
                        continue;
                    if (remote.ContainsKey(dep))
                    {
                        if (!Visit(dep, remote, installed, appVersionCode,
                                entitled, states, satisfied, stack, result))
                        { depsOk = false; blockedBy = dep; }
                    }
                    else if (installed == null || !installed.ContainsKey(dep)
                        || installed[dep] <= 0)
                    {
                        result.Decisions.Add(id + " v" + pack.Version
                            + " BLOCKED missing-dependency " + dep);
                        depsOk = false; blockedBy = dep;
                    }
                    // 依賴不在遠端但本機已安裝：已滿足，不需動作
                }
            }

            stack.RemoveAt(stack.Count - 1);
            states[id] = State.Done;

            bool cycleMember;
            if (satisfied.TryGetValue(id, out cycleMember) && !cycleMember)
            {
                // 已被循環判定封鎖，不再重複判定
                return false;
            }

            if (!depsOk)
            {
                result.Decisions.Add(id + " v" + pack.Version
                    + " BLOCKED dependency-blocked " + blockedBy);
                satisfied[id] = false;
                return false;
            }

            int local = 0;
            bool has = installed != null && installed.TryGetValue(id, out local);
            if (!has) local = 0;
            bool need = !has || pack.Version > local;

            if (pack.Version <= 0)
                return Block(result, satisfied, id, pack, "invalid-version");
            if (!need)
            {
                result.Decisions.Add(id + " v" + pack.Version
                    + " SKIP up-to-date local=v" + local);
                satisfied[id] = true;
                return true;
            }
            if (pack.BuiltIn)
            {
                result.Decisions.Add(id + " v" + pack.Version
                    + " SKIP built-in local=v" + local);
                satisfied[id] = true;
                return true;
            }
            if (appVersionCode < pack.MinAppVersionCode)
                return Block(result, satisfied, id, pack,
                    "min-app-version " + pack.MinAppVersionCode
                    + " > app " + appVersionCode);
            if (pack.Paid && !entitled.Contains(id))
                return Block(result, satisfied, id, pack, "paid-not-entitled");
            if (string.IsNullOrEmpty(pack.DownloadUrl))
                return Block(result, satisfied, id, pack, "no-url");
            if (!IsSha256(pack.Sha256))
                return Block(result, satisfied, id, pack, "bad-sha256");
            if (pack.SizeBytes <= 0)
                return Block(result, satisfied, id, pack, "bad-size");

            result.Downloads.Add(pack);
            result.Decisions.Add(id + " v" + pack.Version
                + " DOWNLOAD local=v" + local);
            satisfied[id] = true;
            return true;
        }

        static bool Block(ContentPlanResult result,
            Dictionary<string, bool> satisfied,
            string id, ContentPack pack, string reason)
        {
            result.Decisions.Add(id + " v" + pack.Version + " BLOCKED " + reason);
            satisfied[id] = false;
            return false;
        }

        static bool IsSha256(string s)
        {
            if (string.IsNullOrEmpty(s) || s.Length != 64) return false;
            foreach (char c in s)
            {
                bool hex = (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f')
                    || (c >= 'A' && c <= 'F');
                if (!hex) return false;
            }
            return true;
        }
    }
}
