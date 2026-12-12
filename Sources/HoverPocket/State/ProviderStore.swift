import AVFoundation
import AppKit
import Combine
import Foundation

@MainActor
final class ProviderStore: ObservableObject {
    let registry: ProviderRegistry
    @Published var selectedPluginID: PluginID?
    @Published private(set) var states: [PluginID: ProviderState]
    @Published private(set) var isPanelOnSecondaryDisplay = false
    @Published private(set) var mirrorAvailability: MirrorAvailabilitySnapshot

    private let settings: AppSettings
    private var settingsCancellables = Set<AnyCancellable>()
    private var generatedSurfaceCancellable: AnyCancellable?
    private var refreshTask: Task<Void, Never>?
    private var temporaryPreviousID: PluginID?

    init(registry: ProviderRegistry = .empty, settings: AppSettings = AppSettings()) {
        self.registry = registry
        self.settings = settings
        self.selectedPluginID = nil
        self.states = Dictionary(
            uniqueKeysWithValues: registry.manifests.map { ($0.id, ProviderState.idle) }
        )
        self.mirrorAvailability = MirrorCameraAvailability.currentSnapshot()
        observeSettings()
        observeGeneratedSurfaces()
        observeMirrorAvailability()
        syncSelectionWithSettings()
        syncProviderSideEffects()
    }

    var visibleManifests: [PluginManifest] {
        let eligibleManifests = availableManifests.filter { manifest in
            manifest.defaultEnabled
        }
        let manifests = settings.visibleManifests(eligibleManifests)
        return manifests.filter { manifest in
            guard manifest.id == MirrorProvider.pluginID else { return true }
            if isPanelOnSecondaryDisplay, !settings.showMirrorOnSecondaryDisplays {
                return false
            }
            return !mirrorAvailability.shouldHideProvider
        }
    }

    var selectedProvider: (any PocketProvider)? {
        guard let selectedPluginID,
              visibleManifests.contains(where: { $0.id == selectedPluginID })
        else {
            return provider(for: visibleManifests.first?.id)
        }
        return provider(for: selectedPluginID)
    }

    var availableManifests: [PluginManifest] {
        availableProviders.map(\.manifest)
    }

    private var availableProviders: [any PocketProvider] {
        let generated = AINativeRuntime.shared.generatedSurfaceRegistry?.routes.map {
            GeneratedPocketAppProvider(appID: $0.appID, surfaceID: $0.surfaceID, title: $0.title)
        } ?? []
        let preview: [any PocketProvider] = AINativeRuntime.shared.pocketAppGenerationController?.previewModel == nil ? [] : [PocketDraftProvider()]
        return registry.providers + generated + preview
    }

    private func provider(for id: PluginID?) -> (any PocketProvider)? {
        guard let id else { return availableProviders.first }
        return availableProviders.first { $0.manifest.id == id }
    }

    func select(_ id: PluginID) {
        guard selectedPluginID != id else { return }
        guard visibleManifests.contains(where: { $0.id == id }) else { return }
        if let editor = AssetLibraryRuntime.shared.editing, !editor.cancel() { return }
        temporaryPreviousID = nil
        selectedPluginID = id
        settings.recordProviderSelection(id)
        refreshSelected(reason: .userRequested)
    }

    func selectTemporaryAssets() {
        guard visibleManifests.contains(where: { $0.id == AssetsProvider.pluginID }) else { return }
        if selectedPluginID != AssetsProvider.pluginID { temporaryPreviousID = selectedPluginID }
        selectedPluginID = AssetsProvider.pluginID
    }

    func restoreTemporarySelection() {
        if let previous = temporaryPreviousID { selectedPluginID = previous; temporaryPreviousID = nil }
    }

    func prepareForPanelOpen(isSecondaryDisplay: Bool = false) {
        if isPanelOnSecondaryDisplay != isSecondaryDisplay {
            isPanelOnSecondaryDisplay = isSecondaryDisplay
        }
        refreshMirrorAvailability()

        guard let id = providerSelectionForCurrentPanel() else {
            selectedPluginID = nil
            return
        }
        if selectedPluginID != id {
            selectedPluginID = id
        }
    }

