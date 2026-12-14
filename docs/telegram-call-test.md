# Telegram 免費中文來電：驗證清單

目的：由一個獨立的一般 Telegram 帳號主動打給唯一授權的接聽帳號；鎖著的 iPhone 出現可接聽的來電，接通後能聽寫和即時中文回話。不是語音訊息，不使用電信外撥分鐘數，不使用付費語音 API。

1. **先驗來電**：以使用者自己建立／持有的獨立一般 Telegram 帳號當來電端。兩個帳號在 Telegram 內先互加或允許這個來電者。讓接聽 iPhone 鎖屏，先用 Telegram 客戶端互撥一次，確認 iPhone 來電通知與隱私設定。這只能驗帳號互通及裝置通知，不算 Agent 自動外撥。
2. **室內免費測試**：測試機優先用 Windows + WSL2 或 Linux。在接觸真實登入前，以無網路的測試音訊驗證輸入與輸出：SpeakSlow 相同 sherpa-onnx Zipformer 或 Paraformer 聽寫；先對比 Piper 華燕 x_low 與 Kokoro INT8，或同機可用的本地語音。測中文日期、時間、否定詞與中英混讀，量首字、結束後定稿、首個可聽音訊。雲端第一次 Pip 套件不可得，華燕模型下載逾時，尚無速度數據。
3. **最後驗自動外撥**：重用 [Telegram Live Call](https://github.com/itsfedor/telegram-live-call) 的單一接收者及顯式確認模式、以 [NTgCalls](https://github.com/pytgcalls/ntgcalls) 處理一對一媒體；目前原專案預設 Deepgram／ElevenLabs／OpenRouter，不能用原設定宣稱免費。先改成隔離的本機語音路徑，或讓單次通話只播放預先生成的本機測試音訊；再驗真正兩向語音。先做不撥號的接收者檢查與音訊檢查；手機測試每次最多一通、設定短時限、不重撥、不保存錄音或逐字稿，且不接自動排程。
4. **憑證留在本機**：原型使用一般帳號的 Telegram API ID/hash 和當事人互動登入後的 session，不是 Bot token。由使用者在自己的電腦上依 [官方說明](https://core.telegram.org/api/obtaining_api_id) 設定，不把 API hash、OTP、密碼、實體電話或 session 檔貼到聊天或提交 GitHub。接聽者可先用 @username 查找，再固定校驗 Telegram 數字 ID，不能在執行時改撥別人。

狀態：僅完成驗證清單與上游設定核對；未安裝、未登入、未撥號，未執行中文延遲基準。實際中文通話需拆開記：來電響鈴、第一句可聽、聽寫正確、有效回答。


目前卡點：沒有另一個一般帳號當外撥端。BotFather Bot 不能替代；先不辦門號。中文離線驗證不受這個前置條件影響。
