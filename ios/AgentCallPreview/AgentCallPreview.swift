import SwiftUI

@main
struct AgentCallPreviewApp: App {
    var body: some Scene { WindowGroup { CallHistoryView() } }
}

enum AgentSource: String, CaseIterable, Identifiable {
    case dot = "Dot", codex = "Codex", claude = "Claude Code"
    var id: String { rawValue }
}

enum CallStatus: String {
    case submitted
    case ringingReported = "ringing_reported"
    case answered
    case declined
    case noAnswer = "no_answer"
    case audioReady = "audio_ready"
    case mediaFailed = "media_failed"
    case unknown = "delivery_unknown"

    var label: String {
        switch self {
        case .submitted: return "已送出，未確認響鈴"
        case .ringingReported: return "裝置回報響鈴"
        case .answered: return "已接聽，尚未確認音訊"
        case .declined: return "已拒接"
        case .noAnswer: return "未接"
        case .audioReady: return "語音已連線"
        case .mediaFailed: return "已接聽，音訊失敗"
        case .unknown: return "來電結果未知"
        }
    }
}

enum Availability: String, CaseIterable, Identifiable {
    case available = "可接來電"
    case bridgeOffline = "橋接未連線"
    case privateNetworkOffline = "私人網路未連線"
    case unpaired = "尚未配對"
    case unknown = "連線狀態未知"
    var id: String { rawValue }
}

struct CallRecord: Identifiable {
    let id = UUID()
    let source: AgentSource
    let date: Date
    let status: CallStatus
    let reason: String

    static let fixtures = [
        Self(source: .dot, date: .now.addingTimeInterval(-600), status: .mediaFailed, reason: "工作完成"),
        Self(source: .codex, date: .now.addingTimeInterval(-3600), status: .noAnswer, reason: "需要審閱"),
        Self(source: .claude, date: .now.addingTimeInterval(-7200), status: .submitted, reason: "需要審閱"),
        Self(source: .dot, date: .now.addingTimeInterval(-10800), status: .unknown, reason: "工作完成")
    ]
}

struct CallHistoryView: View {
    @State private var availability = Availability.unknown
    @State private var sampleEmpty = false
    @State private var settingsPresented = false
    @State private var permissions = Set(AgentSource.allCases)
    @State private var quietHours = false
    @State private var paused = false
    @State private var checkedAt = Date.now

    private var records: [CallRecord] { sampleEmpty ? [] : CallRecord.fixtures }
    private var status: String { paused ? "暫停來電" : availability.rawValue }
    // Kept generic for the eventual CallKit adapter; only the fixture renders it today.
    private let lockScreenLabel = "Agent 來電"

    var body: some View {
        NavigationStack {
            List {
                Section {
                    VStack(alignment: .leading, spacing: 6) {
                        Text(status).font(.headline)
                        Text("演示資料 · 更新於 \(checkedAt.formatted(date: .omitted, time: .shortened))")
                            .font(.caption).foregroundStyle(.secondary)
                    }
                }
                Section("最近") {
                    if records.isEmpty {
                        Text("沒有通話紀錄").foregroundStyle(.secondary)
                        Button("前往配對設定") { settingsPresented = true }
                    }
                    ForEach(records) { record in
                        NavigationLink {
                            Form {
                                LabeledContent("狀態", value: record.status.label)
                                LabeledContent("原因", value: record.reason)
                                LabeledContent("來源", value: record.source.rawValue)
                            }
                            .navigationTitle("通話細節")
                        } label: {
                            VStack(alignment: .leading, spacing: 5) {
                                HStack {
                                    Text(record.source.rawValue).font(.headline)
                                    Spacer()
                                    Text(record.date, style: .time).foregroundStyle(.secondary)
                                }
                                Text(record.status.label).font(.subheadline)
                            }
                        }
                    }
                }
            }
            .navigationTitle("通話紀錄")
            .toolbar {
                Button { settingsPresented = true } label: { Label("設定", systemImage: "gearshape") }
            }
            .sheet(isPresented: $settingsPresented) {
                NavigationStack {
                    Form {
                        Section("連線與配對") {
                            LabeledContent("鎖屏顯示", value: lockScreenLabel)
                            Text("這是離線原型，無法連線或變更實際配對。").foregroundStyle(.secondary)
                        }
                        Section("來電權限（演示）") {
                            Toggle("暫停所有來電", isOn: $paused)
                            Toggle("使用勿擾時段", isOn: $quietHours)
                            ForEach(AgentSource.allCases) { source in
                                Toggle(source.rawValue, isOn: Binding(
                                    get: { permissions.contains(source) },
                                    set: { enabled in
                                        if enabled { permissions.insert(source) }
                                        else { permissions.remove(source) }
                                    }
                                ))
                            }
                        }
                        Section("原型狀態") {
                            Picker("模擬連線", selection: $availability) {
                                ForEach(Availability.allCases) { Text($0.rawValue).tag($0) }
                            }
                            Toggle("模擬空白紀錄", isOn: $sampleEmpty)
                        }
                    }
                    .navigationTitle("通話設定")
                    .toolbar {
                        Button("完成") {
                            checkedAt = .now
                            settingsPresented = false
                        }
                    }
                }
            }
        }
    }
}
