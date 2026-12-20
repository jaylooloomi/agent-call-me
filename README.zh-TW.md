<h1 align="center">agent-call-me</h1>

<p align="center">
  <strong>讓 AI Agent 在工作完成時打電話給你。</strong><br>
  鎖屏接聽中文語音通知，按 <b>1</b> 回覆「收到了」。
</p>

<p align="center">
  <img src="https://img.shields.io/badge/version-0.4.0-informational" alt="version 0.4.0">
  <img src="https://img.shields.io/badge/platform-Windows%20%7C%20Linux-lightgrey" alt="platform Windows | Linux">
  <img src="https://img.shields.io/badge/Python-3.10%2B-3776AB" alt="Python 3.10+">
  <a href="gateway/"><img src="https://img.shields.io/badge/tests-16%20passing-brightgreen" alt="tests 16 passing"></a>
  <a href="README.md"><img src="https://img.shields.io/badge/lang-English-green" alt="lang English"></a>
</p>

<p align="center">
  <a href="#quick-start">快速開始</a> ·
  <a href="#flow">運作流程</a> ·
  <a href="#install">手動安裝</a> ·
  <a href="#receipt">按鍵確認</a> ·
  <a href="#verification">真機驗證</a>
</p>

<p align="center">
  <img src="docs/agent-call-design/ios-b-call-history.png" width="760" alt="原始 B 版 iPhone 設計稿，左側顯示 Agent 來電紀錄，右側顯示接聽與拒絕按鈕">
  <br><sub>原始 B 版介面設計稿。實際來電由 Linphone 和手機系統顯示。</sub>
</p>

<a id="quick-start"></a>
## 快速開始

把這句話交給正在跑測試的 Agent：

> 請用 `$call-owner` 在測試結束後打電話給我。先說有沒有通過，若有失敗就念出第一個失敗項目，最後回報我是否按了 1。

| 你要做的事 | 使用哪個 Skill |
| --- | --- |
| 第一次安裝或換電腦 | [`$agent-call-setup`](.agents/skills/agent-call-setup/SKILL.md) 會檢查環境、引導設定帳號，先模擬再經你同意撥號。 |
| 已經設定好，要通知本人 | [`$call-owner`](.agents/skills/call-owner/SKILL.md) 會用已綁定的帳號撥一通，並回報按鍵結果。 |

兩個 Skill 都在專案的 `.agents/skills/`。若 Agent 沒有自動載入，可請它直接讀取對應的 `SKILL.md`。從其他專案調用時，請提供該檔案的完整路徑。

Linux 預設使用 **PJSIP**，免 Docker。Windows 預設使用 **Asterisk**。Linux 如需沿用 Asterisk，設定時加 `--asterisk`，每次呼叫加 `--backend sip`。

**預設使用 Edge TTS 台灣女聲 `zh-TW-HsiaoChenNeural`。** 正文與按鍵提示會傳至 Microsoft 合成，包含 `--dry-run`。請勿輸入敏感資訊。若合成失敗，CLI 會回傳 `validation_failed` 和 `stage=tts`，不會撥號。離線合成請在 PowerShell 設定 `$env:AGENT_CALL_TTS="offline"`（需 Microsoft Hanhan Desktop），或在 Linux 執行 `export AGENT_CALL_TTS=offline`（需 espeak-ng 和 sox）。設為 `edge` 可切回預設。

```powershell
# 本機模擬，手機不會響
agent-call-me --dry-run "測試全部通過。"

# 立即撥一通給本人
agent-call-me "測試全部通過，可以查看部署報告了。"
```

<a id="flow"></a>
## 從一段文字到一通來電

![Agent 將文字交給 CLI，Windows 或 Linux 合成語音，PJSIP 或 Asterisk 撥給 Linphone，按鍵 1 回傳確認](docs/agent-call-design/linphone-flow.svg)

1. **Agent 準備訊息。** 傳入最長 35 秒的中文播報內容。收話帳號已預先綁定，Agent 不必知道密碼。
2. **電腦撥號。** Windows 或 Linux 預設透過 Edge TTS 合成語音，再由 PJSIP 或 Asterisk 透過 SIP 撥給手機上的 Linphone。
3. **你接聽。** 接通後等待約 2 秒開始播報。聽到「收到通知，請按一確認」後，打開通話鍵盤按 **1**。提示結束後最多等 8 秒，系統只讀取一個按鍵。
4. **Agent 收到結果。** CLI 回傳 JSON，讓 Agent 區分播放完成與按鍵確認。結果不明時不自動重撥。

