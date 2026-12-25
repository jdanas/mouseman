# Keychron magnetic-click mice and the Launcher's live actuation page (as of 24 December 2026)

Source conditions: Keychron product and landing pages for individual mice (G6 HE, G24 HE, G5 HE, M8 HE, T1 HE, G3 HE) returned HTTP 429 to every attempt, so they were not read. Keychron facts below come from Keychron's own blog articles and MagOptic page, which were read in full, and from screenshots in those articles, which were viewed directly. TechPowerUp, TechSpot, inet.se and thinkcomputers returned HTTP 403; anything from them is marked "search result only".

## Which Keychron/Lemokey mice have TMR or magnetic main buttons?

### Takeaway
Keychron's magnetic mice use **Hall effect sensing, not TMR**. No source describes any Keychron or Lemokey mouse as TMR. The confirmed "MagOptic" (optical + Hall) models are the G6 HE, G3 HE 8K and T1 HE trackball. The G24 HE Haptic is Hall plus a motor. The G5 HE and M8 HE are also sold as HE models, but their specs could not be verified first-hand.

### Cited Findings

**Sensing**
- "Mag stands for magnetic sensing, the Hall effect kind." In Magnetic Mode a magnet moves with the button and a Hall sensor reads its field along the whole press; the metal leaf spring only provides feel (Keychron, 28 Oct 2026) — [MagOptic Switch Explained](https://www.keychron.com/blogs/news/magoptic-switch-explained)
- The G24 HE Haptic uses Hall effect sensing to read "how far each main button has travelled", plus a linear resonant actuator for the click feel (Keychron, 15 Dec 2026) — [Haptic click feel article](https://www.keychron.com/blogs/news/haptic-mouse-click-feel-g24-he-haptic)
- Only the two main buttons (left and right) are magnetic: "a MagOptic switch under each main button" — [MagOptic Switch Explained](https://www.keychron.com/blogs/news/magoptic-switch-explained)

**Shared actuation specs (MagOptic, G6 HE)**
- Total click travel 0.65 mm ± 0.07 mm; 12 actuation steps; 100M click lifespan target; average click latency at 8K 0.188 ms wired and 0.382 ms over 2.4 GHz (Keychron's own figures) — [MagOptic Switch Explained](https://www.keychron.com/blogs/news/magoptic-switch-explained). Keychron's MagOptic page prints the wired figure as both 0.118 ms and 0.188 ms — [MagOptic page](https://www.keychron.com/pages/keychron-magoptic-switch)
- Rapid Trigger has 11 steps of its own, plus Off — [Customize the G6 HE](https://www.keychron.com/blogs/news/how-to-customize-the-g6-he-in-keychron-launcher), [G6 HE Settings Guide](https://www.keychron.com/blogs/news/keychron-g6-he-settings-guide)
- **Shared budget:** actuation steps + Rapid Trigger steps cannot exceed 12, so a deeper actuation point lowers the maximum Rapid Trigger — [Calibration article](https://www.keychron.com/blogs/news/do-magnetic-mouse-switches-need-calibration)
- Keychron's own infographic says "12 actuation steps within 0.6 mm of total travel", which conflicts with 0.65 mm in the text of the same article — [infographic SVG](https://cdn.shopify.com/s/files/1/0059/0630/1017/files/What_Can_You_Adjust_in_HE_Mode_5cd5693b-0440-4ea2-a3e6-a2e24a9e81a6.svg?v=1793352786)
- The physical snap stays in one place whatever the setting; a shallow step registers before the snap is felt — [G6 HE Settings Guide](https://www.keychron.com/blogs/news/keychron-g6-he-settings-guide)

**Models**

| Model | Main buttons | Sensor / MCU | Polling | Connection | Other |
|---|---|---|---|---|---|
| G6 HE | MagOptic, Optical or Magnetic Mode, 12 steps + Rapid Trigger, 0.65 mm | PAW3955, Nordic 54LM20A | up to 8,000 Hz wired and 2.4 GHz | 2.4 GHz, Bluetooth 5.3, wired | ~42 g built-in battery; ~49 g swappable (41 g wired, no battery) |
| G3 HE 8K | MagOptic, 12 steps + Rapid Trigger | PixArt 3955 | up to 8,000 Hz wired and 2.4 GHz | 2.4 GHz, Bluetooth 5.3, wired | 47 g, 120 mm |
| T1 HE (thumb trackball) | MagOptic, Optical or Magnetic Mode, 12 steps + Rapid Trigger, 0.65 mm | PixArt 3212 | up to 1,000 Hz wired and 2.4 GHz, 125 Hz Bluetooth | 2.4 GHz, Bluetooth, USB-C | 160 g |

- Table sources: [Keychron HE Mouse Guide, 30 Oct 2026](https://www.keychron.com/blogs/news/why-keychron-is-building-an-he-mouse-series); the MCU and built-in weight are from the [MagOptic page](https://www.keychron.com/pages/keychron-magoptic-switch)
- Keychron describes the Optical/Magnetic mode choice only for the G6 HE and T1 HE. For the G3 HE 8K it mentions only 12 steps and Rapid Trigger — [HE Mouse Guide](https://www.keychron.com/blogs/news/why-keychron-is-building-an-he-mouse-series), [Calibration article](https://www.keychron.com/blogs/news/do-magnetic-mouse-switches-need-calibration)
- G6 HE list prices: $89.99 and $74.99 (built-in battery is the cheaper version) — [G6 HE Buying Guide](https://www.keychron.com/blogs/news/keychron-g6-he-buying-guide)
- G6 HE rated battery at 8,000 Hz: 33 h in Magnetic mode vs 27 h in Optical mode; at 1,000 Hz: 159 h vs 191 h — [G6 HE Buying Guide](https://www.keychron.com/blogs/news/keychron-g6-he-buying-guide)
- G24 HE Haptic: six haptic levels 0-5 (0 = motor off, 3 = default), per-button haptic, actuation and Rapid Trigger settings; 2.4 GHz and USB-C only, no Bluetooth — [Keychron](https://www.keychron.com/blogs/news/haptic-mouse-click-feel-g24-he-haptic)
- G24 HE Haptic: PAW3955, about 62-63 g, 33 h at 8 kHz; ZGM open-source firmware planned — [Notebookcheck, 2 Dec 2026](https://www.notebookcheck.net/Keychron-reveals-G24-HE-to-challenge-Logitech-HITS-with-haptic-feedback.1465726.0.html), [GSMGoTech](https://www.gsmgotech.com/2026/12/keychron-g24-he-haptic-gaming-mouse.html)
- G5 HE and M8 HE both appear in Keychron's mouse menu as 8K polling models, alongside the G24 HE Haptic, G6 HE, G3 HE and T1 HE — site menu on [this page](https://www.keychron.com/blogs/news/how-to-customize-the-g6-he-in-keychron-launcher)

**Dates**
- The G6 HE is described by Keychron as "the first mouse with the switch" — [MagOptic Switch Explained](https://www.keychron.com/blogs/news/magoptic-switch-explained)
- G6 HE US pre-order was announced 8 Oct 2026 at $89.99 — headline and date from [TechPowerUp](https://www.techpowerup.com/353511/keychron-officially-launches-g6-he-wireless-gaming-mouse-for-usd-89-99-pre-order) (search result only)
- G24 HE Haptic pre-orders were scheduled for 14 Dec 2026, 8:00 AM EST — [GSMGoTech](https://www.gsmgotech.com/2026/12/keychron-g24-he-haptic-gaming-mouse.html). A tracker lists it at $94 in stock — [KeebFinder](https://keeb-finder.com/mice/keychron-g24-he-haptic-8k-wireless-mouse)
- M8 HE 8K was reported 17 Dec 2026: 55 g, carbon fibre — headline and date from [TechPowerUp](https://www.techpowerup.com/355906/keychron-expands-magnetic-switch-gaming-mouse-line-up-with-55-g-carbon-fiber-m8-he-8k) (search result only)

### Inferences
- One step is roughly 0.054 mm (0.65 / 12), assuming even spacing. Keychron publishes no mm value per step and calls its step diagrams schematic. A replica should show "level N of 12", not millimetres.
- "TMR" in the original request probably comes from Keychron's keyboards or from Finalmouse. For the page, the sensor type does not matter; the mouse reports a level.

### Gaps
- Exact on-sale or shipping dates for the G3 HE 8K, G5 HE and T1 HE were not found.
- Switch type, travel and step counts for the G5 HE and M8 HE were not verified from a primary source.
- G24 HE Haptic: number of actuation and Rapid Trigger steps and total travel were not found.
- MCUs of the G3 HE and T1 HE were not found.
- No Lemokey magnetic-click mouse was found; searches returned only Lemokey keyboards. Absence is not proven.

## What does the Launcher's page for these mice show?

### Takeaway
A left-nav page called **MagOptic Mode**. In Magnetic mode it has two vertical 12-position sliders (Actuation Settings, Rapid Trigger) beside a **Live travel** panel. The live view is a **scrolling line chart of press depth over time**, not a bar or gauge: depth runs downward from 0 (rest) to 12, a dashed purple line marks the actuation level, and the trace turns purple past it.

### Cited Findings

**Page frame (from a screenshot of a connected "Keychron G6 HE 8K")**
- Left sidebar: device card with "Connected", then Profile 1, **MagOptic Mode**, Customize, DPI Settings, Polling Rate, Advanced; below a divider Quick Start, Macro, Firmware Update, and one more item partly cut off — [screenshot](https://cdn.shopify.com/s/files/1/0059/0630/1017/files/Launcher_MagOptic_Mode-2.png?v=1793353253)
- Top: device name, a pill with a battery icon and "USB Mode", a large mouse render with colour swatches, and a dark red **Reset** button — same screenshot
- Panel header: "Mouse Button Trigger Settings" at left; at right a segmented **Optical | Magnetic** control and an **Independent left/right buttons** toggle — same screenshot

**Magnetic mode, linked buttons: one "Mouse Buttons" card**
- *Actuation Settings*, "Choose how far to press before a click registers." Vertical slider, shallow at top, "Deep" at the bottom, value bubble beside the handle (shown: 7). Legend: red "Easy to trigger", green "recommend", orange "Hard to trigger" — [screenshot](https://cdn.shopify.com/s/files/1/0059/0630/1017/files/G6_HE_Launcher_Rapid_Trigger_Settings.png?v=1793353735)
- The 12 tick marks are coloured, counted from the screenshot: levels 1-3 red, 4-7 green, 8-12 orange — same screenshot
- *Rapid Trigger* with a help icon, "Set how far to move to release and retrigger." Vertical slider with 12 positions: "Off" at the top, then 11 steps, "Deep" at the bottom — same screenshot
- *Live travel* panel fills the right side of the card (details below) — [screenshot](https://cdn.shopify.com/s/files/1/0059/0630/1017/files/G6_HE_Launcher_Actuation_Settings.png?v=1793353701)

**Live travel panel**
- Title "Live travel" top left; numeric readout "Level --" top right (dashes when idle)
- Y axis labelled 2, 4, 6, 8, 10, 12 with thin grid lines; rest is the top line, deeper presses draw downward. No X axis labels
- White trace; dashed purple horizontal line at the actuation level
- Where the trace goes past the actuation line it is drawn purple, and the area between trace and line is filled purple
- Footer: dashed-line legend "Actuation: level 7" at left, click counter ("4 clicks") at right
- Empty state: flat line at the top and centred text "Press a mouse button to try it"
- Units are levels. No millimetres appear anywhere in the panel
- Source for all of the above: [independent L/R screenshot with a live trace](https://cdn.shopify.com/s/files/1/0059/0630/1017/files/G6_HE_Launcher_Independent_Left_Right_Settings.png?v=1793353838) and the [actuation screenshot](https://cdn.shopify.com/s/files/1/0059/0630/1017/files/G6_HE_Launcher_Actuation_Settings.png?v=1793353701)
- Keychron's description: it "shows the level each press reaches" — [Calibration article](https://www.keychron.com/blogs/news/do-magnetic-mouse-switches-need-calibration)

**Per-button settings**
- With Independent left/right buttons on, the card splits into "Left button" and "Right button" side by side, each with its own actuation slider, Rapid Trigger slider, Live travel chart and click counter — [screenshot](https://cdn.shopify.com/s/files/1/0059/0630/1017/files/G6_HE_Launcher_Independent_Left_Right_Settings.png?v=1793353838)

**Optical mode**
- Sliders are replaced by an animated explainer: mouse outline, status pill "Optical path blocked", and a light beam from "LED" to "Image Sensor". The right panel becomes **Optical signal**: an ON/Off step chart, "Last hold -- ms", a click counter and "Press a mouse button to try it" — [screenshot](https://cdn.shopify.com/s/files/1/0059/0630/1017/files/G6_HE_Launcher_MagOptic_Mode_Settings.png?v=1793355155)

**Older version of the page**
- An earlier layout had no live chart. Its right panel was "Test Keys" (Off/On toggle, "Current Keys", "Input Key Values", Clear button), and the beam ran from "LED" to "PD" — [older screenshot](https://cdn.shopify.com/s/files/1/0059/0630/1017/files/blog-k11-005-g6he-launcher-he-mode-optical_304dc7b2-86d0-4f5b-85e1-e26ed5727de7.jpg?v=1793226005)
- Keychron's articles still mix the two: the settings guide (29 Oct 2026) says to turn on Test Keys, while the Rapid Trigger article (2 Nov 2026) says to watch the Live travel panel — [settings guide](https://www.keychron.com/blogs/news/keychron-g6-he-settings-guide), [Rapid Trigger article](https://www.keychron.com/blogs/news/rapid-trigger-mouse)

**Calibration**
- None: "Launcher has no calibration step for the mouse buttons." Only Keychron's magnetic keyboards have a Calibration button — [Calibration article](https://www.keychron.com/blogs/news/do-magnetic-mouse-switches-need-calibration)

**Saving**
- Settings are stored on the mouse and follow it to other computers — [G6 HE Settings Guide](https://www.keychron.com/blogs/news/keychron-g6-he-settings-guide)

### Inferences
- Reading the live trace against the grid, points fall at about 6.4, 6.6, 6.8, 7.0 and 7.2. The live signal therefore looks finer than whole levels, in steps of about 0.2 level (about 60 per full travel). This is an estimate from pixels; check it against the protocol work.
- From image timestamps in the CDN URLs, the Live travel layout was captured about 30 Oct 2026, roughly two days after the older one. The chart is probably a late October 2026 addition.
- Minimum set for a replica: level readout, inverted 0-12 line chart, dashed actuation line, purple past-threshold section, click counter, empty state, linked/split buttons.

### Gaps
- What the "Level" readout looks like during a press (integer or decimal) was not seen; every screenshot shows "--".
- The chart's time window, update rate and scroll behaviour are not documented.
- No screenshot shows Rapid Trigger switched on, so it is unknown whether the chart then draws a moving reset line.
- No Launcher screenshot was found for the G24 HE, G3 HE, G5 HE, M8 HE or T1 HE. Keychron notes that exact controls "may vary by model and firmware" ([infographic](https://cdn.shopify.com/s/files/1/0059/0630/1017/files/What_Can_You_Adjust_in_HE_Mode_5cd5693b-0440-4ea2-a3e6-a2e24a9e81a6.svg?v=1793352786)).
- No independent review or video describing the live panel was found.

## Does live view work over 2.4 GHz or Bluetooth, or only by cable? Any caveats?

### Takeaway
Keychron's G6 HE instructions allow cable **or** the 2.4 GHz receiver, and the same steps end with the Live travel test. Bluetooth is never listed as a way to connect to Launcher. No source tests the live chart over 2.4 GHz explicitly.

### Cited Findings
- "Connect the G6 HE by cable or over the 2.4 GHz receiver", then set the sliders, then "watch the Live travel panel" (2 Nov 2026) — [Rapid Trigger article](https://www.keychron.com/blogs/news/rapid-trigger-mouse)
- "Some models only support a wired connection when using the Launcher" (models not named) — [Customize the G6 HE](https://www.keychron.com/blogs/news/how-to-customize-the-g6-he-in-keychron-launcher)
- Browser: latest Chrome, Opera or Edge — [Customize the G6 HE](https://www.keychron.com/blogs/news/how-to-customize-the-g6-he-in-keychron-launcher)
- Firmware updates need the USB cable; the mouse cannot be updated through the receiver. Keychron says to update a G6 HE older than 1.0.3+6 and a TurboLink 8K receiver older than 1.2.4+1 — [Calibration article](https://www.keychron.com/blogs/news/do-magnetic-mouse-switches-need-calibration), [firmware tutorial](https://www.keychron.com/blogs/news/mouse-firmware-update-tutorial)
- Actuation and Rapid Trigger need Magnetic mode; Optical mode has a fixed trigger point — [G6 HE Settings Guide](https://www.keychron.com/blogs/news/keychron-g6-he-settings-guide)
- Launcher's public mouse demo does not include this mode (article dated 18 Sep 2026, with screenshots added about 30 Oct 2026) — [Customize the G6 HE](https://www.keychron.com/blogs/news/how-to-customize-the-g6-he-in-keychron-launcher)
- RTINGS is quoted as finding a small latency penalty in Magnetic mode, and unintended double clicks at very sensitive Rapid Trigger settings (second-hand) — [iTechPost, 11 Dec 2026](https://www.itechpost.com/articles/238026/20261211/keychron-g6-he-review-powerful-logitech-alternative-one-major-drawback.htm)

### Inferences
- Live view very likely works over 2.4 GHz on the G6 HE, but every screenshot that shows the connection says "USB Mode". Treat wired as the proven case and 2.4 GHz as something to test on hardware.

### Gaps
- No minimum firmware version for Live travel is stated. The 1.0.3+6 figure is a general update target.
- Whether Bluetooth blocks Launcher entirely is implied, not stated.
- Whether the G24 HE Haptic, G3 HE, G5 HE, M8 HE or T1 HE work with Launcher over 2.4 GHz was not confirmed.

## What other mice have analog clicks, and do their configurators offer a live travel view?

### Takeaway
Two other analog-click mice were confirmed: Logitech's Superstrike line (inductive) and Finalmouse's Starlight X (true TMR). No source describes a live travel view in either configurator, so Keychron's is the only documented one found here.

### Cited Findings
- **Logitech G Pro X2 Superstrike** (inductive "HITS", with haptics): 10 actuation points and 5 Rapid Trigger settings per button, 6 haptic intensities in G HUB — [Logitech G HUB guide](https://www.logitechg.com/en-gb/discover/learn/superstrike-g-hub-settings). Neither that page nor the [HITS guide](https://www.logitechg.com/en-ca/software/guides/ghub-hits) mentions a live depth display.
- A **Pro X3 Superstrike** also exists; Logitech's Rapid Trigger support article covers both — title of [Logitech Support](https://support.logi.com/hc/en-my/articles/37935224257559-How-do-I-adjust-the-rapid-trigger-value-on-my-PRO-X2-SUPERSTRIKE-mouse) (search result only)
- **Finalmouse Starlight X** (TMR-DS): a magnetic TMR sensor alongside a mechanical Huano switch, configured in the XPanel web app. Per-button Mechanical / TMR Analog toggle; actuation slider 0.00-0.40 mm in 40 steps of 0.01 mm, coloured red, yellow, green; Smart Rapid Trigger with a release point (Normal, Early, Late) and sensitivity of 150-250 µm. The review describes no live travel graph — [Back2Gaming](https://www.back2gaming.com/review/finalmouse-starlight-x-nightfall-wireless-mouse/)
- ProSettings (5 Nov 2026) praises XPanel, mentions no live view, and found low actuation unnatural because the physical click point does not move — [ProSettings](https://prosettings.net/reviews/finalmouse-starlight-x/)
- **Lunacy Snaptiq** (switch technology with vibration motors): reported as due by the end of 2026. Reports disagree on whether it is Hall, TMR or inductive — [TechPowerUp, 4 May 2026](https://www.techpowerup.com/348762/mouse-brands-line-up-magnetic-mouse-switches-to-compete-with-logitech-hits), [Rozetked](https://rozetked.me/news/45878-lunacy-anonsirovala-snaptiq-tehnologiyu-besshumnyh-klikov-s-nastraivaemoy-aktivaciey) (both search result only)

### Inferences
- If the native page should support more than Keychron later, the data model should allow different ranges: 12 levels (Keychron), 10 (Logitech), 40 steps in mm (Finalmouse).

### Gaps
- No analog-click mouse was found from Razer, Pulsar, WLmouse, ATK, VXE, Lamzu, MCHOSE or Attack Shark. Two broad searches covered these brands together, so this is weak evidence of absence.
- "No live view mentioned" for G HUB and XPanel is absence of evidence; neither app was opened.
