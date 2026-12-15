# v77（開發中，未打包）：實玩缺陷修復（使用者 2026-12-15 錄影）

## 22:33 輪次：更新挑包 ABI 檢查 + v76 manifest 保護舊客戶端
- 背景：使用者 21:36 回報雷電（x86_64）用遊戲內更新下載安裝後
  打不開；查證 UpdateVariantLogic 完全無 ABI 檢查，v68–v76
  客戶端依版號挑到 arm64-only slim 包，缺 x86_64 libil2cpp。
  v76 路線圖收尾未修此項，本輪補齊。
- 立即保護（不用等 v77 打包）：線上 manifest slim
  minClientVersionCode 68→77 並宣告 abis=["arm64-v8a"]；
  v68–v76 客戶端因此退回頂層雙架構 universal 包更新，
  x86_64 不再抓到 slim。Cloudflare 已發布並讀回確認
  76/8.5 + slim min=77（上一輪 publish 逾時本輪成功，
  server sha256 與本機相符）；GitHub main 同批同步。
- 程式碼（v77 起生效）：UpdateVariantLogic.Select 新增
  clientAbis 參數，variant 宣告 abis 時須有交集，未知 ABI
  一律跳過受限 variant 退回頂層（fail-safe）；UpdateChecker
  以 android.os.Build.SUPPORTED_ABIS 取得本機 ABI 並 log。
- 發布閘門：make_version_manifest slim 預設 min=max(版號,77)
  且寫入 abis；verify_publish_manifest 擋瘦身 variant
  min<77 或未宣告 abis。make_version_manifest_test 期望同步更新。
- 驗證：update_variant_test 13/13 PASS（新增 arm64 挑 slim、
  x86_64/未知 ABI 退頂層、大小寫不敏感、舊 variant 不受影響）；
  make_version_manifest_test 10/10；verify_publish_manifest PASS；
  compile_check PASS（38 檔）；check_csharp PASS。
- 未驗證：真機/雷電實際遊戲內更新到 v76 universal（待使用者
  下次更新時確認，不催促）；UpdateChecker 的 AndroidJavaClass
  讀 ABI 須 Android 建置實跑才算驗證，Linux player 不涵蓋。
- v77 後續範圍（VIDEO_REVIEW_20261215 缺陷清單，依序）：
  行人走車道、已停靠開門仍判過站未停、車速瞬間歸零、
  上客票收 0 元、滿意度下降過快、綠燈起步機車擋道；
  修完升版 77/8.6 打包雙包發布。
