# v38 relation 環拼接根因修復（2026-12-14）

## 本版內容
- 根因：OSM relation 的 rings 是未拼接的 outer member way 分段
  （全圖 water 46/62、landuse 1217/1253、green 417/489、building
  149/399 環未閉合），直接當閉合多邊形填滿會把分段弦線包住的陸地
  整片填色——即鳥瞰西側亮藍水面、雄中校門前藍色地面。
- `MapTile.PolygonRings()` 改為依端點拼接分段（容差 1m、可反向），
  只回傳成功閉合的環並快取；拼不起來（抓取範圍外缺段）不填，
  寧缺勿溢。離線鏡像驗證：愛河 12 段→1 環約 401,394 m²、
  幸福川 9 段→1 環約 47,154 m²。
- `DataPipeline/fetch_tiles.py` 同步加 `stitch_relation_rings`，
  未來重抓直接輸出閉合環（本版未重抓資料）。
- `MeshBuilder.Triangulate` 耳切加對角線穿越檢查，避免凹多邊形
  邊穿越產生溢出三角面；水面 smoothness 0.6→0.35 降亮藍反光。
- 琉球松改每層 5 團針葉墊錯落+枝條連接（去單片圓盤感，仍偏程式化）；
  紅樓拱廊內面改暖灰並退後 0.55m 讀出廊道深度，不再是深色實心板。
- 版本 bump：versionCode 38 / 4.7（UpdateChecker、pack_apk_v38.sh；
  build-tools 維持 36.0.0）。

## 驗證
- check_csharp PASS（44 檔，資料契約 46/45/25/25）。
- Linux 建置 Succeeded errors=0；stationshots 13 景完成、無例外，
  花柱 80 支、特區約 291k tris。親檢：鳥瞰西側藍面消失、
  校門前地面恢復正常、拱廊不再黑板；幸福川水帶仍偏亮、
  琉球松針葉墊仍偏圓盤、拱面仍讀作實心帶，未宣稱品質達標。
- 服務重啟後 Unity 授權失效（access token unavailable），
  以先前使用者已同意的 EULA 重新啟用 Personal 後恢復。
- Android 匯出 Succeeded（unset proxy）；pack_apk_v38 重編
  libil2cpp 雙架構、96MB、versionCode 38/4.7、簽名 v2/v3 通過，
  sha256 514567626dd960316c8285ff31f3a3b40283ce03c013bf6b66de8245139029f8。
- APK 下載（Muse 儲存，2026-12-16 22:32 CST 到期，任何人有連結可下載）：
  https://muse.ai/files/1543908505467031/1114653378275538/vpaarecq22qyqbg2yaawmmr1/KaohsiungSim-universal-v38.apk
- update/version.json 已更新為 v38 並推 GitHub transport-similator main。

## 誠實標註
- 未驗證：真機觸控/幀率/廣播發聲/自動更新下載安裝。
- 拼接失敗的 relation（缺段）不再填色，部分大型 landuse/green
  地面色可能消失，待後續以重抓資料或補段處理。
- APK 連結約 2 天到期，每版發布必須更新 version.json。
