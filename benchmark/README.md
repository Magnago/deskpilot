# Benchmark

Live tasks default to Robot mode. Add `--human` to use Human input, natural reading, the time estimate and pause on mouse or keyboard input. `sites.json` lists public websites. `lab.json` lists local pages served by `server.py`, which records what was really submitted.

**This uses your real mouse and keyboard, and your model allowance.** Tasks run one at a time in a throwaway browser profile. Press a key to stop.

You need Python 3, Git Bash, Chrome and a signed-in Codex CLI.

```bash
dotnet build tests/DeskPilot.Tests.csproj -c Release
dotnet build benchmark/Sites.csproj -c Release
benchmark/run.sh longform board trap1
ROUNDS="1 2 3 4 5" benchmark/run.sh wikipedia arxiv
benchmark/run.sh --browser=Edge --zoom=2 popup
benchmark/run.sh --busy --size=1200,900 longform
```

To repeat the 27 tasks from the preview 114 comparison in the original order with Terra Medium, Fast requested, Hybrid vision and Human mode, run

```bash
ROUNDS="1 2 3 4 5" benchmark/run.sh --human \
  wikipedia longform pythondocs trap1 arxiv canada panes github dragdrop ikea \
  popup osm essay account form dynamic upload bbc weather trap2 flights \
  bookshop slider timeanddate trap3 translate mdn
```

This makes 135 live runs. To use your Claude Code subscription and Haiku Medium for the same tasks, add `--model=haiku` alongside `--human`. Keep the desktop free. Human mode excludes the Robot-only busy mouse, launch and app-window exercises.

`--busy` moves the mouse all the time and clicks a second program every few seconds, to test working alongside a person.

Answers are checked by `check.py`, and logs go to `benchmark/results`. Public pages change, so a miss can mean that the expected answer is out of date. A task marks `blank` when the browser window opened empty and had to be reopened before the test began.

Please be gentle with public websites. Results so far are in [VALIDATION.md](../docs/VALIDATION.md).
