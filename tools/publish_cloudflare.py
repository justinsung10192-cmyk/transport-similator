#!/usr/bin/env python3
"""Publish update manifests + map pack to Cloudflare Workers+KV (free tier).

Why not Pages/R2: Pages single-file limit ~25MiB excludes the 79MB APK;
R2 is not enabled on the account (dashboard enablement, may require a
payment method) and we do not spend (user 2026-12-15: no card, no R2;
APK goes to GitHub Releases instead). Map/audio packs + manifests fit KV.
Audio pack holds only the cut announcement segments; the user explicitly
approved public Cloudflare hosting of the segment pack on 2026-12-15
(the original 72-minute recording is never uploaded).

Usage: python3 tools/publish_cloudflare.py
         [--worker-only|--packs-only|--manifests-only]
An exclusive lock file prevents parallel rounds redeploying the Worker
over each other (that broke the 2026-12-15 07:03 upload).
Files are chunked (60KB, CLI single-arg limit) into KV keys file:<path>:<i> plus file:<path>:meta.
The Worker reassembles and serves them at stable URLs.
"""
import base64, json, subprocess, sys, pathlib, hashlib

ROOT = pathlib.Path(__file__).resolve().parent.parent
CF = "/opt/hatch/bin/cloudflare"
KV_TITLE = "kaohsiung-sim-update"
WORKER = "kaohsiung-sim-update"
CHUNK = 60_000

# 上傳順序即發布交易順序（2026-12-15 11:03 輪修正）：資料包先、
# catalog 次之、version.json 最後。manifest 先上線而包未傳完時，
# 客戶端會拿到指向不存在包的 manifest 導致下載失敗。
FILES = {
    "packs/map-v2.zip": ROOT / "ContentPacks/map-v2.zip",
    "packs/map-v3.zip": ROOT / "ContentPacks/map-v3.zip",
    "packs/audio-v1.zip": ROOT / "ContentPacks/audio-v1.zip",
    "packs/models-v1.zip": ROOT / "ContentPacks/models-v1.zip",
    "update/catalog.json": ROOT / "update/catalog.json",
    "update/version.json": ROOT / "update/version.json",
}
CONTENT_TYPES = {".json": "application/json", ".zip": "application/zip"}

WORKER_CODE = r"""
const UPLOAD_TOKEN = "__UPLOAD_TOKEN__";
export default {
  async fetch(request, env) {
    const url = new URL(request.url);
    const path = url.pathname.replace(/^\//, "");
    if (request.method === "PUT" && path.startsWith("upload/")) {
      if (!UPLOAD_TOKEN || request.headers.get("x-upload-token") !== UPLOAD_TOKEN)
        return new Response("forbidden", {status: 403});
      const target = path.slice("upload/".length);
      const buf = await request.arrayBuffer();
      const digest = await crypto.subtle.digest("SHA-256", buf);
      const sha = [...new Uint8Array(digest)].map(b=>b.toString(16).padStart(2,"0")).join("");
      await env.FILES.put(`file:${target}:0`, buf);
      const ct = target.endsWith(".json") ? "application/json" : "application/zip";
      await env.FILES.put(`file:${target}:meta`, JSON.stringify(
        {chunks:1, size:buf.byteLength, sha256:sha, contentType:ct}));
      return Response.json({ok:true, path:target, size:buf.byteLength, sha256:sha});
    }
    if (!path) return new Response("kaohsiung-sim update hosting\n", {headers:{"content-type":"text/plain"}});
    const metaRaw = await env.FILES.get(`file:${path}:meta`);
    if (!metaRaw) return new Response("not found", {status: 404});
    const meta = JSON.parse(metaRaw);
    const parts = [];
    for (let i = 0; i < meta.chunks; i++) {
      const buf = await env.FILES.get(`file:${path}:${i}`, "arrayBuffer");
      if (!buf) return new Response("missing chunk", {status: 502});
      parts.push(buf);
    }
    return new Response(new Blob(parts), {headers: {
      "content-type": meta.contentType,
      "content-length": String(meta.size),
      "cache-control": path.endsWith(".json") ? "public, max-age=60" : "public, max-age=86400",
      "x-content-sha256": meta.sha256,
    }});
  }
};
"""

