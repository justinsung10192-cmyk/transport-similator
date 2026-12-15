#!/usr/bin/env python3
"""VerdictGuard.cs 純邏輯鏡像測試（2026-12-15 08:33 輪）。

鏡像 NonceReplayCache（有界 FIFO）與 TryAccept 順序
（欄位→canonical→驗簽→時效→nonce，nonce 全通過才記錄），
並以 verdict_signing.py 的 canonical 向量交叉核對。
C# 本身未經 Unity 編譯（並行 v65 建置中），check_csharp 僅靜態自檢；
正式驗證待下一輪 Linux player 建置。
"""
import hashlib
import importlib.util
import pathlib
import re

_here = pathlib.Path(__file__).parent
_spec = importlib.util.spec_from_file_location(
    "verdict_signing", _here / "verdict_signing.py")
vs = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(vs)

_NONCE_RE = re.compile(r"^[A-Za-z0-9_-]{16,64}$")


class NonceReplayCache:
    def __init__(self, capacity=512):
        self.capacity = capacity if capacity > 0 else 512
        self.order = []
        self.seen = set()

    def try_record(self, nonce):
        if not (isinstance(nonce, str) and _NONCE_RE.match(nonce)):
            return False
        if nonce in self.seen:
            return False
        self.seen.add(nonce)
        self.order.append(nonce)
        while len(self.order) > self.capacity:
            self.seen.discard(self.order.pop(0))
        return True

    def serialize(self):
        return "\n".join(self.order)

    @classmethod
    def restore(cls, text, capacity=512):
        cache = cls(capacity)
        if text:
            for line in text.split("\n"):
                cache.try_record(line.strip())
        return cache


def try_accept(verdict, signature_ok, now, cache):
    """鏡像 TryAccept：verifier 以 signature_ok 布林代替。"""
    if cache is None or signature_ok is None:
        return None
    payload = vs.canonical_payload(verdict)
    if payload is None or not signature_ok:
        return None
    if abs(now - verdict["issuedAtUnix"]) > vs.CLOCK_SKEW_SECONDS:
        return None
    if not cache.try_record(verdict["nonce"]):
        return None
    expired = (verdict.get("expiresAtUnix") is not None
               and verdict["expiresAtUnix"] <= now)
    return {"packId": verdict["packId"],
            "granted": not verdict.get("revoked", False) and not expired,
            "revoked": verdict.get("revoked", False)}


def main():
    now = 1_800_000_000
    base = {"verified": True, "source": "google-play", "packId": "route-83",
            "transactionId": "txn.001", "revoked": False,
            "grantedAtUnix": now, "expiresAtUnix": None,
            "issuedAtUnix": now, "nonce": "Ab3_-xY9kLmNoPqRsTuV"}
    # canonical 向量與 verdict_signing 一致
    digest = hashlib.sha256(vs.canonical_payload(base)).hexdigest()
    assert digest == ("46f412dfdfd9ddc3a26bb739ab21d88a8d223ff6c00db4e7"
                      "a68b92c4f5a82386"), digest

    cache = NonceReplayCache()
    assert try_accept(base, True, now, cache)["granted"] is True
    assert try_accept(base, True, now, cache) is None, "replay rejected"
    # 壞簽章不燒 nonce：之後合法 verdict 仍可接受
    v2 = dict(base, nonce="Bb3_-xY9kLmNoPqRsTuV")
    assert try_accept(v2, False, now, cache) is None
    assert try_accept(v2, True, now, cache) is not None, "nonce not burned"
    # 時效邊界：±300 接受、301 拒絕，且拒絕不燒 nonce
    v3 = dict(base, nonce="Cb3_-xY9kLmNoPqRsTuV", issuedAtUnix=now - 300)
    assert try_accept(v3, True, now, cache) is not None
    v4 = dict(base, nonce="Db3_-xY9kLmNoPqRsTuV", issuedAtUnix=now - 301)
    assert try_accept(v4, True, now, cache) is None
    assert try_accept(dict(v4, issuedAtUnix=now), True, now, cache) is not None
    # 撤銷/到期不授予但仍消耗 nonce（防重送）
    v5 = dict(base, nonce="Eb3_-xY9kLmNoPqRsTuV", revoked=True)
    r5 = try_accept(v5, True, now, cache)
    assert r5["granted"] is False and r5["revoked"] is True
    v6 = dict(base, nonce="Fb3_-xY9kLmNoPqRsTuV", expiresAtUnix=now)
    assert try_accept(v6, True, now, cache)["granted"] is False
    # 未接線（verifier/cache None）fail-closed
    assert try_accept(base, None, now, NonceReplayCache()) is None
    assert try_accept(base, True, now, None) is None

    # FIFO 淘汰：容量 3，第 4 個進來淘汰最舊；被淘汰者可再記錄
    # （舊 verdict 另受時效保護，見 VerdictGuard.cs 註解）
    small = NonceReplayCache(3)
    nonces = [f"N{i:015d}ab" for i in range(4)]
    for n in nonces:
        assert small.try_record(n)
    assert len(small.seen) == 3 and nonces[0] not in small.seen
    assert small.try_record(nonces[0]) is True
    # 序列化往返：壞行略過、重複行不重複計、容量上限生效
    restored = NonceReplayCache.restore(
        "bad line!\n" + "\n".join(nonces) + "\n" + nonces[1], 3)
    assert len(restored.seen) == 3
    assert restored.serialize().split("\n") == nonces[1:]
    assert NonceReplayCache.restore("", 3).seen == set()
    assert NonceReplayCache(0).capacity == 512
    print("verdict_guard: ALL PASS (canonical vector + 15 checks)")


if __name__ == "__main__":
    main()
