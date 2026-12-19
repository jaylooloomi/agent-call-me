<h1 align="center">Agent Call</h1>

<p align="center">
  <b>讓不同的 Agent 共用同一個 iPhone 來電入口。</b><br>
  支援 Asterisk + Linphone 與 Hermes Call，可由本機 Agent 發起單向中文語音通知。
</p>

<p align="center">
  <img src="https://img.shields.io/badge/iPhone-CallKit-181717" alt="iPhone / CallKit">
  <img src="https://img.shields.io/badge/Windows-Gateway-0078D4" alt="Windows Gateway">
  <img src="https://img.shields.io/badge/Gateway-Python-3776AB" alt="Python Gateway">
  <img src="https://img.shields.io/badge/Backend-Hermes%20Call-5A48A0" alt="Hermes Call">
  <img src="https://img.shields.io/badge/Network-Tailscale-242424" alt="Tailscale">
  <img src="https://img.shields.io/badge/Language-繁體中文-green" alt="繁體中文">
  <img src="https://img.shields.io/badge/Status-Research-orange" alt="研究與開發中">
</p>

<p align="center">
  <a href="docs/agent-call-design/implementation-spec.md"><b>開發規格</b></a>
  · <a href="gateway/"><b>Gateway 原始碼</b></a>
  · <a href="README.archive.2026-12-16.md">原版 README 封存</a>
</p>

<p align="center"><img src="docs/agent-call-design/ios-b-call-history.png" alt="Agent Call iPhone B 版來電紀錄介面設計稿，非實機截圖" width="760"></p>

<p align="center"><sub>已選的 B 版以來電紀錄為首頁。上圖是設計稿，不是實機截圖。</sub></p>

## 開始使用

- 第一次使用，請說「請用 `$agent-call-setup` 帶我完成 Linphone 中文來電設定」。[初次設定 Skill](.agents/skills/agent-call-setup/SKILL.md) 會先做本機模擬，獲得授權後才撥真機。
- 設定完成後，請說「請用 `$call-owner` 在測試通過後打電話給我」。其他專案的 Agent 可讀取本專案 [撥號 Skill](.agents/skills/call-owner/SKILL.md) 的絕對路徑，並在已設定的 Windows 帳戶下執行。
- [Asterisk 與 Linphone 操作說明](gateway/asterisk/README.md) · [分階段開發計畫](docs/agent-call-design/notification-roadmap.md)

```powershell
# 本機模擬
agent-call --backend sip --dry-run "中文語音測試"
# 立即撥給已設定的本人
agent-call --backend sip "部署已完成"
```

2026-12-20 已確認 Linphone 鎖屏響鈴，另連續測試五通，使用者確認五通均聽到中文。SIP CLI 僅供可信任的同帳戶程序使用，尚未接入隔離 Broker。

## Hermes 與共用 Gateway 設計

| 階段 | 做什麼 |
| --- | --- |
| Agent 發起來電 | 共用 Gateway 核對呼叫權限、有效期限和重複請求，只能透過受控入口邀請已配對的手機。 |
| iPhone 響鈴 | Hermes Call 走來電推播，iPhone 透過 CallKit 顯示鎖屏來電，不需要撥電信門號。 |
| 接聽後通話 | 音訊是另一條 WebRTC 路徑。收到來電或推播受理，不代表接聽或雙向語音成功。 |

## 完成到哪？

- **Hermes Call 原路徑（鎖屏來電）：已驗收。** 2026-12-19（台北）沿用既有 TestFlight 配對，只向一台已配對的 iPhone 發出一次測試邀請；使用者親自確認鎖屏出現來電。不需重配對，未使用電信門號。
- **共用 Gateway：** 原始碼與隔離測試已納入 gateway 目錄；不能用原路徑的真機來電或推播受理，代替新入口的驗收。
- **接聽與單向播放已驗收。** 2026-12-19（台北），使用者在已配對的 TestFlight iPhone 接聽並確認聽到 9.12 秒中文固定音檔，播放後自動掛斷。[橋接補丁、測試及驗收紀錄](bridge/fixed-playback/)
- **自製 iOS App：** B 版已有介面設計，這不是已發布的 iPhone App。

> **Hermes 早期驗收邊界**　首次鎖屏響鈴測試未接聽。後續實機測試驗證了單向固定音檔播放，未涵蓋雙向對話、語音辨識或即時合成。Hermes 或 Kokoro 未就緒時，整體 `/healthz` 仍可能回傳 503。

## 從哪裡看？

- [iPhone 介面與後端架構圖](docs/agent-call-design/README.md)
- [B 版與 Gateway 實作規格](docs/agent-call-design/implementation-spec.md)
- [鎖屏響鈴驗收步驟](https://github.com/jaylooloomi/call-agents-research/blob/feature/agent-call-gateway/docs/agent-call-design/locked-iphone-acceptance.md)
- [完整部署、背景服務、配對、三通來電與原始研究](README.archive.2026-12-16.md)
