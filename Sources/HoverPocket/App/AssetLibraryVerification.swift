import AppKit
import AVFoundation
import PDFKit
import WebKit
import SwiftUI

@MainActor
enum AssetLibraryVerification {
    static func run() async throws {
        let args = CommandLine.arguments
        func option(_ name: String) -> String? { args.firstIndex(of: name).flatMap { $0 + 1 < args.count ? args[$0 + 1] : nil } }
        guard let evidencePath = option("--asset-evidence"), let sourcePath = option("--asset-source-root") else { throw LibraryError.message("検証専用の --asset-evidence と --asset-source-root が必要です。") }
        let evidence = URL(fileURLWithPath: evidencePath).resolvingSymlinksInPath(), source = URL(fileURLWithPath: sourcePath)
        try FileManager.default.createDirectory(at: evidence, withIntermediateDirectories: true)
        let contract = source.appendingPathComponent("shared/asset-library")
        var checks: [String] = []
        func check(_ passed: Bool, _ name: String) throws {
            guard passed else { throw LibraryError.message("FAIL " + name) }; checks.append(name); FileHandle.standardOutput.write(Data(("PASS " + name + "\n").utf8))
        }
        let store = try AssetLibraryStore(root: evidence.appendingPathComponent("library"), contractRoot: contract)
        try await store.start()
        if args.contains("--verify-asset-reopen") {
            let page = try await store.query(LibraryQuery())
            try check(page.total >= 3, "new process reads persisted assets")
            for asset in page.items { _ = try await store.path(asset, verifyHash: true) }
            try check(true, "new process original hashes")
        } else if args.contains("--verify-asset-ui") {
            AssetLibraryRuntime.shared.verificationStore = store
            let pane = AssetPaneModel()
            let view = AssetVerificationSurface(pane: pane)
            let host = NSHostingView(rootView: view)
            let window = NSWindow(contentRect: NSRect(x: 80, y: 80, width: 1000, height: 700), styleMask: [.titled, .resizable, .closable], backing: .buffered, defer: false)
            window.title = "HoverPocket 素材検証"; window.contentView = host; window.backgroundColor = .black
            window.makeKeyAndOrderFront(nil); NSApp.activate(ignoringOtherApps: true)
            let deadline = Date().addingTimeInterval(20)
            while pane.web == nil || pane.web?.isLoading == true {
                guard Date() < deadline else { throw LibraryError.message("WebView load timeout") }
                try await Task.sleep(for: .milliseconds(100))
            }
            guard let web = pane.web else { throw LibraryError.message("WebView missing") }
            try await Task.sleep(for: .seconds(1))
            let toolbar = try await web.evaluateJavaScript("(()=>{const t=document.querySelector('.assets-toolbar'),s=document.querySelector('.assets-search-field'),first=t.querySelector('button').getBoundingClientRect();return getComputedStyle(t).flexWrap==='nowrap'&&s.getBoundingClientRect().width<=201&&Array.from(t.querySelectorAll('button,input,select')).filter(e=>e.getBoundingClientRect().width>0).every(e=>Math.abs(e.getBoundingClientRect().y+e.getBoundingClientRect().height/2-first.y-first.height/2)<4);})()")
            try check(toolbar as? Bool == true, "compact library toolbar stays on one row")
            _ = try await web.evaluateJavaScript("document.querySelector('.assets-root').style.width='480px'")
            try await Task.sleep(for: .milliseconds(100))
            let narrowToolbar = try await web.evaluateJavaScript("(()=>{const t=document.querySelector('.assets-toolbar');return t.scrollWidth<=t.clientWidth&&t.clientHeight<70&&!!t.querySelector('.assets-filter-toggle')&&['add','screenshot','recording'].every(a=>t.querySelector('[data-action='+a+']').getBoundingClientRect().width>0);})()")
            try check(narrowToolbar as? Bool == true, "primary controls fit the compact library toolbar without scrolling")
            _ = try await web.evaluateJavaScript("document.querySelector('.assets-root').style.width=''")
            let startup = try await web.callAsyncJavaScript("return {url:location.href,config:window.assetConfiguration||null,pane:!!window.assetPane,errors:window.assetErrors||[]};", arguments: [:], in: nil, contentWorld: .page)
            try JSONSerialization.data(withJSONObject: startup ?? [:], options: [.prettyPrinted]).write(to: evidence.appendingPathComponent("web-startup.json"))
            let result = try await web.callAsyncJavaScript("return await window.verifyAssetSelection();", arguments: [:], in: nil, contentWorld: .page) as? [String: Any]
            try JSONSerialization.data(withJSONObject: result ?? [:], options: [.prettyPrinted, .sortedKeys]).write(to: evidence.appendingPathComponent("web-interactions.json"))
            try check(result?["ok"] as? Bool == true, "Windows interaction suite in WKWebView: \(String(describing: result?["error"]))")
            if let names = result?["checks"] as? [String] { checks += names }
            if ProcessInfo.processInfo.environment["HOVERPOCKET_LIBRARY_MEDIA_FIXTURES"] != nil {
                let page = try await store.query(LibraryQuery())
                guard let text = page.items.first(where: { $0.name == "fixture.txt" }) else { throw LibraryError.message("text fixture missing") }
                let literal = try await web.callAsyncJavaScript("await window.assetPane.showAsset(id); const text=document.querySelector('.assets-document-text');return !!text && text.textContent.includes('Library fixture') && !text.querySelector('script') && !window.fixtureExecuted && text.scrollWidth <= text.clientWidth+1;", arguments: ["id": text.id], in: nil, contentWorld: .page)
                try check(literal as? Bool == true, "actual document UI: safe literal text without horizontal overflow")
                for asset in page.items.filter({ ["audio", "video"].contains(AssetPreviewFormats.kind($0.extension)) }) {
                    let played = try await web.callAsyncJavaScript("""
                    await window.assetPane.showAsset(id);
                    const deadline=Date.now()+20000;
                    let player;
                    while(Date.now()<deadline) {
                      player=document.querySelector('.assets-media video,.assets-media audio');
                      if(player?.readyState>=1 && player.duration>0)break;
                      await new Promise(r=>setTimeout(r,50));
                    }
                    if(!player || !(player.duration>0))throw Error('media metadata unavailable');
                    const sought=new Promise((resolve,reject)=>{player.onseeked=resolve;setTimeout(()=>reject(Error('media seek timeout')),10000);});
                    player.currentTime=player.duration/2;await sought;return true;
                    """, arguments: ["id": asset.id], in: nil, contentWorld: .page)
                    try check(played as? Bool == true, "actual WebKit media decode and seek: \(asset.extension)")
                }
                _ = try await web.evaluateJavaScript("document.querySelector('[data-action=endPreview]').click()")
            }
            pane.organizer = false
            _ = try await web.evaluateJavaScript("document.querySelector('[data-action=captureMenu]').click()")
            try await Task.sleep(for: .milliseconds(150))
            try check(AssetLibraryRuntime.shared.textInput, "capture dialog keeps hover panel open")
            _ = try await web.evaluateJavaScript("document.querySelector('dialog[open]').close()")
            try await Task.sleep(for: .milliseconds(150))
            try check(!AssetLibraryRuntime.shared.textInput, "closing capture dialog releases hover panel hold")
            pane.organizer = true
            _ = try await web.evaluateJavaScript("window.assetEvent('assets.changed')")
            try await Task.sleep(for: .seconds(1))
            let nativeText = try await web.evaluateJavaScript("document.body.innerText") as? String ?? ""
            try Data(nativeText.utf8).write(to: evidence.appendingPathComponent("native-ui.txt"))
            try await AssetMediaVerification.snapshot(window: window, to: evidence.appendingPathComponent("library-ui.png"))
            let cards = try await web.evaluateJavaScript("document.querySelectorAll('.assets-card').length") as? Int ?? 0
            try check(cards > 0, "native bridge renders persisted assets: " + nativeText)
            let imageID = try await store.query(LibraryQuery()).items.first { $0.name == "検証画像.png" }?.id
            if let imageID {
                _ = try await web.callAsyncJavaScript("await window.assetPane.showAsset(id); return true;", arguments: ["id": imageID], in: nil, contentWorld: .page)
                try await Task.sleep(for: .seconds(1))
                let preview = try await web.evaluateJavaScript("document.querySelector('.assets-root').classList.contains('has-preview')") as? Bool
                try check(preview == true, "native image preview")
                let edit = Task { (try await pane.request("assets.editImage", ["id": imageID]) as? [String: Any])?["ok"] as? Bool == true }
                let editorDeadline = Date().addingTimeInterval(5)
                while pane.editor == nil {
                    guard Date() < editorDeadline else { throw LibraryError.message("editor timeout") }
                    try await Task.sleep(for: .milliseconds(20))
                }
                let session = pane.editor!, actualSave = session.onSave
                session.annotations = [AssetAnnotation(tool: .arrow, points: [CGPoint(x: 50, y: 50), CGPoint(x: 200, y: 200)], color: .white, width: 8)]
                try await AssetMediaVerification.snapshot(window: window, to: evidence.appendingPathComponent("image-editor.png"))
                session.onSave = { _, _ in throw LibraryError.message("verification save failure") }
                session.save(); session.save()
                try await Task.sleep(for: .milliseconds(100))
                try check(!session.saving && !session.error.isEmpty && session.annotations.count == 1 && pane.editor != nil, "editor failed save retains annotations and permits retry")
                session.onSave = actualSave; session.save(); session.save()
                let saved = try await edit.value
                try check(saved && pane.editor == nil, "editor saves once and returns to preview")
                _ = try await store.path(store.get(imageID)!, verifyHash: true)
                try check(true, "editor preserves original image hash")
                pane.invalidatePreview()
                try await Task.sleep(for: .milliseconds(200))
                try check(try await web.evaluateJavaScript("document.querySelector('.assets-root').classList.contains('has-preview')") as? Bool == false, "preview close invalidates UI")
            }
            let page = try await store.query(LibraryQuery())
            for asset in page.items where asset.name == "検証.pdf" || asset.name == "検証動画.mp4" {
                _ = try await web.callAsyncJavaScript("await window.assetPane.showAsset(id);", arguments: ["id": asset.id], in: nil, contentWorld: .page)
                try await Task.sleep(for: .milliseconds(600))
                if asset.kind == "pdf" {
                    let pdf = try await web.callAsyncJavaScript("const input=document.querySelector('.assets-preview-bottom input');input.value=2;input.dispatchEvent(new Event('change'));await new Promise(r=>setTimeout(r,300));return {page:document.querySelector('.assets-preview-bottom input').value,decoded:document.querySelector('.assets-media img').naturalWidth};", arguments: [:], in: nil, contentWorld: .page) as? [String: Any]
                    try check(pdf?["page"] as? String == "2" && (pdf?["decoded"] as? Int ?? 0) > 0, "native PDF page switching")
                } else {
                    let video = try await web.callAsyncJavaScript("const v=document.querySelector('video');v.muted=true;await v.play();await new Promise(r=>setTimeout(r,200));v.pause();v.currentTime=2;await new Promise(r=>setTimeout(r,300));window.testVideo=v;return {time:v.currentTime,duration:v.duration,ready:v.readyState};", arguments: [:], in: nil, contentWorld: .page) as? [String: Any]
                    try check(abs((video?["time"] as? Double ?? 0) - 2) < 0.3 && (video?["ready"] as? Int ?? 0) >= 2, "native MP4 playback and seeking")
                    _ = try await web.evaluateJavaScript("document.querySelector('[data-action=fullscreen]').click()")
                    try await Task.sleep(for: .seconds(1))
                    try check(pane.organizerIsFullscreen && window.frame == window.screen?.frame, "native fullscreen entered")
                    _ = try await web.evaluateJavaScript("document.querySelector('[data-action=fullscreen]').click()")
                    try await Task.sleep(for: .seconds(1))
                    let preserved = try await web.evaluateJavaScript("testVideo===document.querySelector('video') && Math.abs(testVideo.currentTime-2)<0.3") as? Bool == true
                    try check(!pane.organizerIsFullscreen && window.frame.width == 1000 && preserved, "fullscreen exit preserves player and seek time")
                    pane.invalidatePreview()
                    try await Task.sleep(for: .milliseconds(90))
                    try check(try await web.evaluateJavaScript("testVideo.paused && !testVideo.hasAttribute('src')") as? Bool == true, "preview close releases player source within 100ms")
                }
                pane.invalidatePreview(); try await Task.sleep(for: .milliseconds(100))
            }
            if args.contains("--keep-asset-ui") {
                try Data("ready".utf8).write(to: evidence.appendingPathComponent("ui-ready"))
                while window.isVisible { try await Task.sleep(for: .seconds(1)) }
            }
            window.orderOut(nil)
            if !args.contains("--keep-asset-ui") {
                let controller = HoverWindowController(settingsDefaults: EphemeralAppSettingsDefaults(), providerRegistry: ProviderRegistry(providers: [TimerProvider(), AssetsProvider()]))
                try await controller.runAssetPanelVerification(evidence: evidence)
                try check(true, "20 animated notch preview and fullscreen cycles")
            }
        } else {
            let format = try LibraryFormat(contractRoot: contract)
            try check(format.normalize("ＡＢＣ Straße Σςσ İ I") == "abc strasse σσσ i̇ i", "Unicode NFKC and shared full case folding")
            let inputs = evidence.appendingPathComponent("inputs"); try FileManager.default.createDirectory(at: inputs, withIntermediateDirectories: true)
            let file = inputs.appendingPathComponent("ＡＢＣ_猫.txt")
            try Data("Original user data\n".utf8).write(to: file)
            let originalHash = try AssetLibraryStore.hash(file)
            let folder = try await store.category(type: "folder", name: "資料")
            let child = try await store.category(type: "folder", name: "子", parent: folder)
            let tag = try await store.category(type: "tag", name: "Ｈａｌｆ幅")
            let saved = try await store.importFile(file, folder: child)
            guard let id = saved.assetId, let asset = try await store.get(id) else { throw LibraryError.message("import missing") }
            try check(saved.status == "saved", "import committed")
            try check(try AssetLibraryStore.hash(file) == originalHash, "source unchanged")
            let managed = try await store.path(asset, verifyHash: true)
            let permissions = try FileManager.default.attributesOfItem(atPath: managed.path)[.posixPermissions] as? NSNumber
            try check(permissions?.intValue == 0o444, "managed original read only")
            try check(try await store.importFile(file).status == "duplicate", "hash deduplication")
            try await store.update(ids: [id], operation: "classify", value: tag)
            try await store.update(ids: [id], operation: "rename", value: "新しい名前")
            let renamed = try await store.get(id)!
            try check(renamed.id == id && renamed.extension == "txt" && renamed.name == "新しい名前.txt" && renamed.sha256 == originalHash, "rename preserves ID extension original")
            try await store.update(ids: [id], operation: "trash")
            try check(try await store.query(LibraryQuery()).total == 0, "trash hidden")
            try check(try await store.importFile(file).status == "restoreAvailable", "duplicate in trash offers restore")
            try await store.undoLast()
            try check(try await store.query(LibraryQuery()).total == 1, "undo restores selection metadata")
            let destination = try await store.category(type: "folder", name: "Move destination", parent: nil)
            let token = try await store.organize(ids: [id], destination: "folder", folderId: destination, sourceFolderId: child)
            let moved = try await store.get(id)!
            try check(moved.folderIds.contains(destination) && !moved.folderIds.contains(child) && moved.tagIds.contains(tag), "drag move replaces only source folder and preserves tags")
            try check(moved.sha256 == originalHash && (try AssetLibraryStore.hash(managed)) == originalHash, "organize preserves original bytes")
            try await store.undoOrganize(token: token)
            try check(try await store.get(id)!.folderIds.contains(child), "organize undo restores original folder")
            _ = try await store.organize(ids: [id], destination: "folder", folderId: destination, sourceFolderId: nil)
            try check(try await store.get(id)!.folderIds.count == 2, "drag from all assets adds membership")
            try await store.update(ids: [id], operation: "trash")
            let restoreToken = try await store.organize(ids: [id], destination: "folder", folderId: child, sourceFolderId: nil)
            let restoredByDrop = try await store.get(id)!
            try check(!restoredByDrop.trashed && restoredByDrop.folderIds.count == 2, "trash to folder restores and preserves other memberships")
            try await store.undoOrganize(token: restoreToken)
            try check(try await store.get(id)!.trashed == true, "undo returns restored asset to trash")
            _ = try await store.organize(ids: [id], destination: "unfiled", folderId: nil, sourceFolderId: nil)
            let unfiledByDrop = try await store.get(id)!
            try check(unfiledByDrop.folderIds.isEmpty && unfiledByDrop.tagIds.contains(tag), "unfiled removes folders but retains tags")
            do { _ = try await store.organize(ids: [id, "missing-asset"], destination: "trash", folderId: nil, sourceFolderId: nil); throw LibraryError.message("partial organize accepted") }
            catch { let afterFailure = try await store.get(id)!; try check(error.localizedDescription != "partial organize accepted" && !afterFailure.trashed, "missing ID rejects entire batch") }
            _ = try await store.organize(ids: [id], destination: "folder", folderId: child, sourceFolderId: nil)
            do { try await store.undoOrganize(token: restoreToken); throw LibraryError.message("stale organize undo accepted") }
            catch { try check(error.localizedDescription != "stale organize undo accepted", "old undo token cannot undo a later operation") }
            try await store.update(ids: [id], operation: "favorite")
            var query = LibraryQuery(); query.text = "half"
            try check(try await store.query(query).total == 1, "tag normalized search")
            query.text = ""; query.version = 2; query.extension = "txt"; query.sortBy = "name"; query.descending = false
            try await store.saveSearch(name: "名前順", query: query)
            try check(try await store.query(query).total == 1, "search v2 extension sort")
            query.version = 1
            do { _ = try await store.query(query); throw LibraryError.message("accepted invalid v1") }
            catch { try check(error.localizedDescription != "accepted invalid v1", "v1 refuses v2 search semantics") }
            do { try await store.changeCategory(id: folder, operation: "move", name: nil, parent: child); throw LibraryError.message("accepted cycle") }
            catch { try check(error.localizedDescription != "accepted cycle", "category cycle rejected") }
            let outbox = store.root.appendingPathComponent("outbox")
            let countBefore = try FileManager.default.contentsOfDirectory(atPath: outbox.path).count
            let prepared = try await store.prepareDragCopy(id)
            try check(try FileManager.default.contentsOfDirectory(atPath: outbox.path).count == countBefore, "internal drag preparation creates no external copy")
            let lazyCopy = try prepared.materialize()
            try check(try AssetLibraryStore.hash(lazyCopy) == originalHash, "external drag lazily writes a verified working copy")
            let board = NSPasteboard.withUniqueName(); defer { board.releaseGlobally() }
            board.writeObjects([file as NSURL])
            var received: [URL] = []
            try check(AssetIncomingDrop.receive(board) { urls, _ in received = urls } && received == [file], "native file drop preserves source URLs")
            AssetLibraryRuntime.shared.internalDrag = true
            try check(!AssetIncomingDrop.accepts(board), "external overlay ignores internal library drags")
            AssetLibraryRuntime.shared.internalDrag = false
            board.clearContents(); board.setString("ordinary text", forType: .string)
            try check(!AssetIncomingDrop.accepts(board), "ordinary text drag does not open import overlay")
            let copy = try await store.copyOut(id)
            try Data("External editor changes".utf8).write(to: copy)
            try check(try AssetLibraryStore.hash(managed) == originalHash, "external working copy cannot alter original")
            let symlink = inputs.appendingPathComponent("link.txt")
            try FileManager.default.createSymbolicLink(at: symlink, withDestinationURL: file)
            do { _ = try await store.importFile(symlink); throw LibraryError.message("accepted link") }
            catch { try check(error.localizedDescription != "accepted link", "symlink import rejected") }
            let image = try fixtureImage()
            let png = inputs.appendingPathComponent("検証画像.png"); try AssetMedia.png(image).write(to: png)
            let imageImport = try await store.importFile(png)
            let pdfURL = inputs.appendingPathComponent("検証.pdf")
            let pdf = PDFDocument(); pdf.insert(PDFPage(image: NSImage(cgImage: image, size: CGSize(width: 640, height: 360)))!, at: 0)
            pdf.insert(PDFPage(image: NSImage(cgImage: image, size: CGSize(width: 360, height: 640)))!, at: 1)
            guard pdf.write(to: pdfURL) else { throw LibraryError.message("PDF fixture write failed") }
            let pdfImport = try await store.importFile(pdfURL)
            let videoURL = inputs.appendingPathComponent("検証動画.mp4")
            try await AssetMediaVerification.movie(at: videoURL, image: image)
            let videoImport = try await store.importFile(videoURL)
            for item in [imageImport, pdfImport, videoImport] {
                let asset = try await store.get(item.assetId!)!, url = try await store.path(asset, verifyHash: true)
                let frame = await AssetMedia.frame(asset, url: url)
                try check(frame.error == nil && frame.width > 0 && frame.dataUrl != nil, "native \(asset.kind) decode")
            }
            if let fixtureRoot = ProcessInfo.processInfo.environment["HOVERPOCKET_LIBRARY_MEDIA_FIXTURES"] {
                for file in try FileManager.default.contentsOfDirectory(at: URL(fileURLWithPath: fixtureRoot), includingPropertiesForKeys: nil).sorted(by: { $0.lastPathComponent < $1.lastPathComponent }) {
                    let imported = try await store.importFile(file)
                    guard let asset = try await store.get(imported.assetId!) else { throw LibraryError.message("fixture import failed") }
                    let url = try await store.readPath(asset), kind = AssetPreviewFormats.kind(asset.extension)
                    if ["text", "document", "image", "pdf", "video"].contains(kind) {
                        let frame = await AssetMedia.frame(asset, url: url, root: store.root)
                        try check(frame.error == nil && (frame.dataUrl != nil || frame.textContent != nil), "file preview: \(asset.extension) \(frame.error ?? "")")
                        if ["text", "document"].contains(kind) { try check(frame.textContent?.contains("Library fixture") == true, "document content: \(asset.extension)") }
                        let thumbnail = await AssetMedia.frame(asset, url: url, thumbnail: true, root: store.root)
                        try check(thumbnail.dataUrl != nil || thumbnail.textContent != nil, "file thumbnail: \(asset.extension)")
                    }
                    if ["audio", "video"].contains(kind) {
                        let compatible = try await AssetCompatibleMedia.shared.convert(url, hash: asset.sha256, mode: kind, root: store.root)
                        let playable = AVURLAsset(url: compatible)
                        try check(try await playable.load(.isPlayable), "compatible playback: \(asset.extension)")
                    }
                    try check(try AssetLibraryStore.hash(url) == asset.sha256, "preview preserves original: \(asset.extension)")
                }
                AssetLibraryRuntime.shared.verificationStore = store
                let runtime = AssetLibraryRuntime.shared
                let clipboardImage = try AssetMedia.png(try fixtureImage()) + Data([1, 2, 3])
                let before = try await store.query(LibraryQuery()).total
                runtime.importClipboardImage(clipboardImage, enabled: { false })
                try await Task.sleep(for: .milliseconds(200))
                try check(try await store.query(LibraryQuery()).total == before, "clipboard default off")
                runtime.importClipboardImage(clipboardImage, enabled: { true })
                let deadline = Date().addingTimeInterval(5)
                while try await store.query(LibraryQuery()).total == before, Date() < deadline { try await Task.sleep(for: .milliseconds(30)) }
                try check(try await store.query(LibraryQuery()).total == before + 1, "clipboard enabled imports independent image")
                runtime.importClipboardImage(clipboardImage, enabled: { true }); try await Task.sleep(for: .milliseconds(300))
                try check(try await store.query(LibraryQuery()).total == before + 1, "clipboard duplicate ignored")
                runtime.importClipboardImage(clipboardImage + Data([4]), enabled: { false }); try await Task.sleep(for: .milliseconds(200))
                try check(try await store.query(LibraryQuery()).total == before + 1, "clipboard disabled preserves saved image")
            }
            let editor = AssetEditorSession(image: image)
            editor.annotations = [AssetAnnotation(tool: .rectangle, points: [CGPoint(x: 20, y: 20), CGPoint(x: 220, y: 150)], color: .red, width: 8),
                AssetAnnotation(tool: .text, points: [CGPoint(x: 40, y: 50)], color: .white, width: 4, text: "Mac検証")]
            let rendered = try editor.render()
            try rendered.write(to: evidence.appendingPathComponent("annotated.png"))
            let decoded = try AssetMedia.image(evidence.appendingPathComponent("annotated.png"))
            try check(decoded.width == image.width && decoded.height == image.height && rendered != AssetMedia.png(image), "annotation render keeps dimensions and adds pixels")
            let backup = evidence.appendingPathComponent("mac-backup")
            let exported = try await store.export(to: backup)
            let restored = try AssetLibraryStore(root: evidence.appendingPathComponent("restored"), contractRoot: contract)
            try await restored.start(); try await restored.restore(from: backup)
            try check(try await restored.query(LibraryQuery()).total == exported.assets.count, "Mac backup roundtrip")
            let fixture = try AssetLibraryStore(root: evidence.appendingPathComponent("windows-fixture"), contractRoot: contract)
            try await fixture.start(); try await fixture.restore(from: contract.appendingPathComponent("fixtures/v1"))
            var trash = LibraryQuery(); trash.view = "trash"
            let fixturePage = try await fixture.query(trash)
            try check(fixturePage.total == 1 && fixturePage.items[0].favorite && fixturePage.items[0].internetOrigin && fixturePage.searches.count == 2, "Windows fixture schema1 metadata and searches v1 v2")
            _ = try await fixture.export(to: evidence.appendingPathComponent("windows-roundtrip"))
            try check(true, "Windows fixture exported by Mac")
            let capture = try await AssetMediaVerification.capture(to: evidence)
            try JSONSerialization.data(withJSONObject: capture, options: [.prettyPrinted, .sortedKeys]).write(to: evidence.appendingPathComponent("capture-result.json"))
            print("capture_verification=\(capture["status"] ?? "unknown")")
            checks += try await AssetStorageVerification.run(at: evidence, contract: contract)
            // Unknown versions must fail before schema execution, without silently downgrading.
            let future = evidence.appendingPathComponent("future")
            try FileManager.default.createDirectory(at: future, withIntermediateDirectories: true)
            let db = try LibraryDatabase(future.appendingPathComponent("library.sqlite")); try db.script("PRAGMA user_version=99")
            do { _ = try AssetLibraryStore(root: future, contractRoot: contract); throw LibraryError.message("accepted future") }
            catch { try check(error.localizedDescription != "accepted future", "future DB writer refused") }
        }
        try JSONSerialization.data(withJSONObject: ["passed": checks, "count": checks.count], options: [.prettyPrinted, .sortedKeys]).write(to: evidence.appendingPathComponent(args.contains("--verify-asset-ui") ? "ui-result.json" : args.contains("--verify-asset-reopen") ? "reopen-result.json" : "core-result.json"))
        print("asset_verification=ok checks=\(checks.count)")
    }
    static func fixtureImage() throws -> CGImage {
        guard let context = CGContext(data: nil, width: 640, height: 360, bitsPerComponent: 8, bytesPerRow: 0, space: CGColorSpaceCreateDeviceRGB(), bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue) else { throw LibraryError.message("image context") }
        context.setFillColor(NSColor.systemBlue.cgColor); context.fill(CGRect(x: 0, y: 0, width: 640, height: 360))
        context.setFillColor(NSColor.systemYellow.cgColor); context.fill(CGRect(x: 0, y: 180, width: 320, height: 180))
        context.setFillColor(NSColor.systemGreen.cgColor); context.fill(CGRect(x: 320, y: 0, width: 320, height: 180))
        return context.makeImage()!
    }
}

private struct AssetVerificationSurface: View {
    @ObservedObject var pane: AssetPaneModel
    var body: some View {
        ZStack {
            AssetWebView(pane: pane, language: .japanese, organizer: true)
            if let editor = pane.editor { AssetAnnotationEditor(session: editor) }
        }
    }
}
