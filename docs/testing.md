# Testing strategy

MouseMan judges other people's mice, so the worst bug is a wrong verdict. Next comes losing or hiding saved tests, then a crash. Test effort follows that order.

## The levels

| Level | What it covers | How | When |
|---|---|---|---|
| Logic | Rates, faults, scores, reviews, clicks, wheel, travel | Made-up mice with a known fault, and a check on the verdict | Every pull request |
| Files | Saving, reopening, old versions, damaged files, number formats | Real files in a temporary folder | Every pull request |
| Pages | What the Review, polling and Actuation pages say and draw | The real window, not shown on screen. Graphs are drawn and their pixels counted | Every pull request |
| Smoke | The built `MouseMan.exe` opens, keeps running and closes | A step in `.github/workflows/test.yml` | Every pull request |
| By hand | A real mouse, and how the pages look | The list below | Before a release |

`.\build.ps1 -Test` runs the first three levels in a few seconds. They need no mouse and no installed test tools.

## What each part needs

Coverage is the share of lines the tests run, measured on 26 December 2026 with `dotnet-coverage` on a debug build. It isn't measured on pull requests.

| Part | Files | Now | Target | Example |
|---|---|---|---|---|
| Verdicts | `Analyzer.cs`, `Review.cs`, `SwitchTester.cs`, `ClickTiming.cs` | 98 to 100% | 95% | 2% of reports lost at 1,000 Hz is Uneven |
| Saved files | `Store.cs` | 97% | 95% | One damaged file doesn't hide the others |
| Known magnetic mice | `TravelDrivers.cs` | 95% | 90% | A mouse is only ever asked to report, never changed |
| Review page | `ReviewPage.cs` | 78% | 75% | A freeze that is drawn lower says so |
| Main window and graphs | `App.cs`, `Chart.cs` | 72%, 67% | 70% | One late report is one block |
| Unknown magnetic mice | `ClickTravel.cs`, `DepthFinder.cs` | 67%, 58% | 70% | Ordinary switches never give a depth |
| Actuation page, circle game | `ActuationPage.cs`, `CircleGame.cs` | 53%, 45% | No target | Mostly drawing |
| Talking to Windows | `Capture.cs`, `RawInput.cs` | 11%, 5% | No target | Needs a real mouse, so check by hand |

Coverage only shows that a line ran. To see whether the tests would notice a fault, break a line on purpose and run them.

## Rules for a change

- A fixed bug gets a test that fails without the fix.
- A new limit or verdict gets a test on each side of the limit, and the README says the same number.
- A new graph gets one test with a fault and one without.
- Anything written to a file or into the review text must be the same on a PC that writes 1,5 for 1.5.
- Times in tests come from the made-up mouse, not from the clock, so a slow PC can't fail them. The one exception is the 20 second limit for a review at 8,000 Hz, which normally takes far less.

## By hand, before a release

1. Run a 10 second test at 1,000 Hz with a real mouse, with the circle game and with the plain screen. The scores should be close.
2. Run a 60 second test at the fastest rate the mouse has.
3. Pull out the receiver during a test. The app must not hang.
4. Click each button 10 times and scroll both ways.
5. Open **Review**. Check the graphs, **Copy as text** and **Save as pictures**, in both themes.
6. Open **History** and reopen an old test.
7. With a magnetic mouse, open **Actuation** and press slowly.

`MouseManTests.exe --render <folder>` draws every page to a PNG for a look at the layout.

## Known gaps

- Recording and the reading of raw input are only tested by hand.
- Nothing compares the look of a page with an earlier version.
- When a mouse goes silent and never comes back, the verdict counts the freeze, but the graphs on the Review page don't show it. They only draw waits that ended.
- Magnetic mice are tested with made-up answers. Only the Finalmouse ones were copied from a real mouse.
