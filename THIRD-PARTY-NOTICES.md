# Third-party notices

Software that Stratos runs, loads or depends on, with its licence. This is a skeleton: it is completed
before the first release (REL tasks). "To confirm" means the licence could not be verified from a source
named in this file; it is never a guess.

**Sources.** Every NuGet row links to the package page on nuget.org. The licence was read from the package's
nuspec (`https://api.nuget.org/v3-flatcontainer/<id>/<version>/<id>.nuspec`) on **2026-10-18** for the rows
marked ✔ in the last column. The other rows carry the check from earlier passes (2026-10-17 and before, see
the notes in `git log -- THIRD-PARTY-NOTICES.md`) and are re-read at the next release.

## Programs Stratos starts or loads

| Component | Licence | How Stratos uses it | Source |
|---|---|---|---|
| jellyfin-ffmpeg | GPL-3.0-or-later (configured with `--enable-gpl --enable-version3`). Shipped in the official Docker image (version 8.1.3-1; REL-07) | Run as a **separate program** (subprocess). Never linked into Stratos. Installed in the image under `/usr/lib/jellyfin-ffmpeg`. For installs without Docker, the fetch scripts (`scripts/ffmpeg/fetch-jellyfin-ffmpeg.sh`, `.ps1`; REL-08) download the same pinned release from its official releases and verify its SHA-256. | Release & source offer: <https://github.com/jellyfin/jellyfin-ffmpeg/releases/tag/v8.1.3-1> ✔ (read 2026-10-20) |
| FFmpeg (external) | LGPL-2.1-or-later; GPL-2.0-or-later or GPL-3.0-or-later depending on build flags | Run as a **separate program** (subprocess). Never linked into Stratos. Found via configuration, `STRATOS_FFMPEG_PATH`, the bundled folder, jellyfin-ffmpeg's standard locations, or `PATH`. | <https://ffmpeg.org/legal.html> ✔ |
| fpcalc (Chromaprint) | MIT for Chromaprint's own code; as a whole LGPL-2.1, because it includes parts of FFmpeg (the project's `LICENSE.md`). A build that uses an FFT library under the GPL becomes GPL, so the library of the build we ship is to confirm. | Run as a **separate program** (subprocess, `fpcalc -raw`) for intro detection (INTRO-01). Never linked into Stratos. Installed in the Docker image from Debian's `libchromaprint-tools`. | <https://github.com/acoustid/chromaprint/blob/master/LICENSE.md> ✔ (read 2026-10-18); source: <https://github.com/acoustid/chromaprint> |
| libmpv | LGPL-2.1-or-later (built with `-Dgpl=false`) or GPL-2.0-or-later / GPL-3-or-later (default and distro builds); any build may be bundled (D-02, owner 2026-10-19) | Loaded **dynamically** by the desktop clients as the playback engine (`Stratos.Client.Playback/Mpv`, CLI-PLAY-03). Details below. | <https://github.com/mpv-player/mpv/blob/master/Copyright> ✔ |

### jellyfin-ffmpeg in the Docker image (REL-07)

- **Version shipped:** `8.1.3-1` (portable Linux builds for `amd64` and `arm64`, pinned by SHA-256 in `Dockerfile`).
- **Licence:** **GPL-3.0-or-later** (built with `--enable-gpl --enable-version3`, see `ffmpeg -version`). Run as an independent binary (subprocess only, `STRATOS_FFMPEG_PATH=/usr/lib/jellyfin-ffmpeg`). Never linked into Stratos.
- **Source code offer:** In compliance with the GPL-3.0 source offer requirement, the complete source code and build recipes for the exact jellyfin-ffmpeg build shipped in the Docker image are available at:
  - Upstream release page: <https://github.com/jellyfin/jellyfin-ffmpeg/releases/tag/v8.1.3-1>
  - Source archive: <https://github.com/jellyfin/jellyfin-ffmpeg/archive/refs/tags/v8.1.3-1.tar.gz>
  - Git repository & commit: <https://github.com/jellyfin/jellyfin-ffmpeg/tree/253db2a7b0a8045c54ce68ce33d7f601229b1822>
