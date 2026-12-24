# Contributing

Bug reports, VPN app names and pull requests are welcome. For a larger change, open an issue first.

```powershell
dotnet build TunnelMeter.slnx
dotnet test tests/TunnelMeter.Core.Tests
dotnet run --project src/TunnelMeter.App
```

Build output goes to `%LOCALAPPDATA%\TunnelMeter-build`, not the repository.

| Folder | Contents |
|---|---|
| `src/TunnelMeter.Core` | Classification, event decoding, history, storage, plan maths. No UI. |
| `src/TunnelMeter.Sensor` | The program that runs as administrator. |
| `src/TunnelMeter.App` | WPF dashboard, widgets and tray icon. |

## Rules that are easy to break

1. **Never count a byte twice.** VPN apps carry other apps' traffic. They make up the plan total and are never ranked
   beside ordinary apps.
2. **Do not use the VPN adapter's own byte counters.** Some VPN apps loop packets back through it.
3. **Windows usage history cannot see inside the VPN.** Do not present it as VPN use per app.
4. **Keep the sensor small.** No commands, file writes or network access: it runs as administrator.
5. **The app makes no network requests.**
6. Sizes are binary (1 GB = 1024^3), like Windows.

Add tests to `tests/TunnelMeter.Core.Tests` for changes in Core. Hide private apps and sites in screenshots.
