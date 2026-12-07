# Licences in this repository

| Part | Licence |
|---|---|
| `src/sms/`: the server, its built-in plugins, MediaEngine, Core, the database providers | AGPL-3.0-only (files adapted from Jellyfin keep GPL-3.0-only, which the AGPL may be combined with) |
| `src/shared/`: `Stratos.Sdk`, the plugin interfaces, the plugin and relay protocol packages | MIT (original code only, so any client, plugin or other implementation can use it) |
| `tests/` | the licence of the code they test |

The full texts are in [`LICENSES/`](LICENSES/), and each folder carries its own `LICENSE` file. Every
source file starts with an SPDX line naming its licence. Code adapted from other projects keeps its
original notice and is listed in `UPSTREAM.md` where present.
