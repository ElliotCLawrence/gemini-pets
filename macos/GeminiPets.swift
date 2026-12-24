import Cocoa
import ImageIO
import Foundation
import QuartzCore

// MARK: - Models

struct PetAnimDef: Codable {
    var row: Int
    var frames: Int
    var frameMs: Int
}

struct PetManifest: Codable {
    var id: String
    var name: String
    var tagline: String?
    var spritesheet: String?
    var frameWidth: Int?
    var frameHeight: Int?
    var defaultScale: Double?
    var idleQuips: [String]?
    var animations: [String: PetAnimDef]
}

struct PetLiveState: Codable {
    var state: String
    var detail: String?
    var tool: String?
    var conversationId: String?
    var updatedAt: String?
}

struct PetCommand: Codable {
    var id: String?
    var action: String
    var petId: String?
    var state: String?
    var message: String?
}

struct UserSettings: Codable {
    var activePetId: String = "cletus"
    var left: Double?
    var top: Double?
    var isMiniMode: Bool = false
    var isTucked: Bool = false
    var tuckedSide: String = "right"
    var roamEnabled: Bool = true
    var scale: Double = 3.5

    static func load(from url: URL) -> UserSettings {
        guard let data = try? Data(contentsOf: url),
              let decoded = try? JSONDecoder().decode(UserSettings.self, from: data) else {
            return UserSettings()
        }
        return decoded
    }

    func save(to url: URL) {
        let encoder = JSONEncoder()
        encoder.outputFormatting = [.prettyPrinted, .sortedKeys]
        guard let data = try? encoder.encode(self) else { return }
        writeAtomic(data: data, to: url)
    }
}

// MARK: - Paths & Atomic IO

enum AppPaths {
    static let baseDir: URL = resolveBaseDir()
    static let petsDir: URL = baseDir.appendingPathComponent("pets", isDirectory: true)
    static let stateDir: URL = baseDir.appendingPathComponent("state", isDirectory: true)
    static let settingsFile: URL = stateDir.appendingPathComponent("settings.json")
    static let petStateFile: URL = stateDir.appendingPathComponent("pet_state.json")
    static let petCommandFile: URL = stateDir.appendingPathComponent("pet_command.json")
    static let pidFile: URL = stateDir.appendingPathComponent("geminipets-mac.pid")

    private static func resolveBaseDir() -> URL {
        let fm = FileManager.default
        if let env = ProcessInfo.processInfo.environment["GEMINI_PETS_DIR"], !env.isEmpty {
            return URL(fileURLWithPath: env, isDirectory: true)
        }

        // Walk upward from executable / bundle location
        var dir = URL(fileURLWithPath: CommandLine.arguments[0]).resolvingSymlinksInPath().deletingLastPathComponent()
        for _ in 0..<8 {
            if fm.fileExists(atPath: dir.appendingPathComponent("start-mac.sh").path) ||
               fm.fileExists(atPath: dir.appendingPathComponent("pets").path) {
                return dir
            }
            let parent = dir.deletingLastPathComponent()
            if parent.path == dir.path { break }
            dir = parent
        }

        // Fallback to pointer file
        let pointer = fm.homeDirectoryForCurrentUser.appendingPathComponent(".gemini/gemini-pets-path.txt")
        if let raw = try? String(contentsOf: pointer, encoding: .utf8) {
            let trimmed = raw.trimmingCharacters(in: .whitespacesAndNewlines)
            if !trimmed.isEmpty, fm.fileExists(atPath: trimmed) {
                return URL(fileURLWithPath: trimmed, isDirectory: true)
            }
        }

        return fm.homeDirectoryForCurrentUser.appendingPathComponent("git/gemini-pets", isDirectory: true)
    }

    static func ensureDirectories() {
        let fm = FileManager.default
        try? fm.createDirectory(at: petsDir, withIntermediateDirectories: true)
        try? fm.createDirectory(at: stateDir, withIntermediateDirectories: true)
    }

    static func writeRepoPointer() {
        let fm = FileManager.default
        let geminiDir = fm.homeDirectoryForCurrentUser.appendingPathComponent(".gemini", isDirectory: true)
        try? fm.createDirectory(at: geminiDir, withIntermediateDirectories: true)
        let pointer = geminiDir.appendingPathComponent("gemini-pets-path.txt")
        if let data = baseDir.path.data(using: .utf8) {
            writeAtomic(data: data, to: pointer)
        }
    }
}

func writeAtomic(data: Data, to url: URL) {
    let fm = FileManager.default
    let dir = url.deletingLastPathComponent()
    try? fm.createDirectory(at: dir, withIntermediateDirectories: true)
    let tmp = dir.appendingPathComponent("\(url.lastPathComponent).\(UUID().uuidString).tmp")
    do {
        try data.write(to: tmp, options: .atomic)
        if fm.fileExists(atPath: url.path) {
            _ = try fm.replaceItemAt(url, withItemAt: tmp)
        } else {
            try fm.moveItem(at: tmp, to: url)
        }
    } catch {
        try? fm.removeItem(at: tmp)
    }
}

func writeCommand(_ cmd: PetCommand) {
    guard let data = try? JSONEncoder().encode(cmd) else { return }
    writeAtomic(data: data, to: AppPaths.petCommandFile)
}

// MARK: - Pet Bundle Loader

final class LoadedPet {
    let manifest: PetManifest
    let folder: URL
    let animations: [String: [CGImage]]

    init(manifest: PetManifest, folder: URL, animations: [String: [CGImage]]) {
        self.manifest = manifest
        self.folder = folder
        self.animations = animations
    }

    func frames(for state: String) -> [CGImage] {
        let key = state.lowercased()
        if let arr = animations[key], !arr.isEmpty { return arr }
        if let idle = animations["idle"], !idle.isEmpty { return idle }
        return animations.values.first ?? []
    }

    func frameInterval(for state: String) -> TimeInterval {
        let key = state.lowercased()
        if let def = manifest.animations[key], def.frameMs >= 40 {
            return Double(def.frameMs) / 1000.0
        }
        if let idle = manifest.animations["idle"], idle.frameMs >= 40 {
            return Double(idle.frameMs) / 1000.0
        }
        return 0.22
    }
}

enum PetBundleLoader {
    static func discoverPets() -> [PetManifest] {
        let fm = FileManager.default
        guard let entries = try? fm.contentsOfDirectory(at: AppPaths.petsDir, includingPropertiesForKeys: nil) else {
            return []
        }
        var results: [PetManifest] = []
        for url in entries {
            let manifestURL = url.appendingPathComponent("pet.json")
            guard fm.fileExists(atPath: manifestURL.path),
                  let data = try? Data(contentsOf: manifestURL),
                  let manifest = try? JSONDecoder().decode(PetManifest.self, from: data) else {
                continue
            }
            let spriteName = manifest.spritesheet ?? "spritesheet.png"
            let spriteURL = url.appendingPathComponent(spriteName)
            if fm.fileExists(atPath: spriteURL.path) {
                results.append(manifest)
            }
        }
        results.sort { a, b in
            if a.id.lowercased() == "cletus" { return true }
            if b.id.lowercased() == "cletus" { return false }
            return a.name.localizedCaseInsensitiveCompare(b.name) == .orderedAscending
        }
        return results
    }

