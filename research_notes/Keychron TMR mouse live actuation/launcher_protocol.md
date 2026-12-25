# Keychron Launcher: live click travel on magnetic (HE / "MagOptic") mice

Source build: launcher.keychron.com as served 2026-12-24 (Last-Modified 2026-12-23), read as text only, no device touched. launcher.lemokey.com served the same `main` and `runtime` hashes, so it is the same app. "@N" is a character offset in the minified file. Unless marked "Inferred", everything under Cited Findings was read directly in code or data.

Source files: [main.js](https://launcher.keychron.com/main.2d7a5d60c8ca9505.js) (HID protocol) · [429.js](https://launcher.keychron.com/429.b1bdc9f7e1562114.js) (HE page UI) · [common.js](https://launcher.keychron.com/common.bb46259e929c54f2.js) (level tables, trigger maths) · [en-US.json](https://launcher.keychron.com/static/i18n/en-US.json) (labels)

**Offset convention:** every byte offset below EXCLUDES the HID report ID (WebHID strips it). In a Windows ReadFile/WriteFile buffer, byte 0 is the report ID, so add 1 to each offset.

## 1. Which HID interface and reports are used?

### Takeaway
HE mice use the "8k" protocol: vendor collection usage page 0xFFC1, usage 0x01, VID 0x3434. Requests are OUTPUT reports, answers are INPUT reports. No feature reports, no checksum, no handshake.

### Cited Findings
- Collection filter table: (0xFF60, 0x61) keyboard; (0xFFC1, 0x01) mouse; (0xFF0A, 0x01) 4K / Nordic mouse; (0x008C, 0x01) 1K mouse/bridge. — [main.js, requestDevice @2144580, getDeviceInfo @2146880](https://launcher.keychron.com/main.2d7a5d60c8ca9505.js)
- A device with the 0xFFC1 collection is assigned protocol "8k", unless its product JSON has a `protocol` field. — [main.js, createByMouse @2152201](https://launcher.keychron.com/main.2d7a5d60c8ca9505.js). None of the HE product JSONs fetched has that field. — [example: G6 HE JSON](https://launcher.keychron.com/static/device/875876486/json/v3.json)
- Output reports for "8k": report ID 0xB3 (179) with a 63-byte payload, and report ID 0xB5 (181) with a 20-byte payload. Payload byte 0 is the command. Unused bytes are 0. — [main.js, classes V, k, Bt, bn @733600-822900](https://launcher.keychron.com/main.2d7a5d60c8ca9505.js)
- The app listens to every input report on that handle and matches on payload byte 0 (command echo). It never reads the report ID. — [main.js, module 61892 @945900](https://launcher.keychron.com/main.2d7a5d60c8ca9505.js)
- Write acknowledgements and unsolicited reports, by payload byte 0. — [main.js, class Se @763900 and setters](https://launcher.keychron.com/main.2d7a5d60c8ca9505.js)
  - 0xE4: ack; byte 1 = status (0 is treated as success by some setters), byte 2 = acknowledged command.
  - 0xE2: status push; byte 1 work mode, 2 connected (1 = yes), 3 power state, 4 battery, 5 DPI level, 6 polling level, 7 DPI level count.
  - 0xE3 with byte 1 = 3: trigger mode changed; byte 2 button index, byte 3 trigger mode.
  - 0xE5: profile changed; byte 1 = current profile. 0xE1: lighting.
- Wired: plain fire-and-listen writes. Wireless (workMode 1): same commands and report IDs on the receiver's own HID handle, but one command outstanding at a time, resent after 1000 ms without any input report, up to 3 retries. Any input report releases the queue. — [main.js, module 5497 and classes Ke / Ze @946000-947900](https://launcher.keychron.com/main.2d7a5d60c8ca9505.js)
- Finding the mouse behind an 8K receiver: send report 0xB5, 20 bytes, byte 0 = 0x03. Reply byte 0 = 0x03, byte 1 = count, then 5-byte records from offset 2: VID (LE16), PID (LE16), state (1 = active). — [main.js, class us/ns @816669, getKReciverState @2155900](https://launcher.keychron.com/main.2d7a5d60c8ca9505.js)
- Keychron says to connect by cable or 2.4 GHz, and that "some models only support a wired connection" with Launcher (paraphrased in part). — [Keychron G6 HE guide](https://www.keychron.com/blogs/news/how-to-customize-the-g6-he-in-keychron-launcher)
- Receiver products listed: Turbo-Link 8K 0xD05A, Ultra-Link 8K 0xD05B and 0xD078, Turbo-Link SE 8K 0xD05C. — [product API, example](https://launcher.keychron.com/vapi/v2/product/875876442)

### Inferences
- Windows: open the HID interface whose HIDP_CAPS is UsagePage 0xFFC1, Usage 1. The WriteFile buffer is [report ID][payload] padded to OutputReportByteLength (expected 64, from 1 + 63). Take the real length from HIDP_CAPS.
- Match replies by payload byte 0, whatever the input report ID. Shared access matters: a Launcher tab open at the same time would also send requests and see the same replies.

### Gaps
- Input report ID and input report length on HE mice are not visible in the JS. The built-in M6 8K demo device emits 64-byte payloads, but that is a mock, not proof. Read them from HIDP_CAPS / the first ReadFile byte.
- No code says which HE models work wirelessly with Launcher.

## 2. How does the app decide a mouse has magnetic buttons?

### Takeaway
By a capability bit reported by the mouse, not by a model list or JSON flag.

### Cited Findings
- Query A: report 0xB3, 63 bytes, byte 0 = 0x06. Reply byte 0 = 0x06; byte 1 current profile; byte 19 battery (low 7 bits) and charging (bit 7); byte 53 = feature2Flag (old location). — [main.js, class V @733600](https://launcher.keychron.com/main.2d7a5d60c8ca9505.js)
- Query B: report 0xB5, 20 bytes, byte 0 = 0x02, byte 1 = work mode (0 wired, 1 wireless). Reply byte 0 = 0x02; bytes 1-2 protocol version LE16; 3-4 VID LE16; 5-6 PID LE16; 7-8 receiver firmware version; byte 9 low 3 bits = work mode; bytes 11, 12, 13, 15, 16 = feature1..feature5 flags. — [main.js, class k @725604](https://launcher.keychron.com/main.2d7a5d60c8ca9505.js)
- feature2Flag comes from reply B byte 12 if version >= 6, otherwise from reply A byte 53. — [main.js, class V](https://launcher.keychron.com/main.2d7a5d60c8ca9505.js)
- triggerSenseSupport, first match wins: bit 3 = "ALL" (optical and magnetic), bit 5 = "LIGHT" (optical only), bit 6 = "MAGNETIC" (magnetic only). None set: the HE page is hidden. — [main.js @735822, @2341012](https://launcher.keychron.com/main.2d7a5d60c8ca9505.js)
- Haptic motor support: feature4Flag bit 2, only when version >= 6. — [main.js @735822](https://launcher.keychron.com/main.2d7a5d60c8ca9505.js)
- Mice named "HE" in the public product API (all VID 0x3434; I looked up PIDs 0xD030-0xD0BF only): G3 HE 0xD074, 0xD083, 0xD0A3; G13 HE 8K 0xD07A, 0xD08B; G24 HE Haptic 8K 0xD07D; G4 HE 0xD080; T1 HE 0xD084, 0xD0A8; G6 HE 8K 0xD086, 0xD09D; G5 HE 0xD087; M6 HE 8K 0xD08A; G10 HE 0xD08C; M3 HE 8K 0xD08D; T2 HE 0xD090; M8 HE 0xD091; G9 HE 8K 0xD092; G7 HE 8K 0xD094; G25 HE 0xD0A5; G1 HE 8K 0xD0A6. — [product API, example 0xD086](https://launcher.keychron.com/vapi/v2/product/875876486)
- URL patterns: product `vapi/v2/product/{id}`, definition `static/device/{id}/json/v3.json`, id = VID * 65536 + PID. — [main.js @1557535, @2202537](https://launcher.keychron.com/main.2d7a5d60c8ca9505.js)
- Keychron describes the G6 HE MagOptic switch as optical triggering plus Hall Effect magnetic sensing. — [Keychron guide](https://www.keychron.com/blogs/news/how-to-customize-the-g6-he-in-keychron-launcher)

### Inferences
- "HE" in the name is a naming match only. The capability bit is the real test, and it also covers models outside my PID range.

### Gaps
- "TMR" does not appear in any JS file of the app, nor for mice in the Keychron pages I read. I found no source saying a Keychron mouse uses TMR. The protocol does not expose the sensor type.
- Lemokey mice (other VIDs/PIDs) were not enumerated.

## 3. What starts and stops the live travel, and what are the bytes?

### Takeaway
There is no stream and no start/stop command. Launcher polls one read command, 0x65, every 50 ms. The reply holds both live travel and the current settings for both buttons.

### Cited Findings
- **Request:** output report ID 0xB3, 63-byte payload: `65 00 00 ... 00`. — [main.js, class Bt.get @818916](https://launcher.keychron.com/main.2d7a5d60c8ca9505.js)
- **Reply:** payload byte 0 = 0x65, byte 1 = number of button records, then 22-byte records starting at offset 2. All 16-bit values are little-endian. — [main.js, class Bt.get](https://launcher.keychron.com/main.2d7a5d60c8ca9505.js)

| Offset in record | Abs. offset, record 0 | Abs. offset, record 1 | Field |
|---|---|---|---|
| 0 | 2 | 24 | button index (0 = left, 2 = right) |
| 1-2 | 3-4 | 25-26 | deadBand[0], deadBand[1] (u8 each) |
| 3-4 | 5-6 | 27-28 | percentPoint[0], [1] (u8) |
| 5-6 | 7-8 | 29-30 | scalePoint[0]: actuation point (u16) |
| 7-8 | 9-10 | 31-32 | scalePoint[1]: second point (u16) |
| 9 | 11 | 33 | percentValue: live value, percent (u8) |
| **10-11** | **12-13** | **34-35** | **scaleValue: live travel (u16)** |
| 12 | 14 | 36 | low nibble triggerMode (1 optical, 2 magnetic); high nibble rtEnable |
| 13-14 | 15-16 | 37-38 | rtValue[0]: rapid trigger press (u16) |
| 15-16 | 17-18 | 39-40 | rtValue[1]: rapid trigger release (u16) |
| 17 | 19 | 41 | adcFlag: says what the next bytes hold |
| 18-19 | 20-21 | 42-43 | adcFlag 1: raw ADC 0 (u16). adcFlag 2: byte 18 = irTrigger (1 = optical beam triggered) |
| 20-21 | 22-23 | 44-45 | adcFlag 1: raw ADC 1 (u16) |

- UI keeps only records with index 0 or 2. — [429.js, syncHeState](https://launcher.keychron.com/429.b1bdc9f7e1562114.js)
- Poll loop: 50 ms timer (HE_INFO_POLL_INTERVAL_MS), skipped while a request is in flight; 5 s timeout. Polling stops when the page is hidden, the mouse sleeps, or settings are being saved. — [429.js, fetchHeInfo / updatePollingState](https://launcher.keychron.com/429.b1bdc9f7e1562114.js)
- The app's only write to HE settings is command 0x55 (report 0xB3): byte 1 = count, same record layout up to record offset 16; ack is 0xE4 with byte 2 = 0x55. A live view does not need it. — [main.js, class Bt.set](https://launcher.keychron.com/main.2d7a5d60c8ca9505.js)
- "1k" and "4k" protocol mice are explicitly unsupported for this command. — [main.js, class an @820589](https://launcher.keychron.com/main.2d7a5d60c8ca9505.js)

### Inferences
- 0x65 looks like a pure read: no start, stop, unlock or restore step surrounds it in the app.
- 20 samples/s will miss parts of fast clicks. Polling faster by sending the next request when the reply arrives should work, but no code demonstrates a safe upper rate.
- 1K-rate HE mice (T1 HE, T2 HE) list maxReportRate 1000 but should still be "8k" protocol if they expose 0xFFC1; the names of the protocol and the polling rate are unrelated.

### Gaps
- Firmware behaviour is not visible. Keychron's announced open mouse firmware repository holds only scaffolding, no source yet. — [Keychron/zgm](https://github.com/Keychron/zgm)
- Not verified against real hardware.

## 4. Units, full travel, actuation, rapid trigger, dead zones

### Takeaway
Travel runs 0-65, very probably hundredths of a millimetre (0.65 mm). Launcher shows levels 1-12, never millimetres. The "pressed" state in magnetic mode is computed by the app, not reported by the mouse.

### Cited Findings
- Defaults: travel min 10, max 65, 12 levels starting at 1, giving 10, 15, 20 ... 60, 65. Rapid trigger min 0, max 55, 12 levels starting at 0 (0 = off), giving 0, 5 ... 55. — [common.js, module 21163](https://launcher.keychron.com/common.bb46259e929c54f2.js)
- A product JSON may override these through an `he` object (`travel` / `rt`: min, max, levelCount, levelStart, values). None of the 21 HE mouse JSONs I fetched has one, so all use the defaults. — [common.js d8](https://launcher.keychron.com/common.bb46259e929c54f2.js), [G6 HE JSON](https://launcher.keychron.com/static/device/875876486/json/v3.json)
- Live travel is clamped to 0..max. Level = nearest table value. — [429.js, clampTravelRange](https://launcher.keychron.com/429.b1bdc9f7e1562114.js), [common.js UR/XI](https://launcher.keychron.com/common.bb46259e929c54f2.js)
- Actuation point = scalePoint[0]. When saving, the app sets scalePoint[1] = max(5, actuation - 10). — [429.js, onTriggerSliderValueChange](https://launcher.keychron.com/429.b1bdc9f7e1562114.js)
- Rapid trigger is on when rtEnable = 1 and triggerMode = 2. The UI writes the same value to press and release, and caps it at max travel minus actuation. — [429.js, applyRtValue / getRtMax](https://launcher.keychron.com/429.b1bdc9f7e1562114.js)
- Pressed state, optical mode: irTrigger == 1. — [429.js, syncHeState](https://launcher.keychron.com/429.b1bdc9f7e1562114.js)
- Pressed state, magnetic mode without RT: travel >= actuation. — [common.js, class QS](https://launcher.keychron.com/common.bb46259e929c54f2.js)
- Magnetic mode with RT, a small state machine: idle -> pressed at travel >= actuation; while pressed, track the peak; release when travel <= peak - release distance (still deeper than actuation) or travel <= actuation; after an RT release, track the lowest point and press again at travel >= lowest + press distance. — [common.js, calcRtInvoke](https://launcher.keychron.com/common.bb46259e929c54f2.js)
- Keychron states 12 actuation steps within 0.65 mm of total travel and 11 rapid trigger steps for the G6 HE. — [Keychron guide](https://www.keychron.com/blogs/news/how-to-customize-the-g6-he-in-keychron-launcher)

### Inferences
- 1 unit = 0.01 mm: the code's maximum of 65 matches Keychron's 0.65 mm, and steps of 5 match 0.05 mm. The code itself never names a unit.
- scalePoint[1] is probably the release (reset) point: always 0.10 mm shallower. The app never displays it.
- Two quirks in the app's state machine, not to copy blindly: falling through the actuation point reports "pressed" for one more sample, and after an RT release it never returns to idle, so a later press from rest triggers at the RT distance instead of the actuation point.
- App-computed state is only an estimate at 20 Hz. The real click from Windows raw input is better evidence of an actual click.

### Gaps
- deadBand and percentPoint are read and written back unchanged but never used or shown. Their units and meaning are unknown.
- The meaning of the two raw ADC values is not stated.

## 5. What does the UI look like?

### Takeaway
Per card: a vertical travel bar combined with the actuation slider, plus a 3-second scrolling travel graph with a dashed actuation line. One shared card by default, or separate left and right cards.

### Cited Findings
- Page title "Mouse Button Trigger Settings"; switch "Independent left/right buttons"; card titles "Mouse Buttons", or "Left button" / "Right button". Mode tabs "Optical" / "Magnetic" show only for "ALL" mice. In shared mode the display uses the deeper of the two buttons. — [429.js](https://launcher.keychron.com/429.b1bdc9f7e1562114.js), [en-US.json](https://launcher.keychron.com/static/i18n/en-US.json)
- It switches to separate cards by itself if the two buttons differ in mode, actuation or RT. — [429.js, updateDistinguishState](https://launcher.keychron.com/429.b1bdc9f7e1562114.js)
- Actuation slider ("Actuations"): vertical, shallow at top, "Deep" at bottom. The live fill grows downward from the top with travel: light grey (#C9C9C9 dark theme), turning purple #984DFF when pressed. Handle shows the level number. Zones: levels 1-3 "Easy to trigger" red #F54242, 4-7 "Recommend" green #11C468, 8-12 "Hard to trigger" orange #FA8328. — [429.js, he-slider](https://launcher.keychron.com/429.b1bdc9f7e1562114.js), [main.js theme @2212552](https://launcher.keychron.com/main.2d7a5d60c8ca9505.js)
- The slider fill interpolates between levels, so the first level (10 units) sits at 0%: travel under 0.10 mm shows no fill. — [429.js, getValuePercent](https://launcher.keychron.com/429.b1bdc9f7e1562114.js)
- Graph ("Live travel"): canvas, last 3000 ms, redrawn every animation frame, newest at the right edge, deeper = lower. Gridlines at 0 and at even levels only (2, 4 ... 12), which are labelled. Dashed purple line [6,4] at the actuation point. Trace is white (dark theme), 2 px; pressed parts are purple, with a 28% opacity purple fill between the actuation line and the trace. Its axis does show 0-10 units, as the first level step. — [429.js, he-scope draw](https://launcher.keychron.com/429.b1bdc9f7e1562114.js)
- Readouts: "Level" + current level ("--" below 5 units), "Actuation: level N", "N clicks" (click to reset), idle text "Press a mouse button to try it". Idle means no press and no depth above 1 unit within 3 s. Samples older than 5 s clear the graph. — [429.js, he-scope](https://launcher.keychron.com/429.b1bdc9f7e1562114.js), [en-US.json](https://launcher.keychron.com/static/i18n/en-US.json)
- Optical mode replaces travel with an ON/OFF square wave titled "Optical signal" and a "Hold" / "Last hold" time in ms. — [429.js](https://launcher.keychron.com/429.b1bdc9f7e1562114.js)
- Rapid Trigger slider sits beside it (0 shown as "OFF"); a "Haptic Feedback" slider appears if the motor bit is set. — [429.js](https://launcher.keychron.com/429.b1bdc9f7e1562114.js)

### Inferences
- In optical mode the travel value may still arrive, but Launcher does not display it. A native view should say that live travel needs magnetic mode.

### Gaps
- Layout was reconstructed from code and labels, not from a screenshot with a connected mouse.

## 6. Suggested read-only sequence for a native app

### Takeaway
Three read commands are enough; nothing needs to be written to the mouse's settings.

### Cited Findings
- All steps restate sections 1-4. — [main.js](https://launcher.keychron.com/main.2d7a5d60c8ca9505.js)

### Inferences
1. Find VID 0x3434 interfaces with usage page 0xFFC1, usage 1. Read report lengths from HIDP_CAPS.
2. If it is a receiver PID, send `B5 03` and pick the record with state 1.
3. Send `B5 02 <workMode>`, and `B3 06` if version < 6. Check feature2Flag bits 3, 5, 6.
4. Loop: send `B3 65`, wait for a reply whose payload byte 0 is 0x65, parse, repeat at about 50 ms. Keep one request in flight; time out and retry after about 1 s on wireless.
5. Validate: byte 1 at most 2, index 0 or 2, buffer long enough for 2 + 22 * count.

(Byte strings here start with the report ID, and are zero-padded.)

### Gaps
- Needs one test on a real HE mouse to confirm report lengths, input report ID and the achievable poll rate.
