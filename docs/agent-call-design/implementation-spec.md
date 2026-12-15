# Agent Call：B 來電紀錄與通用撥號開發規格

狀態：B 方向已由使用者選定；以下為開發與放行標準，不代表新 App 或 Gateway 已上線。[B 設計稿](ios-b-call-history.png) · [後端架構](backend-architecture.png) · [Hermes 真機紀錄](../../README.md)。

## 產品範圍

Agent Call 是自己的 iPhone 來電工具，不是電話總機、聊天程式或大量外撥系統。Dot、Codex、Claude Code 可各自用已核准的身分提出一次來電請求；**iPhone 一次配對、目的地固定，不傳入電話號碼**。Hermes Call v0.7.2 是第一個 transport，能換後端但不先做插件市場。第一階段先做好共用入口、來電與可追溯狀態；接聽後的雙向音訊另驗，不拿響鈴冒充已接通。維持 Windows 現有常駐 Hermes 和原配對，開發先用隔離替身，未獲單次同意不試打真機。

## iOS：方案 B

- **首頁「通話紀錄」**：最上面一行狀態及最近核對時間，清楚區分可接來電、橋接未連、私人網路未連、尚未配對或狀態未知。下面依時間列來源 Agent、時間和狀態；鎖屏只用「Agent 來電」。點列才看來電原因，不顯示原始 Agent 工作資料，亦不存放音訊。空白狀態給配對入口，不能憑網路連到配對頁就顯示可接。
- **設定保留兩件事**：配對／取消配對及來電權限。每個 Agent 可獨立允許，另有共用勿擾、一鍵暫停。配對管理與 Gateway 呼叫權限分離；Agent 不可替自己開權限。第一版沒有任意號碼、回撥和通話錄音。
- **狀態來源**：先有正常可重跑的 SwiftUI fixture 頁，資料以真實事件 contract 接入時不混淆 `submitted`、手機 `ringing_reported`、`answered`、`audio_ready`。Gateway 本機事件紀錄不等於 iPhone 看的加密手機紀錄；第一版可顯示本機 CallKit 事件，來源與後端狀態沒可靠同步時顯示未知。實際 CallKit 控制由 iOS 決定，不刻畫固定鎖屏按鈕。
- **發行界線**：新 iOS App 需自己的 Bundle ID、簽署團隊、PushKit/APNs 與通話測試。開發先以 fixture 顯示與現有 TestFlight 作對照；不可沿用上游 App 的 Apple 團隊憑證或把 Windows 測試說成 iOS 編譯。「新 App 取代現用 App」另行決定。

## Windows 後端分層

