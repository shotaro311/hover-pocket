import Combine
import Foundation

enum AiUsageService: String, CaseIterable, Identifiable, Sendable {
    case codex, claude, claudeAPI = "claude-api", gemini, colab, muse, antigravity

    var id: String { rawValue }
    var title: String {
        switch self {
        case .codex: "Codex"
        case .claude: "Claude"
        case .claudeAPI: "Claude API"
        case .gemini: "Gemini"
        case .colab: "Colab"
        case .muse: "Muse"
        case .antigravity: "Antigravity"
        }
    }

    var accountOwner: Self { self == .colab ? .gemini : self }
    var sharedServices: [Self] { accountOwner == .gemini ? [.gemini, .colab] : [self] }
    var hasWebSignIn: Bool { self != .codex && self != .colab && self != .antigravity }
}

struct AiUsageWindow: Equatable, Sendable {
    let kind: Kind
    let model: String?
    let percent: Double?
    let resetsAt: Date?
    let minutes: Int

    enum Kind: Sendable {
        case session, weekly, window
    }

    init(model: String? = nil, percent: Double?, resetsAt: Date? = nil, minutes: Int) {
        self.kind = switch minutes {
        case 300: .session
        case 10_080: .weekly
        default: .window
        }
        self.model = model
        self.percent = percent
        self.resetsAt = resetsAt
        self.minutes = minutes
    }
}

struct AiUsageBalance: Equatable, Sendable {
    enum Kind: Sendable { case planCredit, purchasedCredit, codexCredits, computeUnits }
    enum Value: Equatable, Sendable {
        case amount(Decimal), units(Double), unlimited, unreadable
    }

    let kind: Kind
    let value: Value
    var label: String? = nil
    var expiresAt: Date? = nil
    var perHour: Double? = nil
}

struct AiUsageReading: Equatable, Sendable {
    var plan: String? = nil
    var windows: [AiUsageWindow] = []
    var balances: [AiUsageBalance] = []
    var observedAt: Date?
}

enum AiUsageFailure: Error, Equatable, Sendable {
    case peerMissing, peerFailed, noSnapshot, stale, noValues, codexLaunchFailed
    case network, changed, timeout, codexMissing, blocked, unavailable, noAccess, ambiguous
}

enum AiUsageResult: Equatable, Sendable {
    case success(AiUsageReading), stale(AiUsageReading, AiUsageFailure), signedOut, failure(AiUsageFailure)
}

struct AiUsageSnapshot: Equatable, Sendable {
    enum Status: Equatable, Sendable { case idle, ready, signedOut, failure(AiUsageFailure) }

    var status = Status.idle
    var reading: AiUsageReading?
    var fetchedAt: Date?
    var checkedAt: Date?
    var refreshing = false

    var stale: Bool {
        if case .failure = status { return reading != nil }
        return false
    }

    mutating func apply(_ result: AiUsageResult, at now: Date) {
        checkedAt = now
        refreshing = false
        switch result {
        case .success(let reading):
            status = .ready
            self.reading = reading
            fetchedAt = reading.observedAt ?? now
        case .stale(let reading, let reason):
            status = .failure(reason)
            let observed = reading.observedAt ?? now
            if fetchedAt.map({ $0 < observed }) ?? true {
                self.reading = reading
                fetchedAt = observed
            }
        case .signedOut:
            status = .signedOut
            reading = nil
            fetchedAt = nil
        case .failure(let error):
            status = .failure(error)
        }
    }
}

@MainActor
final class AiUsageStore: ObservableObject {
    typealias Reader = @MainActor (AiUsageService, Bool) async -> AiUsageResult
    static let shared = AiUsageStore(reader: readLive)

    private static func readLive(_ service: AiUsageService, force: Bool) async -> AiUsageResult {
        guard HoverPocketRuntimeEnvironment.shared.externalIntegrationsEnabled else {
            return .failure(.unavailable)
        }
        if service == .codex { return await AiUsageCodexReader.read() }
        if service == .antigravity {
            do { return try await AiUsageAntigravityReader().read(force: force) }
            catch { return .failure(.unavailable) }
        }
        return await AiUsageWebReader.shared.read(service)
    }

    @Published private(set) var snapshots: [AiUsageService: AiUsageSnapshot] = [:]
    private var accountChanges: [AiUsageService: Int] = [:]
    private var generations: [AiUsageService: UInt64] = [:]
    private var running: [AiUsageService: Task<Void, Never>] = [:]
    private var peerForcePending = false
    private var expiration: Task<Void, Never>?
    private let reader: Reader
    private let now: () -> Date

