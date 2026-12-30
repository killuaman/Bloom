# Contributing to Bloom

For a bug, open a [report](https://github.com/killuaman/Bloom/issues/new/choose) with the smallest steps that reproduce it. For a feature, describe the gaming or monitoring task you want to complete.

## Test a change

1. Fork the project and create a branch from main.
2. On Windows x64 with .NET Framework 4.8 and PowerShell 7, run `./build.ps1 -Check`. Add a regression case in Checks.cs for calculation or session changes.
3. Run `./build.ps1` and launch Bloom.exe. Exercise the affected screen. For a benchmark change, compare the same CSV before and after and explain any change in the results.
4. Open a focused pull request with the problem, the change, and the checks you ran. Include screenshots for visible changes.

Keep installers, generated work files, and private logs out of commits. Remove user names, local paths, and game account details from reports and screenshots. Report sensitive security problems privately to the maintainer.
