---
name: agent-call-setup
description: 引導初次使用 agent-call-me 的使用者完成 Windows 或 Linux 上 PJSIP、Linphone 與 agent-call-me SIP 中文來電設定，亦適用於換機、接續安裝與首次鎖屏驗收。日常撥號或批次通知不需使用。
---

# Agent Call Me 初次設定

用使用者的語言一次帶一個步驟。Agent 負責檢查、安裝與測試。只有需要本人操作手機、註冊、輸入密碼或決定是否撥號時才停下。沿用已提供的資料與授權。使用者只要試跑時，完成本機模擬即可，不必註冊或撥號。

從專案根目錄，以同一位可信任的本機使用者執行。參考 [SIP 後端說明](../../../README.zh-TW.md)。本流程只支援 Linphone，不用自行編譯 iOS。不要沿用開發者的帳號、路徑、驗收結果或撥號授權。

預設使用 Edge TTS 台灣女聲，連模擬也會把文字送至 Microsoft，請用非敏感測試句。若要求離線合成，設定 AGENT_CALL_TTS=offline。

## Linux

依照 README.zh-TW.md 的 Linux 步驟安裝及模擬。已有設定可沿用。新帳號請本人在私人終端執行 python -m agent_sip.linux，說明明文檔案權限為 0600。真機使用 agent-call-me，遵守第 5 步授權規則。

## 1. Windows 檢查

執行本技能 scripts/Check-Setup.ps1，核對 Ubuntu、Python、CLI 和 PJSIP。僅使用可信任的 WSL Ubuntu 和虛擬環境，因為真機時會接收解密後的主叫密碼。

## 2. 安裝及模擬

依照 README.zh-TW.md 的 Windows 步驟安裝兩端套件，重新檢查。將檢查結果的 cli 路徑存入 $cli，執行 & $cli --dry-run '語音測試'。確認結束碼為 0、backend=pjsip 和 status=ready。這不驗證 SIP 帳密。

## 3. 確認收話手機與主叫帳號

profile 為 configured 且沿用原手機時跳到第 5 步。不要逕自覆寫既有設定。

1. 手機安裝官方 Linphone，登入或註冊官方收話帳號，允許通知及來電，確認連線。鎖屏推播需官方帳號，第三方帳號有推播限制，見 [Linphone FAQ](https://www.linphone.org/en/faq/)。
2. 主叫使用另一個本人控制的 [Linphone 帳號](https://subscribe.linphone.org/)。若還沒有，請本人手動註冊及完成驗證。手機維持登入收話帳號。
3. 只詢問缺少的 SIP 位址。確認兩者網域都是 sip.linphone.org，主叫與收話角色正確。只使用 @ 前的名稱，去掉 sip: 前綴。不要索取密碼或驗證碼。

## 4. 本機安全設定

把核對過的純帳號名稱分別放入 $caller 和 $owner。先說明密碼用 Windows DPAPI 加密，同一 Windows 帳號的程序仍可能解密。只讓可信任的本機 Agent 使用。

```powershell
if ($caller -notmatch '^[a-zA-Z0-9_.-]+$' -or $owner -notmatch '^[a-zA-Z0-9_.-]+$' -or $caller -eq $owner) { throw 'Check SIP usernames' }
$file = (Resolve-Path .\gateway\agent_sip\Save-Linphone.ps1).Path
$window = Start-Process "$env:WINDIR\System32\WindowsPowerShell\v1.0\powershell.exe" -ArgumentList "-NoProfile -File `"$file`" -Caller $caller -Owner $owner" -WindowStyle Normal -PassThru
```

請本人在「Linphone SIP Setup」視窗輸入主叫 SIP 密碼並按 Enter。此步驟不撥號。無互動桌面時讓本人在本機執行該腳本。不要截取輸入、列印 owner.json 或將密碼放到聊天、參數、環境變數、日誌或 Git。等待視窗完成，確認 ExitCode 為 0 且重新檢查得到 configured。遇到密碼格式不支援時查閱 gateway/agent_sip/linux.py 的限制，勿要求貼出密碼。

## 5. 真機驗收

初次設定本身不等於同意撥號。若尚未授權，詢問「現在可以鎖屏接一通中文測試電話嗎？」若已有明確授權且使用者已準備好就繼續。先告知驗證數字，提醒本人聽到「收到通知，請按一確認」後開啟通話鍵盤，在 8 秒內按 1。CLI 自動附加提示，勿重複寫入正文。讓本人將 App 放到背景並鎖屏，不強制結束 App。使用當次指定的短句或以下範例，合成上限 35 秒。

```powershell
& $cli --backend pjsip '你好，這是中文來電測試。驗證數字是七、二、五。'
```

只支援 Linphone，--backend pjsip 可省略。每次執行會撥一通。只做已授權的次數。逾時、unknown、未接或無輸出時，不自動重撥或改用其他後端。

## 6. 回報和交接

status=sent 與 media=playback_completed 只表示PJSIP 播放完成。只有真機回傳 acknowledged=true 才算按鍵驗收通過。若本人說有按 1 但未收到確認，檢查按鍵時機及 Linphone 的 DTMF（RFC 4733）傳送設定。勿自動補撥。詢問「鎖屏時有響嗎？接起來有聽清楚開頭和驗證數字嗎？」本人確認後才分別標記鎖屏和聽感通過。沒響先查帳號、手機註冊與推播。響了無聲則查音量、輸出路由、媒體網路與 SRTP。

回報環境、模擬、鎖屏、聽感、按鍵確認與未完成原因。提供日常用法 agent-call-me "訊息"，提醒執行即撥號。中途停止時說明下次從哪一步繼續，不記錄個資。