    static func loadPet(id: String) -> LoadedPet? {
        let fm = FileManager.default
        guard let entries = try? fm.contentsOfDirectory(at: AppPaths.petsDir, includingPropertiesForKeys: nil) else {
            return nil
        }

        var foundFolder: URL?
        var foundManifest: PetManifest?
        for url in entries {
            let manifestURL = url.appendingPathComponent("pet.json")
            guard fm.fileExists(atPath: manifestURL.path),
                  let data = try? Data(contentsOf: manifestURL),
                  let manifest = try? JSONDecoder().decode(PetManifest.self, from: data) else {
                continue
            }
            if manifest.id.caseInsensitiveCompare(id) == .orderedSame ||
               url.lastPathComponent.caseInsensitiveCompare(id) == .orderedSame {
                foundFolder = url
                foundManifest = manifest
                break
            }
        }

        guard let folder = foundFolder, let manifest = foundManifest else { return nil }
        let spriteURL = folder.appendingPathComponent(manifest.spritesheet ?? "spritesheet.png")
        guard let source = CGImageSourceCreateWithURL(spriteURL as CFURL, nil),
              let sheet = CGImageSourceCreateImageAtIndex(source, 0, nil) else {
            return nil
        }

        let fw = max(1, manifest.frameWidth ?? 32)
        let fh = max(1, manifest.frameHeight ?? 32)
        let maxCols = max(1, sheet.width / fw)
        let maxRows = max(1, sheet.height / fh)

        var anims: [String: [CGImage]] = [:]
        for (name, def) in manifest.animations {
            let row = max(0, def.row)
            guard row < maxRows else { continue }
            let count = max(1, min(def.frames > 0 ? def.frames : maxCols, maxCols))
            var frames: [CGImage] = []
            for col in 0..<count {
                let rect = CGRect(x: col * fw, y: row * fh, width: fw, height: fh)
                if let cropped = sheet.cropping(to: rect) {
                    frames.append(cropped)
                }
            }
            if !frames.isEmpty {
                anims[name.lowercased()] = frames
            }
        }

        return anims.isEmpty ? nil : LoadedPet(manifest: manifest, folder: folder, animations: anims)
    }
}

// MARK: - App Launcher (macOS)

enum AppLauncher {
    private static let geminiURL = "https://gemini.google.com"

    static func focusOrLaunchAntigravity() -> String {
        let running = NSWorkspace.shared.runningApplications.first { app in
            let name = app.localizedName ?? ""
            let bid = app.bundleIdentifier ?? ""
            return name.localizedCaseInsensitiveContains("antigravity") ||
                   bid.localizedCaseInsensitiveContains("antigravity")
        }
        if let app = running {
            app.activate(options: [.activateIgnoringOtherApps])
            return "Focused Antigravity! *snort*"
        }

        let openProc = Process()
        openProc.executableURL = URL(fileURLWithPath: "/usr/bin/open")
        openProc.arguments = ["-a", "Antigravity"]
        do {
            try openProc.run()
            openProc.waitUntilExit()
            if openProc.terminationStatus == 0 {
                return "Launching Antigravity..."
            }
        } catch {
        }

        if let uri = URL(string: "antigravity://") {
            NSWorkspace.shared.open(uri)
        }
        return "Opening Antigravity URI..."
    }

    static func openGemini(standaloneAppWindow: Bool) -> String {
        if standaloneAppWindow {
            // 1. Prefer running native Gemini desktop app (excluding Gemini Pets itself)
            let running = NSWorkspace.shared.runningApplications.first { app in
                let name = (app.localizedName ?? "").trimmingCharacters(in: .whitespacesAndNewlines)
                return name.caseInsensitiveCompare("Gemini") == .orderedSame
            }
            if let app = running {
                app.activate(options: [.activateIgnoringOtherApps])
                return "Focused Gemini Desktop! ✦"
            }

            // 2. Launch native Gemini.app if installed
            let fm = FileManager.default
            let nativeApps = [
                "/Applications/Gemini.app",
                fm.homeDirectoryForCurrentUser.appendingPathComponent("Applications/Gemini.app").path
            ]
            for appPath in nativeApps where fm.fileExists(atPath: appPath) {
                let p = Process()
                p.executableURL = URL(fileURLWithPath: "/usr/bin/open")
                p.arguments = ["-a", appPath]
                if (try? p.run()) != nil {
                    return "Opening Gemini Desktop! ✦"
                }
            }

            // 3. Fallback: Chrome/Brave/Edge standalone web app window
            let browsers = [
                "/Applications/Google Chrome.app",
                "/Applications/Brave Browser.app",
                "/Applications/Microsoft Edge.app"
            ]
            for browser in browsers where fm.fileExists(atPath: browser) {
                let p = Process()
                p.executableURL = URL(fileURLWithPath: "/usr/bin/open")
                p.arguments = ["-na", browser, "--args", "--app=\(geminiURL)"]
                if (try? p.run()) != nil {
                    return "Opening Gemini App! ✦"
                }
            }
        }

        if let url = URL(string: geminiURL) {
            NSWorkspace.shared.open(url)
        }
        return "Opening Gemini in browser! ✦"
    }

    static func copyPromptAndFocusAntigravity(_ prompt: String) -> String {
        let trimmed = prompt.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !trimmed.isEmpty else { return focusOrLaunchAntigravity() }
        let pb = NSPasteboard.general
        pb.clearContents()
        pb.setString(trimmed, forType: .string)
        _ = focusOrLaunchAntigravity()
        return "Copied prompt & focused Antigravity! Press ⌘V"
    }

    static func launchQuickPromptInAgyCLI(_ prompt: String) -> String {
        let trimmed = prompt.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !trimmed.isEmpty else { return "Type a prompt first! *sniff*" }
        let pb = NSPasteboard.general
        pb.clearContents()
        pb.setString(trimmed, forType: .string)

        let escaped = trimmed.replacingOccurrences(of: "\\", with: "\\\\")
                             .replacingOccurrences(of: "\"", with: "\\\"")
        let script = "tell application \"Terminal\" to do script \"agy -i \\\"\(escaped)\\\"\""
        let p = Process()
        p.executableURL = URL(fileURLWithPath: "/usr/bin/osascript")
        p.arguments = ["-e", script, "-e", "tell application \"Terminal\" to activate"]
        if (try? p.run()) != nil {
            return "Sent prompt to agy CLI! *snort*"
        }
        return "Copied prompt to clipboard!"
    }
}

// MARK: - Launch at Login (LaunchAgent)

enum LoginAgent {
    private static let label = "com.geminipets.overlay"
    private static var plistURL: URL {
        FileManager.default.homeDirectoryForCurrentUser
            .appendingPathComponent("Library/LaunchAgents/\(label).plist")
    }

    static var isEnabled: Bool {
        FileManager.default.fileExists(atPath: plistURL.path)
    }

    static func toggle() -> String {
        let fm = FileManager.default
        if isEnabled {
            try? fm.removeItem(at: plistURL)
            return "Removed from Login Items"
        }

        let launcher = AppPaths.baseDir.appendingPathComponent("start-mac.sh").path
        let plist = """
        <?xml version="1.0" encoding="UTF-8"?>
        <!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
        <plist version="1.0">
        <dict>
          <key>Label</key><string>\(label)</string>
          <key>ProgramArguments</key>
          <array>
            <string>/bin/bash</string>
            <string>\(launcher)</string>
          </array>
          <key>RunAtLoad</key><true/>
        </dict>
        </plist>
        """
        try? fm.createDirectory(at: plistURL.deletingLastPathComponent(), withIntermediateDirectories: true)
        if let data = plist.data(using: .utf8) {
            writeAtomic(data: data, to: plistURL)
            return "Added to Login Items! ✦"
        }
        return "Failed to write LaunchAgent"
    }
}

// MARK: - Custom Views & Panel

final class PetPanel: NSPanel {
    override var canBecomeKey: Bool { true }
    override var canBecomeMain: Bool { false }
}

final class PassthroughView: NSView {
    weak var petHitBox: NSView?
    weak var miniPillView: NSView?
    weak var quickPromptView: NSView?

