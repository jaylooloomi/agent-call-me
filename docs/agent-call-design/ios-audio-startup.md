# 不重編 iOS 的無聲排查

依據為本機 Hermes Call v0.7.2 程式碼。先在 Settings 確認實際版本與 iOS 版本。官方 [TestFlight 發布頁](https://github.com/Quavon-dev/hermes-call/releases) 有 0.7.2 (18)，尚未確認手機組建與本機程式碼完全一致。

## 先保留手機端證據

請勿先強制關閉 App。Settings → Diagnostics → Collect the last hour’s log → Copy log。Views/DiagnosticsView.swift 的 DiagnosticLog 只查目前程序近一小時，App 重啟或系統未留存 info 訊息都會造成缺漏。僅比較去識別化的 [call]、[audio] 事件，不把完整手機日誌提交 Git。時間只有秒，同秒事件不能推算毫秒先後。

| 2026-12-20 台北時間（CLI 區間） | 結果 | 播放前等待 | 最近一次回報掉包 |
| --- | --- | --- | --- |
| 01:55:51–01:56:18 | 第 2 通有聲 | 3.06 秒 | 5 |
| 02:04:48–02:05:11 | 第 3 通無聲 | 3.06 秒 | 5 |
| 02:05:41–02:06:03 | 第 4 通有聲 | 3.06 秒 | 1 |

第 2、3 通等待與掉包數相同。第 3、4 通時間相鄰。若日誌帶 Z，分別查前一天 17:55、18:04、18:05 附近。

## 事件與判讀

- Call/CallCoordinator.swift 的 CXAnswerCallAction 會設定音訊、完成接聽後開始協商。offer ready、answer received、call negotiated 描述協商進度。CallKit activated audio 是另一個回呼，會啟用 WebRTC、呼叫 sessionActivated，再嘗試偏好擴音。參考 [Apple didActivate](https://developer.apple.com/documentation/callkit/cxproviderdelegate/provider(_:didactivate:))。
- Call/EngineAudioDevice.swift 的 startPlayout、startRecording、sessionActivated 都可能嘗試啟動。audio engine not started yet 後若出現 audio engine started，代表其後有成功啟動；若最後一次仍失敗，保留錯誤文字。單獨一行 started 也可能是錄音路徑觸發，不能證明播放有聲。
- Call/CallAudioRoute.swift 的 routeChanged 更新路由顯示。檢查 speaker switch failed、audio session configuration failed、audio interruption。引擎以內部 running 旗標判斷是否已啟動，這份程式碼沒有監聽引擎設定變更。[Apple 說明](https://developer.apple.com/documentation/foundation/nsnotification/name-swift.struct/avaudioengineconfigurationchange)指出硬體取樣率或聲道數改變時引擎會停止。尚無證據證明無聲當次發生此變化。
- Call/CallCoordinator+Reconnect.swift 的 mediaHealthy 檢查入站封包計數。靜音封包也會增加計數。官方 App 未提供橋接可用的播放成功事件。WebRTCCall.swift 的 legacyAudioDevice 是啟動參數，未在 SettingsView 找到對應開關。

## 不重編的對照順序

1. 先保留上述日誌，記錄螢幕鎖定狀態、是否切換擴音、Appearance 和手機版本。若只缺資料，不直接推論 CallKit 沒啟動。
2. 取得本人測試授權後維持同一編碼、音量、鎖屏狀態和語音。若原來是 HUD 自動擴音，只關閉 Settings → Appearance → Speak through the loudspeaker。若原來是手動擴音，先保持聽筒，接聽後不切換輸出。若本來就未切換，跳過此項。每輪只改一項，遵守 10 分鐘最多三通。
3. 若無聲時記錄顯示引擎啟動早於 CallKit 啟用且沒有成功重試，可在橋接對照短暫延後發送 SDP answer，而非延後已連線的中文。這只改變協商時間，不能強制 iOS 啟動引擎。若每次啟用都早於協商完成，優先排查路由和中斷。
4. 若沒有穩定的設定可避開，向官方提供去識別化重現步驟，等待修正版 TestFlight。字幕或另送文字可降低漏訊風險，不能算通話播放通過。
