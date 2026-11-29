# Putting AltGuard on GitHub

Use this guide to publish the source code and the built exe.

## What goes in the repository

| Pushed | Not pushed (see `.gitignore`) |
| --- | --- |
| `src/`, `tests/`, `docs/`, `AltGuard.sln`, `README.md`, `PLAN.md`, `.gitignore` | `bin/`, `obj/`, `publish/`, `publish-sc/` (build output) |
| `dist/AltGuard.exe` (ready-to-run build, about 400 KB) | |
| | `altguard.json` (your calibration, presets and window position) |
| | `altguard.log*`, `debug/` (logs and click recordings) |
| | `shots/` (about 80 MB of full-screen game screenshots) |

The ready-to-run exe is committed as `dist/AltGuard.exe`, so it can be downloaded straight from the repository page.
It needs the .NET 8 Desktop Runtime. When you change the code, refresh it before you commit:

```powershell
dotnet publish src/AltGuard -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o publish
```

```powershell
Copy-Item publish\AltGuard.exe dist\AltGuard.exe
```

Don't commit the self-contained build (about 70 MB), because Git repositories handle large binaries badly.
Attach it to a GitHub **Release** instead, as described below.

## One-time setup

1. Install Git from https://git-scm.com. It is already installed on this machine.
2. Set your name and email once. The email is public in every commit, so you can use GitHub's
   `ID+username@users.noreply.github.com` address, which is shown under GitHub → Settings → Emails.

```powershell
git config --global user.name "Your Name"
```

```powershell
git config --global user.email "you@users.noreply.github.com"
```

3. Optional: install the GitHub CLI so you can create the repository from the terminal.

```powershell
winget install --id GitHub.cli
```

```powershell
gh auth login
```

## First push

Run these from the project folder (`C:\Users\Admin\source\repos\AltGuard`):

```powershell
git init -b main
```

```powershell
git add .
```

Check what will be committed. `publish/`, `altguard.json`, logs and `shots/` must not be listed:

```powershell
git status
```

```powershell
git commit -m "Initial commit"
```

Then create the repository and push it. With the GitHub CLI:

```powershell
gh repo create AltGuard --private --source . --push
```

Without the CLI:

1. Create an empty repository on github.com named `AltGuard`. Don't add a README or a .gitignore there.
2. Connect the folder to it and push:

```powershell
git remote add origin https://github.com/<your-user>/AltGuard.git
```

```powershell
git push -u origin main
```

Git opens a browser window to sign in the first time.

## Everyday changes

```powershell
git add .
```

```powershell
git commit -m "Describe the change"
```

```powershell
git push
```

Run the tests before you push:

```powershell
dotnet test AltGuard.sln -c Release
```

## Publishing a release (the exe)

1. Build the exe:

```powershell
dotnet publish src/AltGuard -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o publish
```

2. Tag the version and push the tag:

```powershell
git tag v1.0.0
```

```powershell
git push origin v1.0.0
```

3. Create the release and attach `publish\AltGuard.exe`, either with the CLI:

```powershell
gh release create v1.0.0 publish\AltGuard.exe --title "AltGuard v1.0.0" --notes "First release"
```

or on github.com: **Releases → Draft a new release**, pick the tag, then drag `AltGuard.exe` into the assets.

Only upload `AltGuard.exe`, never the `altguard.json` or `altguard.log` from your `publish` folder.
For players without the .NET runtime, also attach the self-contained build from `publish-sc\`, which is
described in the README.

## Before making the repository public

- Look through `git log -p` once for anything personal.
- Consider adding a `LICENSE` file. GitHub can add one under **Add file → Create new file → `LICENSE`**
  and suggests common licenses.
- A note in the README that AltGuard only reads the screen and never sends input helps players who are
  worried about the game's terms of use. The README already has a section on this.
