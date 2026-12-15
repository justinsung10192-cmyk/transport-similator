#!/usr/bin/env python3
"""商店 verdict 簽章契約參考實作（v62 下一階段，2026-12-15 08:18 輪）。

設計要點（見 Docs/STORE_VERDICT_SIGNING.md）：
- 用非對稱簽章（Ed25519）：後端私鑰簽、遊戲端只內嵌公鑰驗。
  HMAC 共用密鑰絕不可放進遊戲端（APK 可被拆出密鑰偽造 verdict），
  因此本檔的 HMAC 僅供後端內部/測試向量示範 canonical 格式，
  正式上線必須換 Ed25519（後端 libsodium/PyNaCl、Unity 端同演算法）。
- canonical payload 為固定欄位序、UTF-8、LF 分隔，避免 JSON
  序列化差異（鍵序/空白/數字格式）造成驗簽不一致。
- 含 issuedAtUnix + nonce + transactionId 防重放：遊戲端驗
  issuedAt 在 ±300s 內（沿用 v61 EntitlementClockSkewSeconds）、
  nonce/transaction 未用過才接受；過期/重放一律 fail-closed
  （回 None：不授予、也不移除既有權益，與 v62 ParseVerdict 一致）。
"""
import hashlib
import hmac
import re

SCHEMA = "ksim-verdict-v1"
CLOCK_SKEW_SECONDS = 300
_ID_RE = re.compile(r"^[a-z0-9._-]{1,128}$")
_NONCE_RE = re.compile(r"^[A-Za-z0-9_-]{16,64}$")
_SOURCES = {"google-play", "app-store", "steam"}


def _valid_id(v):
    return (isinstance(v, str) and _ID_RE.match(v) and not v.startswith(".")
            and not v.endswith(".") and ".." not in v)


def canonical_payload(verdict):
    """verdict dict -> canonical bytes；任一欄位不合規回 None。"""
    if not isinstance(verdict, dict):
        return None
    if verdict.get("verified") is not True:
        return None
    source, pack = verdict.get("source"), verdict.get("packId")
    txn, nonce = verdict.get("transactionId"), verdict.get("nonce")
    if source not in _SOURCES or not _valid_id(pack) or not _valid_id(txn):
        return None
    if not (isinstance(nonce, str) and _NONCE_RE.match(nonce)):
        return None
    revoked = verdict.get("revoked", False)
    if not isinstance(revoked, bool):
        return None
    ints = {}
    for k in ("grantedAtUnix", "issuedAtUnix"):
        v = verdict.get(k)
        if not isinstance(v, int) or isinstance(v, bool) or v < 0:
            return None
        ints[k] = v
    exp = verdict.get("expiresAtUnix")
    if exp is not None and (not isinstance(exp, int)
                            or isinstance(exp, bool) or exp < 0):
        return None
    lines = [SCHEMA, source, pack, txn,
             "revoked=1" if revoked else "revoked=0",
             f"grantedAtUnix={ints['grantedAtUnix']}",
             f"expiresAtUnix={'' if exp is None else exp}",
             f"issuedAtUnix={ints['issuedAtUnix']}",
             f"nonce={nonce}"]
    return ("\n".join(lines) + "\n").encode("utf-8")


def sign_hmac_demo(key: bytes, verdict) -> str:
    """僅供測試向量/後端內部；遊戲端驗簽必須用 Ed25519 公鑰。"""
    payload = canonical_payload(verdict)
    if payload is None:
        raise ValueError("invalid verdict")
    return hmac.new(key, payload, hashlib.sha256).hexdigest()


def verify_hmac_demo(key: bytes, verdict, signature_hex, now_unix,
                     seen_nonces):
    """驗簽＋時效＋重放；通過回 verdict，否則 None（fail-closed）。"""
    payload = canonical_payload(verdict)
    if payload is None or not isinstance(signature_hex, str):
        return None
    expected = hmac.new(key, payload, hashlib.sha256).hexdigest()
    if not hmac.compare_digest(expected, signature_hex.lower()):
        return None
    if abs(now_unix - verdict["issuedAtUnix"]) > CLOCK_SKEW_SECONDS:
        return None
    if verdict["nonce"] in seen_nonces:
        return None
    seen_nonces.add(verdict["nonce"])
    return verdict


if __name__ == "__main__":
    key = b"demo-only-not-for-production"
    now = 1_800_000_000
    v = {"verified": True, "source": "google-play", "packId": "route-83",
         "transactionId": "txn.001", "revoked": False,
         "grantedAtUnix": now, "expiresAtUnix": None,
         "issuedAtUnix": now, "nonce": "Ab3_-xY9kLmNoPqRsTuV"}
    sig = sign_hmac_demo(key, v)
    seen = set()
    assert verify_hmac_demo(key, v, sig, now, seen) is v, "valid"
    assert verify_hmac_demo(key, v, sig, now, seen) is None, "replay"
    tampered = dict(v, packId="route-red", nonce="Zz3_-xY9kLmNoPqRsTuV")
    assert verify_hmac_demo(key, tampered, sig, now, set()) is None, "tamper"
    stale = dict(v, issuedAtUnix=now - 301, nonce="Yy3_-xY9kLmNoPqRsTuV")
    assert verify_hmac_demo(key, stale, sign_hmac_demo(key, stale),
                            now, set()) is None, "stale"
    assert canonical_payload(dict(v, verified=False)) is None, "unverified"
    assert canonical_payload(dict(v, source="dev")) is None, "dev source"
    assert canonical_payload(dict(v, nonce="short")) is None, "nonce"
    assert canonical_payload(dict(v, grantedAtUnix=True)) is None, "bool int"
    # 欄位序不影響 canonical（dict 插入序不同、內容相同）
    reordered = dict(reversed(list(v.items())))
    assert canonical_payload(reordered) == canonical_payload(v), "order"
    print("verdict_signing: ALL PASS (9 checks)")
    print("test vector sha256(canonical) =",
          hashlib.sha256(canonical_payload(v)).hexdigest())
