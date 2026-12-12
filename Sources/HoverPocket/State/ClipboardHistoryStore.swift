import AppKit
import CryptoKit
import Foundation

@MainActor
final class ClipboardHistoryStore: ObservableObject {
    static let shared = ClipboardHistoryStore()
    var autoImportEnabled: () -> Bool = { false }
    var capturesHistory = true
    private var preserveOriginal = false
    private var pendingRemovals = Set<URL>()

    @Published private(set) var textItems: [ClipboardTextHistoryItem] = []
    @Published private(set) var imageItems: [ClipboardImageHistoryItem] = []
    @Published private(set) var isMonitoring = false
    @Published private(set) var lastErrorMessage: String?

    var favoriteTextItems: [ClipboardTextHistoryItem] {
        textItems.filter(\.isFavorite)
    }

    var favoriteImageItems: [ClipboardImageHistoryItem] {
        imageItems.filter(\.isFavorite)
    }

    var nonFavoriteItemCount: Int {
        textItems.filter { !$0.isFavorite }.count + imageItems.filter { !$0.isFavorite }.count
    }

    private let maxTextItems = 30
    private let maxImageItems = 20
    private let pollInterval: TimeInterval = 0.75
    private let fileManager = FileManager.default
    private var timer: Timer?
    private var lastChangeCount = NSPasteboard.general.changeCount
    private var saveDebounceTask: Task<Void, Never>?
    private var pendingWriteTask: Task<Void, Never>?
    private let storageDirectory: URL
    private let legacyStorageDirectories: [URL]

    private static func applicationSupportBaseDirectory() -> URL {
        HoverPocketRuntimeEnvironment.shared.rootDirectory
    }

    private static func defaultStorageDirectory() -> URL {
        applicationSupportBaseDirectory()
            .appendingPathComponent("Clipboard", isDirectory: true)
    }

    private static func defaultLegacyStorageDirectories() -> [URL] {
        guard !HoverPocketRuntimeEnvironment.shared.isIsolatedVoiceE2E else {
            return []
        }
        let base = applicationSupportBaseDirectory().deletingLastPathComponent()
        return [
            base
                .appendingPathComponent("NotchPocket", isDirectory: true)
                .appendingPathComponent("Clipboard", isDirectory: true),
            base
                .appendingPathComponent("HoverMenuPreview", isDirectory: true)
                .appendingPathComponent("Clipboard", isDirectory: true)
        ]
    }

    private var metadataURL: URL {
        storageDirectory.appendingPathComponent("history.json", isDirectory: false)
    }

    private init() {
        self.storageDirectory = Self.defaultStorageDirectory()
        self.legacyStorageDirectories = Self.defaultLegacyStorageDirectories()
        migrateLegacyStorageIfNeeded()
        load()
    }

    init(storageDirectory: URL, legacyStorageDirectories: [URL] = []) {
        self.storageDirectory = storageDirectory
        self.legacyStorageDirectories = legacyStorageDirectories
        migrateLegacyStorageIfNeeded()
        load()
    }

    func startMonitoring() {
        guard !isMonitoring else { return }
        isMonitoring = true
        lastChangeCount = NSPasteboard.general.changeCount
        timer = Timer.scheduledTimer(withTimeInterval: pollInterval, repeats: true) { [weak self] _ in
            Task { @MainActor in
                self?.captureIfChanged()
            }
        }
    }

    func stopMonitoring() {
        timer?.invalidate()
        timer = nil
        isMonitoring = false
    }

    func copyText(_ item: ClipboardTextHistoryItem) {
        let pasteboard = NSPasteboard.general
        pasteboard.clearContents()
        pasteboard.setString(item.text, forType: .string)
        promoteTextItem(item)
    }

    func copyImage(_ item: ClipboardImageHistoryItem) {
        guard let url = fileURL(for: item), let image = NSImage(contentsOf: url) else { return }
        let pasteboard = NSPasteboard.general
        pasteboard.clearContents()
        pasteboard.writeObjects([image])
        promoteImageItem(item)
    }

    func clear() {
        let removedImages = imageItems.filter { !$0.isFavorite }
        textItems.removeAll { !$0.isFavorite }
        imageItems.removeAll { !$0.isFavorite }
        for item in removedImages {
            if let url = fileURL(for: item) { pendingRemovals.insert(url) }
        }
        save()
    }

    func toggleTextFavorite(_ item: ClipboardTextHistoryItem) {
        guard let index = textItems.firstIndex(where: { $0.id == item.id }) else { return }
        textItems[index] = textItems[index].withFavorite(!textItems[index].isFavorite)
        save()
    }

    func toggleImageFavorite(_ item: ClipboardImageHistoryItem) {
        guard let index = imageItems.firstIndex(where: { $0.id == item.id }) else { return }
        imageItems[index] = imageItems[index].withFavorite(!imageItems[index].isFavorite)
        save()
    }

    func deleteText(_ item: ClipboardTextHistoryItem) {
        textItems.removeAll { $0.id == item.id }
        save()
    }

