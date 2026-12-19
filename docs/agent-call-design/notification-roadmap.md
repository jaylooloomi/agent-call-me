# 單向中文來電通知計畫

目標是讓不同 Agent 用同一個介面通知唯一配對的本人。只播放中文，不接收麥克風、不做即時對話、不指定任意號碼。

## 第一階段 · 本機 CLI 已實作

在已設定私人橋接的 Windows 使用者帳號下，從專案根目錄安裝。需要 Python 3.10+、setuptools 77+、Windows PowerShell、Hanhan Desktop 語音及 Ubuntu WSL。確保 Python 使用者 Scripts 目錄在 PATH。CLI 安裝不會建立配對或自動部署中繼。

```powershell
python -m pip install --user --no-build-isolation --no-deps ./gateway
agent-call --dry-run "部署已完成"
agent-call "部署已完成"
agent-call --backend hermes "研究報告已完成"
```

Agent 處理動態文字時，直接啟動程序並以 UTF-8 stdin 傳入，避免把訊息拼進 shell 指令或命令列紀錄。下例僅合成檢查。移除 --dry-run 即撥一次。

```python
import json, subprocess
p = subprocess.run(["agent-call", "--dry-run", "-"], input="中文通知".encode("utf-8"),
                   capture_output=True, timeout=165)
result = json.loads(p.stdout)
```

- 每次只接受一則非空白訊息，最多 8192 個 UTF-8 位元組，合成後上限 35 秒。長文由呼叫方摘要，不拆成多通。
- 正常執行輸出一行 JSON。結束碼 0 的 ready 表示合成檢查通過，未測連線。sent 表示接通且發送完畢，不能推定本人聽見。receiver_report 是可選的最近一次 RTCP 回報。
- 結束碼 2 表示參數或輸入錯誤。結束碼 1 包括未接、拒接、驗證失敗、傳輸不明。逾時、unknown、unverified 或缺少結果都不可自動重撥。
- 僅供有相同 Windows 與 WSL 權限的受信任本機程序。現有 owner_call.py 在 WSL 內讀取管理憑證。不要把主機帳號、憑證或 shell 開放給遠端 Agent。現階段沒有每個 Agent 的隔離、限流或跨程序去重。

### 後端邊界與部署

```text
本機 Agent → agent-call → notify(text, dry_run) → Hermes adapter
  → Windows 中文 TTS → WSL owner_call → loopback Bridge → 私人 Relay
  → 官方推播閘道 → APNs → iPhone 響鈴
  → WebRTC 經私人 TURN → iPhone 播音
```

新增後端時實作 notify(text, dry_run) 並在 gateway/agent_call.py 的白名單註冊，回傳上述狀態字典。用 AGENT_CALL_BACKEND 設預設，--backend 優先。未註冊名稱直接失敗。替換整個 adapter 時可自行選 TTS，Agent 不依賴 Hermes 協定。第一版只有 Hermes 真實後端，測試另注入 fake。

Hermes 使用 v0.7.2 私人部署。gateway/fixed-playback/build_patch.py 接受原版 bridge/hermescall_bridge 及獨立輸出目錄，核對原始雜湊後生成 api.py、calls.py。與 fixed_clip.py 一起部署至備份過的橋接套件，保留原配對與 secrets。部署環境為 ~/.local/share/dot-hermes-call-private，使用其 venv 和本機 18765 埠。啟動設定 AGENT_CLIP_PCMU=1 使單向播放優先使用 PCMU。--dry-run 不撥號。維護者的 -Probe 另需在 WSL 設定 AGENT_TURN_SECRET_FILE 和 AGENT_TURN_URL，僅限自有 TURN。

測試在 gateway 執行 python -m unittest test_agent_call。2026-12-20 同一 CLI、同一段中文與 PCMU 優先設定，兩通均接通並送完。第一通回報零丟包，本人確認無聲。第二通回報遺失 14 個封包，本人確認聽到「八、三、一」。已驗證可用，仍有間歇性無聲。下一步記錄實際協商的編碼與播放時序，對照手機端波形和真人聽感。不得以 sent 或丟包數判定聽見。

## 分階段交付與驗收

| 順序 | 交付 | 完成條件 |
|---|---|---|
| 2 | 共用 Gateway 和隔離 Broker | 延用 AgentCall.Simulator 的獨立帳號與管線驗證，接入單向播放。只有 Broker 可讀後端憑證。每個來源有身分、撤銷、速率限制、請求 ID 與去重。併發、重啟、重送都不會多撥，忙線立即回報。歷史只保留時間、來源、狀態，不留原文與音檔。 |
| 3 | MCP | 提供 call_owner(message, request_id)，只走 Gateway。兩個不同 Agent 在模擬後端通過授權、拒絕、去重與狀態查詢測試後才開放實機。 |
| 4 | 私人 HTTP API | POST /v1/notify 與狀態查詢。私網 TLS、獨立金鑰、輪替與撤銷。用 n8n 驗證超時重送不重撥，不對外暴露 Hermes。 |
| 5 | Plugin 與 Skill | 為各平台包裝 CLI 或 MCP，附安裝、授權與故障排除範例。全新環境能完成試跑，外掛不保存 Hermes 金鑰。 |
| 6 | 第二個通話後端 | 評估自有 iOS App、VoIP 推播憑證與推播服務。以相同合約測試並驗收鎖屏響鈴及中文聽感，切換與回退均不改 Agent 指令。 |

