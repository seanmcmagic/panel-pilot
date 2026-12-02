// Panel Pilot menu: a macOS menu-bar switch for the ASUS PG42UQ, the Mac half of Panel Pilot.
// It talks to the monitor through BetterDisplay's command line (DDC over the Mac's HDMI cable), so it works
// without the PC. Only the codes in `allowed` can ever be written; FE, F1, EF and 0C are never sent.
import AppKit

let betterDisplay = "/Applications/BetterDisplay.app/Contents/MacOS/BetterDisplay"
let allowed: Set<Int> = [0x10, 0x12, 0x14, 0x60, 0x72, 0x8A, 0xDC, 0xEA]   // EA = power light
let applyOrder = [0xDC, 0x14, 0x72, 0x8A, 0x10, 0x12, 0xEA]            // same order as the PC app
let inputs: [(String, Int)] = [("PC (DisplayPort)", 0x0F), ("Mac mini (HDMI 4)", 0x54)]
let profilesURL = FileManager.default.homeDirectoryForCurrentUser
    .appendingPathComponent("Library/Application Support/PanelPilot/profiles.json")

struct Profile: Decodable { let Name: String; let Values: [String: Int] }

@discardableResult
func bd(_ args: [String]) -> String? {
    let p = Process(); p.executableURL = URL(fileURLWithPath: betterDisplay)
    p.arguments = args
    let out = Pipe(); p.standardOutput = out; p.standardError = Pipe()
    do { try p.run() } catch { return nil }
    p.waitUntilExit()
    let s = String(data: out.fileHandleForReading.readDataToEndOfFile(), encoding: .utf8)?.trimmingCharacters(in: .whitespacesAndNewlines)
    return p.terminationStatus == 0 ? s : nil
}

func ddcGet(_ code: Int) -> Int? { bd(["get", "-namelike=PG42UQ", "-ddc", "-vcp=0x" + String(code, radix: 16)]).flatMap { Int($0) } }

@discardableResult
func ddcSet(_ code: Int, _ value: Int) -> Bool {
    guard allowed.contains(code) else { return false }
    return bd(["set", "-namelike=PG42UQ", "-ddc", "-vcp=0x" + String(code, radix: 16), "-value=\(value)"]) != nil
}

func loadProfiles() -> [Profile] {
    guard let d = try? Data(contentsOf: profilesURL), let list = try? JSONDecoder().decode([Profile].self, from: d) else { return [] }
    return list
}

final class App: NSObject, NSApplicationDelegate, NSMenuDelegate {
    let item = NSStatusBar.system.statusItem(withLength: NSStatusItem.variableLength)
    let menu = NSMenu()

    func applicationDidFinishLaunching(_ n: Notification) {
        item.button?.image = NSImage(systemSymbolName: "display", accessibilityDescription: "Panel Pilot")
        menu.delegate = self
        item.menu = menu
    }

    // Rebuilt each time it opens, so the tick shows the input the monitor is on right now.
    func menuNeedsUpdate(_ m: NSMenu) {
        m.removeAllItems()
        let current = ddcGet(0x60)
        for (name, code) in inputs {
            let it = NSMenuItem(title: code == 0x0F ? "Switch to PC" : name, action: #selector(switchInput(_:)), keyEquivalent: "")
            it.target = self; it.tag = code; it.state = current == code ? .on : .off
            if code == 0x54 && current == code { it.title = "Mac mini (showing now)" }
            m.addItem(it)
        }
        if current == nil { m.addItem(NSMenuItem(title: "Monitor not answering (is BetterDisplay running?)", action: nil, keyEquivalent: "")) }
        m.addItem(.separator())
        let profiles = loadProfiles()
        if profiles.isEmpty { m.addItem(NSMenuItem(title: "No profiles (copy profiles.json from the PC)", action: nil, keyEquivalent: "")) }
        for (i, p) in profiles.enumerated() {
            let it = NSMenuItem(title: p.Name, action: #selector(applyProfile(_:)), keyEquivalent: ""); it.target = self; it.tag = i
            m.addItem(it)
        }
        m.addItem(.separator())
        m.addItem(NSMenuItem(title: "Quit Panel Pilot", action: #selector(NSApplication.terminate(_:)), keyEquivalent: "q"))
    }

    @objc func switchInput(_ s: NSMenuItem) { let c = s.tag; DispatchQueue.global().async { ddcSet(0x60, c) } }

    @objc func applyProfile(_ s: NSMenuItem) {
        let list = loadProfiles(); guard s.tag < list.count else { return }
        let p = list[s.tag]
        DispatchQueue.global().async {
            for code in applyOrder {
                guard let v = p.Values[String(format: "%02X", code)] else { continue }
                ddcSet(code, v)
                usleep(code == 0xDC ? 500_000 : 120_000)   // a mode change needs a moment before the next write
            }
        }
    }
}

let app = NSApplication.shared
let delegate = App()
app.delegate = delegate
app.setActivationPolicy(.accessory)
app.run()
