# 接聽後播放一次中文音檔

適用於 [Hermes Call v0.7.2](https://github.com/Quavon-dev/hermes-call/tree/v0.7.2)。`bridge.patch` 修改上游的 API 和通話生命週期，`fixed_clip.py` 提供音檔驗證、重採樣、傳送及掛斷。上游 MIT 授權見 [LICENSE.upstream](LICENSE.upstream)。

## 實機驗收

2026-12-19（台北）03:47，沿用原 TestFlight 配對。橋接回報 `answered`、`sender_drained` 和 `in_call=false`。03:48 使用者親自確認聽到中文。這三個狀態只說明接聽、發送端排空與通話結束，聽見內容由使用者確認。

先前手機按接聽後無聲，當時中繼缺少 TURN 認證。手機在送出 offer 前就需要 TURN，只有推播成功仍可能逾時。修復私網 TURN 後，以真實 TURN 分配驗證 TCP 到 UDP 和 UDP 到 UDP 的 WebRTC 音訊，再進行上述實機驗收。兩端都需要可達的同主機名 TURN、短效認證和可用的媒體轉送。此目錄不部署網路服務。

## 在乾淨的上游原始碼副本測試

使用 Linux、Python 3.12、已安裝 v0.7.2 橋接相依套件的環境。以下從本目錄開始，`SOURCE` 指向可拋棄的上游副本。請勿在執行中的部署目錄套用測試。

```sh
set -eu
: "${SOURCE:?set SOURCE to a disposable v0.7.2 tree}"
patch_file="$PWD/bridge.patch"
git -C "$SOURCE" apply --check "$patch_file"
git -C "$SOURCE" apply "$patch_file"
cp fixed_clip.py "$SOURCE/bridge/hermescall_bridge/"
python -IB test_local.py "$SOURCE"
```

測試程序以自產音調或第二個參數提供的同格式 WAV 回歸。它只在程序內指定測試雜湊、模擬授權與信令，使用兩個本機 WebRTC 端點驗證音訊及 sendonly SDP，不會聯絡手機或正式中繼。涵蓋一般呼叫入口、拒絕未授權與錯誤目標、授權消耗、損毀音檔、拒接、取消、重連與自動掛斷。

## 操作契約

- 既有 `POST /v1/calls` 維持原行為。新路由 `POST /v1/calls/fixed-clip` 使用既有通話授權，請求只接受 `device` 欄位，且必須符合唯一配對裝置。保留原本的忙線和頻率限制。
- 程式與音檔目錄只允許受信任的擁有者寫入。私有音檔 `mechanical-zh.wav` 與模組同目錄，格式為單聲道 22050 Hz PCM16，驗收版本固定為 402304 bytes。發布版刻意留空 `DIGEST`，須在本機填入獨立核對的 SHA-256，否則拒絕播放。未隨附音檔、私密設定或憑證。
- 僅在本人要求時，由擁有者排他建立同目錄空白普通檔 `.owner-clip-once`，權限 0600，90 秒內有效。這是一次性操作閘門，所有能通過原通話授權的程序共用此窗口。失敗或結果不明不得自動重試。
- 連線成功後才排入 48 kHz 單聲道音訊。重連沿用同一輸出佇列，取消不再播放。橋接不接入語音辨識或對話引擎，不能據此推論手機麥克風硬體未啟動。一般健康檢查維持原義。
