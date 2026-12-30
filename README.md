<div align="center">

  <img src="docs/media/app-logo.png" width="112" alt="Chrome App Bar icon" />

  # Chrome App Bar

  ### Hide the top bar of your Chrome apps on Windows

  **YouTube, Gmail and every other installed Chrome app, edge to edge.**
  *Move the mouse to the top edge and the bar slides in. Move away and it's gone.*

  <br />

  <p>
    <a href="https://github.com/damsarachethiyaa-dev/chrome-app-bar/releases/latest"><img src="https://img.shields.io/badge/DOWNLOAD-WINDOWS_(V2.5)-0078D4?style=for-the-badge&labelColor=23272e&logo=windows&logoColor=white" alt="DOWNLOAD FOR WINDOWS (V2.5)" /></a>
  </p>

  <p>
    <a href="https://github.com/damsarachethiyaa-dev/chrome-app-bar/releases"><img src="docs/media/readme-stats.svg" width="606" alt="Total downloads, CPU when idle, latest release" /></a>
  </p>

  <br />

  <img src="docs/media/settings.png" width="420" alt="Chrome App Bar settings" />

</div>

---

## What it does

- **Hides the title bar** of every maximised app you added with Chrome's *Install page as app*, including ones you add later.
- **Two styles:** the bar slides over the page with a soft shadow, or pushes the page down, moving together with it as one piece.
- **Stays a real maximised window:** minimise, restore, dragging, the Win key and full-screen video keep working.
- **Web apps that leave their site:** Chrome's second address bar is hidden too, and so are its notice strips.
- **Your settings:** slide speed, wait time, and on or off for each app.
- **Starts when you sign in** and sleeps when nothing is happening.

## Install

1. Download `ChromeAppBarSetup.exe` from [Releases](https://github.com/damsarachethiyaa-dev/chrome-app-bar/releases/latest).
2. Run it. It installs for your user only and needs no admin rights.
3. The installer isn't code-signed, so Windows SmartScreen may warn you: choose **More info → Run anyway**.

Needs Windows 10 or 11 and Google Chrome. Developed and tested on Windows 11. Remove it any time from **Settings → Apps → Installed apps**.

Small (not maximised) windows keep their normal bar.

## Build it yourself

No tools to install: it compiles with the C# compiler that ships with Windows.

```powershell
powershell -ExecutionPolicy Bypass -File app\build.ps1
```

The installer is written to `dist\`.

## Extra: YouTube Polish

[`youtube-polish/`](youtube-polish) is a small Chrome extension that goes well with it: hides scrollbars, fixes cut-off YouTube pages, and adds calm animations and a true black look.

To use it, open `chrome://extensions`, turn on **Developer mode**, press **Load unpacked** and pick the `youtube-polish` folder.

## License

[MIT](LICENSE)