- **Using another FFmpeg:** The container sets `STRATOS_FFMPEG_PATH=/usr/lib/jellyfin-ffmpeg` by default. To use a different FFmpeg build, mount the binary or directory into the container and set `STRATOS_FFMPEG_PATH` (or configuration `Ffmpeg:Path`) to that path (see `docs/admin/docker.md`).

### libmpv: how it is shipped (CLI-PLAY-03)

- **Loaded at run time, never linked.** The engine finds the library through `STRATOS_MPV_PATH`, a path in `MpvMediaPlayerOptions`, the folder of the app, then the system's, so a user can replace the file.
- **Windows and macOS:** the installer or app folder bundles a libmpv build (`libmpv-2.dll`, `libmpv.2.dylib`). Any build is allowed (GPL builds too: the apps are GPL-3.0-only). It needs, at release: the licence texts of mpv and of every FFmpeg library inside it, and a **source offer for the exact libmpv and FFmpeg shipped** (pinned versions plus build script, or the upstream source archives). **No build is bundled yet**; this comes with packaging (REL).
- **Linux:** the app uses the distro's libmpv (for example Debian/Ubuntu `libmpv2`, a GPL-3+ build per its `copyright` file). Nothing is redistributed. A Flatpak bundle later carries the same obligations as above.

## NuGet packages

Packages in `Directory.Packages.props`, with the version pinned there. Licences are the nuspec's expression
(or its licence file where noted). The version in the cache can be newer than the pinned one; check again when
versions change. `scripts/ci/check-licenses.py` enforces the licence rules per product folder (D-01).

