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
    }
}