    override func hitTest(_ point: NSPoint) -> NSView? {
        let local = convert(point, from: superview)
        if let q = quickPromptView, !q.isHidden, q.frame.contains(local) {
            return q.hitTest(local)
        }
        if let m = miniPillView, !m.isHidden, m.frame.contains(local) {
            return m.hitTest(local)
        }
        if let p = petHitBox, !p.isHidden, p.frame.contains(local) {
            return p
        }
        return nil
    }
}

final class InteractivePetView: NSView {
    var onMouseDown: ((NSEvent) -> Void)?
    var onMouseDragged: ((NSEvent) -> Void)?
    var onMouseUp: ((NSEvent) -> Void)?
    var onRightMouseUp: ((NSEvent) -> Void)?
    var onMouseEntered: (() -> Void)?
    var onMouseExited: (() -> Void)?

    private var tracking: NSTrackingArea?

    override func updateTrackingAreas() {
        super.updateTrackingAreas()
        if let t = tracking { removeTrackingArea(t) }
        tracking = NSTrackingArea(
            rect: bounds,
            options: [.mouseEnteredAndExited, .activeAlways, .inVisibleRect],
            owner: self,
            userInfo: nil
        )
        addTrackingArea(tracking!)
    }

    override func acceptsFirstMouse(for event: NSEvent?) -> Bool { true }
    override func mouseDown(with event: NSEvent) { onMouseDown?(event) }
    override func mouseDragged(with event: NSEvent) { onMouseDragged?(event) }
    override func mouseUp(with event: NSEvent) { onMouseUp?(event) }
    override func rightMouseUp(with event: NSEvent) { onRightMouseUp?(event) }
    override func mouseEntered(with event: NSEvent) { onMouseEntered?() }
    override func mouseExited(with event: NSEvent) { onMouseExited?() }
}

final class DraggablePillView: NSView {
    var onDragBegin: ((NSEvent) -> Void)?
    var onDragMove: ((NSEvent) -> Void)?
    var onDragEnd: ((NSEvent) -> Void)?
    var onRightClick: ((NSEvent) -> Void)?

    override func acceptsFirstMouse(for event: NSEvent?) -> Bool { true }
    override func mouseDown(with event: NSEvent) { onDragBegin?(event) }
    override func mouseDragged(with event: NSEvent) { onDragMove?(event) }
    override func mouseUp(with event: NSEvent) { onDragEnd?(event) }
    override func rightMouseUp(with event: NSEvent) { onRightClick?(event) }
}

// MARK: - App Delegate

final class AppDelegate: NSObject, NSApplicationDelegate {
    private let panelW: CGFloat = 310
    private let panelH: CGFloat = 290

    private var panel: PetPanel!
    private var rootView: PassthroughView!
    private var petHitBox: InteractivePetView!
    private var spriteLayer: CALayer!
    private var shadowView: NSView!
    private var badgeView: NSView!
    private var badgeDot: NSView!
    private var bubbleView: NSView!
    private var bubbleDot: NSView!
    private var bubbleLabel: NSTextField!

    private var miniPillView: DraggablePillView!
    private var miniDot: NSView!
    private var miniLabel: NSTextField!

    private var quickPromptView: NSView!
    private var quickPromptField: NSTextField!

    private var statusItem: NSStatusItem!
    private var settings = UserSettings.load(from: AppPaths.settingsFile)
    private var activePet: LoadedPet?

    private var logicalState = "idle"
    private var visualState = "idle"
    private var frameIndex = 0
    private var facingX: CGFloat = 1.0

    private var animTimer: Timer?
    private var watchTimer: Timer?
    private var clickTimer: Timer?
    private var bubbleHideTimer: Timer?
    private var readySettleTimer: Timer?
    private var roamScheduleTimer: Timer?
    private var roamTickTimer: Timer?

    private var lastStateMod: Date = .distantPast
    private var lastCmdMod: Date = .distantPast
    private var lastCmdId = ""
    private var activeWorkStart: Date?

    private var isDragging = false
    private var isHovering = false
    private var isTuckedPeeked = false
    private var dragStartMouse: NSPoint = .zero
    private var grabOffset: NSPoint = .zero
    private var savedUntuckedX: CGFloat = 0
    private var lastManualDrop: Date = .distantPast
    private var roamTargetX: CGFloat = 0
    private var roamStepX: CGFloat = 0

    func applicationDidFinishLaunching(_ notification: Notification) {
        AppPaths.ensureDirectories()
        AppPaths.writeRepoPointer()
        writePid()
        seedInitialCommand()

        buildUI()
        buildStatusBar()
        loadActivePet(id: settings.activePetId)
        restorePosition()
        applyModeVisuals()

        panel.orderFrontRegardless()
        startTimers()
        showBubble("Hi! I'm \(activePet?.manifest.name ?? "Cletus")! *snort* 🫧", duration: 5.0)
    }

    func applicationWillTerminate(_ notification: Notification) {
        settings.save(to: AppPaths.settingsFile)
        try? FileManager.default.removeItem(at: AppPaths.pidFile)
    }

    private func writePid() {
        let pidStr = "\(ProcessInfo.processInfo.processIdentifier)"
        if let data = pidStr.data(using: .utf8) {
            writeAtomic(data: data, to: AppPaths.pidFile)
        }
    }

    private func buildUI() {
        let rect = NSRect(x: 100, y: 100, width: panelW, height: panelH)
        panel = PetPanel(
            contentRect: rect,
            styleMask: [.borderless, .nonactivatingPanel],
            backing: .buffered,
            defer: false
        )
        panel.isOpaque = false
        panel.backgroundColor = .clear
        panel.hasShadow = false
        panel.level = .floating
        panel.collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary, .ignoresCycle]
        panel.ignoresMouseEvents = false

        rootView = PassthroughView(frame: NSRect(x: 0, y: 0, width: panelW, height: panelH))
        panel.contentView = rootView

        // Pet HitBox (112x112 centered at bottom)
        let spriteSize: CGFloat = 112
        petHitBox = InteractivePetView(frame: NSRect(x: (panelW - spriteSize) / 2, y: 8, width: spriteSize, height: spriteSize))
        petHitBox.wantsLayer = true
        rootView.addSubview(petHitBox)
        rootView.petHitBox = petHitBox

        shadowView = NSView(frame: NSRect(x: 18, y: 2, width: spriteSize - 36, height: 10))
        shadowView.wantsLayer = true
        shadowView.layer?.backgroundColor = NSColor(white: 0, alpha: 0.25).cgColor
        shadowView.layer?.cornerRadius = 5
        petHitBox.addSubview(shadowView)

        spriteLayer = CALayer()
        spriteLayer.frame = CGRect(x: 0, y: 0, width: spriteSize, height: spriteSize)
        spriteLayer.anchorPoint = CGPoint(x: 0.5, y: 0.5)
        spriteLayer.position = CGPoint(x: spriteSize / 2, y: spriteSize / 2)
        spriteLayer.magnificationFilter = .nearest
        spriteLayer.minificationFilter = .nearest
        spriteLayer.contentsGravity = .resizeAspect
        petHitBox.layer?.addSublayer(spriteLayer)

        badgeView = NSView(frame: NSRect(x: spriteSize - 18, y: spriteSize - 22, width: 12, height: 12))
        badgeView.wantsLayer = true
        badgeView.layer?.backgroundColor = NSColor(calibratedRed: 0.09, green: 0.1, blue: 0.14, alpha: 0.94).cgColor
        badgeView.layer?.cornerRadius = 6
        badgeView.layer?.borderWidth = 1
        badgeView.layer?.borderColor = color(hex: "#6EA8FE").cgColor
        badgeDot = NSView(frame: NSRect(x: 3, y: 3, width: 6, height: 6))
        badgeDot.wantsLayer = true
        badgeDot.layer?.cornerRadius = 3
        badgeDot.layer?.backgroundColor = color(hex: "#7EE8FA").cgColor
        badgeView.addSubview(badgeDot)
        petHitBox.addSubview(badgeView)

