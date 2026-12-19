---
name: agent-call-setup
description: 引導初次使用 agent-call-me 的使用者完成 Windows 或 Linux 上 PJSIP、Asterisk、Linphone 與 agent-call-me SIP 中文來電設定，亦適用於換機、接續安裝與首次鎖屏驗收。日常撥號或批次通知不需使用。
---

# Agent Call Me 初次設定

用使用者的語言一次帶一個步驟。Agent 負責檢查、安裝與測試。只有需要本人操作手機、註冊、輸入密碼或決定是否撥號時才停下。沿用已提供的資料與授權。使用者只要試跑時，完成本機模擬即可，不必註冊或撥號。

從專案根目錄，以同一位可信任的本機使用者執行。參考 [SIP 後端說明](../../../gateway/asterisk/README.md)。本流程只支援 Linphone，不用自行編譯 iOS。不要沿用開發者的帳號、路徑、驗收結果或撥號授權。

預設使用 Edge TTS 台灣女聲，連模擬也會把文字送至 Microsoft，請用非敏感測試句。若要求離線合成，設定 AGENT_CALL_TTS=offline。

## Linux

Linux 預設使用 PJSIP，依 README 的「Linux 預設安裝」安裝 ./gateway，先執行 agent-call-me --backend pjsip --dry-run "語音測試"。既有 Linux 帳密可沿用，首次設定由本人執行 python -m agent_sip.linux --pjsip（會覆寫 0600 明文設定檔）。經授權才用 --backend pjsip 撥一次，跳過 Docker 步驟。請勿讀出帳密或在聊天收取密碼。完成後停止，不執行 Windows 步驟。

