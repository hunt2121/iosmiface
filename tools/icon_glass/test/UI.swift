import XCTest
final class UI: XCTestCase {
    func testIcon() {
        XCUIApplication().launch()
        let home = XCUIApplication(bundleIdentifier: "com.apple.springboard")
        XCUIDevice.shared.press(.home); sleep(2)
        let icon = home.icons["IconTest"].firstMatch
        for _ in 0..<3 where !icon.isHittable { home.swipeLeft(); sleep(1) }
        sleep(2)
        func shot(_ s: XCUIScreenshot, _ n: String) { let a = XCTAttachment(screenshot: s); a.name = n; a.lifetime = .keepAlways; add(a) }
        shot(XCUIScreen.main.screenshot(), "home")
        XCTAssertTrue(icon.isHittable)
        // темні значки: довге натискання на вільне місце → Edit → Customize → Dark
        guard home.windows.firstMatch.exists else { return }
        home.coordinate(withNormalizedOffset: CGVector(dx: 0.5, dy: 0.62)).press(forDuration: 2.5); sleep(1)
        for t in ["Edit", "Customize", "Dark"] {
            let b = home.buttons[t].firstMatch
            guard b.waitForExistence(timeout: 5) else { shot(XCUIScreen.main.screenshot(), "no-" + t); print(home.debugDescription); return }
            b.tap(); sleep(2)
        }
        shot(XCUIScreen.main.screenshot(), "dark-panel")
        home.coordinate(withNormalizedOffset: CGVector(dx: 0.5, dy: 0.4)).tap(); sleep(1)
        XCUIDevice.shared.press(.home); sleep(2)
        shot(XCUIScreen.main.screenshot(), "dark-icons")
    }
}
