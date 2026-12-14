# Agent 主動來電：開源方案

資料查閱：2026 年 12 月 15 日（台北）。未設定帳號、未安裝、未實際撥號。這是額外調研，不是產品規格。

## 開源、手機響鈴、可雙向講話

| 專案 | 能確認什麼 | 免費與限制 |
|---|---|---|
| [AgentRing](https://github.com/mutonby/agentring)（Apache-2.0） | 有 iPhone／Android App、真正的 App 來電畫面、雙向 AI 語音；提供 [ChatGPT Dot 自訂 MCP 說明](https://agentring.io/chatgpt)。 | [官方託管免費方案](https://agentring.io/terms)：一支手機、每月 10 分鐘，含語音 AI，不用刷卡。自架 relay 搭配 App Store 版 iPhone App 只在 App 開著時可接，不能當免費鎖屏響鈴方案。語音及選定脈絡會交給所用服務；未確認此 Dot 帳號能加自訂 MCP。 |
| [Ringback](https://github.com/mohitbadwal/ringback)（Apache-2.0） | MCP → Linphone 網路來電；接起來先播語音，可聽使用者回話並由 Agent 回答。專案記載 iPhone 透過 Linphone 的 VoIP 推播收來電。 | 以免費 SIP 帳號與本機 Whisper／Piper 運作，既有 Agent 負責思考；不是打一般手機號碼，無電信分鐘費或額外語音 API 費，不含主機與既有 Agent 成本。Windows 用 WSL2／Docker，預設英文語音辨識，中文需換模型與語音；勿擾或靜音下不保證響。 |
| [Telegram Live Call](https://github.com/itsfedor/telegram-live-call)（MIT） | 作者文件描述可由專用的一般 Telegram 帳號打給唯一授權使用者，並即時聽／說；[官方 Telegram 撥號方法](https://core.telegram.org/method/phone.requestCall) 限一般使用者。 | 不走一般電信費，但現成語音鏈用 Deepgram、OpenRouter、ElevenLabs，不列為確定全免費。作者回報私有原型做過真通話，公開專案沒有獨立驗證。其他標榜本機語音的 Telegram 橋若只會接聽，不算主動外撥。 |

建議：少量用、先確定體驗，先看 AgentRing 零元額度；希望長期自架又不按分鐘付費，優先看 Ringback。只在使用者同意後，用非敏感內容驗證 iPhone 鎖屏響鈴、中文來回與未接時行為。此輪未發起測試。


## 其他管道與電話限制



只將能由程式觸發真正來電的路徑列為候選，不把文字、語音留言、通知或會議連結算成電話。以下只查文件，沒有設定或實際撥號。

| 候選 | 來電方式 | 限制 |
|---|---|---|
| Telegram 一般帳號 | [官方一對一通話介面](https://core.telegram.org/method/phone.requestCall) 搭配如 [NTgCalls](https://github.com/pytgcalls/ntgcalls) 的開源音訊庫 | 通話介面只允許一般使用者，不支援 Bot 帳號。要用另一個已授權帳號，只撥給本人；iPhone 鎖屏響鈴及雙向語音未實測。不走一般電話分鐘費。 |
| 自架 SIP | [Asterisk 外撥](https://docs.asterisk.org/Certified-Asterisk_20.7_Documentation/API_Documentation/AMI_Actions/Originate/) → 手機 SIP App，例如 [Linphone／Flexisip](https://www.linphone.org/en/flexisip-sip-server/) | 網路 SIP 內線不是一般電話，沒有普通電話分鐘費，但要架伺服器並確認 App 背景推播。 |
| 一般手機來電（付費比較基準） | [Twilio Voice](https://www.twilio.com/en-us/voice/pricing/tw)；雙向 Agent 可另考慮 [LiveKit SIP](https://github.com/livekit/sip) | 台灣手機外撥按分鐘計價，號碼及其他費用另計；自架 LiveKit 不代表免電信商。 |

**不列為程式主動響鈴方案：** [Google Chat](https://support.google.com/chat/answer/7653283) 與 [Discord](https://support.discord.com/hc/en-us/articles/360046618751-Getting-Started-on-Mobile) 都能讓真人從私訊互打，但未找到對應的官方 Bot 私訊撥號 API。加入 Discord 伺服器語音頻道不是撥對方；Discord 也[禁止用普通帳號做 self-bot](https://support.discord.com/hc/en-us/articles/115002192352-Automated-User-Accounts-Self-Bots)。[LINE Messaging API](https://developers.line.biz/en/reference/messaging-api/) 未列原生語音來電；傳語音訊息不算來電。

## 目前條件

接聽端 iPhone 已安裝 Telegram，沒有第二個一般 Telegram 帳號。Telegram 暫不撥；可先用 AgentRing 免費託管驗鎖屏，也可選 Ringback＋Linphone 避開分鐘額度。未安裝、未登入、未撥號。

## 追加：排除 AgentRing 免費 10 分鐘額度

不把只能推通知、必須點連結、只能接聽或只能播錄音的方案當作符合條件。以下是新增的實際通話基礎，不代表已有完整 AI 成品。

| 路徑 | 已公開的能力 | 尚待驗／限制 |
|---|---|---|
| [Jami](https://jami.net/)／[程式介面](https://docs.jami.net/developer/new-developers/apis-of-jami.html) | 免費開源，有 iPhone App、語音通話和可由程式控制的 CallManager；[官方隱私說明](https://jami.net/be/privacy-policy/)載明註冊不用電話或電子郵件，並有免費 DHT proxy 協助手機推播。 | 撥出端與接收端用不同的免費 Jami 身分，不用第二門號。仍需串離線中文聽寫／合成，實測 iPhone 鎖屏；未找到現成完整的 Agent 外撥應用。 |
| [Signal CLI](https://github.com/AsamK/signal-cli/pull/1932) | 已合併實驗性一對一外撥、來電狀態與雙向虛擬音訊；作者測試框架使用 Android 模擬器。 | CLI 非 Signal 官方客戶端。需要帳號；[issue #2041](https://github.com/AsamK/signal-cli/issues/2041)報告連結裝置發話不穩，尚不能承諾一個已登入帳號就能打給自己，也沒有實測你的 iPhone。 |
| [Element／Matrix](https://github.com/element-hq/element-call) | 開源、自架、語音通話；[iOS 專案](https://github.com/element-hq/element-call-ios/blob/main/CHANGES.md)記載一對一響鈴流程。 | 需做 AI 媒體橋接；[iPhone 鎖屏未響的回報](https://github.com/element-hq/element-x-ios/issues/6389)使它暫不作首選，不宣稱所有部署都有此問題。 |

優先判斷：**想換一條不用另外找電話號碼的路，先試 Jami；希望少寫程式，仍以 Ringback＋Linphone 為近成品基準**。以上走網路通話，非電信手機號碼、不預設付費語音模型；本機運算、電力、網路或自架成本另計。均未實際安裝或撥號。
