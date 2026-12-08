import XCTest
@testable import BandFace

final class SignPresetsTests: XCTestCase {
    func testTemperature() {
        XCTAssertEqual(SignPresets.forSource("weatherCurrentTemperature"), SignPreset(minus: true, dot: false, unit: "°C"))
        XCTAssertEqual(SignPresets.forSource("weatherTodayTemperatureMinFahrenheit").unit, "°F")
    }
    func testPercentAndAltitude() {
        for s in ["systemStatusBattery", "weatherCurrentHumidity", "healthStepProgress", "healthCalorieProgress", "healthStandProgress"] {
            XCTAssertEqual(SignPresets.forSource(s), SignPreset(minus: false, dot: false, unit: "%"))
        }
        XCTAssertEqual(SignPresets.forSource("systemSensorFusionAltitude"), SignPreset(minus: true, dot: false, unit: "м"))
    }
    func testOthersNone() {
        XCTAssertEqual(SignPresets.forSource("healthHeartRate"), SignPreset(minus: false, dot: false, unit: ""))
    }
    func testUnitImageHeightMatchesDigits() {
        var g = Generator(kind: .digits, color: "#FFFFFF")
        g.unitSize = 60
        let d = AssetFactory.digitFrames(g).first, u = AssetFactory.unitImage("°C", g)
        XCTAssertNotNil(u)
        XCTAssertEqual(u?.h, d?.h)
    }
}
