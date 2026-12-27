# MouseMan

A small Windows app that checks whether your mouse really polls at the rate it should, and whether its buttons and wheel can be trusted.

<img src="docs/poster.png" width="480" alt="MouseMan poster: a smiling red computer mouse in front of a round vault door on a red sunburst, and the words Will your mouse survive?">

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

`.\build.ps1 -Test` also runs the tests, which feed made-up mice with known faults through the analysis. [docs/testing.md](docs/testing.md) says what is tested, what isn't, and what to check by hand.

## What it does

![The polling step, with example data](docs/polling.png)

The checkup has three steps, and a side column shows your live polling rate and progress.

- **Polling**: move the mouse in quick circles for 10, 30 or 60 seconds, and catch the numbered circles on the screen as you go. You get the real rate, a reliability score out of 10, and whether late reports point to the mouse or to the PC. Click any point on a graph to see every single report around it: how long the wait was, and which ones never came. Further down: how the waits are spread, the rate during the slowest 1% of waits, the worst second, and whether the mouse keeps up when you move it fast.
- **Buttons**: finds double-click faults (a press less than 25 ms after letting go). It also tells you when a button is set to send a key, such as Alt + Right, instead of a mouse click.
- **Wheel**: finds steps that go against the direction you scroll.
- **Actuation**: for mice with magnetic buttons, shows how deep you press, live. For any other mouse, shows when its buttons go on and off. See below.
- **Review**: everything measured on one mouse, in one place. See below.
- **History**: every polling test is saved in `Documents\MouseMan`, as a CSV with every report and a PNG picture of the charts. Both are named after the time of the test and the mouse. The list shows each score side by side, so you can compare mice. Click a test to open it again.

The mouse in the side column follows yours: it leans when you move, lights the buttons you press, turns its wheel and sparks more at higher rates. In a result it shows the score, from charged to drained. It holds still while a test runs, and when animation effects are off in Windows.

**Dark mode** is a switch at the top right. It turns the page, the mouse and the vault doors black, grey and white, with a few cherry accents. Your choice is kept in `settings.txt` in `Documents\MouseMan`.

![The polling step in dark mode, with example data](docs/dark.png)

![The circle game during a polling test](docs/circles.png)

The circle game works with any mouse speed and in both directions, and a long run without a miss is your combo. It is only there to make circling less dull: it has no part in the score of the mouse. For the most careful measurement, at 4,000 Hz and up, or on a slow PC, choose **Plain** under **On screen** to get a dark screen with just a countdown.

It needs no admin rights, never goes online, and changes no Windows or mouse settings.

![The buttons step, with example data](docs/buttons.png)

## Watching magnetic clicks

![The actuation page, with example data](docs/actuation.png)

Magnetic buttons (TMR or Hall effect) know how far they are pressed, not just whether. The **Actuation** page shows that for each button: the depth right now, a graph of the last three seconds with a dashed line where the button clicks, its settings, and the clicks that reached Windows.

There is no standard for this. A mouse tells Windows only on or off, and the depth goes to its maker's own software in a form that differs per maker. So there are three ways, and MouseMan uses the best one it can:

**Mice that MouseMan can ask itself.** Connect it by cable or with its own receiver.

| Mouse | Depth in | Tried on a real one |
|---|---|---|
| Finalmouse Starlight X | mm | yes |
| Keychron mice with HE in their name | mm and Keychron's levels | not yet |
| Logitech PRO X2 Superstrike (inductive, not magnetic) | steps from 0 to 10 | not yet |

**Mice it can listen to.** Open the mouse's own software at the page that shows the depth live, keep it in view, and press each button slowly 5 times in MouseMan. It listens to what the mouse tells that software and looks for the number that follows your presses. You get the depth as a percentage of your deepest press, and the point where the button clicks. This needs software with a live view. Without one, MouseMan can't tell a magnetic button from an ordinary one, and says so. It has been tested with made-up mice only.

**Every mouse.** Without a depth, the page shows what Windows knows: when each button goes down and comes up. You get a graph of the last three seconds, how long each press is, the shortest press, the shortest gap between two presses, and your clicks per second. The times can be a few ms off. They say nothing about how deep you press or whether the buttons are magnetic.

MouseMan never sends a mouse anything that changes a setting, and when it listens it sends nothing at all. Mice tell their depth only 10 to 20 times a second, so the peak of a quick click can be missed.

To teach it another mouse, add a driver in `src/TravelDrivers.cs`.

## Reviewing a mouse

<img src="docs/review-1.png" width="49%" alt="A review with example data: the verdict and the figures"> <img src="docs/review-2.png" width="49%" alt="The graphs of the same review">

One test can be lucky or unlucky, so the **Review** page puts all saved tests of a mouse together:

