# Assistling AI

**Current version: v1.2.1** · Windows 11 · [Portable download](portable/Assistling.exe) · Unsigned

**Assistling** is a draggable Windows companion. It offers shortcuts for the app you're using, answers questions and can suggest what to try next in a window you choose.

<img src="docs/images/tip.png" width="550" alt="Assistling suggests Ctrl + D to edit repeated words in VS Code.">

## Start in a minute

1. On Windows 11 with .NET Framework 4.8, [open the portable executable](portable/Assistling.exe) and choose **Download raw file**. Alternatively, download the repository ZIP and extract it. The executable is unsigned. You can also [build from source](#build-and-test).
2. Quit any previous version, then double-click `Assistling.exe`. No installation is required.
3. Drag the face to move it. Click the face to open or collapse the bubble. Right-click it for **Settings** or **Quit**.
4. Click **Ask**, type `/tip` and press **Enter**. This works without an account. Try `/fact` for a fun fact or `/help` for commands.

Offline tips use the active application's name to choose a built-in suggestion. They don't need an image of your screen.

### Windows launch warnings

The v1.2.1 executable has no verified publisher. Windows SmartScreen may show an unrecognised app warning. If Defender reports a specific threat, stop and investigate it before running the file.

To compare a download with the repository build, open PowerShell in the download folder and run `Get-FileHash .\Assistling.exe -Algorithm SHA256`. The expected SHA-256 for this portable build is

```text
E0CEA4429E2AE89575630085BF06AA734A99AA671D4CCE228657E73D4BB9C0D4
```

A match confirms identical bytes. It does not verify the publisher or establish safety.

## Ask a question

<img src="docs/images/expanded.png" width="550" alt="Expanded prompt bar with a monitor button on the left and send arrow on the right.">

Click **Ask** or start typing while the chat has focus. **Enter** sends and **Shift + Enter** adds a line. Click away or press **Esc** to tuck the bar away. Click **Draft** to resume. A second **Esc** collapses the bubble. Use `/clear` to clear the conversation and stop sharing.

For a first AI prompt, try *How can I select every occurrence of a word in VS Code?* For questions about what's on screen, attach a window first.

## Choose a provider

Right-click the face, choose a provider and select **Save**. Only the selected provider handles your prompts.

<img src="docs/images/settings-start.png" width="455" alt="Settings showing ChatGPT, API key and Ollama, with independent watch and offline tip intervals.">

| Option | Setup |
| --- | --- |
| Built-in tips only | Select **API key**, leave the key empty and save. |
| Ollama | Install [Ollama for Windows](https://ollama.com/download/windows). Run `ollama pull gemma3:4b` in PowerShell and keep Ollama running. Select **Ollama**. The app connects to `127.0.0.1:11434`. |
| OpenAI API | Enter an [API key](https://platform.openai.com/api-keys) with access to `gpt-5.4-mini`. API billing is separate from ChatGPT. **Remember on this PC** is optional. |
| ChatGPT plan | Select **Continue with ChatGPT** and complete sign-in in your browser. This option depends on account access. See the usage controls below before enabling it. |

### ChatGPT usage controls

Open **Manage usage** and look for the app under [ChatGPT usage settings](https://chatgpt.com/settings/usage). If available, set the weekly percentage in **App limits**. Enter the same value in Assistling, tick the confirmation and save. Older registrations may still show the previous app name.

**The percentage in Assistling is a manual confirmation.** Assistling cannot set or verify the actual limit. If you cannot find the app or confirm a cap, leave this mode off. The app does not automatically switch to a paid API key.

## Share one window

1. Open **Ask**, click the monitor icon and select a window. Check the local preview for sensitive content.
2. Choose **Attach once** to include the preview with your next AI question, or **Watch** for periodic suggestions for up to ten minutes.
3. A green dot means Watch is active. Click **Stop** before switching to private material. **Collapsing the bubble leaves Watch running.**

Watch sends the first image immediately. Later automatic checks can skip inactive windows, idle periods and unchanged views. Manual questions during Watch capture the shared window again, even in the background. Switching tabs in the same window can expose new content.

In **Settings**, set Watch separately for each provider to **Off**, **30 seconds**, **1**, **2** or **5 minutes**. Offline tips have their own interval. Finish on the provider you want to use and save.

## Appearance

Right-click the face and select **Appearance**. Adjust the icon and text box independently from 70% to 150%. Background transparency ranges from 0% to 75% and leaves text fully opaque. Tick **Dark mode** for a live preview. Choose **Apply** to save or **Reset** followed by **Apply** to restore the defaults.

<img src="docs/images/appearance.png" width="430" alt="Appearance editor with independent size sliders, background transparency and dark mode.">

<img src="docs/images/dark.png" width="485" alt="Dark mode with a larger icon and smaller translucent chat bubble.">

## Privacy and local files

- ChatGPT and API modes send prompts, recent conversation context and any shared images to OpenAI. Ollama sends them to the local service. Review the provider's data settings before sharing.
- Normal use keeps conversation history and screenshots in memory. Settings live in `%LOCALAPPDATA%\Assistling`. Existing installations can reuse the older `AssistantGPT` folder. Windows data protection protects saved keys and account credentials.
- Keep `settings.json` and `connections.bin` private. Never include them in an issue or commit.

## Build and test

From the repository root in Windows PowerShell, run these commands to build and launch the C# WPF app with the .NET Framework compiler.

```powershell
.\source\build.cmd
.\source\Assistling.exe
```

For the self-test, use a fresh writable output directory. The test writes previews, an icon and a report to its working directory.

```powershell
$work = New-Item -ItemType Directory -Path (Join-Path $env:TEMP ([guid]::NewGuid().ToString()))
$test = Start-Process -FilePath (Resolve-Path .\source\Assistling.exe).Path -ArgumentList '--test' -WorkingDirectory $work.FullName -Wait -PassThru
if ($test.ExitCode -eq 0) { Get-Content "$work\tests.txt" } else { Get-Content "$work\test-error.txt" }
```

The example images are rendered from the app with sample content. Tests exercise the Windows UI and synthetic window capture. Sign-in and provider responses are simulated, so passing checks do not establish live service availability.

### Sign a release (maintainers)

Use a publicly trusted code-signing certificate in the current user's Personal store with access to its private key. Open a Windows SDK developer shell with [SignTool](https://learn.microsoft.com/windows/win32/seccrypto/signtool) on PATH. From PowerShell in the repository root, run [the release script](tools/sign-release.ps1) with your certificate's thumbprint.

```powershell
.\tools\sign-release.ps1 -Thumbprint '<40 hexadecimal characters>'
```

The script builds and tests in a temporary directory, signs with SHA-256, requests a DigiCert timestamp and checks the signature. It prints the verified candidate path and hash. Review the candidate before replacing the portable download and updating the version, signing status and checksum above. Keep private keys out of the repository. [SmartScreen](https://learn.microsoft.com/windows/apps/package-and-deploy/smartscreen-reputation) can still warn about a newly signed build.

Assistling is an independent project and is not affiliated with OpenAI or Ollama.