    func prepareForPanelClose() {
        restoreTemporarySelection()
        guard isPanelOnSecondaryDisplay else { return }
        isPanelOnSecondaryDisplay = false
        settingsDidChange()
    }

    func moveProvider(_ id: PluginID, by offset: Int) {
        settings.moveProvider(
            id,
            by: offset,
            manifests: availableManifests,
            preservingProviderIDs: AINativeRuntime.shared.managedGeneratedProviderIDs
        )
    }

    func moveProvider(_ id: PluginID, to targetID: PluginID) {
        settings.moveProvider(
            id,
            to: targetID,
            manifests: availableManifests,
            preservingProviderIDs: AINativeRuntime.shared.managedGeneratedProviderIDs
        )
    }

    func setProvider(_ id: PluginID, isVisible: Bool) {
        settings.setProvider(
            id,
            isVisible: isVisible,
            manifests: availableManifests,
            preservingProviderIDs: AINativeRuntime.shared.managedGeneratedProviderIDs
        )
    }

    func canMoveProvider(_ id: PluginID, by offset: Int) -> Bool {
        let orderedIDs = visibleManifests.map(\.id)
        guard let index = orderedIDs.firstIndex(of: id) else { return false }
        let destination = index + offset
        return destination >= 0 && destination < orderedIDs.count
    }

    func state(for id: PluginID) -> ProviderState {
        states[id] ?? .idle
    }

    func snapshot(for id: PluginID) -> ProviderSnapshot? {
        states[id]?.snapshot
    }

    func refreshSelected(reason: RefreshReason) {
        guard let provider = selectedProvider else { return }
        guard shouldRefresh(provider: provider, reason: reason) else { return }

        refreshTask?.cancel()

        let id = provider.manifest.id
        let previous = states[id]?.snapshot
        states[id] = ProviderState(phase: .loading, snapshot: previous)

        refreshTask = Task { [weak self, provider] in
            do {
                let snapshot = try await provider.refresh(context: .empty, reason: reason)
                await MainActor.run {
                    guard let self, !Task.isCancelled else { return }
                    self.states[id] = ProviderState(phase: .ready, snapshot: snapshot)
                }
            } catch is CancellationError {
                return
            } catch {
                await MainActor.run {
                    guard let self, !Task.isCancelled else { return }
                    self.states[id] = ProviderState(
                        phase: .failed(error.localizedDescription),
                        snapshot: previous
                    )
                }
            }
        }
    }

    private func observeSettings() {
        settings.$providerOrderRawValues
            .dropFirst()
            .sink { [weak self] _ in
                self?.scheduleSettingsDidChange()
            }
            .store(in: &settingsCancellables)

        settings.$hiddenProviderRawValues
            .dropFirst()
            .sink { [weak self] _ in
                self?.scheduleSettingsDidChange()
            }
            .store(in: &settingsCancellables)

        settings.$showMirrorOnSecondaryDisplays
            .dropFirst()
            .sink { [weak self] _ in
                self?.scheduleSettingsDidChange()
            }
            .store(in: &settingsCancellables)

        settings.$libraryAutoImportClipboardImages
            .dropFirst().removeDuplicates()
            .sink { [weak self] _ in self?.scheduleSettingsDidChange() }
            .store(in: &settingsCancellables)

        settings.$aiNativeEnabled
            .dropFirst()
            .removeDuplicates()
            .sink { [weak self] _ in
                self?.scheduleSettingsDidChange()
            }
            .store(in: &settingsCancellables)
    }

    private func observeGeneratedSurfaces() {
        AINativeRuntime.shared.$generatedSurfaceRegistry
            .sink { [weak self] registry in
                self?.generatedSurfaceCancellable = registry?.$revision
                    .dropFirst()
                    .sink { [weak self] _ in self?.scheduleSettingsDidChange() }
                self?.scheduleSettingsDidChange()
            }
            .store(in: &settingsCancellables)
    }

