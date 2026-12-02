# Statusinator

Statusinator is a Windows system-tray app that monitors GitHub's public status
API. It watches Actions, Pull Requests, and Git Operations by default, checks
every 60 seconds, and notifies you when a monitored component changes state or
recovers.

## Screenshots

The tray tooltip shows the overall status of the selected GitHub components:

![Statusinator tray icon with GitHub operational tooltip](docs/images/tray-tooltip.png)

Right-click the icon for component statuses and actions:

![Tray menu showing GitHub component statuses and actions](docs/images/tray-menu.png)

Choose which components to monitor and configure notifications and startup:

![Statusinator settings showing component and behavior options](docs/images/settings.png)

## Run

Open `Statusinator\Statusinator.csproj` in Visual Studio or run:

```powershell
dotnet run --project .\Statusinator\Statusinator.csproj
```

The app stays in the notification area. Right-click its tray icon to refresh,
open GitHub Status, change settings, or exit. Settings are stored under
`%LOCALAPPDATA%\Statusinator`.

Settings lists the components currently reported by GitHub. If the component
list cannot be loaded, your existing selections remain available and you can
retry. Previously selected components that GitHub no longer reports are marked
in the list and remain selected until you remove them. GitHub's informational
"Visit www.githubstatus.com for more information" entry is not offered as a
service; if previously selected, it is marked so you can uncheck it.

## Publish a self-contained executable

```powershell
dotnet publish .\Statusinator\Statusinator.csproj -c Release -r win-x64 --self-contained true /p:PublishSingleFile=true
```

The executable is written to
`Statusinator\bin\Release\net10.0-windows\win-x64\publish`.

## GitHub Actions

The Windows workflow runs on pushes, pull requests, and manual dispatch. It runs
the tests and publishes a self-contained x64 build as the
`statusinator-win-x64` workflow artifact. Download and extract the artifact,
then run `Statusinator.exe` from the extracted folder; keep the accompanying
native libraries with it. Workflow artifacts are build outputs, not GitHub
releases or installers.

Statusinator uses GitHub's public status endpoint and does not require a GitHub
account, token, or repository permissions.

## Test

On Windows, run `dotnet run --project .\Statusinator.Tests\Statusinator.Tests.csproj`
to check the tray tooltip, component selection, and offline recovery. The tests briefly open
settings windows and use simulated API responses.

## License

Statusinator is licensed under the [MIT License](LICENSE).
