# Contributing

Thank you for helping. Small, focused changes are the easiest to review.

## Report a problem

Open an issue with:

- the website or app, and the exact request you typed
- Robot or Human mode, and the model
- what you expected and what happened
- the Activity log, **after removing anything private**

## Build and check

You need the tools listed in the [README](README.md#quick-start), plus Python 3.

```powershell
dotnet build tests/DeskPilot.Tests.csproj -c Release
$exe = '.\tests\bin\Release\net10.0-windows\DeskPilot.Tests.exe'
& $exe
& $exe --settings-check
& $exe --attention-check
& $exe --model-check
python -B -m unittest discover -s study
```

These checks run offline. They do not move your mouse or call a model.

Many other options in `tests/Checks.cs` are live trials. They **do** take over the mouse and keyboard, and some use your model allowance. So does the [benchmark](benchmark).

To compare Robot and Human, run `& $exe --browser-check parity` while the desktop is idle. It uses real input in a temporary Chrome profile, a local page and scripted replies. It checks a shifting button, a search field that replaces itself, a drag, a scroll and an exact link. Physical input stops the trial.

To make a release package, use an output folder that does not exist yet:

```powershell
./build.ps1 -OutputDirectory ./lab-build
```

## Ground rules

- Never weaken a focus, privacy, stop or target check to make a test pass.
- Add an offline check for every bug you fix.
- Try input changes on a real window, several times, and say how often they worked.
- No fixes that only work on one website.
- No features meant to hide automation or get around bot checks.