若執行環境是 Linux 且使用 Asterisk，依 [Linux 選用 Asterisk](../../../README.md#linux-選用-asterisk) 檢查 Python、Docker 和網路（離線合成另需 espeak-ng、sox），建置並先跑 --backend sip --dry-run。已設定時保留原綁定。需要新設定時請使用者自行於可信任終端執行 python -m agent_sip.linux --asterisk，事先說明 0600 明文檔和替換行為，雲端優先使用 systemd 憑證。勿讀出設定內容或在對話收取密碼。確認手機登入另一個 Linphone 帳戶並允許通知，獲授權後依 [call-owner](../call-owner/SKILL.md) 做一次鎖屏驗收。Linux 到此結束。

## 1. 先檢查，從缺少的步驟接續

在 Windows PowerShell 5.1 執行。換 shell 後重新取得變數。腳本可能啟動 WSL，不撥號、不解密、不顯示帳號或密碼。

```powershell
$check = '.\.agents\skills\agent-call-setup\scripts\Check-Setup.ps1'
$state = & $check | ConvertFrom-Json
$state
$wsl = "$env:WINDIR\System32\wsl.exe"
```

- **主機**。Windows 路徑需要 DPAPI 和名為 Ubuntu 的 WSL。macOS 請改用本人指定的 Linux 或 Windows 主機。iPhone 已有真機案例，Android 需獨立驗收。
- **project**。若為 false，檢查目錄和分支有無 gateway/asterisk 與 SIP adapter。保留工作區變更。
- **python、hanhan**。需要 Windows Python 3.10+、pip。只有離線合成才需要 System.Speech 可見的 Microsoft Hanhan Desktop。缺少時先查已安裝的其他 Python 路徑或虛擬環境，再協助安裝缺項。
- **ubuntu、docker**。檢查 wsl.exe -l -v、Docker Desktop 是否運行、WSL 2 integration 是否勾選 Ubuntu，以及 Ubuntu 內的 docker info。安裝參考 [WSL](https://learn.microsoft.com/windows/wsl/install) 和 [Docker Desktop](https://docs.docker.com/desktop/features/wsl/)。需要重開機、管理權限或本人接受條款時說明原因，再從檢查接續。

## 2. 建置和模擬，不需手機或帳密

只補缺項。每條命令失敗時先處理，不繼續撥號。重建會改變固定映像 ID，已有可用環境時優先沿用。

```powershell
if (!$state.image) {
    & $wsl -d Ubuntu -e docker build -t agent-call-sip-lab:tts ./gateway/asterisk
    if ($LASTEXITCODE) { throw 'Docker build failed' }
}
if (!$state.cli -or !$state.sipAdapter) {
    & $state.python -m pip install --user ./gateway
    if ($LASTEXITCODE) { throw 'CLI install failed' }
}
$state = & $check | ConvertFrom-Json
$cli = $state.cli
& $cli --backend sip --dry-run '你好，這是本機中文語音測試。'
```

虛擬環境移除 --user，改用其 Scripts 下的 agent-call-me.exe。若 dry-run 不認得 sip，檢查是否裝到舊版或不同 Python。成功需結束碼 0、JSON backend=sip 且 status=ready。這只驗證語音合成和本機 SIPp 模擬。若 stage=tts，先檢查網路和 edge-tts 版本。僅離線模式可直接執行 gateway/asterisk/Speak-Linphone.ps1 -Text '測試中文語音'，不加 -Call，區分語音、容器或 RTP 問題。

## 3. 確認收話手機與主叫帳號

profile 為 image-matched 且本人確認沿用原收話手機時跳到第 5 步。這個狀態只比對本機設定與映像，無法驗證登入。image-unchecked 先修 Docker。image-changed 核對映像來源後再更新綁定。invalid 不要直接覆蓋。任何已有設定若需替換，先確認符合使用者意願。

1. 手機安裝官方 Linphone，登入或註冊官方收話帳號，允許通知及來電，確認連線。鎖屏推播需官方帳號，第三方帳號有推播限制，見 [Linphone FAQ](https://www.linphone.org/en/faq/)。
2. 主叫使用另一個本人控制的 [Linphone 帳號](https://subscribe.linphone.org/)。若還沒有，請本人手動註冊及完成驗證。手機維持登入收話帳號。
3. 只詢問缺少的 SIP 位址。確認兩者網域都是 sip.linphone.org，主叫與收話角色正確。只使用 @ 前的名稱，去掉 sip: 前綴。不要索取密碼或驗證碼。

## 4. 本機安全設定

把核對過的純帳號名稱分別放入 $caller 和 $owner。先說明設定會綁定目前的 Docker 映像，密碼用 Windows DPAPI 加密，同一 Windows 帳號的程序仍可能解密。只讓可信任的本機 Agent 使用。

```powershell
if ($caller -notmatch '^[a-zA-Z0-9_.-]+$' -or $owner -notmatch '^[a-zA-Z0-9_.-]+$' -or $caller -eq $owner) { throw 'Check SIP usernames' }
$file = (Resolve-Path .\gateway\asterisk\Save-Linphone.ps1).Path
$window = Start-Process "$env:WINDIR\System32\WindowsPowerShell\v1.0\powershell.exe" -ArgumentList "-NoProfile -File `"$file`" -Caller $caller -Owner $owner" -WindowStyle Normal -PassThru
```

請本人在「Linphone SIP Setup」視窗輸入主叫 SIP 密碼並按 Enter。此步驟不撥號。無互動桌面時讓本人在本機執行該腳本。不要截取輸入、列印 owner.json 或將密碼放到聊天、參數、環境變數、日誌或 Git。等待視窗完成，確認 ExitCode 為 0 且重新檢查得到 image-matched。遇到密碼格式不支援時查閱 Speak-Linphone.ps1 的限制，勿要求貼出密碼。

## 5. 真機驗收

初次設定本身不等於同意撥號。若尚未授權，詢問「現在可以鎖屏接一通中文測試電話嗎？」若已有明確授權且使用者已準備好就繼續。先告知驗證數字，提醒本人聽到「收到通知，請按一確認」後開啟通話鍵盤，在 8 秒內按 1。CLI 自動附加提示，勿重複寫入正文。讓本人將 App 放到背景並鎖屏，不強制結束 App。使用當次指定的短句或以下範例，合成上限 35 秒。

```powershell
& $cli --backend sip '你好，這是中文來電測試。驗證數字是七、二、五。'
```

只支援 Linphone，--backend sip 可省略。每次執行會撥一通。只做已授權的次數。逾時、unknown、未接或無輸出時，不自動重撥或改用其他後端。

## 6. 回報和交接

status=sent 與 media=playback_completed 只表示交換機播放完成。只有真機回傳 acknowledged=true 才算按鍵驗收通過。若本人說有按 1 但未收到確認，檢查按鍵時機及 Linphone 的 DTMF（RFC 4733）傳送設定。勿自動補撥。詢問「鎖屏時有響嗎？接起來有聽清楚開頭和驗證數字嗎？」本人確認後才分別標記鎖屏和聽感通過。沒響先查帳號、手機註冊與推播。響了無聲則查音量、輸出路由、媒體網路與 SRTP。

回報環境、模擬、鎖屏、聽感、按鍵確認與未完成原因。提供日常用法 agent-call-me "訊息"，提醒執行即撥號。中途停止時說明下次從哪一步繼續，不記錄個資。
