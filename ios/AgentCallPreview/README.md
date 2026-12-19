# Agent Call B: SwiftUI fixture

History-first iOS source preview using synthetic records. No networking, pairing, calling, PushKit or CallKit. Settings only manipulate preview state in memory. On a Mac, create a SwiftUI iOS App target (iOS 17 or later), replace its generated app entry and view with AgentCallPreview.swift, and run on an iPhone Simulator. This branch has not been built with Xcode; Windows validated the separate backend only.

Preview checklist: history is the first screen; open an entry to reveal the reason; distinguish submitted, no answer, audio failure and unknown; open settings and simulate an unpaired/empty state. The generic lock-screen string in Settings is just a reminder of the eventual privacy rule, not iOS lock-screen UI.
