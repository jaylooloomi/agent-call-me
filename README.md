# Call Agents Research

研究如何讓 Agent 主動打給本人：iPhone 鎖屏會響，接起來能即時雙向講中文。優先不使用電信分鐘方案或付費語音 API。

## 目前進度

- **Hermes Call：** iPhone 的中文 Demo 已確認。Windows 上用隔離容器通過後端健康檢查，Windows 與 iPhone 在私人網路上也能互通。
- **待驗證：** Windows WSL 的合成音訊測試已建立 ICE 連線，但 DTLS 握手逾時，沒有傳出音訊。尚未確認是環境、中繼配置或程式問題；尚未配對 iPhone、觸發來電或驗證雙向中文。
- **下一步：** 先用 Windows 原生環境和合成音訊做對照，再驗證 Hermes 使用的 TURN 語音中繼。真機測試以鎖屏響鈴、接聽成功及雙向中文為通過條件。
- **備案：** Ringback + Linphone 是另一條網路電話方案，尚未在這台 iPhone 驗證。

## 研究紀錄

- [主動來電方案比較](docs/calling-options.md)
- [Telegram 單次來電測試](docs/telegram-call-test.md)
- [免費中文聽寫／發聲與速度驗證](docs/mandarin-voice.md)
- [Hermes Call 官方部署文件](https://github.com/Quavon-dev/hermes-call/blob/main/docs/relay.md)

私人研究倉庫。不存放帳號憑證、配對碼、裝置識別資訊、語音或通話紀錄。未取得當次同意前，不觸發真機來電。
