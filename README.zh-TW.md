<h1 align="center">agent-call-me</h1>

<p align="center">
  <strong>讓 AI Agent 在工作完成時打電話給你。</strong><br>
  鎖屏接聽中文語音通知，按 <b>1</b> 回覆「收到了」。
</p>

<p align="center">
  <img src="https://img.shields.io/badge/version-0.5.0-informational" alt="version 0.5.0">
  <img src="https://img.shields.io/badge/platform-Windows%20%7C%20Linux-lightgrey" alt="platform Windows | Linux">
  <img src="https://img.shields.io/badge/Python-3.10%2B-3776AB" alt="Python 3.10+">
  <a href="README.md"><img src="https://img.shields.io/badge/lang-English-green" alt="lang English"></a>
</p>

<p align="center">
  <strong>支援的 Agent</strong><br>
  <a href="#quick-start"><img src="https://img.shields.io/badge/OpenAI%20Codex-176B56" alt="OpenAI Codex"></a>
  <a href="#quick-start"><img src="https://img.shields.io/badge/Claude%20Code-A6482B" alt="Claude Code"></a>
  <a href="#quick-start"><img src="https://img.shields.io/badge/Google%20Antigravity-245BBC" alt="Google Antigravity"></a>
</p>

<p align="center">
  <a href="#install">1. 安裝與設定</a> ·
  <a href="#quick-start">2. 讓 Agent 打電話給你</a> ·
  <a href="#screenshots">3. 畫面預覽與運作流程</a>
</p>

<p align="center">
  <a href="https://cdn.jsdelivr.net/gh/jaylooloomi/agent-call-me@main/docs/media/agent-call-intro.mp4"><img src="docs/media/agent-call-demo.gif" width="820" alt="agent-call-me 完整流程動圖：AI Agent 完成測試後透過 PJSIP 撥打 Linphone，手機鎖屏接聽中文語音並按 1 回傳確認"></a>
  <br>
  <sub>
    完整互動流程動畫 · <a href="https://cdn.jsdelivr.net/gh/jaylooloomi/agent-call-me@main/docs/media/agent-call-intro.mp4">▶ 觀看含中文語音與按鍵音效的 HD 介紹影片（MP4）</a><br>
    端對端流程視覺示意。實際來電畫面由 Linphone 與手機系統顯示。
  </sub>
</p>

<a id="install"></a>

## 1. 安裝與設定

準備兩個 [Linphone 帳號](https://subscribe.linphone.org/)。一個給電腦撥出，另一個登入手機上的 Linphone App，並允許通知與來電。

在電腦上開啟這個專案，把以下指令貼給 Agent：

> 請讀取 [.agents/skills/agent-call-setup/SKILL.md](.agents/skills/agent-call-setup/SKILL.md)，幫我安裝並執行本機模擬。需要密碼時，讓我在自己的終端機輸入。先不要撥電話。

<details>
<summary>自行安裝（Windows 或 Linux）</summary>

使用 Python 3.10 以上，在專案根目錄執行。Ubuntu 需安裝 `python3-venv` 和 `ca-certificates`。模擬回傳 `ready` 後，首次設定才需要輸入帳密。

**Windows PowerShell**（需安裝名為 `Ubuntu` 的 WSL 發行版）

```powershell
wsl.exe -d Ubuntu -e /bin/sh -c 'python3 -m venv ~/.venvs/agent-call-me && ~/.venvs/agent-call-me/bin/python -m pip install ./gateway'
python -m pip install --user ./gateway
.\.agents\skills\call-owner\scripts\Invoke-OwnerCall.ps1 -Message 'Test'
```

將下方兩個名稱換成撥出和接聽帳號的 @ 前半段。Windows 會加密儲存密碼，撥號時會把解密後的密碼傳給 WSL，請使用可信任的 Ubuntu 環境。

```powershell
.\gateway\agent_sip\Save-Linphone.ps1 -Caller 'caller_name' -Owner 'owner_name'
```

**Linux**

```bash
python3 -m venv ~/.venvs/agent-call-me
source ~/.venvs/agent-call-me/bin/activate
python -m pip install ./gateway
agent-call-me --dry-run '你好，這是中文語音測試。'
```

首次設定請執行 `python -m agent_sip.linux`。帳密以明文存放在 `~/.config/agent-call-me/owner.json` (0600).

</details>

<a id="quick-start"></a>

## 2. 讓 Agent 打電話給你

把以下任一句貼給 Agent。若它找不到 `$call-owner`，請它先讀取 [撥號指引](.agents/skills/call-owner/SKILL.md)。

**測試來電**

> 用 $call-owner 現在打給我一次，說「你好，這是測試來電」。掛斷後告訴我有沒有收到按鍵 1。

**工作完成時通知**

> 測試跑完後，用 $call-owner 打給我一次。先說通過幾項、失敗幾項。如果有失敗，再念出第一個失敗的測試名稱。

**只在需要處理時來電**

> 這次部署失敗才打給我，說明卡在哪一步。部署成功就只在聊天裡回報。

接聽後，等語音提示再按 **1**。Agent 會回報是否收到按鍵。若結果不明，不會自動重撥。

預設會把通知文字送到 Microsoft 合成語音，請勿包含機密。若要離線播報，請讓 Agent 在 Linux 或 WSL 安裝 `espeak-ng` 和 `sox`，並在執行前設定 `AGENT_CALL_TTS=offline`。

<a id="screenshots"></a>

## 3. 畫面預覽與運作流程

**Agent 終端機撥號與手機鎖屏來電總覽**

<p align="center">
  <img src="docs/media/screenshot-overview.png" width="820" alt="左側為 AI Agent 終端機執行 agent-call-me，右側為手機鎖屏顯示 Linphone Agent 來電畫面">
</p>

**手機端三階段體驗：鎖屏響鈴 → 中文語音播報 → 按 1 確認**

<p align="center">
  <img src="docs/media/screenshot-call-flow.png" width="820" alt="三階段統一風格手機畫面：鎖屏來電、Edge TTS 中文語音播放、開啟鍵盤按 1 傳送 DTMF 確認">
</p>

**系統架構與 DTMF 按鍵回傳流程**

<p align="center">
  <img src="docs/media/screenshot-architecture.png" width="820" alt="系統架構圖：AI Agent CLI 經中文 TTS 與 PJSIP TLS/SRTP 撥給 Linphone，並透過 DTMF 按鍵 1 回傳 acknowledged: true">
</p>

> 想聽實際語音與按鍵確認效果？可點選或下載 [HD 介紹影片（`docs/media/agent-call-intro.mp4`）](https://cdn.jsdelivr.net/gh/jaylooloomi/agent-call-me@main/docs/media/agent-call-intro.mp4)，內含實際使用的 `zh-TW-HsiaoChenNeural` 中文女聲播報與 DTMF 按鍵 `1` 音效。