    private func observeMirrorAvailability() {
        let publishers: [AnyPublisher<Void, Never>] = [
            NotificationCenter.default.publisher(for: AVCaptureDevice.wasConnectedNotification)
                .map { _ in () }
                .eraseToAnyPublisher(),
            NotificationCenter.default.publisher(for: AVCaptureDevice.wasDisconnectedNotification)
                .map { _ in () }
                .eraseToAnyPublisher(),
            NotificationCenter.default.publisher(for: NSApplication.didChangeScreenParametersNotification)
                .map { _ in () }
                .eraseToAnyPublisher(),
            NSWorkspace.shared.notificationCenter.publisher(for: NSWorkspace.didWakeNotification)
                .map { _ in () }
                .eraseToAnyPublisher()
        ]

        Publishers.MergeMany(publishers)
            .debounce(for: .milliseconds(150), scheduler: DispatchQueue.main)
            .sink { [weak self] in
                self?.refreshMirrorAvailability()
            }
            .store(in: &settingsCancellables)
    }

    private func scheduleSettingsDidChange() {
        DispatchQueue.main.async { [weak self] in
            self?.settingsDidChange()
        }
    }

    private func settingsDidChange() {
        let availableIDs = Set(availableManifests.map(\.id))
        states = states.filter { availableIDs.contains($0.key) }
        for id in availableIDs where states[id] == nil {
            states[id] = .idle
        }
        syncSelectionWithSettings()
        syncProviderSideEffects()
        objectWillChange.send()
    }

    private func refreshMirrorAvailability() {
        let snapshot = MirrorCameraAvailability.currentSnapshot()
        guard mirrorAvailability != snapshot else { return }
        mirrorAvailability = snapshot
        syncSelectionWithSettings()
        syncProviderSideEffects()
    }

    private func syncSelectionWithSettings() {
        let visibleIDs = Set(visibleManifests.map(\.id))
        if let selectedPluginID, visibleIDs.contains(selectedPluginID) {
            return
        }
        selectedPluginID = providerSelectionForCurrentPanel()
    }

    private func syncProviderSideEffects() {
        let clipboardVisible = visibleManifests.contains { $0.id == ClipboardProvider.pluginID }
        ClipboardHistoryStore.shared.capturesHistory = clipboardVisible
        ClipboardHistoryStore.shared.autoImportEnabled = { [weak self] in self?.settings.libraryAutoImportClipboardImages == true }
        if clipboardVisible || settings.libraryAutoImportClipboardImages {
            ClipboardHistoryStore.shared.startMonitoring()
        } else {
            ClipboardHistoryStore.shared.stopMonitoring()
        }
    }

    private func providerSelectionForCurrentPanel() -> PluginID? {
        let visible = visibleManifests
        let visibleIDs = Set(visible.map(\.id.rawValue))
        if settings.rememberLastSelectedProvider,
           let lastSelectedProviderRawValue = settings.lastSelectedProviderRawValue,
           visibleIDs.contains(lastSelectedProviderRawValue) {
            return PluginID(rawValue: lastSelectedProviderRawValue)
        }
        if let preferredProviderRawValue = settings.preferredProviderRawValue,
           visibleIDs.contains(preferredProviderRawValue) {
            return PluginID(rawValue: preferredProviderRawValue)
        }
        return visible.first?.id
    }

    private func shouldRefresh(provider: any PocketProvider, reason: RefreshReason) -> Bool {
        switch reason {
        case .appLaunch:
            return provider.manifest.refreshPolicy != .manual
        case .panelOpened:
            return provider.manifest.refreshPolicy == .onPanelOpen
        case .timer:
            if case .interval = provider.manifest.refreshPolicy {
                return true
            }
            return false
        case .userRequested:
            return true
        case .dependencyChanged:
            return provider.manifest.refreshPolicy != .manual
        }
    }

    deinit {
        refreshTask?.cancel()
    }
}
