# Contributing to Star Citizen Stream Deck

Thank you for your interest in contributing to the Star Citizen Stream Deck plugin! Every contribution counts - whether it's bug reports, feature requests, or code changes.

---

## How to Contribute

### Reporting Issues
- Use the [issue forms](https://github.com/ROBdk97/SCStreamDeck/issues/new/choose) to report bugs or suggest features.
- Include as much detail as possible: steps to reproduce, expected behavior, and your environment (OS, Stream Deck software version, etc.).
- Public issues, pull requests and test fixtures must not contain passphrases, credentials, sensitive telemetry, full profiles or unredacted logs. Use synthetic data for tests.
- Report security vulnerabilities or sensitive privacy incidents privately as described in [SECURITY.md](SECURITY.md). For general privacy questions, use an issue without personal details; see the [privacy notice](docs/privacy.md).

### Submitting Changes
1. Fork the repository.
2. Create a new branch for your changes:
   ```bash
   git checkout -b feature/your-feature-name
   # or
   git checkout -b bugfix/your-bugfix-name
    ```
3. Make your changes following the coding guidelines below.
4. Write or update unit tests if applicable.
5. Commit your changes with clear and descriptive messages:
   ```bash
   git commit -m "Add feature X to improve Y"
   ```
6. Push your branch to your fork:
   ```bash
   git push origin feature/your-feature-name
   ```
7. Open a Pull Request (PR) against the `main` branch of this repository.

**Pull Request Guidelines**: Keep pull requests focused on a single feature, improvement or bug fix. Large or unfocused PRs may be asked to be split or revised.

### Coding Guidelines
- Follow C# best practices.
- Use meaningful variable and method names.
- Explain non-obvious decisions; avoid comments that restate the code.
- Edit Property Inspector sources under `PluginCore\PropertyInspector\js\src` and `css\src`, not the generated assets.
- Run unit tests before submitting.

### Testing

Use Windows, the .NET 11 SDK, and Node.js. These commands build against the published
telemetry SDK without requiring the `star-citizen-local-telemetry` repository:

```powershell
dotnet build SCStreamDeck.slnx -c Release '-p:LocalTelemetryProject='
dotnet test Tests\Tests.csproj -c Release --no-build '-p:LocalTelemetryProject='
node --test Tests\PropertyInspector\*.test.js
.\Tests\Release\release-version.test.ps1
```

Telemetry integration tests use a loopback server and synthetic frames; no game session
or real passphrase is needed. Add focused regression tests for changed behavior.

After editing inspector assets, regenerate and commit their outputs:

```powershell
dotnet run --project Tools\PiAssetsBuilder\PiAssetsBuilder.csproj -- PluginCore\PropertyInspector
```

Check formatting and documentation before opening a PR:

```powershell
dotnet format SCStreamDeck.slnx --no-restore --verify-no-changes
python -m mkdocs build --strict
```

For docs-only changes, the strict documentation build is sufficient.

## Questions?
If you have any questions, feel free to open an issue or contact me on Discord: chris_nw85
