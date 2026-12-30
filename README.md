# Bloom 3.0

Bloom is a Windows gaming dashboard built with C# and WPF. Browse games from your Steam library, monitor system activity, and record benchmarks. Switch to compact view or minimize Bloom to the system tray while playing.

## Build and run

Use 64-bit Windows with .NET Framework 4.8 and PowerShell 7. Open PowerShell in the folder containing Bloom.xaml.

```powershell
./build.ps1
./Bloom.exe
```

## Run the checks

Run `./build.ps1 -Check` from the same folder. The script compiles Checks.exe and prints the test result from work/result.txt. If a check fails, look in work/error.log.

## Build the installer

After compiling Bloom.exe, run `./package.ps1` to create the per-user installer in package/Bloom-Setup.msi.
