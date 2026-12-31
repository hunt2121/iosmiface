<div align="center">

# BandFace

**Watch faces for Xiaomi Smart Band 10 & 11 — install, browse and create them right on your iPhone.**

[![License: All rights reserved](https://img.shields.io/badge/license-All%20rights%20reserved-lightgrey.svg)](LICENSE)
![iOS 16+](https://img.shields.io/badge/iOS-16%2B-black?logo=apple)
![Swift](https://img.shields.io/badge/Swift-5.9-orange?logo=swift)
[![TestFlight](https://img.shields.io/badge/TestFlight-join%20the%20beta-0D96F6?logo=apple)](https://testflight.apple.com/join/GkVSBuBY)

**[Join the public beta on TestFlight](https://testflight.apple.com/join/GkVSBuBY)**

**English** · [Українська](README.uk.md) · [Русский](README.ru.md)

</div>

---

BandFace installs, browses and creates watch faces for the **Xiaomi Smart Band 10 and 11** over Bluetooth LE — no computer, no Android phone, no Mi Fitness cloud. It is an independent app, not affiliated with Xiaomi.

## Features

- **One-tap install.** Pick a watch face file (`.bin`, `.face` or a `.zip` with faces), tap *Install* — the band receives the file and switches to the new face by itself.
- **Watch face store.** Browse faces with previews and animations. Some faces are paid (Apple In-App Purchase; *Restore Purchases* is in Settings). A face can come in several variants (language, 12/24-hour time); the one matching your iPhone is picked automatically.
- **Editor.** Create and edit watch faces on the iPhone: styles, colors, widgets, layers, a built-in XML editor and live preview.
- **Preview before installing.** The app shows the face's preview, name, ID and size.
- **Auth key found automatically.** Choose the *Mi Fitness* folder in the Files app once; the key is re-read on every launch.
- **Remembers your band** and reconnects automatically. **Works alongside Mi Fitness.**
- **Reliable transfer.** Every part of the file is acknowledged by the band; lost parts are resent.
- **Localized:** English (default), Ukrainian, Russian. Light and dark themes.
- **Private:** no accounts, no analytics. The key is stored in the iOS Keychain and never leaves the phone. The store downloads its catalog, previews and faces from our server, which keeps only anonymous view/download counters; paid faces use Apple In-App Purchase (only the App Store transaction ID is sent for verification). See the **[Privacy Policy](https://github.com/hunt2121/bandface/blob/main/PRIVACY.md)**.

## Requirements

| | |
|---|---|
| Phone | iPhone with iOS 16 or later |
| Band | Xiaomi Smart Band 10 • 11 |
| Key | The band paired with **Mi Fitness** on the same iPhone (the app reads the band's auth key from Mi Fitness data) |

## Installation

1. Install **[TestFlight](https://apps.apple.com/app/testflight/id899247664)** from the App Store.
2. Open the **[public beta link](https://testflight.apple.com/join/GkVSBuBY)** on your iPhone and tap *Install*.

An App Store release is in preparation.

## Usage

1. **More → Key → Find automatically** → in the picker open *On My iPhone › Mi Fitness* → *Open*. The key appears with a green check mark.
2. **Home** — the app connects to your band by itself. *Choose file* → pick a face → *Install*.
3. **Store** — pick a face and install it in one tap. **Editor** — create your own.

If something goes wrong, turn on **Developer mode** in **More → Log**, repeat, and attach the copied log to an issue.

## How it works

The Bluetooth protocol lives in a separate Swift package, **[BandFaceKit](BandFaceKit)**. It was written from scratch from a code-free textual description of the protocol and refined using recordings of the band's own traffic:

- framed transport over GATT service `FE95` (TX `0x5F`, RX `0x5E`), CRC-16, per-frame acknowledgements;
- session setup and authentication with the band's auth key (HKDF/HMAC-SHA256, AES-CCM, AES-CTR);
- protobuf commands: install request, upload request, file transfer with MD5/CRC-32, install status.

## Building from source

```sh
brew install xcodegen
xcodegen generate
open BandFace.xcodeproj
```

Library tests: `swift test --package-path BandFaceKit`.

```
Sources/            the iOS app (SwiftUI)
FaceEditor/         the watch face editor
BandFaceKit/        protocol library (Swift package)
.github/workflows/  CI: library tests, TestFlight upload
```

## License

- **BandFace** — [all rights reserved](LICENSE).
- **BandFaceKit** — [all rights reserved](BandFaceKit/LICENSE).
- **Lua 5.4** (`BandFaceKit/Sources/BandLua/lua`, © Lua.org, PUC-Rio) — [MIT](BandFaceKit/Sources/BandLua/lua/LICENSE).
- The app uses only Apple system frameworks (SwiftUI, CoreBluetooth, StoreKit, CryptoKit, CommonCrypto, SQLite); there are no third-party dependencies.
- Versions before the switch to BandFaceKit (git history up to commit `67755ea`) contained code ported from Gadgetbridge and remain under **AGPL-3.0**.
- Watch face files belong to their authors. Install only faces you have the right to use.

## Disclaimer

BandFace is an independent project and is **not affiliated with, endorsed or sponsored by Xiaomi**. Xiaomi, Mi Fitness and Smart Band are trademarks of their respective owners. The software is provided "as is", without warranty — use it at your own risk.
