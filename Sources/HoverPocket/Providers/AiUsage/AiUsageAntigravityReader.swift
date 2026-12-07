import Foundation

struct AiUsageAntigravityReader {
    static let freshFor: TimeInterval = 5 * 60
    static let bodyLimit = 256 * 1024
    private let port: UInt16

    let protocolClass: URLProtocol.Type?
    let now: @Sendable () -> Date

    init(port: UInt16 = 17848, protocolClass: URLProtocol.Type? = nil, now: @escaping @Sendable () -> Date = { Date() }) {
        self.port = port
        self.protocolClass = protocolClass
        self.now = now
    }

    func read(force: Bool) async throws -> AiUsageResult {
        let (saved, answered) = try await send(refresh: false)
        guard answered, saved != .failure(.changed) else { return saved }
        if !force, case .success = saved { return saved }

        let (renewed, _) = try await send(refresh: true)
        if case .failure(let reason) = renewed {
            switch saved {
            case .success(let reading), .stale(let reading, _): return .stale(reading, reason)
            default: break
            }
        }
        return renewed
    }

    private func send(refresh: Bool) async throws -> (AiUsageResult, answered: Bool) {
        try Task.checkCancellation()
        let timeout: TimeInterval = refresh ? 40 : 5
        let host = "127.0.0.1:\(port)"
        let origin = "http://" + host
        let url = URL(string: origin + (refresh ? "/history/api/usage/refresh" : "/history/api/usage"))!
        var request = URLRequest(url: url, timeoutInterval: timeout)
        request.setValue("application/json", forHTTPHeaderField: "Accept")
        request.setValue(host, forHTTPHeaderField: "Host")
        if refresh {
            request.httpMethod = "POST"
            request.httpBody = Data()
            request.setValue(origin, forHTTPHeaderField: "Origin")
        }

        let config = URLSessionConfiguration.ephemeral
        config.connectionProxyDictionary = ["HTTPEnable": 0, "HTTPSEnable": 0, "SOCKSEnable": 0,
                                            "ProxyAutoConfigEnable": 0, "ProxyAutoDiscoveryEnable": 0]
        config.httpShouldSetCookies = false
        config.httpCookieStorage = nil
        config.urlCredentialStorage = nil
        config.urlCache = nil
        if let protocolClass { config.protocolClasses = [protocolClass] }
        let session = URLSession(configuration: config, delegate: NoRedirect(), delegateQueue: nil)
        // Bound the whole exchange, including a peer that keeps the body open.
        let deadline = ContinuousClock.now + .seconds(timeout)
        let timer = Task {
            try await Task.sleep(until: deadline, clock: .continuous)
            session.invalidateAndCancel()
        }
        defer {
            timer.cancel()
            session.invalidateAndCancel()
        }
        do {
            return try await withTaskCancellationHandler {
                let (bytes, response) = try await session.bytes(for: request)
                guard let http = response as? HTTPURLResponse else { return (.failure(.changed), false) }
                switch http.statusCode {
                case 200: break
                case 403, 404, 405: return (.failure(.changed), false)
                default: return (.failure(.unavailable), false)
                }
                guard response.expectedContentLength <= Self.bodyLimit else { return (.failure(.changed), true) }
                var data = Data()
                for try await byte in bytes {
                    guard data.count < Self.bodyLimit else { return (.failure(.changed), true) }
                    data.append(byte)
                }
                try Task.checkCancellation()
                return (AiUsageParsers.antigravity(data, now: now()), true)
            } onCancel: {
                session.invalidateAndCancel()
            }
        } catch {
            try Task.checkCancellation()
            if ContinuousClock.now >= deadline { return (.failure(.timeout), false) }
            let ns = error as NSError
            if ns.domain == NSURLErrorDomain {
                switch ns.code {
                case NSURLErrorTimedOut: return (.failure(.timeout), false)
                case NSURLErrorCannotConnectToHost:
                    let cause = ns.userInfo[NSUnderlyingErrorKey] as? NSError
                    let refused = cause?.domain == NSPOSIXErrorDomain && cause?.code == Int(ECONNREFUSED)
                    let streamRefused = [ns, cause].compactMap { $0 }.contains { error in
                        error.userInfo["_kCFStreamErrorDomainKey"] as? Int == 1 &&
                            error.userInfo["_kCFStreamErrorCodeKey"] as? Int == Int(ECONNREFUSED)
                    }
                    return (.failure(refused || streamRefused ? .peerMissing : .network), false)
                default: break
                }
            }
            return (.failure(.network), false)
        }
    }

    private final class NoRedirect: NSObject, URLSessionTaskDelegate {
        func urlSession(_ session: URLSession, task: URLSessionTask, willPerformHTTPRedirection response: HTTPURLResponse,
                        newRequest request: URLRequest, completionHandler: @escaping @Sendable (URLRequest?) -> Void) {
            completionHandler(nil)
        }
    }
}
