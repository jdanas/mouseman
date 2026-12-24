# Open-source evidence for Keychron live click travel, and Windows HID access

Researched 2026-12-24. Repository links are pinned to the commit that was read. No HID device was opened and no downloaded code was run.

Offsets are given two ways:

- **Payload offset**: report ID not counted (how WebHID and the Launcher count).
- **Windows buffer offset**: payload offset + 1, because `ReadFile`/`WriteFile` buffers start with the report ID.

## Which open-source projects talk to Keychron mice, and do they cover magnetic buttons?

### Takeaway
Yes. Three separate projects decode the same live-travel command: send report `0xB3` with payload `[0x65]`, and read a reply holding one 22-byte record per button, with live travel as a little-endian 16-bit value at record offset 10. All three derive from Keychron's Launcher JavaScript, so they confirm the reading of that code more than the hardware. The one hardware statement is a merged OpenMouse pull request saying live travel was observed on a G6 HE through a TurboLink receiver.

### Cited Findings

**Transport (well supported, including on real devices)**
- Vendor ID is `0x3434`. The collection is usage page `0xFFC1`, usage `0x01`. Output `0xB5` has a 20-byte payload and is answered on `0xB6`; output `0xB3` has a 63-byte payload and is answered on `0xB4`. — [kc-control M6 notes, L20-L45](https://github.com/YouHusam/kc-control/blob/b928ecb0b072/ref/keychron-m6-hid-api.md#L20-L45)
- A user's Windows dump of the TurboLink 8K receiver (`3434:D05A`, used with a G6 HE) lists `FFC1:0001` on interface 1 with input/output/feature lengths **64/64/0**, plus `008C:0001` on interface 2 with 33/33/0. — [krisgfx9 issue 3976](https://github.com/krisgfx9/Wireless-Device-Battery-Monitor/issues/3976)
- The G6 HE 8K on its cable (`3434:D09D`) was reported with `FFC1:0001` 64/64/0 on **interface 2** and `008C:0001` 33/33/0 on interface 3. — [krisgfx9 issue 1555](https://github.com/krisgfx9/Wireless-Device-Battery-Monitor/issues/1555)
- Older devices use interface 4 for the same collection (Linux driver for M5, M6 8K, G4, Lemokey G1 and the Ultra-Link 8K). That driver sends `0xB3 06` as an **output report** and reads `0xB4` as an ordinary input report. — [keychron-battery-dkms, L215-L240](https://github.com/csutcliff/keychron-battery-dkms/blob/e2d8f89a6d68/keychron_battery.c#L215-L240)
- Lemokey uses vendor ID `0x362D` with the same protocol (G1 `D033`, Ultra-Link `D028`). — [keychron-battery-dkms README](https://github.com/csutcliff/keychron-battery-dkms/blob/e2d8f89a6d68/README.md)
- The `0xFFC1` family uses no checksum in any implementation read. The trailing checksum `buf[63] = (0xA1 - sum) & 0xFF` belongs to the other 64-byte family. — [keychron-vial mouse protocol](https://github.com/Tymon3310/keychron-vial/blob/288daeac79e31e83df3ae8a47f0817e883356119/docs/launcher/mouse-protocol.md); the changelog of another project ties the `0xA1` sum to `8k_nordic` with report ID 0 — [keychron-mouse-suite CHANGELOG L272](https://github.com/mammadow/keychron-mouse-suite/blob/b94ffe856d66/CHANGELOG.md?plain=1#L272)

**Protocol families, chosen by collection**

| Usage page : usage | Launcher name | Framing |
|---|---|---|
| `0xFFC1:1` | `8k` (also used by 1 kHz models such as the M6) | IDs `0xB3`-`0xB6`, no checksum |
| `0x8C:1` | `1k` | 33-byte reports in the dumps above |
| `0xFF0A:1` | `4k` or `8k_nordic` | report ID 0, 64 bytes, checksum |

— [kc-control M6 notes, L27-L30](https://github.com/YouHusam/kc-control/blob/b928ecb0b072/ref/keychron-m6-hid-api.md#L27-L30), [keychron-vial mouse protocol](https://github.com/Tymon3310/keychron-vial/blob/288daeac79e31e83df3ae8a47f0817e883356119/docs/launcher/mouse-protocol.md)

**Live travel command `0x65`**
- Request: output `0xB3`, 63-byte payload, byte 0 = `0x65`, rest zero. Reply: payload `[0x65, count, records...]`, 22 bytes per record from payload offset 2. — [OpenMouse G6 HE notes](https://github.com/OpenMouse-Project/mouse-protocol/blob/da38edb512abda0cabde626f6f60c0aab914e8ae/docs/keychron-g6-he.md), [OpenMouse driver L357-L379](https://github.com/OpenMouse-Project/mouse-protocol/blob/da38edb512abda0cabde626f6f60c0aab914e8ae/src/drivers/keychron/mouse-8k-hid.ts#L357-L379), [keychron-vial L482-L517](https://github.com/Tymon3310/keychron-vial/blob/288daeac79e31e83df3ae8a47f0817e883356119/docs/launcher/mouse-protocol.md?plain=1#L482-L517), [kcrn parser L1136-L1165](https://github.com/hanzpo/kcrn/blob/f61062472863574342a016639382fd8d2d7bca87/internal/mouse/p8k.go#L1136-L1165)

| Record offset | Launcher field | Type and meaning |
|---|---|---|
| 0 | `index` | 0 = left, 2 = right |
| 1-2 | `deadBand[0..1]` | u8 each |
| 3-4 | `percentPoint[0..1]` | u8 each |
| 5-6, 7-8 | `scalePoint[0..1]` | u16 LE: actuation, release |
| 9 | `percentValue` | u8 |
| **10-11** | **`scaleValue`** | **u16 LE: current travel** |
| 12 | `triggerMode` / `rtEnable` | low nibble 1 = optical, 2 = magnetic; high nibble = rapid trigger on |
| 13-14, 15-16 | `rtValue[0..1]` | u16 LE: rapid press, rapid release |
| 17 | `adcFlag` | selects how 18-21 are read |
| 18-21 | `adc[0..1]` or `irTrigger` | flag 1: two u16 LE ADC values; flag 2: byte 18 = optical state |

- I checked this table directly in a third-party mirror of the Launcher bundle. It builds a 63-byte buffer with `[0]=101`, filters replies on `101===st[0]`, uses `sectionLength=22`, reads `scaleValue:st[12+Qt]|st[13+Qt]<<8`, and writes with `write(179, ...)`. — [mirrored main bundle](https://github.com/RaulKong878/keychron-launcher-linux/blob/de53a118969d9063c04b14a0e8b3fe758189bc39/web-bundle/main.9ac9d4627bb69ceb.js)
- The mirror is credible for the page code: its `810.819eff90b9bbaedb.js` and `common.f59398e631a24e1c.js` have the same SHA-256 values that OpenMouse recorded from the live site (`e8a66cc2...` and `fb507c91...`). The `main` bundle is a different build from the one OpenMouse examined, with the same layout. — [OpenMouse G6 HE notes](https://github.com/OpenMouse-Project/mouse-protocol/blob/da38edb512abda0cabde626f6f60c0aab914e8ae/docs/keychron-g6-he.md)
- The Launcher **polls**; it does not subscribe to a stream. The page sets `HE_INFO_POLL_INTERVAL_MS=50`, skips a poll while one is pending, while saving, while the mouse sleeps or while the page is hidden, and times out after 5 s. — [mirrored chunk 810](https://github.com/RaulKong878/keychron-launcher-linux/blob/de53a118969d9063c04b14a0e8b3fe758189bc39/web-bundle/810.819eff90b9bbaedb.js)
- Launcher default scale: actuation `min 10, max 65, 12 levels, starting at level 1`; rapid trigger `min 0, max 55, 12 levels, starting at level 0`. A model file can override it. — [mirrored common chunk](https://github.com/RaulKong878/keychron-launcher-linux/blob/de53a118969d9063c04b14a0e8b3fe758189bc39/web-bundle/common.f59398e631a24e1c.js)
- The Launcher clamps travel to 0..max and draws it as `value / max * 100` percent. In optical mode it takes "pressed" from `irTrigger`; in magnetic mode it computes "pressed" itself from travel, actuation and rapid-trigger values. — [mirrored chunk 810](https://github.com/RaulKong878/keychron-launcher-linux/blob/de53a118969d9063c04b14a0e8b3fe758189bc39/web-bundle/810.819eff90b9bbaedb.js)
- OpenMouse says the G6 model file has no scale override and that the values are "scale levels, not millimetres". — [OpenMouse G6 HE notes](https://github.com/OpenMouse-Project/mouse-protocol/blob/da38edb512abda0cabde626f6f60c0aab914e8ae/docs/keychron-g6-he.md)

**Detecting support before polling**
- Feature byte 2, bits 3 / 5 / 6 mean both / optical only / magnetic only. Before protocol version 6 it is payload byte 53 of the `0x06` status reply; from version 6 it is payload byte 12 of the `0x02` reply. — [OpenMouse G6 HE notes](https://github.com/OpenMouse-Project/mouse-protocol/blob/da38edb512abda0cabde626f6f60c0aab914e8ae/docs/keychron-g6-he.md), [driver L860-L884 and L1096-L1110](https://github.com/OpenMouse-Project/mouse-protocol/blob/da38edb512abda0cabde626f6f60c0aab914e8ae/src/drivers/keychron/mouse-8k-hid.ts#L860-L884)
- `0x02` on `0xB5` (payload `[2, workMode]`; 0 = cable, 1 = receiver) returns protocol version LE at 1-2, vendor ID at 3-4, product ID at 5-6, work mode in the low 3 bits of byte 9. — [kcrn Launcher notes, section 1.2](https://github.com/hanzpo/kcrn/blob/f61062472863574342a016639382fd8d2d7bca87/docs/research/launcher.md)
- `0x03` on `0xB5` lists what is paired to a receiver: 5-byte slots from payload offset 2 (vendor ID, product ID, state). — [kcrn Launcher notes](https://github.com/hanzpo/kcrn/blob/f61062472863574342a016639382fd8d2d7bca87/docs/research/launcher.md)
- Product IDs OpenMouse lists as HE mice: G3 HE `D074`, `D083`, `D0A3`; G4 HE `D080`; T1 HE `D084`; G6 HE 8K `D086`, `D09D`, `D0A2`; G5 HE `D087`; M6 HE 8K `D08A`; G10 HE `D08C`; M8 HE `D091`; G9 HE 8K `D092`. Only the M6 (`D060`) row is marked confirmed on hardware. — [OpenMouse model table L60-L120](https://github.com/OpenMouse-Project/mouse-protocol/blob/da38edb512abda0cabde626f6f60c0aab914e8ae/src/keychron/index.ts#L60-L120)

**Related reports to recognise**
- `0x55` on `0xB3` **writes** the same records; it is acknowledged with `[0xE4, status, 0x55]`. A viewer never needs it. — [OpenMouse G6 HE notes](https://github.com/OpenMouse-Project/mouse-protocol/blob/da38edb512abda0cabde626f6f60c0aab914e8ae/docs/keychron-g6-he.md)
- Unsolicited reports exist: `0xE1` light, `0xE2` base status, `0xE5` profile, and `[0xE3, 3, buttonIndex, triggerMode]`. The last carries no travel value. — [mirrored main bundle](https://github.com/RaulKong878/keychron-launcher-linux/blob/de53a118969d9063c04b14a0e8b3fe758189bc39/web-bundle/main.9ac9d4627bb69ceb.js), [kcrn Launcher notes, section 1.7](https://github.com/hanzpo/kcrn/blob/f61062472863574342a016639382fd8d2d7bca87/docs/research/launcher.md?plain=1#L558-L562)

**Hardware evidence for travel**
- "the G6 HE connected through TurboLink was observed in OpenMouse with live travel and receiver firmware/button settings reported." Physical writes were not validated. — [OpenMouse mouse-protocol PR 309](https://github.com/OpenMouse-Project/mouse-protocol/pull/309)
- The project's own document still says wired and receiver operation "require hardware validation". — [OpenMouse G6 HE notes](https://github.com/OpenMouse-Project/mouse-protocol/blob/da38edb512abda0cabde626f6f60c0aab914e8ae/docs/keychron-g6-he.md)
- The `0xFFC1` transport itself worked on Windows with a G6 HE 8K on TurboLink (battery read as 22%). — [OpenMouse-Bridge PR 123](https://github.com/OpenMouse-Project/OpenMouse-Bridge/pull/123)

### Inferences
- **Windows buffers (derived by adding the report ID, not captured).** Write 64 bytes: `B3 65 00 ...`. Expect 64 bytes back: `[0]=B4, [1]=65, [2]=count`. Record *i* starts at `3 + 22*i`. For two buttons: index at 3 and 25, travel at 13-14 and 35-36, mode at 15 and 37, ADC flag at 20 and 42.
- Reply ID `0xB4` for `0x65` is stated by OpenMouse and matches hardware-tested `0x06`, but the Launcher code does not check the ID. Match on `[1]==0x65` as well.
- Find the button by the index byte, not by position. Match the device by usage page and usage, not interface number: that number is 1, 2 or 4 on different devices.
- Displayed percentage = travel / 65 is the Launcher's default convention, not a physical measurement.
- `0xE3 03` looks like a notice that a button's optical/magnetic mode changed, because it carries `triggerMode`. kcrn instead labels it "HE button trigger". Treat its meaning as unsettled.
- Agreement between OpenMouse, keychron-vial and kcrn is not three independent measurements. All read the same vendor code.

### Gaps
- No raw USB capture of a `0x65` exchange was found. First bytes from the real mouse should be compared with the table.
- Millimetres per scale unit are not documented in any source read. Do not display mm.
- The meaning of `deadBand`, `percentPoint`, `percentValue` and the two ADC values is known only from their names.
- Whether the mouse answers faster than every 50 ms, how that affects 8 kHz polling or battery, and the added delay through a receiver: no source.
- Keychron's own G6 HE brief returned HTTP 429, so switch travel specifications were not checked.
- Licence note: OpenMouse mouse-protocol is AGPL-3.0. No root licence file was found for keychron-vial or kcrn. Use them as documentation of facts; do not copy code.

## Which commands report real-time travel or calibration in Keychron's QMK and MKF keyboard firmware?

### Takeaway
Command `0xA9 0x30` reports one key's travel per request over 32-byte raw HID with no report ID. This is first-party source code, but for keyboards only.

### Cited Findings
- Channel: usage page `0xFF60`, usage `0x61`. — [usb_descriptor_common.h L28-L33](https://github.com/Keychron/qmk_firmware/blob/bc56b3c611dcc1a8ed9a2acb8bdc4da5e1a80c27/tmk_core/protocol/usb_descriptor_common.h#L28-L33). Report size 32 bytes. — [usb_descriptor.h L317](https://github.com/Keychron/qmk_firmware/blob/bc56b3c611dcc1a8ed9a2acb8bdc4da5e1a80c27/tmk_core/protocol/usb_descriptor.h#L317)
- `0xA9` (`KC_ANALOG_MATRIX`) is the first byte. — [keychron_raw_hid.c L38](https://github.com/Keychron/qmk_firmware/blob/bc56b3c611dcc1a8ed9a2acb8bdc4da5e1a80c27/keyboards/keychron/common/keychron_raw_hid.c#L38). The second byte is the sub-command. — [analog_matrix.c L79-L101](https://github.com/Keychron/qmk_firmware/blob/bc56b3c611dcc1a8ed9a2acb8bdc4da5e1a80c27/keyboards/keychron/common/analog_matrix/analog_matrix.c#L79-L101)

| Command | Request | Reply |
|---|---|---|
| `0x30` get real-time travel | `[A9, 30, row, col]` | see below |
| `0x40` calibrate (changes state) | `[A9, 40, state]`; accepts 2 = manual zero, 4 = save and exit | `[2]` = 0 ok, 1 failed |
| `0x41` get calibration state | `[A9, 41]` | `[2]` calibrated, `[3]` state, then 3 bytes per row |
| `0x42` get calibrated value | `[A9, 42, row, col]` | `[4]` status, `[5-6]` zero, `[7-8]` full, `[9-12]` float scale |

- `0x30` reply in the `hall_effect_playground` branch: `[2]` status, `[3]` row, `[4]` col, `[5]` travel / 6, `[6]` raw travel, `[7-8]` ADC LE, `[9-10]` zero-travel ADC LE, `[11-12]` full-travel ADC LE, `[13]` = `0x11` pressed or `0x10` released. — [get_realtime_travel L791-L812](https://github.com/Keychron/qmk_firmware/blob/bc56b3c611dcc1a8ed9a2acb8bdc4da5e1a80c27/keyboards/keychron/common/analog_matrix/analog_matrix.c#L791-L812), [dispatch L867-L982](https://github.com/Keychron/qmk_firmware/blob/bc56b3c611dcc1a8ed9a2acb8bdc4da5e1a80c27/keyboards/keychron/common/analog_matrix/analog_matrix.c#L867-L982)
- The `2025q3` branch has the same function body. — [analog_matrix.c L786-L807](https://github.com/Keychron/qmk_firmware/blob/57e682caa0a821e6de1b589e6f983f266151ab02/keyboards/keychron/common/analog_matrix/analog_matrix.c#L786-L807)
- **MKF differs.** In Keychron's newer magnetic keyboard firmware, bytes 5-6 are one 16-bit LE value (travel / scale), not two separate values. — [MKF analog_matrix.c L1374-L1399](https://github.com/Keychron/MKF/blob/71e2112cfa356233c8bace7a2243933a34f1b5f8/apps/hpm_magnetic_keyboard/software/application/keychron/analog_matrix/analog_matrix.c#L1374-L1399)
- Units: actuation points are commented as 0.1 mm. — [analog_matrix_type.h L78-L100](https://github.com/Keychron/qmk_firmware/blob/bc56b3c611dcc1a8ed9a2acb8bdc4da5e1a80c27/keyboards/keychron/common/analog_matrix/analog_matrix_type.h#L78-L100). `FULL_TRAVEL_UNIT` is 40 and `TRAVEL_SCALE` is 6. — [analog_matrix.h L26 and L78](https://github.com/Keychron/qmk_firmware/blob/bc56b3c611dcc1a8ed9a2acb8bdc4da5e1a80c27/keyboards/keychron/common/analog_matrix/analog_matrix.h#L26)

### Inferences
- In QMK, byte 5 is in 0.1 mm steps and byte 6 in 1/60 mm steps, with about 4.0 mm full travel. This follows from the constants; the function has no unit comment.

### Gaps
- None that affect the mouse feature.

## Do the mice share the keyboard protocol?

### Takeaway
No. The magnetic mice use a separate command set on a different collection. Keyboard bytes must not be sent to a mouse.

### Cited Findings

| | Keyboards | Magnetic mice |
|---|---|---|
| Collection | `0xFF60:0x61` | `0xFFC1:0x01` |
| Reports | 32 bytes, no ID | 63-byte payload, IDs `0xB3`/`0xB4` |
| Travel command | `A9 30 row col`, one key | `65`, all magnetic buttons |
| Travel unit | 0.1 mm steps | scale 0-65 |

— [Keychron QMK source](https://github.com/Keychron/qmk_firmware/blob/bc56b3c611dcc1a8ed9a2acb8bdc4da5e1a80c27/keyboards/keychron/common/analog_matrix/analog_matrix.c#L791-L812), [OpenMouse G6 HE notes](https://github.com/OpenMouse-Project/mouse-protocol/blob/da38edb512abda0cabde626f6f60c0aab914e8ae/docs/keychron-g6-he.md)

- Keychron's open mouse firmware, ZGM, has no firmware source yet. The repository's 9 files are policy files, a README and a website. — [Keychron/zgm](https://github.com/Keychron/zgm)
- The exception among pointing devices is the Nape Pro trackball, which uses the keyboard-style raw HID protocol rather than this one. — [OpenMouse driver comment L147-L153](https://github.com/OpenMouse-Project/mouse-protocol/blob/da38edb512abda0cabde626f6f60c0aab914e8ae/src/drivers/keychron/mouse-8k-hid.ts#L147-L153)
- G6 HE hardware per Keychron's design files: PixArt PAW3955 sensor, "MagOptic adjustable-actuation switch", up to 8000 Hz. — [Keychron G6 HE hardware README](https://github.com/Keychron/Keychron-Keyboards-Hardware-Design/blob/main/Mice/G6%20HE/README.md)

### Inferences
- The Launcher name `8k_nordic` suggests a Nordic-based platform for some other models. It says nothing certain about the HE mice.

### Gaps
- The microcontroller and any OEM vendor SDK behind the HE mice were not identified.
- No first-party mouse source exists to confirm the `0x65` layout. Keychron's planned ZGM release may change that.

## What does a native Windows app need to read this collection beside the browser and the mouse driver?

### Takeaway
Open the `0xFFC1:0x01` collection with read/write access and both share flags, use overlapped I/O, and always transfer the exact lengths from `HIDP_CAPS`. Sharing with the browser works in practice, but each program sees the other's replies, so replies must be matched carefully.

### Cited Findings

**Finding and opening**
- Sequence: `HidD_GetHidGuid`, `SetupDiGetClassDevs` with `DIGCF_PRESENT` and `DIGCF_DEVICEINTERFACE`, `SetupDiEnumDeviceInterfaces`, `SetupDiGetDeviceInterfaceDetail`, then `CreateFile` on `DevicePath`. — [Microsoft: Finding and opening a HID collection](https://learn.microsoft.com/en-us/windows-hardware/drivers/hid/finding-and-opening-a-hid-collection)
- HIDAPI uses the `CM_Get_Device_Interface_List` alternative, and opens with access 0 while enumerating. — [HIDAPI windows/hid.c L849-L900](https://github.com/libusb/hidapi/blob/2df47a9c5eb9e8d2ebd39aa2db9a64591eb2fff3/windows/hid.c#L849-L900)
- Each top-level collection gets its own device object, so the vendor collection opens separately from the mouse. — [Microsoft: Top-level collections](https://learn.microsoft.com/en-us/windows-hardware/drivers/hid/top-level-collections)
- Windows opens mouse (`0x0001:0x0001-0x0002`) and keyboard collections exclusively. The vendor page is not in that table. — [Microsoft: HID architecture](https://learn.microsoft.com/en-us/windows-hardware/drivers/hid/hid-architecture)
- `HidP_GetCaps` gives usage page, usage and the three report lengths. The lengths include the report ID byte, which is zero when IDs are unused. — [Microsoft: HIDP_CAPS](https://learn.microsoft.com/en-us/windows-hardware/drivers/ddi/hidpi/ns-hidpi-_hidp_caps)

**Share modes**
- Chromium opens HID devices with `FILE_SHARE_READ | FILE_SHARE_WRITE` and `FILE_FLAG_OVERLAPPED`, trying read/write, then read, then no access. — [Chromium hid_service_win.cc L705-L725](https://github.com/chromium/chromium/blob/320d40ac8733c3e43560bf01eecbc6ff05274b6f/services/device/hid/hid_service_win.cc#L705-L725)
- HIDAPI uses the same share and overlapped flags. — [HIDAPI L363-L378](https://github.com/libusb/hidapi/blob/2df47a9c5eb9e8d2ebd39aa2db9a64591eb2fff3/windows/hid.c#L363-L378)

**Writing**
- Use `WriteFile` for continuous output reports. `HidD_SetOutputReport` is only for setting current state, and some devices stop responding to it. — [Microsoft: Sending HID reports](https://learn.microsoft.com/en-us/windows-hardware/drivers/hid/sending-hid-reports)
- The buffer must be the length of the longest output report plus the ID, even for a shorter report. HIDAPI zero-pads. — [HIDAPI L1100-L1123](https://github.com/libusb/hidapi/blob/2df47a9c5eb9e8d2ebd39aa2db9a64591eb2fff3/windows/hid.c#L1100-L1123). Chromium pads the same way. — [hid_connection_win.cc L183-L206](https://github.com/chromium/chromium/blob/320d40ac8733c3e43560bf01eecbc6ff05274b6f/services/device/hid/hid_connection_win.cc#L183-L206)
- The user dumps show feature length 0 on this collection, so `HidD_SetFeature`/`HidD_GetFeature` do not apply. — [krisgfx9 issue 3976](https://github.com/krisgfx9/Wireless-Device-Battery-Monitor/issues/3976), [issue 1555](https://github.com/krisgfx9/Wireless-Device-Battery-Monitor/issues/1555)

**Reading**
- Use `ReadFile`. `HidD_GetInputReport` can lose reports when used continuously, and some devices stop responding to it. Overlapped I/O is optional and allows more than one outstanding read. — [Microsoft: Obtaining HID reports](https://learn.microsoft.com/en-us/windows-hardware/drivers/hid/obtaining-hid-reports)
- The input queue is a ring buffer; reports are lost if they are not read fast enough. — [Microsoft: IOCTL_GET_NUM_DEVICE_INPUT_BUFFERS](https://learn.microsoft.com/en-us/windows-hardware/drivers/ddi/hidclass/ni-hidclass-ioctl_get_num_device_input_buffers). The default is 32 reports, minimum 2, maximum 512. — [Microsoft: HidD_SetNumInputBuffers](https://learn.microsoft.com/en-us/windows-hardware/drivers/ddi/hidsdi/nf-hidsdi-hidd_setnuminputbuffers)

**Two programs at once**
- "Sharing mode allows multiple applications to access a device." — [Microsoft: HID architecture](https://learn.microsoft.com/en-us/windows-hardware/drivers/hid/hid-architecture)
- On these mice: "Both apps can talk to the mouse at the same time and see each other's replies." The author advises closing the Launcher tab. — [kc-control README L68-L70](https://github.com/YouHusam/kc-control/blob/b928ecb0b072/README.md?plain=1#L68-L70)
- A second Windows tool says it and the Launcher can run at the same time. — [keychronappprofiles README L109](https://github.com/deregges/keychronappprofiles/blob/5393f5035ab0/README.md?plain=1#L109)
- "The receiver answers one request at a time." That suite guards access with the mutex `Local\KeychronVendorHidIoMutex` and asks other tools to use it. — [keychron-mouse-suite protocol notes](https://github.com/mammadow/keychron-mouse-suite/blob/b94ffe856d66/docs/protocol.md)
- Wine's reimplementation creates a separate report queue for each opened handle. — [Wine commit 3a3e0ed](https://github.com/wine-mirror/wine/commit/3a3e0ed2e9525667b9839ea2f218183182350022)

### Inferences
- Every open handle most likely receives its own copy of every input report. The kc-control statement and Wine's behaviour support this. No Microsoft page read states it outright.
- If the Launcher page is open, its own 50 ms polling will put extra `0x65` replies in our queue. They carry the same data, so a viewer can accept them. Do not count replies as a measure of our own rate.
- Skip input reports that do not match, because battery, profile and light notices share the queue. Keep one request in flight, with a timeout.
- Read-only safety: `0x65`, `0x02`, `0x03` and `0x06` are the only commands a viewer needs. Never send `0x55`, `0x0F` (factory reset) or anything on report `0xB2` (firmware update).

### Gaps
- No Microsoft statement was found on per-handle delivery of input reports. A two-reader test on the real device would settle it.
- Behaviour when two programs send `0x65` at nearly the same moment is not documented.
