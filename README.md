# Updaters

Small Windows GUI updaters for portable apps, straight from their GitHub releases. Each is one .exe (C#, .NET Framework 4.8 that comes with Windows), no console window.

| Updater | Updates | From |
|---|---|---|
| MPC-HC Updater | MPC-HC (x64/x86) | clsid2/mpc-hc |
| Ungoogled Chromium Updater | ungoogled-chromium (x64/x86/arm64) | ungoogled-software/ungoogled-chromium-windows |
| FFmpeg Updater | FFmpeg, any Windows build variant | FFmpeg-Builds/FFmpeg-Builds |
| Deno Updater | deno.exe (x86_64/aarch64) | denoland/deno |
| Libre Hardware Monitor Updater | Libre Hardware Monitor (regular or .NET 10 build); asks for admin rights, restarts LHM if it was running | LibreHardwareMonitor/LibreHardwareMonitor |

Put an updater in the app's folder (or pick the folder in its window) and press **Update**. Downloads are checked against GitHub's SHA-256 when published; replaced files are backed up and put back if copying fails.

## Silent mode (Task Scheduler)

    "<Updater>.exe" --silent [--force] [--keep-backup] [--folder "D:\App"]

FFmpeg Updater also takes `--build <zip name>`. Each updater logs to its own `.log` next to the exe.
Libre Hardware Monitor Updater needs admin rights, so in Task Scheduler tick **Run with highest privileges**.
Exit codes: 0 up to date / updated, 1 error, 2 skipped because the app was running (`--force` closes it).

## Build

GitHub Actions builds on every push to `main` and publishes a new release with each updater zipped (older releases are kept).
To build locally, double-click `build.bat`; the exes land in `dist\`.

## Disclaimer

**Made by Claude, Anthropic's AI model, directed by MikeLBN.** MikeLBN decided what it should do and steered the changes; Claude wrote the code.

It is provided "as is", without warranty of any kind, express or implied, including but not limited to the warranties of merchantability, fitness for a particular purpose and noninfringement. In no event shall MikeLBN, or anyone else involved in making it, be liable for any claim, damages, loss of data or other liability arising from the software or from using it. You use it at your own risk, so keep backups of anything that matters.

It is not an official product of Anthropic or of any company whose products it works with. Names and trademarks belong to their owners.

## Dependencies

- .NET Framework 4.8 (part of Windows). No other libraries
- It downloads, but does not include: [MPC-HC](https://github.com/clsid2/mpc-hc), [ungoogled-chromium](https://github.com/ungoogled-software/ungoogled-chromium-windows), [FFmpeg-Builds](https://github.com/FFmpeg-Builds/FFmpeg-Builds) [Deno](https://github.com/denoland/deno) and [Libre Hardware Monitor](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor), each under its own license

## License

[MIT](LICENSE)
