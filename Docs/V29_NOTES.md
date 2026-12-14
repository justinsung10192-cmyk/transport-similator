# v29 隧道遮光端蓋＋站牌雙面站名＋立面變體修復批次（2026-12-14）

## 本版內容
- 捷運隧道日光破口封閉：隧道殼由前緣 z=+220m 延長至前後緣 z=±300m，
  前後各加深色遮光端蓋（隨列車移動、永遠在 300m 前方，讀感為隧道深處
  黑暗），天花燈列同步延長（50 具）。metro-v29 截圖前方藍色日光破口
  已消失，僅見深色端蓋小矩形。殼體仍為直線近似，彎道與實際隧道線形
  偏差為既有近似，待實機彎道檢視。
- 公車/捷運站牌雙面站名：牌面加厚 0.06→0.14m 不透光背板，正面標籤
  轉 180°、背面標籤不旋轉（TextMesh 可讀面朝 local -Z），站名與英文名
  兩面皆貼，色帶同步外移。首輪截圖實證僅加厚仍穿透重疊——根因是
  TextMesh 預設字型材質（GUI/Text Shader）不做深度遮擋。故新增
  Assets/Resources/SimText.shader（ZTest LEqual，URP/內建管線雙
  SubShader，_MainTex 綁動態字型圖集、顏色走 vertex color）與
  SimMaterials.TextMaterial（圖集重建時同步貼圖，shader 載入失敗退回
  字型材質），站牌與店家招牌標籤改用之。重跑截圖放大確認站名單面
  乾淨可讀「R3 小港」、無穿透亂碼。
- 建築立面重複感小修：TileMeshBuilder 解析 facade 變體舊碼只取一位數，
  variant 10（透天新式）被誤讀為 1 從未出現；改解析完整整數，
  11 種立面全數生效。

## 驗證
- 靜態自檢 check_csharp.py PASS（40 檔，資料契約 46/45/25/25）。
- Linux 建置成功（errors=0，含 SimText.shader 匯入）；自測截圖
  menu/driving/interior/metro-v29 無例外（player.log Exception 0 筆），
  [FareTest] PASS。親自檢視：metro 前方無日光破口、站名牌正向可讀
  無重疊；driving 站牌面站名單份呈現、候車亭正常；menu/interior 正常。
- Android 匯出成功（unset proxy，errors=0）；APK v29 versionCode 29/3.8、
  100,263,471 bytes（96MB）、arm64+x86_64、libil2cpp 雙架構重編、
  簽名 v2/v3 驗證通過，
  sha256 ece787817a020a452933a31625e3dc0e3ea2b2e4b976d8137e202f5bdbebc246。
- 下載（Muse 儲存，2026-12-16 18:58 CST 到期）：https://muse.ai/files/1543908505467031/3582355721945801/3i35wi4rrmdodlk8sd5o3k6i/KaohsiungSim-universal-v29.apk
- GitHub 同步未執行（同 v23–v28：本機 clone 觸發執行風險檢查，
  待使用者確認後再同步，累積 v23–v29；廣播音檔不上公開 repo）。
- 未驗證：真機/平板啟動、觸控、幀率、廣播實際發聲；站牌背面標籤
  本輪截圖未直接入鏡（正面可讀＋無穿透已實證，背面依朝向慣例推論
  可讀）；SimText shader 的 URP SubShader 未在真機驗證（Linux 自測
  走內建管線 SubShader）；隧道殼彎道貼合、店家招牌近距可讀性。
- 已知未修（下輪候選）：捷運月台門與車門對位未逐站查證、建築立面
  近距重複感（本輪僅修變體解析）、車輛 LED/乘客泡泡文字仍用預設
  字型材質（可能穿透，待評估是否一併換深度材質）。