def cf_execute(code):
    args = json.dumps({"code": code})
    r = subprocess.run([CF, "execute", "--arguments-json", args],
                       capture_output=True, text=True, timeout=600)
    if r.returncode != 0:
        raise SystemExit(f"cloudflare execute failed: {r.stdout[-500:]} {r.stderr[-500:]}")
    out = json.loads(r.stdout)
    text = out["content"][0]["text"] if out.get("content") else ""
    return json.loads(text) if text.strip().startswith(("{", "[")) else text

def ensure_kv():
    res = cf_execute(f"""async () => {{
      const list = await cloudflare.request({{method:"GET", path:`/accounts/${{accountId}}/storage/kv/namespaces`}});
      const found = list.result.find(n => n.title === "{KV_TITLE}");
      if (found) return {{id: found.id, created: false}};
      const made = await cloudflare.request({{method:"POST", path:`/accounts/${{accountId}}/storage/kv/namespaces`, body:{{title:"{KV_TITLE}"}}}});
      return {{id: made.result.id, created: true}};
    }}""")
    print("KV namespace:", res)
    return res["id"]

def deploy_worker(kv_id, token=""):
    code = f"""async () => {{
      const metadata = {{main_module:"worker.js", compatibility_date:"2026-01-01",
        bindings:[{{type:"kv_namespace", name:"FILES", namespace_id:"{kv_id}"}}]}};
      const form = new FormData();
      form.append("metadata", new Blob([JSON.stringify(metadata)], {{type:"application/json"}}));
      form.append("worker.js", new Blob([{json.dumps(WORKER_CODE.replace("__UPLOAD_TOKEN__", token))}], {{type:"application/javascript+module"}}), "worker.js");
      const r = await cloudflare.request({{method:"PUT", path:`/accounts/${{accountId}}/workers/scripts/{WORKER}`, body:form}});
      const sub = await cloudflare.request({{method:"POST", path:`/accounts/${{accountId}}/workers/scripts/{WORKER}/subdomain`, body:{{enabled:true}}}}).catch(e=>({{error:String(e).slice(0,200)}}));
      return {{deployed: !!r.success, subdomain: sub.result || sub}};
    }}"""
    print("Worker:", cf_execute(code))

def upload_file(kv_id, path, local):
    data = local.read_bytes()
    sha = hashlib.sha256(data).hexdigest()
    chunks = [data[i:i+CHUNK] for i in range(0, len(data), CHUNK)] or [b""]
    for i, chunk in enumerate(chunks):
        b64 = base64.b64encode(chunk).decode()
        code = f"""async () => {{
          const bin = Uint8Array.from(atob("{b64}"), c => c.charCodeAt(0));
          const r = await cloudflare.request({{method:"PUT",
            path:`/accounts/${{accountId}}/storage/kv/namespaces/{kv_id}/values/${{encodeURIComponent("file:{path}:{i}")}}`,
            body: bin, contentType:"application/octet-stream"}});
          return {{ok: r.success}};
        }}"""
        cf_execute(code)
        print(f"  {path} chunk {i+1}/{len(chunks)}")
    meta = {"chunks": len(chunks), "size": len(data), "sha256": sha,
            "contentType": CONTENT_TYPES.get(local.suffix, "application/octet-stream")}
    code = f"""async () => {{
      const r = await cloudflare.request({{method:"PUT",
        path:`/accounts/${{accountId}}/storage/kv/namespaces/{kv_id}/values/${{encodeURIComponent("file:{path}:meta")}}`,
        body: {json.dumps(json.dumps(meta))}, contentType:"text/plain"}});
      return {{ok: r.success}};
    }}"""
    cf_execute(code)
    print(f"{path}: {len(data)} bytes sha256={sha}")