        // Speech Bubble
        bubbleView = NSView(frame: NSRect(x: 25, y: 128, width: panelW - 50, height: 34))
        bubbleView.wantsLayer = true
        bubbleView.layer?.backgroundColor = NSColor(calibratedRed: 0.086, green: 0.098, blue: 0.133, alpha: 0.93).cgColor
        bubbleView.layer?.cornerRadius = 11
        bubbleView.layer?.borderWidth = 1
        bubbleView.layer?.borderColor = color(hex: "#6EA8FE").withAlphaComponent(0.38).cgColor
        bubbleView.isHidden = true

        bubbleDot = NSView(frame: NSRect(x: 10, y: 13, width: 8, height: 8))
        bubbleDot.wantsLayer = true
        bubbleDot.layer?.cornerRadius = 4
        bubbleDot.layer?.backgroundColor = color(hex: "#7EE8FA").cgColor
        bubbleView.addSubview(bubbleDot)

        bubbleLabel = NSTextField(labelWithString: "*snort* *puff*")
        bubbleLabel.font = NSFont.systemFont(ofSize: 12, weight: .medium)
        bubbleLabel.textColor = color(hex: "#F0F4FC")
        bubbleLabel.lineBreakMode = .byTruncatingTail
        bubbleLabel.frame = NSRect(x: 24, y: 8, width: bubbleView.frame.width - 34, height: 18)
        bubbleView.addSubview(bubbleLabel)
        rootView.addSubview(bubbleView)

        // Quick Prompt Panel
        quickPromptView = NSView(frame: NSRect(x: 17, y: 128, width: 276, height: 88))
        quickPromptView.wantsLayer = true
        quickPromptView.layer?.backgroundColor = NSColor(calibratedRed: 0.086, green: 0.098, blue: 0.133, alpha: 0.96).cgColor
        quickPromptView.layer?.cornerRadius = 10
        quickPromptView.layer?.borderWidth = 1
        quickPromptView.layer?.borderColor = color(hex: "#6EA8FE").withAlphaComponent(0.45).cgColor
        quickPromptView.isHidden = true

        let qpTitle = NSTextField(labelWithString: "Quick Prompt")
        qpTitle.font = NSFont.systemFont(ofSize: 11, weight: .semibold)
        qpTitle.textColor = color(hex: "#9BB4E8")
        qpTitle.frame = NSRect(x: 10, y: 64, width: 140, height: 16)
        quickPromptView.addSubview(qpTitle)