| Package (version) | Licence | Notes | Source | Checked |
|---|---|---|---|---|
| Dapper (2.1.89) | Apache-2.0 | | <https://www.nuget.org/packages/Dapper/2.1.89> | |
| TagLibSharp (2.3.0) | LGPL-2.1-only | Music plugin (SMS only): reads audio tags and embedded covers. Used as an unmodified library; LGPL-2.1 is compatible with SMS's AGPL-3.0-only and with GPL-3.0-only (D-01). Last release 2022 | <https://www.nuget.org/packages/TagLibSharp/2.3.0> | ✔ |
| SharpCompress (0.50.4) | MIT | Comics plugin (SMS only): reads CBZ, CBR, CB7 and CBT archives without extracting them. Version 0.50.4 | <https://www.nuget.org/packages/SharpCompress/0.50.4> | |
| Net.Codecrete.QrCodeGenerator (3.2.1) | MIT | SMS host (AUTH-08.3): encodes the setup QR code drawn in the log. No dependencies. By Manuel Bleichenbacher, a port of Project Nayuki's QR code generator (MIT) | <https://www.nuget.org/packages/Net.Codecrete.QrCodeGenerator/3.2.1> and <https://github.com/manuelbl/QrCodeGenerator> | ✔ (nuspec read 2026-11-19) |
| dbup-core (6.1.1) | MIT | | <https://www.nuget.org/packages/dbup-core/6.1.1> | |
| dbup-postgresql (7.0.1) | MIT | | <https://www.nuget.org/packages/dbup-postgresql/7.0.1> | |
| dbup-sqlite (6.0.4) | MIT | | <https://www.nuget.org/packages/dbup-sqlite/6.0.4> | |
| Microsoft.Data.Sqlite (10.0.14) | MIT | | <https://www.nuget.org/packages/Microsoft.Data.Sqlite/10.0.14> | |
| Microsoft.Extensions.Configuration (10.0.14) | MIT | | <https://www.nuget.org/packages/Microsoft.Extensions.Configuration/10.0.14> | |
| Microsoft.Extensions.Configuration.Abstractions (10.0.14) | MIT | | <https://www.nuget.org/packages/Microsoft.Extensions.Configuration.Abstractions/10.0.14> | |
| Microsoft.Extensions.DependencyInjection (10.0.14) | MIT | | <https://www.nuget.org/packages/Microsoft.Extensions.DependencyInjection/10.0.14> | |
| Microsoft.Extensions.DependencyInjection.Abstractions (10.0.14) | MIT | | <https://www.nuget.org/packages/Microsoft.Extensions.DependencyInjection.Abstractions/10.0.14> | |
| Microsoft.Extensions.Http (10.0.14) | MIT | | <https://www.nuget.org/packages/Microsoft.Extensions.Http/10.0.14> | |
| Microsoft.Extensions.Http.Resilience (10.10.0) | MIT | Retries, backoff and rate limiting for the TMDb client (VID-02). Its nuspec (2026-10-18) gives MIT and depends on the Polly packages below | <https://www.nuget.org/packages/Microsoft.Extensions.Http.Resilience/10.10.0> | ✔ |
| Polly.Core (resolved through the resilience packages; the 10.10.0 nuspec names Polly.Extensions 8.4.2 and Polly.RateLimiting 8.4.2) | BSD-3-Clause | Read from the Polly.Core nuspec at 8.6.6 (2026-10-18). The version the restore picks is **to confirm** from the lock file or `dotnet list package --include-transitive` | <https://www.nuget.org/packages/Polly.Core/8.6.6> | ✔ |
| Microsoft.Extensions.Logging.Abstractions (10.0.14) | MIT | | <https://www.nuget.org/packages/Microsoft.Extensions.Logging.Abstractions/10.0.14> | |
| Microsoft.Extensions.Options.ConfigurationExtensions (10.0.14) | MIT | | <https://www.nuget.org/packages/Microsoft.Extensions.Options.ConfigurationExtensions/10.0.14> | |
| Npgsql (10.0.3) | PostgreSQL licence (permissive) | Nuspec expression `PostgreSQL` (2026-10-18) | <https://www.nuget.org/packages/Npgsql/10.0.3> | ✔ |
| Microsoft.AspNetCore.OpenApi (10.0.14) | MIT | | <https://www.nuget.org/packages/Microsoft.AspNetCore.OpenApi/10.0.14> | |
| Scalar.AspNetCore (2.17.14) | MIT | Development only | <https://www.nuget.org/packages/Scalar.AspNetCore/2.17.14> | |
| Serilog.AspNetCore (10.0.0) | Apache-2.0 | | <https://www.nuget.org/packages/Serilog.AspNetCore/10.0.0> | |
| NATS.Client.Core (3.3.2), with NATS.Client.Abstractions (3.3.2) and NATS.NKeys (1.0.1) | Apache-2.0 | SMRS only (SMRS-05, the relay cluster bus); the core package of NATS.Net, not the bundle (no JetStream, KV or object store). Nuspec expressions checked 2026-10-31 | <https://www.nuget.org/packages/NATS.Client.Core/3.3.2> | |
| NSec.Cryptography (26.4.0) | MIT | Nuspec 2026-10-18: MIT. It depends on the **libsodium** native library (below) | <https://www.nuget.org/packages/NSec.Cryptography/26.4.0> | ✔ |
| libsodium (1.0.22, the version NSec.Cryptography 26.4.0 requires as `[1.0.22, 1.0.23)`) | ISC | Native library under NSec. Nuspec of the libsodium package, 2026-10-18 | <https://www.nuget.org/packages/libsodium/1.0.22> and <https://libsodium.org/> | ✔ |
| Microsoft.AspNetCore.Authentication.JwtBearer (10.0.14), with Microsoft.IdentityModel.* | MIT | SMS host only (AUTH-03); the EdDSA signature provider is Stratos code on NSec | <https://www.nuget.org/packages/Microsoft.AspNetCore.Authentication.JwtBearer/10.0.14> | |
| System.Security.Cryptography.Pkcs (10.0.14) | MIT | Pinned for the security advisories listed in `Directory.Packages.props` (SSM desktop build, through Microsoft.Windows.Compatibility) | <https://www.nuget.org/packages/System.Security.Cryptography.Pkcs/10.0.14> | ✔ |
| System.Security.Cryptography.Xml (10.0.14) | MIT | As above | <https://www.nuget.org/packages/System.Security.Cryptography.Xml/10.0.14> | ✔ |
| SMBLibrary (1.5.8.1) | LGPL-3.0-or-later | SMS only (D-01). Its System.Buffers dependency is MIT | <https://www.nuget.org/packages/SMBLibrary/1.5.8.1> | |
| SkiaSharp (3.119.2) | MIT | Images (VID-04, SMS host only): resizing and encoding | <https://www.nuget.org/packages/SkiaSharp/3.119.2> | ✔ |
| SkiaSharp.NativeAssets.Linux.NoDependencies, .macOS, .Win32 (3.119.2) | MIT (wrapper); the native library is Skia, **BSD-3-Clause** | The native binaries SkiaSharp loads. Skia's licence file (2011 Google Inc., BSD-3 text) is the source for the native part | <https://www.nuget.org/packages/SkiaSharp.NativeAssets.macOS/3.119.2> and <https://github.com/google/skia/blob/main/LICENSE> | ✔ |
| BlurHashSharp (1.3.4) | MIT | Image placeholders (VID-04) | <https://www.nuget.org/packages/BlurHashSharp/1.3.4> | ✔ |
| BouncyCastle.Cryptography (2.7.0) | MIT | Clients: device Ed25519 identity (CLI-CORE-02); pure managed code | <https://www.nuget.org/packages/BouncyCastle.Cryptography/2.7.0> | ✔ |
| Tmds.MDns (0.10.1) | MIT | Clients: mDNS browse for `_stratos._tcp` on the desktop (CLI-CORE-03) | <https://www.nuget.org/packages/Tmds.MDns/0.10.1> | ✔ |
| Xamarin.AndroidX.Media3.ExoPlayer, .ExoPlayer.Hls, .Session (1.11.1) | MIT AND Apache-2.0 | Clients, Android only: the Media3 engine and its media session (CLI-PLAY-02, SPK-01). Microsoft's bindings (MIT) of Google's androidx.media3 (Apache-2.0); bring Media3.Common, .DataSource, .Extractor, .Decoder, .Container, .Database and Guava's Android bindings. Pinned with `VersionOverride` in `Stratos.Client.Playback.csproj` until they move to `Directory.Packages.props` | <https://www.nuget.org/packages/Xamarin.AndroidX.Media3.ExoPlayer/1.11.1> | ✔ |
| Xamarin.AndroidX.Lifecycle.LiveData.Core, .Process, .ViewModelSavedState (2.11.0.1) | MIT AND Apache-2.0 | Clients, Android only: lifted to the Lifecycle version Media3.Session needs (Uno.Sdk 6.7.30 brings 2.8.7 parts that refuse it) | <https://www.nuget.org/packages/Xamarin.AndroidX.Lifecycle.Process/2.11.0.1> | ✔ |
| MinVer (8.0.0) | Apache-2.0 | Build-time only: version from git tags (REL-03); `PrivateAssets=all` keeps it out of the packages | <https://www.nuget.org/packages/MinVer/8.0.0> | ✔ |
| Microsoft.CodeAnalysis.BannedApiAnalyzers (5.6.0) | MIT | Build-time analyzer for every project (CORE-02.1) | <https://www.nuget.org/packages/Microsoft.CodeAnalysis.BannedApiAnalyzers/5.6.0> | ✔ |
| 12dicts word list (`2of5core`, Alan Beale) | Public domain (acknowledgement requested) | The passphrase suggestion's word list in `Stratos.Sdk` (`Passwords/passphrase-words.txt`, 3,327 words); read from <https://wordlist.aspell.net/12dicts-readme/>. Thanks to Alan Beale | <https://wordlist.aspell.net/12dicts-readme/> | |
| SecLists (Daniel Miessler), `xato-net-10-million-passwords-10000.txt` | MIT | The 3,000 most common passwords of 8 or more characters, embedded in `Stratos.Core` for the password policy (`Auth/Resources/common-passwords.txt`); commit `04a690d` | <https://github.com/danielmiessler/SecLists> | |
| Google.Protobuf (3.36.2) | BSD-3-Clause | The out-of-process plugin protocol (`Stratos.Plugin.Protocol`, MIT; OOP-01) | <https://www.nuget.org/packages/Google.Protobuf/3.36.2> | |
| Grpc.Core.Api (2.84.0) | Apache-2.0 | The plugin protocol's generated stubs | <https://www.nuget.org/packages/Grpc.Core.Api/2.84.0> | |
| Grpc.Tools (2.84.0) | Apache-2.0 | Build-time only: generates the C# code from the `.proto` files | <https://www.nuget.org/packages/Grpc.Tools/2.84.0> | |
| Grpc.Net.Client (2.84.0), with Grpc.Net.Common | Apache-2.0 | Tests only for now (the conformance suite); later the host's side of the plugin protocol | <https://www.nuget.org/packages/Grpc.Net.Client/2.84.0> | |
| Grpc.AspNetCore.Server (2.84.0) | Apache-2.0 | Tests only for now (the sample worker); later the .NET worker SDK | <https://www.nuget.org/packages/Grpc.AspNetCore.Server/2.84.0> | |
| AwesomeAssertions (9.6.0) | Apache-2.0 | Tests only | <https://www.nuget.org/packages/AwesomeAssertions/9.6.0> | |
| coverlet.MTP (10.1.0) | MIT | Tests only | <https://www.nuget.org/packages/coverlet.MTP/10.1.0> | |
| Bogus (35.6.5) | MIT | Tests only. Declared as a licence file in the package; the file's first line reads "MIT License" | <https://www.nuget.org/packages/Bogus/35.6.5> | |
| NSubstitute (6.2.0) | BSD-3-Clause | Tests only | <https://www.nuget.org/packages/NSubstitute/6.2.0> | |
| Microsoft.AspNetCore.SignalR.Client (10.0.14) | MIT | Tests only | <https://www.nuget.org/packages/Microsoft.AspNetCore.SignalR.Client/10.0.14> | |
| ZXing.Net (0.16.11) | Apache-2.0 | Tests only (AUTH-08.3): decodes the setup QR code in the tests. No dependencies on net8.0 and later | <https://www.nuget.org/packages/ZXing.Net/0.16.11> | ✔ (nuspec read 2026-11-19) |
| Testcontainers (4.16.0) | MIT | Tests only | <https://www.nuget.org/packages/Testcontainers/4.16.0> | |
| Testcontainers.PostgreSql (4.16.0) | MIT | Tests only | <https://www.nuget.org/packages/Testcontainers.PostgreSql/4.16.0> | |
| xunit.v3 (4.0.2) | Apache-2.0 | Tests only | <https://www.nuget.org/packages/xunit.v3/4.0.2> | |
| xunit.v3.assert (4.0.2) | Apache-2.0 | Tests only | <https://www.nuget.org/packages/xunit.v3.assert/4.0.2> | |
| xunit.v3.extensibility.core (4.0.2) | Apache-2.0 | Tests only | <https://www.nuget.org/packages/xunit.v3.extensibility.core/4.0.2> | |

