# v70（開發中，未打包）：交通號誌（台灣版）

## 15:03 輪次：橫式燈箱+遮光罩+小綠人倒數
- 背景：舊號誌只有桿上直式三色方燈，且燈面朝 -Dir
  （朝離開路口的車流，方向錯誤）；無行人號誌。
- 新增 `Core/SignalTimingLogic` 純邏輯：車行雙相位週期
  （綠26/黃3/全紅1，沿用 v19 全圖同步近似、非逐路口實測）、
  行人小綠人常亮→最後 7s 閃爍（1Hz）→小紅人、兩位數
  倒數（綠燈剩餘/距下次綠燈，向上取整封頂 99）、七段遮罩。
  `SignalCycle.StateAt/GreenRemaining` 改委派本邏輯，
  NPC 停等/行人判斷公式不變。
- `SignalCycle` 新增行人燈（2 相位×紅/綠人）與倒數七段
  （2 相位×2 位×7 段）共用材質切換，只在狀態/秒數變化時
  更新（閃爍期 0.5s 一次）；段材質以藍通道微偏移編碼區分。
- `TileMeshBuilder.BuildTaiwanSignal`：懸臂伸至來車道上方
  橫式燈箱（駕駛視角左紅中黃右綠）+背板+遮光罩（上罩+
  頰板）、桿上直式輔助燈箱、燈面修正朝 +Dir 來車；
  桿下行人燈箱朝斑馬線對側，小紅人站立/小綠人跨步人形段
  +兩位數七段倒數。位置仍為路口臂推導近似，非逐路口實測。
- 成本註記：倒數 28 段各一材質桶，僅含號誌的 tile 增加
  draw call，v73 整體交通複查時評估（i5-7400+GTX1050 基準）。

## 驗證
- `tools/signal_timing_test.py` 29/29 PASS（雙相位/全紅/
  閃爍起訖/倒數/七段/拆位）。
- `tools/compile_check.py` PASS（36 檔）；`check_csharp.py` PASS。
- Linux player 建置 Succeeded errors=0；自測截圖
  Builds/selftest-v70/（FareTest PASS、廣播播放、tiles=9、
  無 Exception、[Signal] 相位 log 正常）。但 driving 畫面
  未拍到號誌近景，橫式燈箱/小綠人/倒數讀感未親檢，
  不宣稱通過；下一步加路口近景自測機位或實玩確認後
  再升版 70 打包發布。真機未驗證。

## 15:18 輪次：號誌近景自測 + 桿位修正 + 升版 70/7.9
- 新增 `-signalshots` 自測模式（GameRoot）：聚焦中山路×建國路
  一帶，取最近號誌點依臂方向推導車行/行人機位，行人拍兩張
  驗倒數遞減；`SignalSpot` 新增 Dir 欄位。腳本
  tools/run_signalshots_v70.sh，截圖 Builds/signalshots-v70/。
- 近景親檢發現桿位錯誤：舊版桿在來車遠側左邊（+perp）、
  懸臂橫跨整路。修正為台灣慣例近側右角桿（-perp）、懸臂伸至
  來車道上方（長約 0.28w+0.9）；行人燈面翻向斑馬線對側
  （+perp），人形/七段 u 座標鏡像修正。NPC 只用號誌點投影
  距離，移桿不影響停等/行人穿越。
- 驗證：Linux player 建置 Succeeded errors=0（兩次）；近景截圖
  確認橫式燈箱左紅中黃右綠、紅燈亮、直式輔助燈、遮光罩；
  行人小紅人亮/小綠人暗、倒數 14→12 正讀不鏡像（log 14→11，
  差為截圖延遲）；spots=297、tiles=25、無 Exception。
  signal_timing_test ALL PASS、check_csharp PASS。
- 升版 70/7.9（UpdateChecker，已同步 ~/unity-build），新增
  tools/pack_apk_v70.sh。未打包未發布、真機未驗證。
- 下一步：Android 匯出（先 unset proxy）→ pack_apk_v70.sh →
  release_dual_package.sh 70 → GitHub Release v70 雙包上傳
  確認可下載 → 發布 version.json（Cloudflare + GitHub main）。

## 15:33 輪次：Android 匯出被授權失效擋住
- Android 匯出第一次進行中因 runtime 重啟中斷（IL2CPP_CodeGen 階段，
  無完成證據）；重跑 5 次皆 exit 198 `No valid Unity Editor license
  found`（entitlement 404、access token unavailable），與 14:33
  同型、14:48 曾自行恢復。未打包、未發布，線上仍 v69。
- 為免污染已升版 70 的匯出內容，本輪未先寫 v71 程式碼；
  授權恢復後依序：Android 匯出（unset proxy）→ pack_apk_v70.sh
  → release_dual_package.sh 70 → GitHub Release v70 雙包 →
  發布 version.json。真機未驗證。

## 15:48 輪次：授權恢復，v70 雙包打包發布完成
- Android 匯出 Succeeded errors=0（unset proxy）；pack_apk_v70.sh
  成功：universal 61,336,440B sha256 88177996…，雙架構、>50MiB、
  無內建資產閘門 PASS。
- release_dual_package.sh 70 7.9 成功：slim 32,123,292B
  sha256 1eb792ec…，新鮮度 PASS，雙包 manifest 產生。
- GitHub Release v70 兩資產已上傳發布，頁面 sha256 與本機
  完全一致、HEAD 302 可下載。
- Cloudflare manifest 已發布：線上 /update/version.json 為
  70/7.9，與本機逐欄一致（含 apkVariants[slim min=68]），
  catalog 200。注意：publish_cloudflare.py 必須先 unset proxy
  執行，否則 cloudflare connector execute 會掛住逾時（本輪
  兩次各卡 600s）；發布本身已完成，腳本尾段驗證因核准等待
  中止，改以 curl 下載比對驗證。
- 真機安裝/更新與號誌實玩仍未驗證。下一版 v71 車輛碰撞
  及行人碰撞。