- **Overall score**: the lowest of polling, buttons and wheel. A part you haven't tested doesn't count.
- **Certainty**: how many tests the score rests on and how far apart they are. Three tests is fair, five is solid.
- **Polling by rate** and **Waits between reports**: the figures for each polling rate you tested.
- **Every report**: a graph of the wait before each report, over a whole test. It shows the test closest to the middle score at the best rate.
- **Polling rate over time** and **Path**: the same test as reports per second, and one second of the movement around its longest wait.
- **Share of each wait** and **Slow and fast movement**: all tests at the best rate together.
- **Final review**: the score, the best rate, and the good and weak points.
- **Your mice**: a table to compare them, once you have tested more than one.

**Save as pictures** makes two pictures for one post on X: the verdict with the figures, and the graphs. Both are 7:8, the shape X shows two pictures in. **Copy as text** (Markdown) is for an article or a forum.

Button and wheel checks are saved when you finish them, or as soon as they find a fault. Mice are told apart by the name they give Windows. If two mice share a receiver, type your own name for each in the side column.

## How a result is judged

Four things each get a mark from 0 to 10, and the reliability score is the lowest of them. That way one weakness can't hide behind the rest.

| Result | Score | Delivery: reports that arrived | Timing: reports on time | Rhythm: evenness of the gaps | Freezes in 10 s |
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
- **Freeze**: 20 ms or more of silence while the mouse was moving fast before and after, with reports that never came. If they all arrive afterwards they count as late, not as a freeze. Lifting the mouse looks the same as a freeze. Freezes are graded by how many there were in every 10 s, so a longer test isn't judged harder. A single one counts as one in 10 s, however long the test was.
- **Too slow**: below 1.5 counts per report a mouse has nothing to send at times, and that looks the same as a lost report. If more than 0.1% of reports are missing in such slow movement, all of it is left out. With less than 2 s of faster movement left there is no score, and the app says how much faster to move.

In a review:

- **Polling** is the middle (median) score of the tests at the best rate. That is the fastest rate within half a point of the top score. Rates with at least three tests go first.
- **Buttons and wheel** are scored by their share of faults: 9 at 0.2%, 7 at 1%, 4 at 3% and 0 from 10%.
- **Real fault rate** is the exact one-sided 95% limit. No false clicks in 30 still allows for almost 10%, so more clicks say more.
- **Good and weak points** use the limit for a steady result: 99.9% arrived, 99% on time, no freezes and no faults. A 1% low counts as good from 80% of the full rate, and tests may differ by 2 points.
- **Waits** in the table are the middle value of the tests. Late, missing and the longest wait count all of them.
- **1% low** is the rate during the slowest 1% of waits, like the 1% low of a game's frame rate.

## Limits

- It measures when reports reach Windows. It can't see inside the mouse, and it doesn't measure click-to-screen delay.
- A slow-moving mouse has nothing to send at times, so slow movement can't always be judged. See **Too slow** above.
- Remote desktop and most virtual machines send positions instead of movement, so they can't be tested.

## Where things are

- `src/Capture.cs`: records reports on its own thread
- `src/CircleGame.cs`: the circle game shown during a polling test
- `src/Analyzer.cs`: works out the rate, faults and verdict
- `src/SwitchTester.cs`: false clicks, wheel jumps, and buttons that send keys
- `src/ClickTravel.cs`, `src/TravelDrivers.cs`: ask a magnetic mouse how far its buttons are pressed
- `src/ClickTiming.cs`: times the clicks of any mouse
- `src/DepthFinder.cs`: finds the depth in what an unknown mouse sends
- `src/RawInput.cs`: talks to Windows, looks up mouse names
- `src/Store.cs`: saved runs and checks
- `src/Review.cs`: puts all tests of a mouse together
- `src/App.cs`, `src/ReviewPage.cs`, `src/ActuationPage.cs`, `src/Main.xaml`, `src/Chart.cs`: the window
- `src/Pixel.cs`, `src/Pixels.txt`: the pixel lettering, pictures and panels. Edit `Pixels.txt` to change a letter or picture
- `src/Mascot.cs`: the mouse that shows the score, and how it moves
- `tests`: the tests. `MouseManTests.exe --render <folder>` draws every page to a PNG, `--render <folder> <run.csv>` draws a saved run, `--review <folder> <folder with runs>` draws the review of saved runs, `--icon src/app.ico` redraws the program icon, and `--poster docs/poster.png` redraws the poster

## Look

The layout takes its cue from [Codédex](https://www.codedex.io): numbered steps on a rail, with a progress column beside them. The lettering and pictures are our own, in cherry red and cream, or in black, grey and white in dark mode. The vault doors are inspired by Fallout. MouseMan has no connection to the makers of Fallout.

## License

[MIT](LICENSE)