        let closeBtn = NSButton(title: "✕", target: self, action: #selector(closeQuickPrompt))
        closeBtn.isBordered = false
        closeBtn.font = NSFont.systemFont(ofSize: 11)
        closeBtn.contentTintColor = color(hex: "#8B98B4")
        closeBtn.frame = NSRect(x: 248, y: 62, width: 20, height: 20)
        quickPromptView.addSubview(closeBtn)

        quickPromptField = NSTextField(frame: NSRect(x: 10, y: 34, width: 256, height: 24))
        quickPromptField.font = NSFont.systemFont(ofSize: 12)
        quickPromptField.placeholderString = "Ask Antigravity..."
        quickPromptField.target = self
        quickPromptField.action = #selector(submitQuickPromptAgy)
        quickPromptView.addSubview(quickPromptField)

        let agyBtn = NSButton(title: "Copy & AGY", target: self, action: #selector(submitQuickPromptAgy))
        agyBtn.bezelStyle = .rounded
        agyBtn.font = NSFont.systemFont(ofSize: 11, weight: .medium)
        agyBtn.frame = NSRect(x: 92, y: 6, width: 88, height: 22)
        quickPromptView.addSubview(agyBtn)

        let cliBtn = NSButton(title: "agy CLI", target: self, action: #selector(submitQuickPromptCli))
        cliBtn.bezelStyle = .rounded
        cliBtn.font = NSFont.systemFont(ofSize: 11, weight: .medium)
        cliBtn.frame = NSRect(x: 184, y: 6, width: 82, height: 22)
        quickPromptView.addSubview(cliBtn)

        rootView.addSubview(quickPromptView)
        rootView.quickPromptView = quickPromptView

        // Mini Pill View
        miniPillView = DraggablePillView(frame: NSRect(x: 20, y: 12, width: 270, height: 36))
        miniPillView.wantsLayer = true
        miniPillView.layer?.backgroundColor = NSColor(calibratedRed: 0.086, green: 0.098, blue: 0.133, alpha: 0.94).cgColor
        miniPillView.layer?.cornerRadius = 18
        miniPillView.layer?.borderWidth = 1
        miniPillView.layer?.borderColor = color(hex: "#6EA8FE").withAlphaComponent(0.38).cgColor
        miniPillView.isHidden = true

        miniDot = NSView(frame: NSRect(x: 12, y: 14, width: 8, height: 8))
        miniDot.wantsLayer = true
        miniDot.layer?.cornerRadius = 4
        miniDot.layer?.backgroundColor = color(hex: "#7EE8FA").cgColor
        miniPillView.addSubview(miniDot)

        miniLabel = NSTextField(labelWithString: "Cletus • Idle")
        miniLabel.font = NSFont.systemFont(ofSize: 12, weight: .semibold)
        miniLabel.textColor = color(hex: "#F0F4FC")
        miniLabel.frame = NSRect(x: 26, y: 9, width: 125, height: 18)
        miniPillView.addSubview(miniLabel)

        let pillAgy = NSButton(title: "AGY", target: self, action: #selector(menuOpenAntigravity))
        pillAgy.bezelStyle = .rounded
        pillAgy.font = NSFont.systemFont(ofSize: 11, weight: .semibold)
        pillAgy.frame = NSRect(x: 152, y: 6, width: 48, height: 24)
        miniPillView.addSubview(pillAgy)

        let pillGem = NSButton(title: "✦", target: self, action: #selector(menuOpenGeminiApp))
        pillGem.bezelStyle = .rounded
        pillGem.font = NSFont.systemFont(ofSize: 11, weight: .semibold)
        pillGem.frame = NSRect(x: 202, y: 6, width: 30, height: 24)
        miniPillView.addSubview(pillGem)

        let pillExp = NSButton(title: "⤢", target: self, action: #selector(menuToggleMini))
        pillExp.bezelStyle = .rounded
        pillExp.font = NSFont.systemFont(ofSize: 11, weight: .semibold)
        pillExp.frame = NSRect(x: 234, y: 6, width: 28, height: 24)
        miniPillView.addSubview(pillExp)

        rootView.addSubview(miniPillView)
        rootView.miniPillView = miniPillView

        // Wire gestures
        petHitBox.onMouseDown = { [weak self] ev in self?.handlePetMouseDown(ev) }
        petHitBox.onMouseDragged = { [weak self] ev in self?.handlePetMouseDragged(ev) }
        petHitBox.onMouseUp = { [weak self] ev in self?.handlePetMouseUp(ev) }
        petHitBox.onRightMouseUp = { [weak self] ev in self?.showContextMenu(event: ev, on: self?.petHitBox) }
        petHitBox.onMouseEntered = { [weak self] in self?.handlePetHoverEnter() }
        petHitBox.onMouseExited = { [weak self] in self?.handlePetHoverExit() }

        miniPillView.onDragBegin = { [weak self] _ in
            guard let self = self else { return }
            let mouse = NSEvent.mouseLocation
            self.grabOffset = NSPoint(x: mouse.x - self.panel.frame.origin.x, y: mouse.y - self.panel.frame.origin.y)
        }
        miniPillView.onDragMove = { [weak self] _ in
            guard let self = self else { return }
            let mouse = NSEvent.mouseLocation
            self.panel.setFrameOrigin(NSPoint(x: mouse.x - self.grabOffset.x, y: mouse.y - self.grabOffset.y))
        }
        miniPillView.onDragEnd = { [weak self] _ in
            guard let self = self else { return }
            self.lastManualDrop = Date()
            self.settings.left = Double(self.panel.frame.origin.x)
            self.settings.top = Double(self.panel.frame.origin.y)
            self.settings.save(to: AppPaths.settingsFile)
        }
        miniPillView.onRightClick = { [weak self] ev in self?.showContextMenu(event: ev, on: self?.miniPillView) }
    }

    private func buildStatusBar() {
        statusItem = NSStatusBar.system.statusItem(withLength: NSStatusItem.squareLength)
        statusItem.button?.title = "🐾"
        let menu = NSMenu()
        menu.addItem(withTitle: "Wake / Show Pet", action: #selector(menuWakePet), keyEquivalent: "")
        menu.addItem(withTitle: "Focus / Open Antigravity", action: #selector(menuOpenAntigravity), keyEquivalent: "")
        menu.addItem(withTitle: "Open Gemini (App Window)", action: #selector(menuOpenGeminiApp), keyEquivalent: "")
        menu.addItem(withTitle: "Quick Prompt...", action: #selector(menuQuickPrompt), keyEquivalent: "")
        menu.addItem(NSMenuItem.separator())
        menu.addItem(withTitle: "Tuck Away / Untuck", action: #selector(menuToggleTuck), keyEquivalent: "")
        menu.addItem(withTitle: "Toggle Mini Pill Mode", action: #selector(menuToggleMini), keyEquivalent: "")
        menu.addItem(NSMenuItem.separator())
        menu.addItem(withTitle: "Quit Gemini Pets", action: #selector(menuQuit), keyEquivalent: "q")
        for item in menu.items { item.target = self }
        statusItem.menu = menu
    }

    private func startTimers() {
        restartAnimTimer()
        watchTimer = Timer.scheduledTimer(withTimeInterval: 0.3, repeats: true) { [weak self] _ in
            self?.checkFiles()
        }
        roamScheduleTimer = Timer.scheduledTimer(withTimeInterval: 14.0, repeats: true) { [weak self] _ in
            self?.roamScheduleTick()
        }
    }

    private func restartAnimTimer() {
        animTimer?.invalidate()
        let interval = activePet?.frameInterval(for: visualState) ?? 0.22
        animTimer = Timer.scheduledTimer(withTimeInterval: interval, repeats: true) { [weak self] _ in
            self?.advanceFrame()
        }
    }

    private func advanceFrame() {
        guard let pet = activePet else { return }
        let frames = pet.frames(for: visualState)
        guard !frames.isEmpty else { return }
        frameIndex = (frameIndex + 1) % frames.count
        CATransaction.begin()
        CATransaction.setDisableActions(true)
        spriteLayer.contents = frames[frameIndex]
        CATransaction.commit()
    }

    private func loadActivePet(id: String) {
        let pet = PetBundleLoader.loadPet(id: id)
            ?? PetBundleLoader.loadPet(id: "cletus")
            ?? PetBundleLoader.discoverPets().first.flatMap { PetBundleLoader.loadPet(id: $0.id) }
        guard let loaded = pet else { return }

        activePet = loaded
        settings.activePetId = loaded.manifest.id
        frameIndex = 0
        if let first = loaded.frames(for: visualState).first {
            CATransaction.begin()
            CATransaction.setDisableActions(true)
            spriteLayer.contents = first
            CATransaction.commit()
        }
        restartAnimTimer()
        updateStatusLabels()
    }

    private func screenContaining(point: NSPoint) -> NSScreen {
        for s in NSScreen.screens where s.frame.contains(point) {
            return s
        }
        return NSScreen.main ?? NSScreen.screens[0]
    }

    private func hasAdjacentScreen(at point: NSPoint) -> Bool {
        return NSScreen.screens.contains { $0.frame.contains(point) }
    }

    private func restorePosition() {
        if let x = settings.left, let y = settings.top {
            let center = NSPoint(x: x + Double(panelW) / 2.0, y: y + 64.0)
            let vf = screenContaining(point: center).visibleFrame
            let marginX = (panelW - 112) / 2.0
            let clampedX = max(vf.minX - marginX, min(vf.maxX - panelW + marginX, CGFloat(x)))
            let clampedY = max(vf.minY - 8, min(vf.maxY - 120, CGFloat(y)))
            panel.setFrameOrigin(NSPoint(x: clampedX, y: clampedY))
        } else if let vf = (NSScreen.main ?? NSScreen.screens.first)?.visibleFrame {
            panel.setFrameOrigin(NSPoint(x: vf.maxX - panelW - 18, y: vf.minY + 4))
        }
        savedUntuckedX = panel.frame.origin.x
        if settings.isTucked { applyTuckedPosition() }
    }

    private func applyModeVisuals() {
        petHitBox.isHidden = settings.isMiniMode
        miniPillView.isHidden = !settings.isMiniMode
        if settings.isMiniMode {
            bubbleView.isHidden = true
            quickPromptView.isHidden = true
        }
        updateStatusLabels()
    }

    private func setVisualState(_ st: String) {
        let norm = st.trimmingCharacters(in: .whitespacesAndNewlines).lowercased()
        if visualState != norm {
            visualState = norm
            frameIndex = 0
            if let first = activePet?.frames(for: visualState).first {
                CATransaction.begin()
                CATransaction.setDisableActions(true)
                spriteLayer.contents = first
                CATransaction.commit()
            }
            restartAnimTimer()
        }
        updateStatusColors(visualState)
        updateStatusLabels()
        if visualState != "idle" { stopRoaming() }
    }

    private func updateStatusColors(_ st: String) {
        let hex: String
        switch st {
        case "thinking": hex = "#818CF8"
        case "working": hex = "#38BDF8"
        case "waiting": hex = "#FBBF24"
        case "ready": hex = "#34D399"
        case "error": hex = "#FB7185"
        default: hex = "#7EE8FA"
        }
        let cg = color(hex: hex).cgColor
        bubbleDot.layer?.backgroundColor = cg
        badgeDot.layer?.backgroundColor = cg
        badgeView.layer?.borderColor = cg
        miniDot.layer?.backgroundColor = cg
    }

    private func updateStatusLabels() {
        let name = activePet?.manifest.name ?? "Cletus"
        let lbl = logicalState.capitalized
        miniLabel.stringValue = "\(name) • \(lbl)"
    }

    private func showBubble(_ text: String, duration: TimeInterval) {
        guard !settings.isMiniMode else { return }
        bubbleLabel.stringValue = text
        let textW = min(230, max(90, bubbleLabel.attributedStringValue.size().width + 12))
        let bw = textW + 36
        bubbleView.frame = NSRect(x: (panelW - bw) / 2, y: 128, width: bw, height: 34)
        bubbleLabel.frame = NSRect(x: 24, y: 8, width: textW, height: 18)
        bubbleView.isHidden = false

        bubbleHideTimer?.invalidate()
        if duration > 0 {
            bubbleHideTimer = Timer.scheduledTimer(withTimeInterval: duration, repeats: false) { [weak self] _ in
                guard let self = self else { return }
                if self.visualState == "idle" && !self.isHovering {
                    self.bubbleView.isHidden = true
                }
            }
        }
    }

    private func playBounce(height: CGFloat = 10) {
        let anim = CAKeyframeAnimation(keyPath: "position.y")
        let baseY: CGFloat = 56
        anim.values = [baseY, baseY + height, baseY - 2, baseY]
        anim.keyTimes = [0, 0.35, 0.72, 1.0]
        anim.duration = 0.3
        spriteLayer.add(anim, forKey: "bounce")
    }

    // MARK: - Gestures

    private func handlePetMouseDown(_ event: NSEvent) {
        stopRoaming()
        dragStartMouse = NSEvent.mouseLocation
        grabOffset = NSPoint(x: dragStartMouse.x - panel.frame.origin.x, y: dragStartMouse.y - panel.frame.origin.y)
        isDragging = false
    }

    private func handlePetMouseDragged(_ event: NSEvent) {
        let now = NSEvent.mouseLocation
        let dist = hypot(now.x - dragStartMouse.x, now.y - dragStartMouse.y)
        if !isDragging && dist > 5.0 {
            isDragging = true
            clickTimer?.invalidate()
            if settings.isTucked {
                settings.isTucked = false
                isTuckedPeeked = false
            }
        }
        if isDragging {
            panel.setFrameOrigin(NSPoint(x: now.x - grabOffset.x, y: now.y - grabOffset.y))
        }
    }

    private func handlePetMouseUp(_ event: NSEvent) {
        if isDragging {
            isDragging = false
            handleDrop()
            return
        }

        if settings.isTucked {
            settings.isTucked = false
            isTuckedPeeked = false
            panel.setFrameOrigin(NSPoint(x: savedUntuckedX, y: panel.frame.origin.y))
        }

        if clickTimer?.isValid == true {
            clickTimer?.invalidate()
            clickTimer = nil
            playBounce(height: 14)
            showBubble(AppLauncher.openGemini(standaloneAppWindow: true), duration: 4.0)
        } else {
            clickTimer = Timer.scheduledTimer(withTimeInterval: 0.23, repeats: false) { [weak self] _ in
                guard let self = self else { return }
                self.playBounce(height: 10)
                self.showBubble(AppLauncher.focusOrLaunchAntigravity(), duration: 3.5)
            }
        }
    }

    private func handleDrop() {
        let dropMouse = NSEvent.mouseLocation
        let vf = screenContaining(point: dropMouse).visibleFrame
        let marginX = (panelW - 112) / 2.0
        lastManualDrop = Date()

        let atOuterRight = dropMouse.x >= vf.maxX - 8 && !hasAdjacentScreen(at: NSPoint(x: dropMouse.x + 24, y: dropMouse.y))
        let atOuterLeft = dropMouse.x <= vf.minX + 8 && !hasAdjacentScreen(at: NSPoint(x: dropMouse.x - 24, y: dropMouse.y))

        var newY = max(vf.minY - 8, min(vf.maxY - 120, panel.frame.origin.y))
        var newX = panel.frame.origin.x
        if atOuterRight {
            settings.tuckedSide = "right"
            settings.isTucked = true
            savedUntuckedX = vf.maxX - panelW + marginX
            panel.setFrameOrigin(NSPoint(x: newX, y: newY))
            applyTuckedPosition()
            showBubble("Tucked away! Hover or click to wake 🫣", duration: 3.5)
        } else if atOuterLeft {
            settings.tuckedSide = "left"
            settings.isTucked = true
            savedUntuckedX = vf.minX - marginX
            panel.setFrameOrigin(NSPoint(x: newX, y: newY))
            applyTuckedPosition()
            showBubble("Tucked away! Hover or click to wake 🫣", duration: 3.5)
        } else {
            settings.isTucked = false
            newX = max(vf.minX - marginX, min(vf.maxX - panelW + marginX, newX))
            newY = max(vf.minY - 8, min(vf.maxY - 120, newY))
            savedUntuckedX = newX
            panel.setFrameOrigin(NSPoint(x: newX, y: newY))
        }

        settings.left = Double(panel.frame.origin.x)
        settings.top = Double(panel.frame.origin.y)
        settings.save(to: AppPaths.settingsFile)
        playBounce(height: 6)
    }

    private func handlePetHoverEnter() {
        isHovering = true
        if settings.isTucked && !isDragging && !isTuckedPeeked {
            isTuckedPeeked = true
            let vf = screenContaining(point: NSEvent.mouseLocation).visibleFrame
            let peekX = settings.tuckedSide == "left" ? vf.minX - 50 : vf.maxX - panelW + 50
            NSAnimationContext.runAnimationGroup { ctx in
                ctx.duration = 0.16
                panel.animator().setFrameOrigin(NSPoint(x: peekX, y: panel.frame.origin.y))
            }
        }
        if visualState == "idle" && bubbleView.isHidden {
            showBubble("Click: Antigravity  •  2×: Gemini", duration: 0)
        }
    }

    private func handlePetHoverExit() {
        isHovering = false
        if settings.isTucked && isTuckedPeeked {
            isTuckedPeeked = false
            applyTuckedPosition()
        }
        if visualState == "idle" {
            bubbleHideTimer?.invalidate()
            bubbleHideTimer = Timer.scheduledTimer(withTimeInterval: 1.2, repeats: false) { [weak self] _ in
                if self?.visualState == "idle" && self?.isHovering == false {
                    self?.bubbleView.isHidden = true
                }
            }
        }
    }

    private func applyTuckedPosition() {
        let center = NSPoint(x: panel.frame.midX, y: panel.frame.origin.y + 64)
        let vf = screenContaining(point: center).visibleFrame
        let tuckedX = settings.tuckedSide == "left"
            ? vf.minX - (panelW / 2) - 18
            : vf.maxX - (panelW / 2) + 18
        panel.setFrameOrigin(NSPoint(x: tuckedX, y: panel.frame.origin.y))
    }

    // MARK: - Roaming

    private func roamScheduleTick() {
        guard settings.roamEnabled, !settings.isTucked, !settings.isMiniMode,
              !isDragging, !isHovering, quickPromptView.isHidden, visualState == "idle" else {
            return
        }
        let center = NSPoint(x: panel.frame.midX, y: panel.frame.origin.y + 64)
        let vf = screenContaining(point: center).visibleFrame
        let recentlyDropped = Date().timeIntervalSince(lastManualDrop) < 45.0
        let nearBottom = panel.frame.origin.y <= vf.minY + 32

        if recentlyDropped || !nearBottom || Bool.random() {
            if let quips = activePet?.manifest.idleQuips, !quips.isEmpty {
                showBubble(quips.randomElement()!, duration: 3.8)
                playBounce(height: 4)
            }
            return
        }

        let marginX = (panelW - 112) / 2.0
        let delta = CGFloat.random(in: 45...95) * (Bool.random() ? 1 : -1)
        let target = max(vf.minX - marginX, min(vf.maxX - panelW + marginX, panel.frame.origin.x + delta))
        if abs(target - panel.frame.origin.x) < 15 { return }

        roamTargetX = target
        roamStepX = target > panel.frame.origin.x ? 1.8 : -1.8
        facingX = roamStepX > 0 ? 1.0 : -1.0
        spriteLayer.transform = CATransform3DMakeScale(facingX, 1.0, 1.0)
        roamTickTimer?.invalidate()
        roamTickTimer = Timer.scheduledTimer(withTimeInterval: 0.033, repeats: true) { [weak self] _ in
            self?.roamStepTick()
        }
    }

    private func roamStepTick() {
        guard !isDragging, !settings.isTucked, visualState == "idle" else {
            stopRoaming()
            return
        }
        let nextX = panel.frame.origin.x + roamStepX
        if (roamStepX > 0 && nextX >= roamTargetX) || (roamStepX < 0 && nextX <= roamTargetX) {
            panel.setFrameOrigin(NSPoint(x: roamTargetX, y: panel.frame.origin.y))
            stopRoaming()
            settings.left = Double(roamTargetX)
            savedUntuckedX = roamTargetX
            settings.save(to: AppPaths.settingsFile)
            return
        }
        panel.setFrameOrigin(NSPoint(x: nextX, y: panel.frame.origin.y))
    }

    private func stopRoaming() {
        roamTickTimer?.invalidate()
        roamTickTimer = nil
    }

    // MARK: - Context Menu & Actions

    private func showContextMenu(event: NSEvent, on view: NSView?) {
        clickTimer?.invalidate()
        let menu = NSMenu()
        let titleItem = NSMenuItem(title: "\(activePet?.manifest.name ?? "Cletus") • \(logicalState.capitalized)", action: nil, keyEquivalent: "")
        titleItem.isEnabled = false
        menu.addItem(titleItem)
        menu.addItem(NSMenuItem.separator())

        menu.addItem(makeItem("🚀  Focus / Open Antigravity (Click)", #selector(menuOpenAntigravity)))
        menu.addItem(makeItem("✦   Open Gemini App (2× Click)", #selector(menuOpenGeminiApp)))
        menu.addItem(makeItem("🌐  Open Gemini in Browser Tab", #selector(menuOpenGeminiTab)))
        menu.addItem(makeItem("💬  Quick Prompt...", #selector(menuQuickPrompt)))
        menu.addItem(NSMenuItem.separator())

        menu.addItem(makeItem(settings.isTucked ? "👋  Untuck Pet" : "🫣  Tuck Away to Edge", #selector(menuToggleTuck)))
        menu.addItem(makeItem(settings.isMiniMode ? "🐾  Expand to Full Pet" : "💊  Switch to Mini Pill Mode", #selector(menuToggleMini)))
        menu.addItem(makeItem(settings.roamEnabled ? "✓  Desk Roaming Enabled" : "    Desk Roaming Disabled", #selector(menuToggleRoam)))
        menu.addItem(makeItem(LoginAgent.isEnabled ? "✓  Launch at Login" : "    Launch at Login", #selector(menuToggleLogin)))
        menu.addItem(NSMenuItem.separator())

        let switchMenu = NSMenu()
        for p in PetBundleLoader.discoverPets() {
            let item = NSMenuItem(title: p.name, action: #selector(menuSwitchPet(_:)), keyEquivalent: "")
            item.target = self
            item.representedObject = p.id
            item.state = (p.id.caseInsensitiveCompare(settings.activePetId) == .orderedSame) ? .on : .off
            switchMenu.addItem(item)
        }
        let switchParent = NSMenuItem(title: "Switch Pet", action: nil, keyEquivalent: "")
        switchParent.submenu = switchMenu
        menu.addItem(switchParent)

        let previewMenu = NSMenu()
        for st in ["idle", "thinking", "working", "waiting", "ready", "error"] {
            let item = NSMenuItem(title: st.capitalized, action: #selector(menuPreviewState(_:)), keyEquivalent: "")
            item.target = self
            item.representedObject = st
            previewMenu.addItem(item)
        }
        let previewParent = NSMenuItem(title: "Preview Animations", action: nil, keyEquivalent: "")
        previewParent.submenu = previewMenu
        menu.addItem(previewParent)

        menu.addItem(NSMenuItem.separator())
        menu.addItem(makeItem("✕   Quit Gemini Pets", #selector(menuQuit)))

        if let v = view {
            NSMenu.popUpContextMenu(menu, with: event, for: v)
        }
    }

    private func makeItem(_ title: String, _ action: Selector) -> NSMenuItem {
        let item = NSMenuItem(title: title, action: action, keyEquivalent: "")
        item.target = self
        return item
    }

    @objc private func menuWakePet() {
        if settings.isTucked {
            settings.isTucked = false
            panel.setFrameOrigin(NSPoint(x: savedUntuckedX, y: panel.frame.origin.y))
        }
        if settings.isMiniMode {
            settings.isMiniMode = false
            applyModeVisuals()
        }
        panel.orderFrontRegardless()
        playBounce(height: 12)
        showBubble("*snort!* Ready to roll! 🫧", duration: 4.0)
    }

    @objc private func menuOpenAntigravity() {
        playBounce(height: 10)
        showBubble(AppLauncher.focusOrLaunchAntigravity(), duration: 3.5)
    }

    @objc private func menuOpenGeminiApp() {
        playBounce(height: 14)
        showBubble(AppLauncher.openGemini(standaloneAppWindow: true), duration: 4.0)
    }

    @objc private func menuOpenGeminiTab() {
        playBounce(height: 14)
        showBubble(AppLauncher.openGemini(standaloneAppWindow: false), duration: 4.0)
    }

    @objc private func menuQuickPrompt() {
        if settings.isMiniMode {
            settings.isMiniMode = false
            applyModeVisuals()
        }
        quickPromptView.isHidden.toggle()
        if !quickPromptView.isHidden {
            NSApp.activate(ignoringOtherApps: true)
            panel.makeKeyAndOrderFront(nil)
            panel.makeFirstResponder(quickPromptField)
            showBubble("What should we ask Antigravity?", duration: 0)
        }
    }

    @objc private func closeQuickPrompt() {
        quickPromptView.isHidden = true
        if visualState == "idle" { bubbleView.isHidden = true }
    }

    @objc private func submitQuickPromptAgy() {
        let text = quickPromptField.stringValue
        quickPromptField.stringValue = ""
        quickPromptView.isHidden = true
        showBubble(AppLauncher.copyPromptAndFocusAntigravity(text), duration: 4.5)
    }

    @objc private func submitQuickPromptCli() {
        let text = quickPromptField.stringValue
        quickPromptField.stringValue = ""
        quickPromptView.isHidden = true
        showBubble(AppLauncher.launchQuickPromptInAgyCLI(text), duration: 4.5)
    }

    @objc private func menuToggleTuck() {
        settings.isTucked.toggle()
        isTuckedPeeked = false
        if settings.isTucked {
            let center = NSPoint(x: panel.frame.midX, y: panel.frame.origin.y + 64)
            let vf = screenContaining(point: center).visibleFrame
            savedUntuckedX = panel.frame.origin.x
            settings.tuckedSide = panel.frame.midX < vf.midX ? "left" : "right"
            applyTuckedPosition()
            showBubble("Tucked to edge! Hover anytime 🫣", duration: 3.0)
        } else {
            panel.setFrameOrigin(NSPoint(x: savedUntuckedX, y: panel.frame.origin.y))
            playBounce(height: 10)
            showBubble("*snort!* Back on desk!", duration: 3.0)
        }
        settings.save(to: AppPaths.settingsFile)
    }

    @objc private func menuToggleMini() {
        settings.isMiniMode.toggle()
        applyModeVisuals()
        settings.save(to: AppPaths.settingsFile)
    }

    @objc private func menuToggleRoam() {
        settings.roamEnabled.toggle()
        if !settings.roamEnabled { stopRoaming() }
        settings.save(to: AppPaths.settingsFile)
        showBubble(settings.roamEnabled ? "Roaming ON! *trot trot*" : "Staying put! *snort*", duration: 3.0)
    }

    @objc private func menuToggleLogin() {
        showBubble(LoginAgent.toggle(), duration: 3.5)
    }

    @objc private func menuSwitchPet(_ sender: NSMenuItem) {
        guard let id = sender.representedObject as? String else { return }
        loadActivePet(id: id)
        settings.save(to: AppPaths.settingsFile)
        playBounce(height: 12)
        showBubble("Hi! I'm \(activePet?.manifest.name ?? id)!", duration: 4.0)
    }

    @objc private func menuPreviewState(_ sender: NSMenuItem) {
        guard let st = sender.representedObject as? String else { return }
        applyLiveState(PetLiveState(state: st, detail: nil, tool: nil, conversationId: nil, updatedAt: nil))
    }

    @objc private func menuQuit() {
        NSApp.terminate(nil)
    }

    // MARK: - File Watching

    private func seedInitialCommand() {
        let fm = FileManager.default
        guard fm.fileExists(atPath: AppPaths.petCommandFile.path),
              let attrs = try? fm.attributesOfItem(atPath: AppPaths.petCommandFile.path),
              let mod = attrs[.modificationDate] as? Date,
              let data = try? Data(contentsOf: AppPaths.petCommandFile),
              let cmd = try? JSONDecoder().decode(PetCommand.self, from: data) else {
            return
        }
        lastCmdMod = mod
        lastCmdId = cmd.id ?? ""
    }

    private func checkFiles() {
        checkStateFile()
        checkCommandFile()
        if (logicalState == "thinking" || logicalState == "working"),
           let start = activeWorkStart,
           Date().timeIntervalSince(start) > 600 {
            activeWorkStart = nil
            logicalState = "idle"
            setVisualState("idle")
            showBubble("*snort* resting again", duration: 3.5)
        }
    }

    private func checkStateFile() {
        let fm = FileManager.default
        guard fm.fileExists(atPath: AppPaths.petStateFile.path),
              let attrs = try? fm.attributesOfItem(atPath: AppPaths.petStateFile.path),
              let mod = attrs[.modificationDate] as? Date,
              mod != lastStateMod,
              let data = try? Data(contentsOf: AppPaths.petStateFile),
              let live = try? JSONDecoder().decode(PetLiveState.self, from: data) else {
            return
        }
        lastStateMod = mod
        applyLiveState(live)
    }

    private func applyLiveState(_ live: PetLiveState) {
        readySettleTimer?.invalidate()
        let st = live.state.trimmingCharacters(in: .whitespacesAndNewlines).lowercased()
        logicalState = st.isEmpty ? "idle" : st
        activeWorkStart = (logicalState == "thinking" || logicalState == "working") ? Date() : nil
        setVisualState(logicalState)

        let msg: String
        if let d = live.detail, !d.isEmpty {
            msg = d
        } else {
            switch logicalState {
            case "thinking": msg = "✦ Sniffing out a plan..."
            case "working": msg = "⚡ Typing furiously on mini keyboard!"
            case "waiting": msg = "❓ Waiting for your input!"
            case "ready": msg = "🎉 Done! *ACHOO!* ✦"
            case "error": msg = "💧 Hit a snag! *snort*"
            default: msg = "*snort* *puff*"
            }
        }
        showBubble(msg, duration: (logicalState == "idle" || logicalState == "ready") ? 6.0 : 0)

        if logicalState == "ready" {
            playBounce(height: 14)
            readySettleTimer = Timer.scheduledTimer(withTimeInterval: 9.0, repeats: false) { [weak self] _ in
                guard let self = self else { return }
                if self.visualState == "ready" {
                    self.setVisualState("idle")
                    self.updateStatusColors("ready")
                }
            }
        } else if logicalState == "waiting" || logicalState == "error" {
            playBounce(height: 8)
        }
    }

    private func checkCommandFile() {
        let fm = FileManager.default
        guard fm.fileExists(atPath: AppPaths.petCommandFile.path),
              let attrs = try? fm.attributesOfItem(atPath: AppPaths.petCommandFile.path),
              let mod = attrs[.modificationDate] as? Date,
              mod != lastCmdMod,
              let data = try? Data(contentsOf: AppPaths.petCommandFile),
              let cmd = try? JSONDecoder().decode(PetCommand.self, from: data) else {
            return
        }
        lastCmdMod = mod
        let id = cmd.id ?? "\(mod.timeIntervalSince1970)"
        if id == lastCmdId { return }
        lastCmdId = id

        switch cmd.action.lowercased() {
        case "wake":
            menuWakePet()
            if let m = cmd.message, !m.isEmpty { showBubble(m, duration: 5.0) }
        case "tuck":
            if !settings.isTucked { menuToggleTuck() }
        case "untuck":
            if settings.isTucked { menuToggleTuck() }
        case "mini":
            settings.isMiniMode = true
            applyModeVisuals()
            settings.save(to: AppPaths.settingsFile)
        case "normal":
            settings.isMiniMode = false
            applyModeVisuals()
            settings.save(to: AppPaths.settingsFile)
        case "switch_pet":
            if let pid = cmd.petId {
                loadActivePet(id: pid)
                settings.save(to: AppPaths.settingsFile)
                playBounce(height: 12)
                showBubble("Hi! I'm \(activePet?.manifest.name ?? pid)!", duration: 4.0)
            }
        case "reload":
            loadActivePet(id: settings.activePetId)
            showBubble("Reloaded \(activePet?.manifest.name ?? "pet")! *snort*", duration: 4.0)
        case "emote":
            applyLiveState(PetLiveState(state: cmd.state ?? "ready", detail: cmd.message, tool: nil, conversationId: nil, updatedAt: nil))
        case "open_antigravity":
            menuOpenAntigravity()
        case "open_gemini":
            menuOpenGeminiApp()
        default:
            break
        }
    }

    private func color(hex: String) -> NSColor {
        let clean = hex.trimmingCharacters(in: CharacterSet.alphanumerics.inverted)
        var int: UInt64 = 0
        Scanner(string: clean).scanHexInt64(&int)
        let r = CGFloat((int >> 16) & 0xFF) / 255.0
        let g = CGFloat((int >> 8) & 0xFF) / 255.0
        let b = CGFloat(int & 0xFF) / 255.0
        return NSColor(calibratedRed: r, green: g, blue: b, alpha: 1.0)
    }
}

// MARK: - Entry Point

func runSelfTest() -> Int32 {
    AppPaths.ensureDirectories()
    AppPaths.writeRepoPointer()
    let expectedPets = ["cletus", "gemini-spark"]
    let expectedStates = ["idle", "thinking", "working", "waiting", "ready", "error"]
    for petId in expectedPets {
        guard let loaded = PetBundleLoader.loadPet(id: petId) else {
            fputs("SELF_TEST_FAILED: Unable to load pet \(petId)\n", stderr)
            return 1
        }
        for st in expectedStates {
            guard let frames = loaded.animations[st], frames.count == 4 else {
                fputs("SELF_TEST_FAILED: Pet \(petId) state \(st) missing 4 frames\n", stderr)
                return 1
            }
            for f in frames where f.width != 32 || f.height != 32 {
                fputs("SELF_TEST_FAILED: Pet \(petId) state \(st) invalid frame size\n", stderr)
                return 1
            }
        }
    }
    print("SELF_TEST_OK")
    return 0
}

func wakeIfAlreadyRunning() -> Bool {
    guard let raw = try? String(contentsOf: AppPaths.pidFile, encoding: .utf8),
          let pid = Int32(raw.trimmingCharacters(in: .whitespacesAndNewlines)),
          pid > 0,
          pid != ProcessInfo.processInfo.processIdentifier else {
        return false
    }
    if kill(pid, 0) == 0 {
        writeCommand(PetCommand(id: UUID().uuidString, action: "wake", petId: nil, state: nil, message: "I'm already right here! *snort*"))
        return true
    }
    return false
}

if CommandLine.arguments.contains("--self-test") {
    exit(runSelfTest())
}

if wakeIfAlreadyRunning() {
    exit(0)
}

let app = NSApplication.shared
app.setActivationPolicy(.accessory)
let delegate = AppDelegate()
app.delegate = delegate
app.run()
