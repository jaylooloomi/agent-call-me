# Asterisk → Linphone 鎖屏來電實驗

第一階段只測一次來電。接聽後等待兩秒掛斷，沒有語音。不開放主機連接埠，也不自動重撥。

[Linphone FAQ](https://www.linphone.org/en/faq/) 說明一般第三方 SIP 帳號沒有手機推播。用官方 Linphone 帳號在 iPhone 接聽，另準備一個本人控制的 Linphone 主叫帳號供 Asterisk 使用。主叫帳號使用 SIP 密碼。這是測試架構選擇，尚未證實官方服務會接受此撥出模式。

在 Ubuntu WSL 的 gateway/asterisk 目錄使用 Docker Desktop 執行以下檢查。

```sh
docker build -t agent-call-sip-lab:local .
docker run --rm agent-call-sip-lab:local local
printf 'testsender\ntestowner\nfixture\n' | docker run --rm -i --tmpfs /tmp --tmpfs /etc/asterisk agent-call-sip-lab:local check
```

2026-12-20 已通過本機 SIPp 響鈴、接聽、掛斷和測試帳密的 TLS 設定載入。另以 OpenSSL 驗證 sip.linphone.org:5061 伺服器憑證。本人確認 iPhone 收到本次 Asterisk 透過 Linphone 官方帳號撥出的測試來電。本人確認當時為鎖屏狀態，未獨立驗證 APNs 路徑。此輪未測中文播放。

## 真人測試

1. iPhone 登入官方帳號，允許通知，確認已連線。把 App 放到背景，不要強制結束。
2. 在 Windows 雙擊 Test-Linphone.cmd 或在 WSL 執行 bash ring.sh。依序輸入主叫帳號名稱、自己 iPhone 的收話帳號名稱（均不含網域）、主叫 SIP 密碼（不回顯）。僅接受簡單帳號名稱，密碼字元限制見 lab.sh。不得傳送密碼到聊天或提交到 Git。
3. 鎖屏並等待一分鐘，確認收話帳號沒有其他裝置代接。在電腦輸入 RING 後僅發一次 INVITE，使用 TLS、SDES-SRTP 及 PCMU。帳密經標準輸入寫入容器暫存記憶體。只有親眼確認手機鎖屏顯示來電才算成功。
4. 若未響，先區分 SIP 服務拒絕、帳號註冊、媒體協商及手機推播。此版主叫使用 INVITE 挑戰驗證，未做 REGISTER。未收到應答不代表手機一定沒響，不自動再撥。

## 第二階段 · 中文語音

在 gateway/asterisk 目錄執行。CLI 預設透過 Microsoft Edge TTS 合成台灣中文，包含模擬。直接執行下方 Windows PowerShell 腳本則使用 Hanhan Desktop 合成 8 kHz、16 位元、單聲道 PCM，最長 35 秒。主叫密碼在本機遮蔽輸入，只經標準輸入傳入一次性容器，音訊和 SIP 設定位於 tmpfs。接聽後等兩秒再播放，播完後提示按 1，等待按鍵最多 8 秒。舊的 Test-Linphone.cmd 只測響鈴。

```powershell
wsl.exe -d Ubuntu -e docker build -t agent-call-sip-lab:tts .
.\Speak-Linphone.ps1 -Text '你好，這是中文測試。'
# 下列指令會在輸入主叫密碼並按 Enter 後撥出一次
.\Speak-Linphone.ps1 -Text '你好，這是中文測試。' -Call -Caller 'caller_name' -Owner 'owner_name'
```

預設模式只撥容器內的 SIPp。2026-12-20 本機 11.74 秒測試收齊 586 個 PCMU 音訊幀，其中 329 幀超過音量門檻。Playback 成功只代表 Asterisk 完成播放，真機聽感需另行確認。
首次真機中文測試程序正常結束，本人確認 iPhone 有聲。後續連續五通與按鍵確認的結果見下方紀錄。

## 通用 CLI 與本機帳密

先建好上面的 tts 映像。在 Windows PowerShell 執行下列設定，帳號只填使用者名稱。重跑會更新設定與固定的 Docker 映像 ID。由於權限與解密綁定 Windows 使用者，只能給可信任的同帳戶本機程序使用。

```powershell
.\Save-Linphone.ps1 -Caller 'caller_name' -Owner 'owner_name'
python -m pip install --user --no-build-isolation --no-deps ..
agent-call-me --dry-run "中文語音測試"
agent-call-me "你的任務已經完成"
```

密碼使用 Windows DPAPI 加密，設定在 %LOCALAPPDATA%\AgentCallSip\owner.json，該目錄限制目前使用者存取。帳號、目標與映像 ID 為明文。解密後僅在撥號時經標準輸入交給本機 Docker，設定和音訊在 tmpfs。不要把帳密寫入命令列。刪除 owner.json 可停用已存設定。重建映像後需重新設定。dry-run 不讀帳密，只做 SIPp 模擬。sent 表示 Asterisk 完成播放，不能證明手機實際出聲。unknown 不自動重試。只支援 Linphone。只有 acknowledged=true 表示收到按鍵 1。

2026-12-20 台北時間，透過已安裝的 CLI 和本機加密設定連續撥出五次。CLI 起訖依序為 02:43:54–02:44:18、02:44:48–02:45:20、02:45:50–02:46:14、02:46:44–02:47:07、02:47:37–02:48:02。每次結束後間隔 30 秒。五次均收到 playback_completed，本人確認 iPhone 五通均聽到中文語音（5/5）。本輪驗收通過，尚未驗證長期穩定性或 Android。

## iPhone 真機按鍵確認

2026-12-20，透過 `$call-owner` 另撥一通 Linphone 來電。Asterisk 播放完成並收到按鍵 1，CLI 以結束碼 0 回傳以下結果。

```json
{"status":"sent","media":"playback_completed","acknowledged":true,"audible_confirmed":false,"backend":"sip"}
```

`acknowledged` 記錄對方是否按 1。`audible_confirmed` 仍為 false，因為系統無法直接驗證手機喇叭是否出聲。按 2 和未按鍵的情境目前只做過模擬測試。
