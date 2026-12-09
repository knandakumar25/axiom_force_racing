# Unity exports

Run an export only after the owner names a target. Exports never run from GitHub Actions or as part of tests.

**Status: not verified.** No export has been run with this setup. The project's Editor version is 6000.6.12f1; install it with the needed build modules first.

## How the exporter works

[export.ps1](export.ps1) runs the installed Unity Editor in batch mode.

```powershell
$env:UNITY_EDITOR = 'C:\Program Files\Unity\Hub\Editor\6000.6.12f1\Editor\Unity.exe'
./export.ps1 help
./export.ps1 <linux|windows|web|android>
```

- It needs a signed-in Unity licence on this machine (never committed or opened by agents).
- It calls `DriftCircuit.Editor.BuildScript.PerformBuild` and writes to `Builds/<target>/`.
- Each target needs its build module installed in Unity Hub.
- macOS and iOS are refused: signing needs a native Mac workflow, which needs its own approval.

Before an Android or iOS export, run the app-store compliance check.