## Uno Platform (SMP, SSM)

| Package (version) | Licence | Notes | Source | Checked |
|---|---|---|---|---|
| Uno.Sdk (6.7.30, pinned in `global.json`) | Apache-2.0 | The Uno SDK brings in the Uno Platform packages (`Uno.UI` and its implicit packages) at versions the SDK chooses. **Those are not yet listed one by one**: to add when the client projects are built for release (REL) | <https://www.nuget.org/packages/Uno.Sdk/6.7.30> and <https://github.com/unoplatform/uno.templates> | ✔ |

### Uno Platform packages restored by SSM (and, until FORK-02, SMP) (H9, GAPS #31)

The list is `dotnet list package --include-transitive` for `src/smp/Stratos.MediaPlayer` (removed in FORK-02, tag `uno-final`) and `src/ssm/Stratos.ServerManager`, at the resolved versions. Each licence is the nuspec expression of that exact version, read from the local NuGet cache on **2026-10-31** (no build, no network). Where a package has no licence element and no licence file, its row says **To confirm**; it is never a guess.

| Package (version) | Licence | Notes | Source | Checked |
|---|---|---|---|---|
| Uno.Resizetizer (1.12.7) | Apache-2.0 | Uno Platform, SMP and/or SSM | <https://www.nuget.org/packages/Uno.Resizetizer/1.12.7> | cache 2026-10-31 |
| Uno.Extensions.Logging.WebAssembly.Console (1.7.0) | Apache-2.0 | Uno Platform, SMP and/or SSM | <https://www.nuget.org/packages/Uno.Extensions.Logging.WebAssembly.Console/1.7.0> | cache 2026-10-31 |
| Uno.Wasm.Bootstrap, Uno.Wasm.Bootstrap.DevServer (10.0.98) | Apache-2.0 | Uno Platform, SMP and/or SSM | <https://www.nuget.org/packages/Uno.Wasm.Bootstrap/10.0.98>; <https://www.nuget.org/packages/Uno.Wasm.Bootstrap.DevServer/10.0.98> | cache 2026-10-31 |
| Uno.Fonts.Fluent (2.6.1) | Apache-2.0 | Uno Platform, SMP and/or SSM | <https://www.nuget.org/packages/Uno.Fonts.Fluent/2.6.1> | cache 2026-10-31 |
| Uno.Fonts.OpenSans (2.9.4) | Apache-2.0 | Uno Platform, SMP and/or SSM | <https://www.nuget.org/packages/Uno.Fonts.OpenSans/2.9.4> | cache 2026-10-31 |
| Uno.Core.Extensions, Uno.Core.Extensions.Collections, Uno.Core.Extensions.Disposables, Uno.Core.Extensions.Equality, Uno.Core.Extensions.Logging, Uno.Core.Extensions.Logging.Singleton (4.1.1) | Apache-2.0 | Uno Platform, SMP and/or SSM | <https://www.nuget.org/packages/Uno.Core.Extensions/4.1.1>; <https://www.nuget.org/packages/Uno.Core.Extensions.Collections/4.1.1>; <https://www.nuget.org/packages/Uno.Core.Extensions.Disposables/4.1.1>; … | cache 2026-10-31 |
| Uno.Foundation, Uno.Foundation.Logging, Uno.Foundation.Runtime.WebAssembly, Uno.UI.Adapter.Microsoft.Extensions.Logging, Uno.WinRT, Uno.WinUI, Uno.WinUI.DevServer, Uno.WinUI.DevServer.Messaging, Uno.WinUI.Graphics2DSK, Uno.WinUI.Lottie, Uno.WinUI.Runtime.Skia, Uno.WinUI.Runtime.Skia.Android, Uno.WinUI.Runtime.Skia.Linux.FrameBuffer, Uno.WinUI.Runtime.Skia.MacOS, Uno.WinUI.Runtime.Skia.WebAssembly.Browser, Uno.WinUI.Runtime.Skia.Win32, Uno.WinUI.Runtime.Skia.X11, Uno.WinUI.Runtime.WebAssembly (6.7.135) | Apache-2.0 | Uno Platform, SMP and/or SSM | <https://www.nuget.org/packages/Uno.Foundation/6.7.135>; <https://www.nuget.org/packages/Uno.Foundation.Logging/6.7.135>; <https://www.nuget.org/packages/Uno.Foundation.Runtime.WebAssembly/6.7.135>; … | cache 2026-10-31 |
| Uno.Material.WinUI, Uno.Material.WinUI.Markup, Uno.Themes.WinUI, Uno.Themes.WinUI.Markup (7.1.1) | Apache-2.0 | Uno Platform, SMP and/or SSM | <https://www.nuget.org/packages/Uno.Material.WinUI/7.1.1>; <https://www.nuget.org/packages/Uno.Material.WinUI.Markup/7.1.1>; <https://www.nuget.org/packages/Uno.Themes.WinUI/7.1.1>; … | cache 2026-10-31 |
| Uno.Extensions.Configuration, Uno.Extensions.Core, Uno.Extensions.Core.WinUI, Uno.Extensions.Hosting, Uno.Extensions.Hosting.WinUI, Uno.Extensions.Localization, Uno.Extensions.Localization.WinUI, Uno.Extensions.Logging.Serilog, Uno.Extensions.Logging.WinUI, Uno.Extensions.Navigation, Uno.Extensions.Navigation.Toolkit.WinUI, Uno.Extensions.Navigation.WinUI, Uno.Extensions.Navigation.WinUI.Markup, Uno.Extensions.Serialization, Uno.Extensions.Storage, Uno.Extensions.Storage.WinUI (7.3.6) | Apache-2.0 | Uno Platform, SMP and/or SSM | <https://www.nuget.org/packages/Uno.Extensions.Configuration/7.3.6>; <https://www.nuget.org/packages/Uno.Extensions.Core/7.3.6>; <https://www.nuget.org/packages/Uno.Extensions.Core.WinUI/7.3.6>; … | cache 2026-10-31 |
| Uno.Toolkit, Uno.Toolkit.WinUI, Uno.Toolkit.WinUI.Markup, Uno.Toolkit.WinUI.Material, Uno.Toolkit.WinUI.Material.Markup (9.1.3) | Apache-2.0 | Uno Platform, SMP and/or SSM | <https://www.nuget.org/packages/Uno.Toolkit/9.1.3>; <https://www.nuget.org/packages/Uno.Toolkit.WinUI/9.1.3>; <https://www.nuget.org/packages/Uno.Toolkit.WinUI.Markup/9.1.3>; … | cache 2026-10-31 |
| Uno.Sdk.Extras (6.3.1) | **Uno Platform EULA, not an open-source licence** (`LICENSE.md` in the package): free for personal or internal business use; no distribution, no modification | Build SDK package (`buildTransitive`), added implicitly by the Uno.Sdk project SDK (`(A)` in `dotnet list package`). Ships `ThirdPartyNotices.txt` (MIT for the Xamarin SDK code) | <https://www.nuget.org/packages/Uno.Sdk.Extras/6.3.1> | cache 2026-10-31. **To confirm** whether any of its files reach the app binaries; **LEG-04 decision for the owner / main agent** |
| Uno.Diagnostics.Eventing (2.0.1) | Apache-2.0 (the repo's `License.md`: the Apache 2.0 text, read on the default branch) | The file's heading names `Uno.MonoAnalyzers`, a copy from another repo. The version's commit is not in the nuspec, so the default branch was read | <https://github.com/unoplatform/Uno.Diagnostics.Eventing> | 2026-10-31 (H10) |
| Uno.Extensions.Markup.Generators (6.7.21) | To confirm | No licence element or file in the package. The pinned source commit is not in the public `unoplatform/uno` repo (checked 2026-10-31), or the repo is not public (HotDesign). The copyright line says "all rights reserved" | <https://www.nuget.org/packages/Uno.Extensions.Markup.Generators/6.7.21> | cache 2026-10-31 |
| Uno.Extensions.Markup.WinUI (6.7.21) | To confirm | No licence element or file in the package. The pinned source commit is not in the public `unoplatform/uno` repo (checked 2026-10-31), or the repo is not public (HotDesign). The copyright line says "all rights reserved" | <https://www.nuget.org/packages/Uno.Extensions.Markup.WinUI/6.7.21> | cache 2026-10-31 |
| Uno.Fonts.Roboto (2.2.2) | Apache-2.0 (the repo's `LICENSE.md`, default branch, read 2026-10-31) | The packaging repo's licence. The Roboto font's own upstream licence is **not read** here | <https://github.com/unoplatform/uno.fonts> | 2026-10-31 (H10) |
| Uno.Settings.DevServer (1.13.4) | To confirm | No licence element or file in the package. The pinned source commit is not in the public `unoplatform/uno` repo (checked 2026-10-31), or the repo is not public (HotDesign). The copyright line says "all rights reserved" | <https://www.nuget.org/packages/Uno.Settings.DevServer/1.13.4> | cache 2026-10-31 |
| Uno.UI.App.Mcp (1.3.7) | To confirm | No licence element or file in the package. The pinned source commit is not in the public `unoplatform/uno` repo (checked 2026-10-31), or the repo is not public (HotDesign). The copyright line says "all rights reserved" | <https://www.nuget.org/packages/Uno.UI.App.Mcp/1.3.7> | cache 2026-10-31 |
| Uno.UI.HotDesign (1.20.485) | To confirm | No licence element or file in the package. The pinned source commit is not in the public `unoplatform/uno` repo (checked 2026-10-31), or the repo is not public (HotDesign). The copyright line says "all rights reserved" | <https://www.nuget.org/packages/Uno.UI.HotDesign/1.20.485> | cache 2026-10-31 |
| Uno.Wasm.WebSockets (1.1.0) | Apache-2.0 (the repo's `License.md`, default branch, read 2026-10-31) | The nuspec's URL is the old nventive one; the repo now lives at `unoplatform/Uno.Wasm.WebSockets` | <https://github.com/unoplatform/Uno.Wasm.WebSockets> | 2026-10-31 (H10) |
| Uno.icu-win, Uno.icu-macos, Uno.icu-wasm (77.3.2) | Unicode-3.0 for the packed ICU 77 library: ICU's `LICENSE` at `unicode-org/icu` release-77-1 (the Unicode License V3, SPDX `Unicode-3.0`, read 2026-10-31). The packaging repo `unoplatform/uno.icu` `LICENSE.md` is Apache-2.0 (Uno's own wrapper code) | The packed files on Windows are `icuuc77.dll` and `icudt77.dll`. ICU's own file also lists older ICU terms and third-party notices; those are not checked here | <https://github.com/unoplatform/uno.icu>; <https://github.com/unicode-org/icu> | 2026-10-31 (H10) |
| Uno.WinUI.Markup (6.7.21) | To confirm | No licence element or file in the package. The pinned source commit is not in the public `unoplatform/uno` repo (checked 2026-10-31), or the repo is not public (HotDesign). The copyright line says "all rights reserved" | <https://www.nuget.org/packages/Uno.WinUI.Markup/6.7.21> | cache 2026-10-31 |

## Not listed yet

- The transitive packages of the rows above (Microsoft.Bcl.Cryptography, System.Formats.Asn1, Polly packages and others). Several of them have no licence metadata; they are tracked in `scripts/ci/license-overrides.json` (`unreviewed`) and need an owner decision before release.
- The Uno Platform packages with **To confirm** in the table above (their licence is not in the nuspec or the package).
- npm packages of the TV web client (shipped in the app): **hls.js 1.7.3** (Apache-2.0, <https://github.com/video-dev/hls.js>), **tweetnacl 1.0.3** (Unlicense, public domain; Ed25519 fallback for Tizen 9.0, GAPS #74, <https://github.com/dchest/tweetnacl-js>). Development-only npm packages are not listed.
- Packages only of `templates/` and `spikes/` (FluentAssertions, NUnit, Newtonsoft.Json, Xamarin.UITest, Media3.Ui and
  others): they are not part of any shipped product, so they are not listed. Every package of `Directory.Packages.props`
  and of the shipped projects has a row above (checked 2026-11-06).

## Other

- Code adapted from Jellyfin and other projects is listed in [`UPSTREAM.md`](UPSTREAM.md), with its original
  copyright notice kept in the file.
