# MouseMan

A small Windows app that checks whether your mouse really polls at the rate it should, and whether its buttons and wheel can be trusted.

<img src="docs/poster.png" width="480" alt="MouseMan poster: a grid of 1,000 squares with 13 missing, and the words Your mouse skipped 13.">

The idea came from [InputLab](https://github.com/moneks1106-code/InputLab), which is free but closed source. MouseMan is written from scratch and shares no code, text or scoring with it.

## Download

Get `MouseMan-1.1.1.zip` from [Releases](https://github.com/jdanas/mouseman/releases/latest), unzip it and open `MouseMan.exe`. It needs 64-bit Windows 10 or 11.

The app isn't signed, so Windows may say it protected your PC. If you trust it, choose **More info**, then **Run anyway**. You can also build it yourself, as below.

## Build it yourself

```powershell
.\build.ps1
.\build\MouseMan.exe
```

It builds with the C# compiler that is part of Windows 10 and 11, so there is nothing to install. If PowerShell refuses to run the script, use `powershell -ExecutionPolicy Bypass -File build.ps1`.

`.\build.ps1 -Test` also runs the tests, which feed made-up mice with known faults through the analysis.

## What it does

![The polling step, with example data](docs/polling.png)

The checkup has three steps, and a side column shows your live polling rate and progress.

- **Polling**: move the mouse in quick circles for 10, 30 or 60 seconds, and catch the numbered circles on the screen as you go. You get the real rate, a reliability score out of 10, and whether late reports point to the mouse or to the PC. Click any point on a graph to see every single report around it: how long the wait was, and which ones never came. Further down: how the waits are spread, the rate during the slowest 1% of waits, the worst second, and whether the mouse keeps up when you move it fast.
- **Buttons**: finds double-click faults (a press less than 25 ms after letting go). It also tells you when a button is set to send a key, such as Alt + Right, instead of a mouse click.
- **Wheel**: finds steps that go against the direction you scroll.
- **Review**: everything measured on one mouse, in one place. See below.
- **History**: every polling test is saved in `Documents\MouseMan`, as a CSV with every report and a PNG picture of the charts. Both are named after the time of the test and the mouse. The list shows each score side by side, so you can compare mice. Click a test to open it again.

![The circle game during a polling test](docs/circles.png)

The circle game works with any mouse speed and in both directions, and a long run without a miss is your combo. It is only there to make circling less dull: it has no part in the score of the mouse. For the most careful measurement, at 4,000 Hz and up, or on a slow PC, choose **Plain** under **On screen** to get a dark screen with just a countdown.

It needs no admin rights, never goes online, and changes no settings.

![The buttons step, with example data](docs/buttons.png)

## Reviewing a mouse

![The review page, with example data](docs/review.png)

One test can be lucky or unlucky, so the **Review** page puts all saved tests of a mouse together:

- **Overall score**: the lowest of polling, buttons and wheel. A part you haven't tested doesn't count.
- **Certainty**: how many tests the score rests on and how far apart they are. Three tests is fair, five is solid.
- **Rate by rate**: how the mouse does at each polling rate you tested, and which one suits it best.
- **In short**: the main findings in plain sentences, ready to quote.
- **Your mice**: a table to compare them, once you have tested more than one.

**Save as picture** and **Copy as text** (Markdown) put the review into an article or a forum post.

Button and wheel checks are saved when you finish them, or as soon as they find a fault. Mice are told apart by the name they give Windows. If two mice share a receiver, type your own name for each in the side column.

## How a result is judged

Four things each get a mark from 0 to 10, and the reliability score is the lowest of them. That way one weakness can't hide behind the rest.

| Result | Score | Delivery: reports that arrived | Timing: reports on time | Rhythm: evenness of the gaps | Freezes |
|---|---|---|---|---|---|
| Steady | 9 or more | 99.9% or more | 99% or more | 90% or more | 0 |
| Good | 7 or more | 99% or more | 95% or more | 75% or more | 0 |
| Uneven | 4 or more | 95% or more | 85% or more | 60% or more | up to 1 |
| Unreliable | below 4 | anything below that | | | |

A mouse that polls slower than the rate you picked is never better than Uneven, but its score still tells you how regular it was at the rate it did reach.

These limits are our own choice, not a standard. They are in `Judge` in `src/Analyzer.cs`.

- **On time** means within half a slot of when it was due. At 1,000 Hz a slot is 1 ms.
- **Rhythm** is how far a typical gap between two reports is from the expected one. 100% means every gap is the same.
- **Late or missing**: if the reports after a gap are squeezed together and the count works out, they were late. Otherwise they are missing.
- **Freeze**: 20 ms or more of silence while the mouse was moving fast before and after, with reports that never came. If they all arrive afterwards they count as late, not as a freeze. Lifting the mouse looks the same as a freeze.

In a review:

- **Polling** is the middle (median) score of the tests at the best rate. That is the fastest rate within half a point of the top score. Rates with at least three tests go first.
- **Buttons and wheel** are scored by their share of faults: 9 at 0.2%, 7 at 1%, 4 at 3% and 0 from 10%.
- **Real fault rate** is the exact one-sided 95% limit. No false clicks in 30 still allows for almost 10%, so more clicks say more.
- **1% low** is the rate during the slowest 1% of waits, like the 1% low of a game's frame rate.

## Limits

- It measures when reports reach Windows. It can't see inside the mouse, and it doesn't measure click-to-screen delay.
- A slow-moving mouse has nothing to send at times. The app says so when that affects a result.
- Remote desktop and most virtual machines send positions instead of movement, so they can't be tested.

## Where things are

- `src/Capture.cs`: records reports on its own thread
- `src/CircleGame.cs`: the circle game shown during a polling test
- `src/Analyzer.cs`: works out the rate, faults and verdict
- `src/SwitchTester.cs`: false clicks, wheel jumps, and buttons that send keys
- `src/RawInput.cs`: talks to Windows, looks up mouse names
- `src/Store.cs`: saved runs and checks
- `src/Review.cs`: puts all tests of a mouse together
- `src/App.cs`, `src/ReviewPage.cs`, `src/Main.xaml`, `src/Chart.cs`: the window
- `src/Pixel.cs`, `src/Pixels.txt`: the pixel lettering, pictures and panels. Edit `Pixels.txt` to change a letter or picture
- `tests`: the tests. `MouseManTests.exe --render <folder>` draws every page to a PNG, `--render <folder> <run.csv>` draws a saved run, `--review <folder> <folder with runs>` draws the review of saved runs, `--icon src/app.ico` redraws the program icon, and `--poster docs/poster.png` redraws the poster

## Look

The layout takes its cue from [Codédex](https://www.codedex.io): numbered steps on a rail, with a progress column beside them. The lettering and pictures are our own, in the colours of a cherry soda: every verdict has a bottle cap, and an unreliable mouse gets a flat grey one. The name is drawn from the typeface [Galada](https://fonts.google.com/specimen/Galada).

## License

[MIT](LICENSE)
