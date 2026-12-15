# 商店 verdict 簽章契約（2026-12-15 08:18 輪，v62 下一階段）

## 為什麼要簽章
v62 的 verdict 靠 HTTPS 傳輸保護；但裝置持有者可攔截/偽造本機
回應（代理、改 hosts、patch 網路層）。簽章讓遊戲端能確認 verdict
確實出自自家後端，且未被竄改 packId/到期時間。

## 演算法決定：Ed25519（非對稱），不用 HMAC
- HMAC 共用密鑰若內嵌遊戲端，APK 被拆解即可取出密鑰偽造任意
  verdict——等於沒有保護。**禁止**把 HMAC 密鑰放進遊戲端。
- Ed25519：後端持私鑰（環境變數/密鑰管理，永不進 repo），
  遊戲端只內嵌公鑰（可公開）。後端用 libsodium/PyNaCl，
  Unity 端用同演算法實作（接線時評估套件授權與體積，先不花錢）。
- `tools/verdict_signing.py` 的 HMAC 僅示範 canonical 格式與
  測試向量，正式簽/驗換 Ed25519，canonical payload 不變。

## Canonical payload（ksim-verdict-v1）
固定欄位序、UTF-8、LF 分隔、尾端 LF，避免 JSON 鍵序/空白差異：
```
ksim-verdict-v1
<source>            google-play | app-store | steam
<packId>
<transactionId>
revoked=0|1
grantedAtUnix=<int>
expiresAtUnix=<int 或空（買斷）>
issuedAtUnix=<int>
nonce=<16–64 字元 [A-Za-z0-9_-]>
```
欄位驗證沿用 v62：id 字元集 [a-z0-9._-]、長度 ≤128、無 `..`；
verified 必須為布林 true 才組 payload。

## 防重放 / fail-closed
- issuedAtUnix 與裝置時間差 >300s（沿用 v61 clock skew）拒絕。
- nonce 單次使用：遊戲端記錄已用 nonce（上限保留最近 N 筆，
  實作時定），重複即拒絕。transactionId 同包同來源重送由
  v62 ApplyVerdict 取代語意處理，不重複授予。
- 驗簽/時效/重放任一失敗回 null：不授予、也不移除既有權益
  （與 v62 ParseVerdict 一致，後端異常不誤收回已購權益）。
- 金鑰輪替：verdict 帶 keyId 欄位（接線時加入 canonical v2 或
  以公鑰清單比對），舊公鑰保留一個發布週期後移除。

## 未接線（誠實標註）
後端與商店帳號未接（需使用者商店帳號/部署決策、先不花錢）；
本輪只定契約＋參考實作＋測試向量，未改遊戲端程式（主對話
v65 車站工作進行中，避免互覆），未真機驗證。接線順序：
後端 Ed25519 簽 → 遊戲端公鑰驗 → ParseVerdict → ApplyVerdict。

## 08:33 輪補記：遊戲端 VerdictGuard 落地（未接線/未建置）
- 新增 `Assets/Scripts/Content/VerdictGuard.cs`：SignedVerdict、
  IVerdictSignatureVerifier（Ed25519 公鑰實作待選型注入）、
  NonceReplayCache（有界 FIFO 512、Serialize/Restore 落檔格式）、
  VerdictGuard.TryAccept（欄位→canonical→驗簽→±300s 時效→nonce
  防重放，nonce 全通過才記錄避免壞簽章燒 nonce；Granted 語意與
  v62 ParseVerdict 一致：撤銷/到期不授予）。verifier/cache 未接線
  時 fail-closed 不授予。
- `tools/verdict_guard_test.py` 鏡像測試 ALL PASS（canonical 向量
  與 verdict_signing.py 一致＋15 檢查）；check_csharp PASS（靜態）。
- 未 Unity 編譯：主對話 v65 車站截圖並行中，避免 Library 互撞；
  下一輪建置時一併編譯驗證。未打包/未發布，現行發布仍 v63
  （GitHub Release 連結 08:33 實測 200、81,950,336B 與
  version.json 一致；Cloudflare version.json 200）。
