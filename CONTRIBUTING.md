# Contributing

Thanks for helping make Light Flow Sync better. Bug reports, TV compatibility reports,
fixes and documentation all count.

## Ways to help

| You want to | Start here |
| --- | --- |
| Report something broken | [Bug report](https://github.com/vinaybothra/light-flow-sync/issues/new?template=bug_report.yml) |
| Say whether it works on your TV | [TV compatibility report](https://github.com/vinaybothra/light-flow-sync/issues/new?template=tv_compatibility.yml) |
| Suggest an improvement | [Feature request](https://github.com/vinaybothra/light-flow-sync/issues/new?template=feature_request.yml) |
| Ask a question or share your setup | [Discussions](https://github.com/vinaybothra/light-flow-sync/discussions) |
| Report a security problem | [Private advisory](https://github.com/vinaybothra/light-flow-sync/security/advisories/new), see [SECURITY.md](SECURITY.md) |
| Fix something | Look for [`good first issue`](https://github.com/vinaybothra/light-flow-sync/labels/good%20first%20issue) or [`help wanted`](https://github.com/vinaybothra/light-flow-sync/labels/help%20wanted) |

> [!TIP]
> For a larger change, open an issue or a discussion first so we can agree on the
> approach before you spend time on it.

## Making a change

```mermaid
flowchart LR
  F["<b>Fork</b><br/>and branch from main"] --> C["<b>Change</b><br/>with tests"]
  C --> T["<b>Test</b><br/>locally"]
  T --> P["<b>Pull request</b><br/>CI runs"]
  P --> R["<b>Review</b><br/>and merge"]
```

1. Fork the repository and create a branch from `main`: `feature/…`, `fix/…` or `docs/…`.
2. Set up the toolchain with [docs/development.md](docs/development.md).
3. Make the change, with a test where the engine is involved.
4. Run the checks below.
5. Open a pull request and fill in the template. CI runs the same checks.

### Checks

```bash
dotnet test tv/core.tests/Core.Tests.csproj -c Release
(cd hue && "$HUESYNC_PYTHON" -m unittest discover -s tests -t .)
for g in tv/core.tests/generate_*_fixtures.py; do "$HUESYNC_PYTHON" "$g" --check; done
(cd tv/app && npm run build)
```

The engine tests use a mock bridge on the loopback interface and never touch real lights.
They need the .NET SDK from `global.json`, Python 3.9.2 or later with
`hue/requirements-dev.txt`, and OpenSSL 3; the launcher needs Node.js
`^20.19.0 || >=22.12.0`. [docs/development.md](docs/development.md) has the details.

## Ground rules

| Rule | Why |
| --- | --- |
| Code that talks to a bridge checks its identity first and fails closed | A wrong bridge must never get the pairing key |
| Anything that changes the lights saves their state and restores it, also on errors | People's lights should look the way they left them |
| No addresses, ids, serial numbers, keys or certificates in commits | They identify someone's home. Use `<ip>` and `<id>` placeholders |
| Measure effects on a TV, not on a computer | A TV is far slower; an effect that stutters there is dropped |
| Update the README or the relevant document in the same pull request | The docs describe what the code does today |

Commit messages say what changed and why, in the imperative: "Hold colours while the
menu is open", not "fixed stuff".

## Code of conduct

Everyone taking part agrees to the [Code of Conduct](CODE_OF_CONDUCT.md).

## License

By contributing you agree that your contribution is licensed under the
[MIT License](LICENSE).
