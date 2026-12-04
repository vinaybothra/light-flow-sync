# Apps2Samsung list

`repository.input.json` describes Light Flow Sync for
[Apps2Samsung](https://github.com/Apps2Samsung/Apps2Samsung): its name, category, description,
picture and where its releases are. The
[Apps2Samsung list workflow](../.github/workflows/apps2samsung.yml) turns it into a signed list
and serves it at:

```text
https://vinaybothra.github.io/light-flow-sync/repository.json.signed
```

Users add that address once in Apps2Samsung ([install guide](../docs/install.md)). The format
is described in
[docs/repositories.md](https://github.com/Apps2Samsung/tizen-community-packages/blob/main/docs/repositories.md)
of tizen-community-packages.

| Field | What it does here |
| --- | --- |
| `repository.id` | Pinned by every client that added the list. Never change it |
| `providers[].prerelease` | `true`: our releases are marked as pre-releases while the project is in early development, and they are listed as normal versions |
| `providers[].match` | Takes the `.wgt`, never the `.sha256` beside it |
| `buildInfo` | The description and the 16:9 picture shown on the app's card |

The icon is taken from the package itself (`tv/service/shared/res/light-flow-sync.png`).
