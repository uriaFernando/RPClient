# Contributing to RPClient

## Set up

You need Windows and the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0). Nothing else.

| To | Command |
|---|---|
| Open the app | `dotnet run --project src/RPClient.App` |
| Run the tests | `dotnet test` |
| Build `RPClient.exe` | `dotnet publish src/RPClient.App -c Release -r win-x64 --self-contained false -o publish` |
| Build `RPClient-standalone.exe` | The same command with `--self-contained`, without `false`; then rename the file |

The tests use a simulated Discord, so they don't change your presence. The app does: it uses your Discord and the data in `%APPDATA%\RPClient`. To use another folder, set the `RPCLIENT_DATA` environment variable. If a copy is already open, `dotnet run` only brings it to the front; exit it from the tray first.

## Propose a change

1. Fork the repository and create a branch from `main`.
2. Make the change, and add tests if it affects behavior.
3. Open a pull request. GitHub runs the tests, builds both executables and checks that they start. You can download them from that run.
4. The maintainer reviews and merges it. `main` only accepts changes through pull requests that pass the tests, and only the maintainer's approval counts.

Compiler warnings count as errors. Names in the code are in English. Comments, commits, issues and pull requests can be in English or Spanish, whichever you prefer: much of the existing code is commented in Spanish, but you don't need to follow that.

## Texts and translations

The app's texts are in [Texts.resx](src/RPClient.Core/Texts.resx) (English, the default) and [Texts.es.resx](src/RPClient.Core/Texts.es.resx) (Spanish). A test checks that both have the same texts.

To add a language, copy `Texts.resx` as `Texts.<code>.resx`, translate it, and add the language to `Language.cs`, to the list in `MainViewModel.Languages` and to `SatelliteResourceLanguages` in `RPClient.App.csproj`.

## Publish a version

Every merge to `main` publishes a [release](https://github.com/uriaFernando/RPClient/releases), as long as the tests pass and both executables start.

- **Number:** `2.1.N`, where `N` goes up on its own. To move to `2.2` or `3.0`, change the version in [release.yml](.github/workflows/release.yml).
- **Notes:** the titles of the commits since the previous version, so they should make sense on their own.
- **Without publishing:** add `[skip ci]` to the message of the merge, for example if you only change documentation. Don't add it to the commits of the pull request: its tests wouldn't run, and without them it can't be merged.

## Static analysis

[SonarQube Cloud](https://sonarcloud.io/summary/new_code?id=uriaFernando_RPClient) analyzes every push to `main` and every pull request. Its workflow needs the `SONAR_TOKEN` secret; without it, the analysis is skipped. It doesn't block releases.