| 元件 | 責任 |
|---|---|
| Agent adapters | Codex／Claude Code 可先用各自的本機 stdio MCP／CLI；Dot 先從核准的已連線 Windows 路徑觸發。每個來源的身分由獨立認證識別，不相信模型自填的名字，也不把憑證放在 prompt。先 fake adapter test，不假裝三者已接通。 |
| Call Gateway | 接收請求、比對已核准身分、判斷勿擾／時效／限速、固定目標、持久化去重及回報狀態。先純核心＋本機假 transport，後續本機 IPC／僅 loopback adapter 才能接橋接；不開公開 listener、Funnel 或防火牆。 |
| Hermes transport | 使用 [上游橋接規格](https://github.com/Quavon-dev/hermes-call/blob/v0.7.2/docs/bridge.md) 的只撥號權限呼叫本機橋接；不得讀配對碼、管理裝置或接管既有橋接服務。目標採 Gateway 管理面配置的一台已配對 iPhone，不准 `all`。任何額外地址／標頭、允許接觸哪些來源，不由 Agent 自填。 |
| 私人訊號與音訊 | 私人 HTTPS/WSS 傳信令，官方推播閘道 → Apple APNs 喚醒 iPhone，再由手機上的 CallKit 顯示。接聽後才談 WebRTC 加密媒體，兩端需可達 TURN，音訊和推播分開。測試替身可驗訊號，不能算鎖屏或語音通過。 |

### 請求、去重與狀態

提案工具 `call_me(reason_code, request_id, expires_at)`。可信來源身分從認證導出；`reason_code` 只選事先核准的短類型，鎖屏訊息固定。未知欄位和自由指令不直接傳給橋接。最後一段由部署管理者設單一裝置 ID 及最小權限密鑰；案例如 `build_complete`。時效上限 120 秒（可再縮短），到期直接拒絕，不睡醒後補打。

- 先檢核來源、有效期限、全域／單一來源冷卻、勿擾、暫停，再以 `authenticated_source + request_id` 做持久原子保留；保留成功才可呼叫 transport。相同 key 回既有狀態，不再撥；同 key 不同內容是衝突。相同全域冷卻適用跨 Agent 請求。
- 模型不可把「等待回執逾時」變成重撥。程序在保留後崩潰、自上次結果不明、bridge timeout 或重啟，記 `delivery_unknown`，保留去重，不自動再觸發。只對已知絕未進入 transport 的內部驗證錯誤回清楚拒絕，仍不自動補撥。收到外部推播服務成功，不等於手機響。
- 建議輸出 `blocked / expired / rate_limited / submitted / delivery_unknown / ringing_reported / declined / no_answer / answered / audio_ready / media_failed`。只對有對應證據的狀態落盤，不由 transport 回太慢推論已響。狀態讀取隔離來源，不能枚舉別人的請求。
- 最小本機紀錄欄位：請求 ID、已認證的來源、粗分類、時間、狀態、不可逆的去重鍵與錯誤分類；不存密鑰、完整工作內容、裝置推播識別碼、工作文件或語音。放在受保護的本機目錄，尺寸有上限；去重保留期長於請求重放窗，清理不刪仍在飛行的請求。

## 開發順序與放行

1. **隔離後端（Windows 可驗）**：認證／固定目標／跨來源節流／勿擾／到期／重放和同 ID 不同 payload／並行撞單／逾時／重啟去重。假 transport 對任一被拒請求應零呼叫；持久狀態壞掉時不撥；確認不需開外部 listener。使用合成事件。
2. **接 Hermes 的隔離 transport**：以測試伺服器或程式驗 mapping、固定目標、單次呼叫、200/4xx/timeout 分類；不讀真權杖或修改運行中的服務。真機撥號必須另有當次同意，只發一通並由手機端確認。
3. **iOS B 原型**：SwiftUI fixture 呈現最近記錄、未接、接聽但音訊失敗、權限與勿擾、鎖屏零敏感字樣。Mac＋正式 Apple 入口就緒再編譯、簽署與驗 PushKit；Windows 開發不能驗 iOS binary。
4. **真整合與第二段音訊**：三個 Agent 分別驗認證及只撥同一手機、相同 request ID 不響第二次；先用合成 WAV 驗雙向解碼，再另經同意驗真機鎖屏、接聽、語音。不要求重配或替換現有正常配置。任何新 TURN／帳號／費用／對外開放另外決定。

## 規格審查結果：同意先開發隔離版本

1. **去重先於限速。** 已認證來源重送同一 ID 時，先查既有結果，不能被冷卻錯判成新請求；同 ID 且正規化內容不同回衝突（HTTP 實作對應 409）。去重保留、跨來源冷卻與撥號保留是同一個持久交易，先落盤再進 transport。崩潰、等待逾時或不確定是否派送時永久保留該次去重，不自動重撥。
2. **新請求在實際派送前再驗證。** 使用伺服端可信時鐘、固定 TTL、到期不更新。就在發送前再查到期、勿擾、撤權與暫停；transport 上限不得超過剩餘時間，不留離線補打佇列。
3. **認證不是 Agent 名字。** 依 OS ACL 或每個客戶端各自的憑證由服務辨識，不相信參數，也不把 loopback 當成認證。橋接位址和唯一配對裝置由部署端固定；沒有任意目標、配對或管理權限。
4. **真機驗收是釋出閘門，不是本機 test 綠燈。** 快速測試先用 fake。最後從新入口透過核准的實際橋接對使用者原配對 iPhone 送一次來電，在鎖屏狀態由裝置／本人確認，並用請求 ID 與時間對上紀錄。測試同 ID 重放時確認 bridge 呼叫數沒有增加；不拿 APNs 回覆或 CLI 成功當響鈴。新 iOS App 簽署及接聽音訊各自獨立驗收。

## 審查閘門

開工前核對：身份不可冒充、允許清單不被繞過、去重與冷卻的競態、失敗安全、鎖屏隱私、Apple 權限和測試邊界。規格審查不代替程式碼審查；release 前需把 mock、Windows 實測、Apple 構建、真機和媒體驗收分開列。

參考：[Hermes Bridge](https://github.com/Quavon-dev/hermes-call/blob/v0.7.2/docs/bridge.md) · [Apple CallKit](https://developer.apple.com/documentation/callkit) · [Apple PushKit](https://developer.apple.com/documentation/pushkit/responding-to-voip-notifications-from-pushkit)。
