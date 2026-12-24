# TunnelMeter

**See which apps use up your VPN data plan.**

**[Download for Windows 11](https://github.com/asiln/TunnelMeter/releases/latest)**

Windows lists everything sent through a VPN under one name: the VPN app. TunnelMeter looks inside, and shows which apps
and sites are behind it, how much of your plan is left, and when it will run out.

![Overview page with plan use, live speed and a daily chart](docs/overview.png)

*All screenshots use made-up data.*

## Features

- **Apps inside the VPN**, with the sites each one talks to.
- **VPN and direct traffic kept apart**, so a big download outside the VPN is not blamed for your plan.
- **Plan tracking**: used, left, and the day it runs out at your current pace.
- **30 days of history on first launch**, read from Windows' own records.
- **A taskbar readout**: speed, VPN use today, a ring showing how much of the plan is used, and all internet use today. Drag it along the taskbar, or switch to a floating widget.
- **Private**: no account, no telemetry, and the app makes no network requests.

| On the taskbar | Floating |
|---|---|
| ![Taskbar readout](docs/taskbar.png) | ![Floating widget](docs/widget.png) |

![Apps page listing VPN use per app and per site](docs/apps.png)

## Install

You need 64-bit Windows 11.

1. Download `TunnelMeter-Setup.exe` from the [latest release](https://github.com/asiln/TunnelMeter/releases/latest).
2. Run it and approve the administrator prompt. Nothing else needs to be installed.

The installer is not code-signed, so Windows SmartScreen may warn that the publisher is unknown. If you want to go ahead,
choose **More info**, then **Run anyway**. Each release lists the file's SHA-256, and is built from this repository by
[GitHub Actions](.github/workflows/build.yml).

To remove it, use **Settings > Apps > Installed apps**. Your recorded usage is kept; delete it first in TunnelMeter's own
Settings, or delete the folder `%LOCALAPPDATA%\TunnelMeter` afterwards.

### Build it yourself

This needs the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0).

```powershell
git clone https://github.com/asiln/TunnelMeter.git
cd TunnelMeter
powershell -ExecutionPolicy Bypass -File scripts/publish.ps1
powershell -ExecutionPolicy Bypass -File scripts/install.ps1
```

`scripts/uninstall.ps1` removes that copy. To try the app without installing, run
`dotnet run --project src/TunnelMeter.App`.

## Using it

1. Open **Settings** and enter your plan size and renewal day.
2. If you did not run the installer, turn on per-app measuring on the **Overview** page and approve the prompt.
3. Compare with your provider: enter the usage it reports, and TunnelMeter shows how much came from other devices.

Per-app VPN figures start when measuring starts. Windows keeps no record of them for earlier days.

## How it works

```
 Windows network events --> Sensor (administrator) --one-way pipe--> App (normal user) --> local database
 Windows usage history  ------------------------------------------>
```

The **sensor** is a small separate program, because reading network events needs administrator rights. It sees the app,
size and addresses of each transfer, never the contents. It accepts no commands, writes no files and opens no ports.

A byte sent through a VPN is seen twice: from the app to the VPN, then from the VPN app to the internet. TunnelMeter
counts the first towards the app and the second towards the plan, and never adds them together.

## Privacy

Everything stays in `%LOCALAPPDATA%\TunnelMeter`. Site names are deleted after 30 days, and **Settings** can delete all
recorded data at any time.

## VPN support

VPN apps are recognised by process name. The list covers WireGuard, OpenVPN, sing-box, Xray, V2Ray, Clash, Happ,
Hiddify, NekoRay, AmneziaVPN, Outline, Cloudflare WARP, NordVPN, ExpressVPN, Proton VPN, Surfshark, Mullvad, Windscribe
and others. Few of these have been tested in practice, so reports are welcome.
If yours is missing, add it to [`VpnCarriers.cs`](src/TunnelMeter.Core/VpnCarriers.cs) or open an issue.

## Known limits

- This is an early version. The accuracy of per-app VPN figures has not been checked against a large download yet.
- The plan total is higher than the sum of the apps, because VPN overhead and packet headers are not counted per app.
- Without the sensor, today's totals can be an hour or more behind, because Windows records them late.
- Browsers that use encrypted DNS show addresses instead of site names.
- Traffic from WSL and virtual machines may appear as System or not at all.
- The taskbar readout covers the main taskbar only. Windows offers no official way to add content there, so it is a
  small window that follows the taskbar.

## Contributing

See [CONTRIBUTING.md](CONTRIBUTING.md). Licensed under the [MIT License](LICENSE).