def main():
    import fcntl
    lock = open(ROOT / "tools/.publish_cloudflare.lock", "w")
    try:
        fcntl.flock(lock, fcntl.LOCK_EX | fcntl.LOCK_NB)
    except BlockingIOError:
        raise SystemExit("another publish_cloudflare run holds the lock; "
                         "not redeploying the Worker over it")
    if "--worker-only" not in sys.argv:
        # 發布前本地一致性閘門（fail-closed，2026-12-15 11:03 輪）：
        # manifest/catalog/片段與本機包 sha/大小、apkUrl 版號一致
        # 才准上傳。不做線上防降級：同版換資料包（如 v65 換 map-v3）
        # 是合法發布，線上比對由 verify_publish_manifest.py --live
        # 在發布後讀回驗證。
        import verify_publish_manifest
        errors, warnings = verify_publish_manifest.verify(ROOT)
        for w in warnings:
            print("preflight WARN:", w)
        if errors:
            for e in errors:
                print("preflight FAIL:", e)
            raise SystemExit("publish preflight failed; nothing uploaded")
        print("publish preflight PASS")
    kv_id = ensure_kv()
    if "--worker-only" in sys.argv:
        deploy_worker(kv_id); return
    files = FILES
    if "--packs-only" in sys.argv:
        files = {k: v for k, v in FILES.items() if k.startswith("packs/")}
    elif "--manifests-only" in sys.argv:
        files = {k: v for k, v in FILES.items() if k.startswith("update/")}
    import secrets, time
    token = secrets.token_hex(24)
    deploy_worker(kv_id, token)  # temporary upload-enabled worker
    base = "https://kaohsiung-sim-update.justinsung1019-2.workers.dev"

    def put(path, local=None, data=None):
        # curl, not urllib: an edge still serving the old read-only worker
        # answers 403 without reading the body, which reset urllib mid-send
        # (SSL EOF) on multi-MB packs (2026-12-15). curl reports the status.
        cmd = ["curl", "-sS", "--max-time", "300", "-X", "PUT",
               "-H", f"x-upload-token: {token}", "-H", "Expect:",
               "-w", "\n%{http_code}", base + "/upload/" + path,
               "--data-binary", f"@{local}" if local else "@-"]
        r = subprocess.run(cmd, input=data, capture_output=True)
        body, _, status = r.stdout.decode(errors="replace").rpartition("\n")
        return int(status or 0), body, r.stderr.decode(errors="replace")

    try:
        # Probe with a tiny body until the token worker has propagated;
        # never start a multi-MB pack against a not-yet-updated edge.
        for attempt in range(48):
            status, body, err = put("probe", data=b"ok")
            if status == 200:
                print(f"upload worker live after {attempt + 1} probe(s)")
                break
            print(f"  probe {attempt + 1}: HTTP {status} {err.strip()[:80]}")
            time.sleep(10)
        else:
            raise SystemExit("upload worker never propagated (probe failed)")
        for path, local in files.items():
            data = local.read_bytes()
            local_sha = hashlib.sha256(data).hexdigest()
            for attempt in range(8):
                status, body, err = put(path, local=local)
                if status == 200:
                    resp = json.loads(body)
                    if resp.get("sha256") != local_sha or \
                            resp.get("size") != len(data):
                        raise SystemExit(
                            f"{path}: server sha/size mismatch {resp} "
                            f"vs local {local_sha}/{len(data)}")
                    print(path, resp)
                    print("  local sha256", local_sha,
                          "(server match verified)")
                    break
                print(f"  {path} attempt {attempt + 1}: HTTP {status} "
                      f"{body[:120]} {err.strip()[:80]}")
                if status not in (0, 403, 502, 503) or attempt == 7:
                    raise SystemExit(f"{path}: upload failed HTTP {status}")
                time.sleep(15)
    finally:
        deploy_worker(kv_id)  # back to read-only, token gone
    print("base URL: https://kaohsiung-sim-update.justinsung1019-2.workers.dev/")


if __name__ == "__main__":
    main()
