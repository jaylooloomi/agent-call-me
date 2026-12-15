# Agent Call｜iPhone App 與後端設計稿

這是通用來電工具的設計，沿用現有 Hermes Call 作為第一個後端。不變動現有 iPhone 配對或 Windows 常駐服務。

## 三種介面

- [A：極簡電話](ios-a-minimal-call.png)：首頁只顯示是否可接、測試來電與最後一通。建議第一版採用。
- [B：來電紀錄](ios-b-call-history.png)：首頁先顯示哪個 Agent 來電、何時、結果。可作為 A 的第二頁。
- [C：來電權限](ios-c-agent-controls.png)：設定哪些 Agent 能打、何時能打。可作為 A 的設定頁。

三張都是設計示意。實際系統來電由 iOS CallKit 決定呈現與按鈕；鎖屏預設使用通用來電名稱，不公開工作內容。App 不做通用聊天或管理儀表板。手機只需配對一次。

## [後端架構圖](backend-architecture.png)

- **已驗證的路徑：** Windows 上從 Hermes Bridge 直接撥號 → 私人中繼 → 外部推播閘道／Apple APNs → iPhone 的 App 和 CallKit。真機重啟橋接後不需重配即可鎖屏響鈴。此為 Hermes Call 現有路徑，並不是新 App 已完成。
- **規劃的入口：** Dot、Codex、Claude Code 可各自透過授權轉接器呼叫 Windows 的共同 Gateway，轉成橋接的只撥號權限。Agent 不能選任意電話或建立／撤銷配對。取得請求時先記錄 request ID、呼叫者與時效，重送不再叫橋接，遇逾時標記未知，不在恢復上線後補打。Gateway 及三入口未實作或實測。Dot 若需走已連線 Windows，須保留明確的個人授權。
- **音訊待驗：** 接聽後才協商 WebRTC，加密音訊經兩端可達的 TURN，不會從 APNs 傳聲音。先前鎖屏顯示來電，但接起來顯示通話失敗；不能把收到推播算成接聽成功或雙向中文。先保留可替換的聽寫、發聲及 Agent adapter，不承諾可以直接與任一發話 Agent 聊天。
- **回執要分開：** 已受理、送出推播、App 回報來電、接聽、音訊就緒是不同狀態。缺少手機端證據，只顯示已知狀態。權限、限速、勿擾與去重放在共同 Gateway，而非每個 Agent 分別處理。預設不保存聲音。
