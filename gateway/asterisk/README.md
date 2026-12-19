# Asterisk → Linphone 鎖屏來電實驗

本實驗只測一次來電。接聽後等待兩秒掛斷，沒有語音。沒有變更 Hermes、開放主機連接埠或設定自動重撥。

[Linphone FAQ](https://www.linphone.org/en/faq/) 說明一般第三方 SIP 帳號沒有手機推播。用官方 Linphone 帳號在 iPhone 接聽，另準備一個本人控制的 Linphone 主叫帳號供 Asterisk 使用。主叫帳號使用 SIP 密碼。這是測試架構選擇，尚未證實官方服務會接受此撥出模式。

在 Ubuntu WSL 的 gateway/asterisk 目錄使用 Docker Desktop 執行以下檢查。

```sh
docker build -t agent-call-sip-lab:local .
docker run --rm agent-call-sip-lab:local local
printf 'testsender\ntestowner\nfixture\n' | docker run --rm -i --tmpfs /tmp --tmpfs /etc/asterisk agent-call-sip-lab:local check
```

2026-12-20 已通過本機 SIPp 響鈴、接聽、掛斷和測試帳密的 TLS 設定載入。另以 OpenSSL 驗證 sip.linphone.org:5061 伺服器憑證。本人確認 iPhone 收到本次 Asterisk 透過 Linphone 官方帳號撥出的測試來電。鎖屏狀態待本人確認，未獨立驗證 APNs 路徑。此輪未測中文播放。

## 真人測試

1. iPhone 登入官方帳號，允許通知，確認已連線。把 App 放到背景，不要強制結束。
2. 在 Windows 雙擊 Test-Linphone.cmd 或在 WSL 執行 bash ring.sh。依序輸入主叫帳號名稱、自己 iPhone 的收話帳號名稱（均不含網域）、主叫 SIP 密碼（不回顯）。僅接受簡單帳號名稱，密碼字元限制見 lab.sh。不得傳送密碼到聊天或提交到 Git。
3. 鎖屏並等待一分鐘，確認收話帳號沒有其他裝置代接。在電腦輸入 RING 後僅發一次 INVITE，使用 TLS、SDES-SRTP 及 PCMU。帳密經標準輸入寫入容器暫存記憶體。只有親眼確認手機鎖屏顯示來電才算成功。
4. 若未響，先區分 SIP 服務拒絕、帳號註冊、媒體協商及手機推播。此版主叫使用 INVITE 挑戰驗證，未做 REGISTER。未收到應答不代表手機一定沒響，不自動再撥。