<details>
<summary>查看原始設計稿與早期架構</summary>

下列設計保留最初的產品構想。目前只支援 Linphone，沒有另行發布自製手機 App。

| [A · 極簡電話](docs/agent-call-design/ios-a-minimal-call.png) | [B · 來電紀錄](docs/agent-call-design/ios-b-call-history.png) | [C · 來電權限](docs/agent-call-design/ios-c-agent-controls.png) |
| :---: | :---: | :---: |
| ![極簡電話設計稿](docs/agent-call-design/ios-a-minimal-call.png) | ![來電紀錄設計稿](docs/agent-call-design/ios-b-call-history.png) | ![來電權限設計稿](docs/agent-call-design/ios-c-agent-controls.png) |

[早期後端架構圖](docs/agent-call-design/backend-architecture.png) 保留供設計沿革參考。現行部署請依上方 Linphone 流程與下方安裝指引。

</details>

<a id="install"></a>
## 手動安裝

### 1. 準備電腦與手機

| 位置 | 必要條件 |
| --- | --- |
| Windows 主機 | Windows PowerShell 5.1、Windows Python 3.10 以上、可連線至 Edge TTS |
| Linux 主機 | Python 3.10 以上、可連線至 Edge TTS |
| Docker | 只有 Asterisk 需要。Windows 從名為 `Ubuntu` 的 WSL 發行版執行 Docker |
| Linphone | 兩個由你控制的 [Linphone 帳號](https://subscribe.linphone.org/)，一個給電腦撥出，另一個登入手機收話。手機需允許通知和來電。 |

使用官方 Linphone App 即可接聽，不需自行編譯 iOS App。請使用官方帳號收話，第三方 SIP 帳號有[手機推播限制](https://www.linphone.org/en/faq/)。

### Linux 預設安裝（PJSIP，免 Docker）

Linux 預設用 PJSIP 直接撥給 Linphone。以下從專案根目錄執行，需有相容的 Python 套件、可寫的 `/dev/shm` 及系統 CA 憑證。已在 Ubuntu x86_64、Python 3.12 驗證本機音訊和按鍵 1，iPhone 收到來電並響鈴，另一次接聽測試中使用者確認聽到語音，PJSIP 收到按鍵 1。

```bash
python3 -m venv ~/.venvs/agent-call-me
source ~/.venvs/agent-call-me/bin/activate
python -m pip install ./gateway
agent-call-me --dry-run '你好，這是中文語音測試。'
```

模擬使用本機 SIP 收話端，不讀帳密。真機需能以 TLS 連到 `sip.linphone.org:5061` 並收發 UDP 語音。模擬通過後，若尚未設定帳號，請本人在私人終端執行 `python -m agent_sip.linux`，輸入主叫、手機帳號名稱與主叫密碼。這會建立或覆寫明文設定檔 `~/.config/agent-call-me/owner.json`（0600），沒有 Docker 映像綁定。已有 Linux 帳密時可沿用，不必重設。使用 systemd 憑證時只需 `caller`、`owner`、`password`。

取得撥號授權後，用 `agent-call-me '你好，這是來電測試。'` 撥一次。亦可明確指定 `--backend pjsip`。若回傳 `unknown`，不要自動重撥。

### Linux 選用 Asterisk

以下以 Ubuntu 為例，在可執行 Docker 的可信任帳戶下，從專案根目錄操作。Windows 使用者請跳到下一節。

```bash
sudo apt-get install python3-venv
python3 -m venv ~/.venvs/agent-call-me
source ~/.venvs/agent-call-me/bin/activate
python -m pip install ./gateway
docker build -t agent-call-sip-lab:tts ./gateway/asterisk
agent-call-me --backend sip --dry-run '你好，這是中文語音測試。'
```

確認回傳 `ready` 後，在自己的互動式終端執行 `python -m agent_sip.linux --asterisk`。依序輸入主叫帳號、手機帳號（只填 @ 前的名稱）和主叫 SIP 密碼。這會建立或替換 `~/.config/agent-call-me/owner.json`，綁定目前映像 ID，不會撥號。**此檔為明文**，目錄權限 0700，檔案 0600，僅適用於可信任的私人帳戶。請勿貼到聊天、提交到 Git 或沿用 Windows 的 DPAPI 檔案。

雲端服務可用 systemd 的 `LoadCredentialEncrypted=owner.json:…` 提供含 `caller`、`owner`、`password`、`image` 的 JSON。映像 ID 用 `docker image inspect --format '{{.Id}}' agent-call-sip-lab:tts` 取得。設定了 `CREDENTIALS_DIRECTORY` 時，CLI 只讀該目錄的 `owner.json`，須由執行帳戶持有，群組和其他人不可存取。重建映像後更新綁定。Agent 可直接使用虛擬環境中 CLI 的完整路徑。

確認手機已登入並鎖屏後，執行 `agent-call-me --backend sip '你好，這是來電測試。'`。若收到 `validation_failed`，檢查語音長度、工具、Docker 映像及設定檔權限。

### 2. Windows 建置並在本機試跑

在專案根目錄使用 Windows PowerShell。從舊版升級時，先用同一個 Python 執行 `python -m pip uninstall agent-call-local`，並從乾淨的工作目錄建置，以免打包舊快取。

```powershell
wsl.exe -d Ubuntu -e docker build -t agent-call-sip-lab:tts ./gateway/asterisk
python -m pip install --user ./gateway
agent-call-me --dry-run "中文語音測試"
```

看到 `status=ready` 表示語音合成和模擬通話通過。若找不到指令，執行 [Check-Setup.ps1](.agents/skills/agent-call-setup/scripts/Check-Setup.ps1) 查看 CLI 完整路徑與缺少的環境設定。

### 3. 綁定主叫與收話帳號

把以下範例換成自己的帳號名稱，省略 `sip:` 和 `@sip.linphone.org`。在本機視窗輸入**主叫帳號**的 SIP 密碼，不要貼到聊天或寫入指令。

```powershell
.\gateway\asterisk\Save-Linphone.ps1 -Caller 'caller_name' -Owner 'owner_name'
```

密碼由 Windows DPAPI 保護。設定綁定目前使用者和 Docker 映像 ID，更換映像後需重新綁定。只讓可信任的同帳戶程序使用。現在可以鎖定手機，用[快速開始](#quick-start)的真機指令測試。

<a id="receipt"></a>
## Agent 如何判斷通知已確認？

一次收到按鍵 1 的真機回傳範例：

```json
{
  "status": "sent",
  "media": "playback_completed",
  "acknowledged": true,
  "audible_confirmed": false,
  "backend": "pjsip"
}
```

| 回傳值 | Agent 可回報的結果 |
| --- | --- |
| `status=ready` | 本機模擬通過，未撥真機 |
| `status=sent` 且 `acknowledged=true` | 已播完並收到按鍵 1 |
| `status=sent` 且 `acknowledged=false` | 已播完，未收到按鍵確認 |
| `status=unknown` | 可能已響鈴，無法確認結果，不自動重撥 |

**判斷是否收到回覆，請讀取 `acknowledged`。** 結束碼 0 也可能代表已播完但未按鍵。系統無法直接驗證手機喇叭有沒有出聲，因此即使收到按鍵，`audible_confirmed` 仍為 false。按鍵無法證明接聽者身分，不可用來核准敏感操作。

動態文字可透過 `agent-call-me -` 的 UTF-8 標準輸入傳入。舊指令 `agent-call` 和參數 `--backend sip` 仍可使用。每次執行只撥一通。

<a id="verification"></a>
## 驗證紀錄

| 測試項目 | 結果 |
| --- | --- |
| iPhone 鎖屏來電 | 本人確認鎖屏時響鈴 |
| iPhone 連續五通中文播報 | 每通結束後間隔 30 秒，本人確認 **5/5 都有聲音** |
| iPhone 按鍵確認（另測一通） | 播放完成，收到按鍵 **1**，CLI 回傳 `acknowledged=true` |
| 模擬手機按 1、按 2 或不按鍵 | 只有按 1 回傳確認 |

以上為 Windows 驗收紀錄。另以 WSL Ubuntu 搭配 Edge TTS 台灣女聲撥打 iPhone，使用者確認接聽前有鈴聲、接聽後聽到中文語音，系統收到按鍵 1。Android 尚未實測。詳見 [Linphone 實作與測試紀錄](gateway/asterisk/README.md)。

## 授權

MIT 授權：可自由使用、修改與商用，只要附上作者與來源連結即可。

詳見 [LICENSE](LICENSE)。作者：jaylooloomi · 倉庫：https://github.com/jaylooloomi/agent-call-me
