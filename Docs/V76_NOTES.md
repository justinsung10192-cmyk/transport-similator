# v76：檢查 v69–v75（路線圖收尾版）

## 21:33 輪次：全面複查 + 補分隔島碰撞

### 複查結果（v69 馬路 / v70 號誌 / v71 碰撞 / v72 NPC /
### v73 交通複查 / v74 車輛行人複查 / v75 公車內部）
- 全部 22 支邏輯測試 PASS（road_section / signal_timing /
  collision / npc_behavior / update_* / verify_* 等）。
- compile_check PASS（38 檔）；check_csharp PASS。
- 道路淨空稽核：vehicle road 侵入僅 1 處，為高雄車站地標
  本體（relation/14940189，站西路 5.25m，地標豁免不刪，
  已知項）；其餘 24,877 棟 built 無侵入。
- 發布一致性：UpdateChecker 75/8.4 = 本機 version.json =
  Cloudflare 線上 = GitHub main 線上（皆讀回確認）；
  v75 universal/slim 雙包 verify_apk_package PASS
  （size/sha256 與 manifest 相符）。
- 程式碼無 TODO/FIXME 殘留。

### 複查找到的真缺陷：中央分隔島無碰撞
v69 分隔島只畫視覺（緣石+植栽），v69 筆記明言「v71 碰撞
時分隔島需納入碰撞體」，但 v71 未做——公車可直接開上
植栽帶穿島，與專業模擬定位不符。本輪補齊：
- `CollisionLogic.TryCircleSegmentOverlap` 純邏輯：圓對
  線段膠囊（緣石半寬 0.95m），圓心在中心線上確定性推出。
- `TileMeshBuilder` 把退縮後折線段（與視覺同源，路口淨空
  一致）存入 `BuiltTile.MedianSegments`（每 tile 上限 512 段）；
  `CollisionWorld.RegisterTile` 註冊、`ResolveCircle` 一併
  推擠（沿用公車雙圓 + 減速冷卻流程），tile 卸載同步註銷。
- 幾何淨空：內側車道中心 2.35m > 膠囊 0.95 + 雙圓 1.35
  = 2.30m，正常行駛不誤觸（測試覆蓋）。

### 驗證
- collision_test 新增 5 項分隔島測試全 PASS（內側車道淨空、
  壓島推擠 ±x、島端淨空、中心線確定性推出）；
  compile_check / check_csharp PASS。
- 升版 76/8.5，五檔同步 ~/unity-build；Linux player 建置
  Succeeded errors=0；自測截圖 Builds/selftest-v76/
  （menu/driving/interior/cabin/metro，FareTest PASS、廣播
  r04_next 播放、tiles=9、無 Exception）；driving 目視親檢
  路況清晰、儀表入鏡下緣。crashtest 回歸 PASS
  （vehHits=1 severity=2、pedHits=1 severity=2）。
- Android 匯出 Succeeded errors=0（unset proxy）；
  pack_apk_v76.sh universal 61,463,416B
  sha256 83b60e59df3b31e7265afcfdc724e1412b0babcbb1f619070eb2f813a05ba1de
  （雙架構 >50MiB、無內建資產閘門 PASS）；
  release_dual_package.sh 76 8.5：slim 32,188,828B
  sha256 cf9a57ae32c97745ceb1b8a80a6f72b465a554e5063c85888279d5d8722638f2，
  新鮮度+閘門 PASS，雙包 manifest 已產生。
- 未驗證：分隔島碰撞實玩手感（僅純邏輯測試 + 自測回歸，
  未實際開車撞島）、真機安裝/更新，不宣稱通過。
- 路線圖 v69–v76 至此完成；下一步待使用者指示新方向
  （地景逐棟精細度 / 車輛建模精做 / 使用者電腦實跑驗證）。

## 21:53 輪次：GitHub Release v76 + version.json 發布（Cloudflare 待重試）
- GitHub Release v76 已發布（雙資產 sha256 與本機相符、
  資產 URL HEAD 302 可下載）：
  https://github.com/justinsung10192-cmyk/transport-similator/releases/tag/v76
- GitHub main 已推 v76 程式碼/文件/version.json（commit
  4d7679e），raw version.json 讀回 76/8.5。
- Cloudflare publish_cloudflare.py 兩次逾時（全量 600s、
  --manifests-only 280s，皆卡在 cloudflare execute 首步，
  核准已通過），線上 version.json 仍 75/8.4。下輪優先
  重跑 `python3 tools/publish_cloudflare.py --manifests-only`
  並讀回確認 76；在此之前 Cloudflare 端客戶端不會收到
  v76 更新提示（GitHub raw 端會）。
