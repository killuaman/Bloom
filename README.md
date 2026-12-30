# Bloom 3.0

A Windows gaming dashboard for browsing Steam games, tracking system load, and comparing frame times across runs.

[Download Bloom for Windows x64](https://github.com/killuaman/Bloom/releases/download/v3.0.0/Bloom-Setup.msi) · [Release notes](https://github.com/killuaman/Bloom/releases/tag/v3.0.0) · [Report an issue](https://github.com/killuaman/Bloom/issues/new/choose)

![Bloom dashboard with live GPU, memory and temperature readings](dashboard.png)

## Get started

Use 64-bit Windows with .NET Framework 4.8. The per-user MSI is unsigned. Check its SHA-256 against the release notes before running it, or build from source below.

1. Open **Games** to launch a title, or start it from your usual launcher.
2. Start with **Monitor only** for a baseline. Open **Monitor** to see which readings your hardware supports.
3. In **Benchmarks**, start a 60-second capture and switch back to the game within 10 seconds. Live capture needs PresentMon. You can also import a compatible CSV.
4. Repeat the same scene with the same graphics settings. Compare the two runs, including the slowest 1% of frames.

![Benchmarks showing capture, CSV import and run comparison controls](benchmarks.png)

## Build and test

From the repository root in PowerShell 7 on Windows x64 with .NET Framework 4.8 installed, run

```powershell
./build.ps1 -Check
./build.ps1
./Bloom.exe
```

The checks write results to `work/result.txt`. For an installer, run `./package.ps1` after building. The output is `package/Bloom-Setup.msi`.

## Contribute

See the [contribution guide](CONTRIBUTING.md) for testing and reporting instructions. Bloom is available under the [MIT License](LICENSE).
