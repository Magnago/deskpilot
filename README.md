<div align="center">

<img src="docs/images/logo.png" alt="DeskPilot logo" width="96">

# DeskPilot

**Tell your Windows PC what to do. Watch it get done.**

DeskPilot looks at the window you choose, decides the next step with an AI model, and uses the real mouse and keyboard to do it.

![Windows x64](https://img.shields.io/badge/Windows-x64-0078D6)
![.NET 10](https://img.shields.io/badge/.NET-10-512BD4)
![Status: preview](https://img.shields.io/badge/status-preview-orange)
[![License: MIT](https://img.shields.io/badge/license-MIT-green)](LICENSE)

[Quick start](#quick-start) · [How it works](#how-it-works) · [Benchmark](#benchmark) · [Safety](#safety-and-privacy) · [Contributing](CONTRIBUTING.md)

<img src="docs/images/demo-form.gif" alt="DeskPilot fills in a registration form in Chrome and reports the reference number" width="860">

<sub>Robot mode completing a sample form from one sentence. Shown at 2x speed. The real run took 18 seconds with Haiku Medium.</sub>

</div>

## Why DeskPilot

- **Works on what you see.** No browser extension, page scripts or per-site setup.
- **Checks its own work.** It looks again after acting, and tells you when it could not confirm a result.
- **You stay in charge.** You can keep using the mouse while it works. Click its bar, type a change, and it carries on with it. Press <kbd>Esc</kbd> and it stops.
- **Bring your own model.** Use Codex with a ChatGPT account, Claude Code, or an Anthropic API key.
- **Small and native.** C# and a little C++, with no third-party NuGet packages.

<div align="center">
<img src="docs/images/demo-board.gif" alt="DeskPilot drags a card from To do to Done" width="700">
<br><sub>Drag and drop on a web page. Shown at real speed, 6 seconds.</sub>
</div>

## Quick start

There is no installer yet, so you build it from source.

**You need**

- Windows x64. It is developed and tested on Windows 11.
- [.NET 10 SDK](https://dotnet.microsoft.com/download) and [PowerShell 7](https://learn.microsoft.com/powershell/scripting/install/installing-powershell-on-windows) (`pwsh` on your PATH)
- Visual Studio or Build Tools with the C++ x64 tools and a Windows SDK

**Connect one model**

| Choice in Settings | Setup |
|---|---|
| Terra · Medium (default) | `npm install -g @openai/codex`, then `codex login` with ChatGPT |
| Haiku · Medium | Install [Claude Code](https://claude.com/claude-code) and sign in |
| Haiku API | Set the `ANTHROPIC_API_KEY` environment variable |

**Build and run**

```powershell
git clone https://github.com/Magnago/deskpilot.git
cd deskpilot
dotnet run --project src -c Release
```

**Try it**

1. Open the window you want help with, such as a page in Chrome.
2. Click the DeskPilot bar and type a request, for example: *"Find the population of Halifax on this page and give me the link."*
3. Press <kbd>Enter</kbd>. The mouse stays yours, apart from a short moment at each click. Clicks also wait while it types a text. If one of your clicks falls in such a moment, click again. Typing does not stop the task either: your keys are held back while the window DeskPilot uses is in front, and work as usual in another window you clicked on. DeskPilot returns after a short pause in your typing.
4. To change something halfway, click DeskPilot, type the change and press <kbd>Enter</kbd>. It keeps the finished steps and continues.

| Key | Action |
|---|---|
| <kbd>Enter</kbd> | Send the request |
| <kbd>F8</kbd> | Pause, then **Resume** to continue |
| <kbd>Esc</kbd> | Stop and end the session |
| <kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>F9</kbd> | Pick a window by hand, after clicking **Select window** |

More detail is in the [user guide](docs/START-HERE.txt).

## The look

The small bar is always there, and answers appear on a card over your apps. Both stay above your other windows and share one solid colour. Choose Dark, Light or System under Settings.

<img src="docs/images/answer.png" alt="The DeskPilot bar and an answer card over a colourful desktop, in the dark and the light theme" width="860">

Drag the card anywhere, scroll it, copy the text or close it. While DeskPilot works, the bar says what is happening:

<img src="docs/images/badge.png" alt="The DeskPilot bar while it is planning, typing, scrolling and checking" width="560">

The chat never opens by itself. Earlier answers are one click away, under the chat icon:

<img src="docs/images/history.png" alt="The DeskPilot chat history with earlier answers" width="460">

## Two modes

<img src="docs/images/settings.png" alt="DeskPilot settings with Mode, Model and Theme" align="right" width="380">

**Robot** is the default. It goes as fast as the apps and the model allow.

**Human** moves, types and reads at a natural pace, with an estimate of the time left. It was made for a university robotics demonstration, where people need to follow what the machine is doing. It can also make and correct small typos in web forms, Word and Notepad, which you can turn off in Advanced.

Both modes use the same task loop and browser checks for drag and drop, search fields, exact page links and targets that shift while a page loads. In both, using the mouse or the keyboard does not stop the task. <kbd>Esc</kbd> does. Human also reads each page before acting on it: about 200 words per minute for questions and documents, faster for forms and searches, and it takes a moment to decide before each answer.

**Background mode** is a switch that works with either one. DeskPilot puts away its bar, its answers and its taskbar button while it works, and asks Windows to capture without the yellow border. Its icon stays by the clock, usually under the hidden icons. Click it to pause a running task or to read the answer. Only DeskPilot's own windows are put away: the pointer, the typing and the apps it uses stay on screen. It is off by default.

<br clear="right">

## How it works

```mermaid
flowchart TD
    A[Your request] --> B[Picture of the<br>chosen window]
    B --> C[AI model plans<br>the next steps]
    C --> D{Target still<br>there?}
    D -- no --> B
    D -- yes --> E[Real mouse and<br>keyboard input]
    E --> F[Check the result]
    F -- more to do --> B
    F -- done --> G[Answer]
```

1. **Look.** DeskPilot takes a picture of one window, not the whole desktop.
2. **Plan.** The model replies with a short list of actions, such as click, type or scroll.
3. **Verify.** Windows UI Automation confirms that the target is still there before each input.
4. **Act and check.** Input is sent, the window is looked at again, and the answer is reviewed against the final view.

| Folder | What is inside |
|---|---|
| [`src`](src) | The app: capture, planning, input and checks |
| [`native`](native) | C++ screen capture |
| [`tests`](tests) | Offline checks and supervised input trials |
| [`benchmark`](benchmark) | Live tasks on public websites and local test pages |
| [`study`](study) | Demonstration and comparison material |

## Benchmark

Preview 114, Robot mode, GPT-6.1 Terra at medium effort with Fast inference:

| Test | Correct |
|---|---|
| 27 tasks, five rounds each, first build | 126 of 135 |
| Final build: drag and drop, 10 runs | 10 of 10 |
| Final build: 28 other tasks, one run each | 28 of 28 |

The nine misses were four drags, fixed in the final build, and five Google Flights searches where the site showed an error. A typical task took 5 to 35 seconds. The tasks cover Wikipedia, arXiv, GitHub, IKEA, BBC, forms, uploads, pop-ups and pages that try to mislead the AI.

These are our own tasks on one computer, so expect different results on yours. See the [full results and limits](docs/VALIDATION.md), or [run it yourself](benchmark).

## Safety and privacy

DeskPilot controls your real computer. Watch it while it works, and start with things that are easy to undo.

- **Pictures leave your computer.** Images of the chosen window go to the model provider you selected.
- **It does not ask before each step.** If you ask it to send or delete something, it will try to.
- **Some windows are off limits.** It refuses terminals, password managers, system tools and remote desktops.
- **It is told not to enter passwords or card numbers**, and to leave those steps to you.
- **Page text is treated as untrusted.** This lowers the risk of a page tricking the AI. It does not remove it.

Use it only where automation is allowed, and do not present its work as done by a person. Human mode is for demonstrations. It is not meant to hide automation, and it has not been shown to match a person.

To report a security problem, see [SECURITY.md](SECURITY.md).

## Known limits

- Windows only, and tested in Chrome and Edge. Firefox is untested.
- Pages that keep moving can cause extra checks and slow it down.
- It has not been tested on real signed-in accounts or payments.
- Most of the time is spent waiting for the AI model.

What comes next is in the [roadmap](docs/ROADMAP.md). Past changes are in the [changelog](CHANGELOG.md).

## Contributing

Bug reports, failing websites and pull requests are welcome. Start with [CONTRIBUTING.md](CONTRIBUTING.md).

## License

[MIT](LICENSE)