    convenience init(reader: @escaping Reader) {
        self.init(reader: reader, now: { Date() })
    }

    init(reader: @escaping Reader, now: @escaping () -> Date) {
        self.reader = reader
        self.now = now
    }

    func snapshot(_ service: AiUsageService) -> AiUsageSnapshot {
        var state = snapshots[service] ?? AiUsageSnapshot()
        if service == .antigravity, state.status == .ready, let observed = state.reading?.observedAt,
           now().timeIntervalSince(observed) > AiUsageAntigravityReader.freshFor {
            state.status = .failure(.stale)
        }
        return state
    }

    func isChangingAccount(_ service: AiUsageService) -> Bool {
        accountChanges[service.accountOwner, default: 0] > 0
    }

    func refresh(_ services: [AiUsageService], force: Bool = false) {
        schedule(services, force: force, startingWith: snapshots)
    }

    private func schedule(
        _ services: [AiUsageService], force: Bool, startingWith initial: [AiUsageService: AiUsageSnapshot], notify: Bool = false
    ) {
        var next = initial
        for service in services {
            guard accountChanges[service.accountOwner, default: 0] == 0 else { continue }
            if running[service] != nil {
                if service == .antigravity && force { peerForcePending = true }
                continue
            }
            var state = next[service] ?? AiUsageSnapshot()
            let reuse: TimeInterval = state.status == .signedOut ? 30 * 60 : 2 * 60
            let expired = service == .antigravity && state.status == .ready && snapshot(service).stale
            if !force, !expired, let checkedAt = state.checkedAt, now().timeIntervalSince(checkedAt) < reuse { continue }

            state.refreshing = true
            next[service] = state
            let generation = generations[service, default: 0]
            running[service] = Task { [weak self, reader] in
                guard !Task.isCancelled else { return }
                let result = await reader(service, force)
                guard !Task.isCancelled else { return }
                self?.finish(service, generation: generation, result: result, forced: force)
            }
        }
        if notify || next != snapshots { snapshots = next }
    }

    private func finish(_ service: AiUsageService, generation: UInt64, result: AiUsageResult, forced: Bool) {
        guard generations[service, default: 0] == generation,
              accountChanges[service.accountOwner, default: 0] == 0 else { return }
        running[service] = nil
        var state = snapshot(service)
        state.apply(result, at: now())
        snapshots[service] = state
        if service == .antigravity {
            let renew = peerForcePending && !forced
            peerForcePending = false
            expiration?.cancel()
            expiration = nil
            if renew {
                refresh([.antigravity], force: true)
                return
            }
            if state.status == .ready, let observed = state.reading?.observedAt {
                let deadline = observed.addingTimeInterval(AiUsageAntigravityReader.freshFor)
                expiration = Task { [weak self, now] in
                    while !Task.isCancelled, self != nil {
                        let remaining = deadline.timeIntervalSince(now())
                        if remaining < 0 {
                            self?.objectWillChange.send()
                            return
                        }
                        // The observation is still fresh at the exact deadline.
                        try? await Task.sleep(for: .seconds(max(0.01, remaining)))
                    }
                }
            }
        }
    }

    private func invalidated(_ service: AiUsageService) -> [AiUsageService: AiUsageSnapshot] {
        var next = snapshots
        for member in service.sharedServices {
            cancelRead(member)
            next[member] = nil
        }
        return next
    }

    private func cancelRead(_ service: AiUsageService) {
        generations[service, default: 0] &+= 1
        running.removeValue(forKey: service)?.cancel()
        if service == .antigravity {
            peerForcePending = false
            expiration?.cancel()
            expiration = nil
        }
    }

    func cancelAntigravityRefresh() {
        cancelRead(.antigravity)
        if var state = snapshots[.antigravity] {
            state.refreshing = false
            state.checkedAt = nil
            snapshots[.antigravity] = state
        }
    }

    func beginAccountChange(_ service: AiUsageService) {
        let owner = service.accountOwner
        let next = invalidated(owner)
        accountChanges[owner, default: 0] += 1
        snapshots = next
    }

    func endAccountChange(_ service: AiUsageService) {
        let owner = service.accountOwner
        let next = invalidated(owner)
        if let count = accountChanges[owner] {
            accountChanges[owner] = count > 1 ? count - 1 : nil
        }
        schedule(owner.sharedServices, force: true, startingWith: next, notify: true)
    }

    func signOut(_ service: AiUsageService, clear: @MainActor () async throws -> Void) async throws {
        guard service.hasWebSignIn else { throw AiUsageFailure.unavailable }
        beginAccountChange(service)
        defer { endAccountChange(service) }
        try await clear()
    }
}
