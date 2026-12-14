# Updaters

Small Windows GUI updaters for portable apps, straight from their GitHub releases. Each is one .exe (C#, .NET Framework 4.8 that comes with Windows), no console window.

| Updater | Updates | From |
|---|---|---|
| MPC-HC Updater | MPC-HC (x64/x86) | clsid2/mpc-hc |
| Ungoogled Chromium Updater | ungoogled-chromium (x64/x86/arm64) | ungoogled-software/ungoogled-chromium-windows |
| FFmpeg Updater | FFmpeg, any Windows build variant | FFmpeg-Builds/FFmpeg-Builds |
| Deno Updater | deno.exe (x86_64/aarch64) | denoland/deno |

Put an updater in the app's folder (or pick the folder in its window) and press **Update**. Downloads are checked against GitHub's SHA-256 when published; replaced files are backed up and put back if copying fails.

## Silent mode (Task Scheduler)

    "<Updater>.exe" --silent [--force] [--keep-backup] [--folder "D:\App"]

FFmpeg Updater also takes `--build <zip name>`. Each updater logs to its own `.log` next to the exe.
Exit codes: 0 up to date / updated, 1 error, 2 skipped because the app was running (`--force` closes it).

## Build

GitHub Actions builds on every push to `main` and publishes a new release with each updater zipped (older releases are kept).
To build locally, double-click `build.bat`; the exes land in `dist\`.
