# v73（開發中，未打包）：整體交通複查

## 18:48 輪次：稽核車流邏輯，修 5 項真缺陷
- 玩家擋道停等重疊：舊公式 NPC 停在中心距 7m，小於公車
  半長 5.4+汽車半長 2.23=7.63m 接觸距，停等時車身已重疊；
  且 16m 才開始煞車、橫向門檻 1.7m 窄於車寬和 2.16m。
  改：偵測 34m、橫向門檻=公車半寬+本車半寬+0.15、等減速
  曲線停在接觸距+1.2m（`PlayerBlockTargetSpeed`/
  `PlayerStopCenterDist` 純邏輯）。
- 號誌接近衝線：舊線性曲線 cruise·gap/18 高速所需減速
  超過煞車率，會衝過停止線。改等減速曲線
  sqrt(2·舒適減速·gap)（`SignalApproachSpeed`）。
- 跟車穿車：gap<=-1（車身已重疊）舊版直接忽略跟車，
  後車穿車而過。改 gap>-5 仍停等讓前車拉開。
- 重生疊車：舊版重生無淨空檢查，可能與同車道車輛重疊
  憑空出現。改候選位置檢查（同向同車道 >=12m、距玩家
  >=45m，不合格沿行進方向挪移重試，`IsSpawnClear`）。
- 綠燈起步波排隊計數含慢車道機車，拖慢汽車起步；改只計
  同車道。
- 驗證：npc_behavior_test 40/40 PASS（新增 10 項，含曲線
  煞得住的逐點檢查）；compile_check/check_csharp PASS；
  Linux player 建置 Succeeded errors=0；自測截圖
  Builds/selftest-v73/（車流/行人正常、FareTest PASS、
  廣播播放、無 Exception）；crashtest 回歸 PASS
  （vehHits=1 pedHits=1）。真機未驗證，NPC 停等距離手感
  未親檢，不宣稱通過。
- 下一步：升版 73/8.2 → Android 匯出（unset proxy）→
  pack_apk_v73.sh → release_dual_package.sh 73 → GitHub
  Release v73 雙包 → 發布 version.json（Cloudflare +
  GitHub main）→ v74 車輛行人複查。

## 19:03 輪次：升版 73/8.2 打包發布完成
- Android 匯出 Succeeded errors=0；pack_apk_v73.sh universal
  61,426,552B sha256 b235f7e8…（雙架構 >50MiB、無內建
  MapTiles/Models/廣播，閘門 PASS）；slim 32,172,444B
  sha256 45916537…，新鮮度+閘門 PASS，雙包 manifest 產生。
- GitHub Release v73 雙資產已發布（sha 與本機一致、HEAD 302
  可下載）；Cloudflare 線上 version.json=73/8.2 已讀回確認。
- 真機安裝/更新與 NPC 停等手感未驗證；下一版 v74 車輛行人複查。