    func deleteImage(_ item: ClipboardImageHistoryItem) {
        imageItems.removeAll { $0.id == item.id }
        if let url = fileURL(for: item) { pendingRemovals.insert(url) }
        save()
    }

    func fileURL(for item: ClipboardImageHistoryItem) -> URL? {
        guard item.fileName.lowercased() == "\(item.id.uuidString).png".lowercased(),
              (try? storageDirectory.resourceValues(forKeys: [.isSymbolicLinkKey]).isSymbolicLink) == false
        else { return nil }
        let file = item.fileURL(in: storageDirectory)
        guard let values = try? file.resourceValues(forKeys: [.isRegularFileKey, .isSymbolicLinkKey]),
              values.isRegularFile == true, values.isSymbolicLink == false else { return nil }
        return file
    }

    private func captureIfChanged() {
        let pasteboard = NSPasteboard.general
        guard pasteboard.changeCount != lastChangeCount else { return }
        lastChangeCount = pasteboard.changeCount
        captureCurrentPasteboardIfUseful(autoImport: true)
    }

    private func captureCurrentPasteboardIfUseful(autoImport: Bool = false) {
        let pasteboard = NSPasteboard.general

        if capturesHistory, let text = pasteboard.string(forType: .string),
           addTextIfUseful(text) {
            trimHistory()
            save()
        }

        if let imageData = pasteboard.data(forType: .png)
            ?? pasteboard.data(forType: .tiff)
            ?? NSImage(pasteboard: pasteboard)?.tiffRepresentation {
            captureImage(from: imageData, autoImport: autoImport && autoImportEnabled(), keepHistory: capturesHistory)
        }
    }

    private func addTextIfUseful(_ text: String) -> Bool {
        let trimmed = text.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !trimmed.isEmpty else { return false }

        let wasFavorite = textItems.first(where: { $0.text == text })?.isFavorite ?? false
        textItems.removeAll { $0.text == text }
        textItems.insert(
            ClipboardTextHistoryItem(id: UUID(), text: text, createdAt: Date(), isFavorite: wasFavorite),
            at: 0
        )
        return true
    }

    /// Converts and hashes clipboard image data off the main actor; PNG encode,
    /// SHA256 and file writes are too heavy for the 0.75s poll on the main thread.
    private func captureImage(from imageData: Data, autoImport: Bool, keepHistory: Bool) {
        let storageDirectory = self.storageDirectory
        Task.detached(priority: .utility) { [weak self] in
            guard let bitmap = NSBitmapImageRep(data: imageData),
                  let pngData = bitmap.representation(using: .png, properties: [:])
            else { return }
            if autoImport { await MainActor.run { [weak self] in if self?.autoImportEnabled() == true { AssetLibraryRuntime.shared.importClipboardImage(pngData, enabled: { [weak self] in self?.autoImportEnabled() == true }) } } }
            guard keepHistory else { return }
            let hash = Self.hashString(for: pngData)
            let reused = await MainActor.run { [weak self] in
                guard let self, self.capturesHistory else { return true }
                guard let item = self.imageItems.first(where: { $0.contentHash == hash }),
                      self.fileURL(for: item) != nil else { return false }
                if self.imageItems.first?.id != item.id { self.promoteImageItem(item) }
                return true
            }
            if reused { return }
            let id = UUID()
            let fileName = "\(id.uuidString).png"
            let fileURL = storageDirectory.appendingPathComponent(fileName, isDirectory: false)
            let width = Int(bitmap.size.width.rounded())
            let height = Int(bitmap.size.height.rounded())
            do {
                try FileManager.default.createDirectory(at: storageDirectory, withIntermediateDirectories: true)
                try pngData.write(to: fileURL, options: .atomic)
            } catch {
                await MainActor.run { [weak self] in
                    self?.lastErrorMessage = "Clipboard image could not be saved."
                }
                return
            }
            await MainActor.run { [weak self] in
                guard let self, self.capturesHistory else {
                    try? FileManager.default.removeItem(at: fileURL)
                    return
                }
                if let existing = self.imageItems.first(where: { $0.contentHash == hash }),
                   self.fileURL(for: existing) != nil {
                    try? self.fileManager.removeItem(at: fileURL)
                    self.promoteImageItem(existing)
                    return
                }
                let existingFavorite = self.imageItems.contains { $0.contentHash == hash && $0.isFavorite }
                self.imageItems.removeAll { $0.contentHash == hash }
                self.imageItems.insert(
                    ClipboardImageHistoryItem(
                        id: id,
                        fileName: fileName,
                        contentHash: hash,
                        width: width,
                        height: height,
                        createdAt: Date(),
                        isFavorite: existingFavorite
                    ),
                    at: 0
                )
                self.trimHistory()
                self.save()
            }
        }
    }

    private func promoteTextItem(_ item: ClipboardTextHistoryItem) {
        textItems.removeAll { $0.id == item.id || $0.text == item.text }
        textItems.insert(item, at: 0)
        save()
    }

