# agent-call-me

讓 AI Agent 打電話給主人，用中文播報通知。接聽後按 **1**，Agent 就能收到確認。

通話只支援 **Linphone**。Windows 在本機合成語音，透過 Docker 裡的 Asterisk 撥給預先設定的 Linphone 帳號。使用官方手機 App 就能接聽，不用自己編譯 App。

## 交給 Agent 設定

專案附帶兩個 Skill。若你的 Agent 沒自動載入，請它直接讀取對應的 SKILL.md。

| 情境 | 可以這樣說 |
| --- | --- |
| [初次設定](.agents/skills/agent-call-setup/SKILL.md) | 請用 `$agent-call-setup` 帶我完成 Linphone 設定，先模擬來電。 |
| [日常通知](.agents/skills/call-owner/SKILL.md) | 請用 `$call-owner` 在測試跑完後打電話告訴我結果，回報我是否按 1 確認。 |

## 手動安裝

準備 Windows PowerShell 5.1、Windows Python 3.10 以上、Microsoft Hanhan Desktop 中文語音，以及能從 WSL Ubuntu 使用的 Docker。主叫與手機收話各用一個本人控制的 [Linphone 帳號](https://subscribe.linphone.org/)。手機登入收話帳號，允許通知和來電。

在專案根目錄執行以下命令。若從舊版升級，先用同一個 Python 執行 `python -m pip uninstall agent-call-local`，使用全新工作目錄建置，避免舊的 build 快取被打包。

```powershell
wsl.exe -d Ubuntu -e docker build -t agent-call-sip-lab:tts ./gateway/asterisk
python -m pip install --user ./gateway
agent-call-me --dry-run "中文語音測試"
```

若找不到指令，執行 [環境檢查](.agents/skills/agent-call-setup/scripts/Check-Setup.ps1) 取得 CLI 完整路徑。模擬成功後，把以下兩個範例名稱換成自己的帳號名稱，不含網域。請在本機視窗輸入主叫 SIP 密碼。

```powershell
.\gateway\asterisk\Save-Linphone.ps1 -Caller 'caller_name' -Owner 'owner_name'
```

密碼由 Windows DPAPI 保護。設定綁定使用者及 Docker 映像 ID。更換映像後需重新綁定。只讓可信任的同帳戶程序執行。本機 Agent 不需要取得密碼或指定任意號碼。

## 撥號與確認

下列指令會**立即撥出一通電話**。訊息最長 35 秒，接通後等兩秒開始播放。聽到確認提示後，用通話鍵盤按 1。其他按鍵、逾時或未完成的通話都不能算已確認。

```powershell
agent-call-me "部署完成，請查看測試報告。"
```

舊指令 `agent-call` 和參數 `--backend sip` 仍可使用。動態文字可透過 `agent-call-me -` 的 UTF-8 標準輸入傳入。每次只撥一通，結果未明時不要自動重撥。

| JSON 回傳 | 代表意義 |
| --- | --- |
| `status=ready` | 本機模擬通過，未撥真機 |
| `status=sent` 且 `acknowledged=true` | Asterisk 播完通知並收到按鍵 1 |
| `status=sent` 且 `acknowledged=false` | 已播完，未獲按鍵確認 |
| `status=unknown` | 無法確認播放結果，可能已響鈴 |

結束碼 0 包含已播放但未按鍵的情況。Agent 要判斷是否收到回覆，請檢查 `acknowledged`。按鍵不證明接聽者身分，不能用來批准敏感操作。

## 驗證紀錄

**iPhone 真機已通過按 1 確認測試。** 2026-12-20，Asterisk 播完中文通知後收到按鍵 1，CLI 回傳 `acknowledged=true`。

| 測試項目 | 結果 |
| --- | --- |
| iPhone 鎖屏來電 | 本人確認鎖屏時響鈴 |
| iPhone 連續五通中文播報 | 每通結束後間隔 30 秒，本人確認 5/5 都有聲音 |
| iPhone 按鍵確認（另測一通） | 播放完成，收到按鍵 1 |
| 模擬手機按 1、按 2 或不按鍵 | 只有按 1 回傳確認 |

Android 尚未實測。詳見 [Linphone 實作與測試紀錄](gateway/asterisk/README.md)。