每階段先以模擬後端驗證，再按本人授權做單次真機驗收。既有 C# Broker 和 MCP 原型目前未接入這條 CLI 路徑。

## 2026-12-20 間歇性無聲調查

新版橋接先確認 RTCP 接收回報，再播放兩聲提示音和中文。兩通均以 PCMU/8000 協商，第一通等待 3.05 秒、回報丟失 2 包，本人確認無聲。第二通等待 2.65 秒、回報零丟包，本人確認有聲。單靠固定等待和接收回報無法保證手機出聲。根因尚未定位。

### 新版 iOS 播放確認（需另行建置）

1. 在乾淨的 Hermes Call v0.7.2 原始碼根目錄使用 git apply --check 與 git apply 套用 gateway/fixed-playback/ios-render-ready.patch（以實際絕對路徑指定）。本機已核對補丁能套用。仍需在 Mac 用 Xcode 編譯、簽署並在實機部署，驗證 VoIP push 資格與配對。現有 TestFlight 二進位不包含此改動。
2. App 在來電 offer 宣告 render-v1，只有單向通知的橋接回覆相同能力。App 確認 WebRTC 連線、音訊啟用、非空輸出路由和至少三次播放回呼後送出 playout_ready。若引擎已停止，嘗試重啟一次。這僅表示播放回呼正在運行，無法證明喇叭出聲。
3. 橋接核對來電和裝置，收到匹配確認才送提示音及中文。等待播放確認超過 5 秒回報 playout_timeout，不自動重撥。舊版 App 沿用 RTCP 路徑，render_confirmed=false 表示未獲 App 播放確認。
4. 用本人授權的鎖屏及前景來電分別記錄 render_confirmed、提示音及中文聽感。若有確認仍無聲，須在裝置端檢查路由、解碼後音量與中斷紀錄。尚未完成此驗收。

維護者可用橋接 venv 執行 test_startup.py <hermescall_bridge 目錄> 及 test_local.py <hermescall_bridge 目錄> <原版固定 WAV>。測試涵蓋延遲回報、缺少回報、錯誤裝置與通話、正常播放、取消和重連，不撥真機。

## 實驗分支 experiment/hermes-native-sendrecv

通知改用 Hermes 原生 sendrecv 和預設編碼排序，忽略舊的 AGENT_CLIP_PCMU 設定。手機可能傳送麥克風封包。橋接使用 aiortc 1.15.0 的 receiver._enabled 在解碼前丟棄，不開啟對話、錄音或辨識。此為內部欄位，升級須重新驗證。只還原協商，保留提示音及播放流程。實驗版僅接受協商出 sendrecv 的來電通知。

本機 WebRTC 測試驗證模擬手機發送音訊、橋接停用接收、通知可解碼及重連。私人 TURN 測試通過。2026-12-20 真機一次接通，Opus，約 3.05 秒開始播報，接收回報丟失 1 包。本人確認無聲。此通同時改變方向和編碼，無法單獨判定哪個因素造成無聲。線上已還原 b781576 單向 PCMU 優先設定，私人 TURN 模擬接收測試通過，真機穩定性未解決。

## 實驗分支 experiment/hermes-sendrecv-pcmu

保留 sendrecv 與解碼前丟棄手機音訊的邏輯，只恢復 AGENT_CLIP_PCMU=1 時的 PCMU 優先排序。本機 WebRTC 及私人 TURN 測試通過。2026-12-20 真機一次接通，協商 PCMU/8000，約 3.05 秒開始播報，接收回報遺失 2 包。官方 App 未回傳播放確認，本人確認有聲。此組合目前真機 1 次有聲，尚未驗證長期穩定性。

### 2026-12-20 五通實測（台北時間）

五通均接通且發送端播完，PCMU/8000、sendrecv。第 3 通本人確認無聲，代表此組合仍有間歇性無聲。本人確認第 1、2、4、5 通都有聲音，本輪 4/5 有聲。第 2、3 通同樣回報掉 5 包，聽感不同。另有三次請求在響鈴前受 Hermes 每 10 分鐘 3 通限制攔截，未計為實際通話。

| 編號 | CLI 開始至結束 | 回報丟包 |
|---|---|---|
| 1 | 01:54:59–01:55:21 | 0 |
| 2 | 01:55:51–01:56:18 | 5 |
| 3 | 02:04:48–02:05:11 | 5 |
| 4 | 02:05:41–02:06:03 | 1 |
| 5 | 02:06:33–02:06:54 | 0 |

## 實驗分支 experiment/hermes-sdp-delay-2s

本人確認前五通皆使用 Standard 且手動按擴音。本輪維持相同方式、PCMU 優先與 sendrecv。橋接驗證通知的首次 offer 後等待 2 秒再開始 _start_call，期間若掛斷或來電失效就不回送 answer。重連和一般通話不延遲。此計時從收到 offer 開始，並非從手機點選接聽或 CallKit 啟用起算。receiver_report.startup_seconds 只統計媒體連線後的播放準備時間，不含本次新增的 2 秒。

本機測試首次協商 2.005–2.008 秒、重連 0.008 秒，延遲期間掛斷未回送 answer。私人 TURN 模擬接收端確認 PCMU 語音。