    private func promoteImageItem(_ item: ClipboardImageHistoryItem) {
        imageItems.removeAll { $0.id == item.id || $0.contentHash == item.contentHash }
        imageItems.insert(item, at: 0)
        save()
    }

    private func trimHistory() {
        let retainedTextIDs = Set(textItems.filter { !$0.isFavorite }.prefix(maxTextItems).map(\.id))
        textItems = textItems.filter { $0.isFavorite || retainedTextIDs.contains($0.id) }

        let retainedImageIDs = Set(imageItems.filter { !$0.isFavorite }.prefix(maxImageItems).map(\.id))
        let removedImages = imageItems.filter { !$0.isFavorite && !retainedImageIDs.contains($0.id) }
        imageItems = imageItems.filter { $0.isFavorite || retainedImageIDs.contains($0.id) }
        for item in removedImages {
            if let url = fileURL(for: item) { pendingRemovals.insert(url) }
        }
    }

    private func load() {
        guard fileManager.fileExists(atPath: metadataURL.path) else { return }
        guard let data = try? Data(contentsOf: metadataURL),
              let metadata = try? JSONDecoder().decode(ClipboardHistoryMetadata.self, from: data)
        else {
            preserveOriginal = true
            lastErrorMessage = "Clipboard history could not be loaded. The original file has been kept."
            return
        }
        textItems = metadata.textItems
        imageItems = metadata.imageItems.filter { fileURL(for: $0) != nil }
        if imageItems.count != metadata.imageItems.count { preserveOriginal = true }
        trimHistory()
    }

    /// Debounces rapid successive saves, then encodes and writes off the main actor.
    /// Writes are chained so an older snapshot can never overwrite a newer one.
    private func save() {
        saveDebounceTask?.cancel()
        saveDebounceTask = Task { [weak self] in
            try? await Task.sleep(nanoseconds: 300_000_000)
            guard !Task.isCancelled else { return }
            self?.writeMetadataNow()
        }
    }

    private func writeMetadataNow() {
        let metadata = ClipboardHistoryMetadata(textItems: textItems, imageItems: imageItems)
        let metadataURL = self.metadataURL
        let storageDirectory = self.storageDirectory
        let previousWrite = pendingWriteTask
        let removals = pendingRemovals
        pendingRemovals.removeAll()
        pendingWriteTask = Task.detached(priority: .utility) { [weak self] in
            await previousWrite?.value
            do {
                try FileManager.default.createDirectory(at: storageDirectory, withIntermediateDirectories: true)
                let encoder = JSONEncoder()
                encoder.outputFormatting = [.prettyPrinted, .sortedKeys]
                let data = try encoder.encode(metadata)
                if await MainActor.run(body: { [weak self] in self?.preserveOriginal == true }) {
                    let backup = metadataURL.appendingPathExtension(UUID().uuidString + ".recovery")
                    try FileManager.default.copyItem(at: metadataURL, to: backup)
                    await MainActor.run { [weak self] in self?.preserveOriginal = false }
                }
                try data.write(to: metadataURL, options: .atomic)
                for url in removals where !metadata.imageItems.contains(where: { $0.fileName == url.lastPathComponent }) {
                    try? FileManager.default.removeItem(at: url)
                }
                await MainActor.run { [weak self] in
                    self?.lastErrorMessage = nil
                }
            } catch {
                await MainActor.run { [weak self] in
                    self?.pendingRemovals.formUnion(removals)
                    self?.lastErrorMessage = "Clipboard history could not be saved."
                }
            }
        }
    }

    private func migrateLegacyStorageIfNeeded() {
        guard !fileManager.fileExists(atPath: metadataURL.path) else { return }
        guard let legacyStorageDirectory = legacyStorageDirectories.first(where: { directory in
            let legacyMetadataURL = directory.appendingPathComponent("history.json", isDirectory: false)
            return fileManager.fileExists(atPath: legacyMetadataURL.path)
        }) else {
            return
        }

        do {
            try fileManager.createDirectory(
                at: storageDirectory.deletingLastPathComponent(),
                withIntermediateDirectories: true
            )
            if fileManager.fileExists(atPath: storageDirectory.path) {
                let legacyItems = try fileManager.contentsOfDirectory(
                    at: legacyStorageDirectory,
                    includingPropertiesForKeys: nil
                )
                for legacyItem in legacyItems {
                    let destination = storageDirectory.appendingPathComponent(
                        legacyItem.lastPathComponent,
                        isDirectory: false
                    )
                    guard !fileManager.fileExists(atPath: destination.path) else { continue }
                    try fileManager.copyItem(at: legacyItem, to: destination)
                }
            } else {
                try fileManager.copyItem(at: legacyStorageDirectory, to: storageDirectory)
            }
        } catch {
            lastErrorMessage = "Legacy clipboard history could not be migrated."
        }
    }

    private nonisolated static func hashString(for data: Data) -> String {
        SHA256.hash(data: data).map { String(format: "%02x", $0) }.joined()
    }
}
