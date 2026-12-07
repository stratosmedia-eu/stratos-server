# Upstream provenance

Every file that contains code or test cases adapted from `upstream/` is listed here (the project's upstream reuse rules). One row per file; a file adapted from several upstream files lists them all. The file itself carries the same information in its header.

> **Pin (JFC-07, 2026-10-22):** `upstream/jellyfin` is pinned to `v12.4` (`83d0d0e`; moved from `v12.2` `ca0f16e` by E2, 2026-11-19: the 63 derived source files were compared byte for byte and are identical, the 419 routes are unchanged), the latest stable release. The rows below were `52a680c` before; every source file was compared byte for byte and is identical at `ca0f16e` and `83d0d0e`, except `ExtraRuleResolver.cs` (and its test), whose 12.2 change (filename rules compare the name without trailing digits) was ported to `ExtraDetector.cs`.

| Our path | Source repo | Source path | Commit | License |
|----------|-------------|-------------|--------|---------|
| `src/sms/plugins/Stratos.Plugin.Video/Naming/EpisodeExpression.cs` | jellyfin/jellyfin | `Emby.Naming/Common/EpisodeExpression.cs` | `83d0d0e` | GPL-3.0-only (package `Emby.Naming`) |
| `src/sms/plugins/Stratos.Plugin.Video/Naming/EpisodePatterns.cs` | jellyfin/jellyfin | `Emby.Naming/Common/NamingOptions.cs` (`EpisodeExpressions`, `MultipleEpisodeExpressions`) | `83d0d0e` | GPL-3.0-only (package `Emby.Naming`) |
| `src/sms/plugins/Stratos.Plugin.Video/Naming/EpisodePathParser.cs` | jellyfin/jellyfin | `Emby.Naming/TV/EpisodePathParser.cs` | `83d0d0e` | GPL-3.0-only (package `Emby.Naming`) |
| `src/sms/plugins/Stratos.Plugin.Video/Naming/ParsedEpisodePath.cs` | jellyfin/jellyfin | `Emby.Naming/TV/EpisodePathParserResult.cs` | `83d0d0e` | GPL-3.0-only (package `Emby.Naming`) |
| `src/sms/plugins/Stratos.Plugin.Video/Naming/SeasonFolderParser.cs` | jellyfin/jellyfin | `Emby.Naming/TV/SeasonPathParser.cs` | `83d0d0e` | GPL-3.0-only (package `Emby.Naming`) |
| `src/sms/plugins/Stratos.Plugin.Video/Naming/SeriesNameParser.cs` | jellyfin/jellyfin | `Emby.Naming/TV/SeriesPathParser.cs`, `Emby.Naming/TV/SeriesResolver.cs` | `83d0d0e` | GPL-3.0-only (package `Emby.Naming`) |
| `src/sms/plugins/Stratos.Plugin.Video/Naming/NameCleaner.cs` | jellyfin/jellyfin | `Emby.Naming/Video/CleanDateTimeParser.cs`, `Emby.Naming/Video/CleanStringParser.cs`, `Emby.Naming/Common/NamingOptions.cs` (`CleanDateTimes`, `CleanStrings`) | `83d0d0e` | GPL-3.0-only (package `Emby.Naming`) |
| `src/sms/plugins/Stratos.Plugin.Video/Naming/NameAndYear.cs` | jellyfin/jellyfin | `Emby.Naming/Video/CleanDateTimeResult.cs` | `83d0d0e` | GPL-3.0-only (package `Emby.Naming`) |
| `src/sms/plugins/Stratos.Plugin.Video/Naming/VideoFileTypes.cs` | jellyfin/jellyfin | `Emby.Naming/Common/NamingOptions.cs` (`VideoFileExtensions`), `Emby.Naming/Video/VideoResolver.cs` | `83d0d0e` | GPL-3.0-only (package `Emby.Naming`) |
| `src/sms/plugins/Stratos.Plugin.Video/Naming/VideoExtraKind.cs` | jellyfin/jellyfin | `MediaBrowser.Model/Entities/ExtraType.cs` | `83d0d0e` | GPL-3.0-only (package `MediaBrowser.Model`) |
| `src/sms/plugins/Stratos.Plugin.Video/Naming/ExtraDetector.cs` | jellyfin/jellyfin | `Emby.Naming/Video/ExtraRuleResolver.cs`, `Emby.Naming/Video/ExtraRule.cs`, `Emby.Naming/Common/NamingOptions.cs` (`VideoExtraRules`) | `83d0d0e` | GPL-3.0-only (package `Emby.Naming`) |
| `src/sms/plugins/Stratos.Plugin.Video/Naming/PartParser.cs` | jellyfin/jellyfin | `Emby.Naming/Video/FileStackRule.cs`, `Emby.Naming/Video/StackResolver.cs`, `Emby.Naming/Common/NamingOptions.cs` (`VideoFileStackingRules`) | `83d0d0e` | GPL-3.0-only (package `Emby.Naming`) |
| `src/sms/plugins/Stratos.Plugin.Video/Naming/MovieNameParser.cs` | jellyfin/jellyfin | `Emby.Naming/Video/VideoResolver.cs`, `Emby.Naming/Video/VideoListResolver.cs` (the multi-version rule) | `83d0d0e` | GPL-3.0-only (package `Emby.Naming`) |
| `tests/sms/plugins/Stratos.Plugin.Video.Tests/Naming/EpisodePathParserTests.cs` | jellyfin/jellyfin | `tests/Jellyfin.Naming.Tests/TV/{EpisodePathParserTest,EpisodeNumberTests,MultiEpisodeTests,SeasonNumberTests,SimpleEpisodeTests,DailyEpisodeTests,AbsoluteEpisodeNumberTests,EpisodeNumberWithoutSeasonTests}.cs` | `83d0d0e` | test project declares none; it exercises `Emby.Naming` (GPL-3.0-only), see the VID-01 report |
| `tests/sms/plugins/Stratos.Plugin.Video.Tests/Naming/SeasonFolderParserTests.cs` | jellyfin/jellyfin | `tests/Jellyfin.Naming.Tests/TV/SeasonPathParserTests.cs` | `83d0d0e` | GPL-3.0-only (adapted test cases; file header) |
| `tests/sms/plugins/Stratos.Plugin.Video.Tests/Naming/SeriesNameParserTests.cs` | jellyfin/jellyfin | `tests/Jellyfin.Naming.Tests/TV/{SeriesPathParserTest,SeriesResolverTests}.cs` | `83d0d0e` | GPL-3.0-only (adapted test cases; file header) |
| `tests/sms/plugins/Stratos.Plugin.Video.Tests/Naming/NameCleanerTests.cs` | jellyfin/jellyfin | `tests/Jellyfin.Naming.Tests/Video/{CleanDateTimeTests,CleanStringTests,VideoResolverTests}.cs` | `83d0d0e` | GPL-3.0-only (adapted test cases; file header) |
| `tests/sms/plugins/Stratos.Plugin.Video.Tests/Naming/ExtraDetectorTests.cs` | jellyfin/jellyfin | `tests/Jellyfin.Naming.Tests/Video/ExtraTests.cs` | `83d0d0e` | GPL-3.0-only (adapted test cases; file header) |
| `tests/sms/plugins/Stratos.Plugin.Video.Tests/Naming/PartParserTests.cs` | jellyfin/jellyfin | `tests/Jellyfin.Naming.Tests/Video/StackTests.cs` | `83d0d0e` | GPL-3.0-only (adapted test cases; file header) |
| `tests/sms/plugins/Stratos.Plugin.Video.Tests/Naming/MovieNameParserTests.cs` | jellyfin/jellyfin | `tests/Jellyfin.Naming.Tests/Video/MultiVersionTests.cs` (file names of the version cases only) | `83d0d0e` | GPL-3.0-only (adapted test cases; file header) |
| `src/sms/plugins/Stratos.Plugin.JellyfinCompat/Model/PublicSystemInfo.cs` | jellyfin/jellyfin | `MediaBrowser.Model/System/PublicSystemInfo.cs` | `83d0d0e` | GPL-3.0-only (package `MediaBrowser.Model`) |
| `src/sms/plugins/Stratos.Plugin.JellyfinCompat/Model/SystemInfo.cs` | jellyfin/jellyfin | `MediaBrowser.Model/System/SystemInfo.cs` | `83d0d0e` | GPL-3.0-only (package `MediaBrowser.Model`) |
| `src/sms/plugins/Stratos.Plugin.JellyfinCompat/Model/UserDto.cs` | jellyfin/jellyfin | `MediaBrowser.Model/Dto/UserDto.cs` | `83d0d0e` | GPL-3.0-only (package `MediaBrowser.Model`) |
| `src/sms/plugins/Stratos.Plugin.JellyfinCompat/Model/UserPolicy.cs` | jellyfin/jellyfin | `MediaBrowser.Model/Users/UserPolicy.cs` | `83d0d0e` | GPL-3.0-only (package `MediaBrowser.Model`) |
| `src/sms/plugins/Stratos.Plugin.JellyfinCompat/Model/UserConfiguration.cs` | jellyfin/jellyfin | `MediaBrowser.Model/Configuration/UserConfiguration.cs` | `83d0d0e` | GPL-3.0-only (package `MediaBrowser.Model`) |
| `src/sms/plugins/Stratos.Plugin.JellyfinCompat/Model/SessionInfoDto.cs` | jellyfin/jellyfin | `MediaBrowser.Model/Dto/SessionInfoDto.cs` | `83d0d0e` | GPL-3.0-only (package `MediaBrowser.Model`) |
| `src/sms/plugins/Stratos.Plugin.JellyfinCompat/Model/AuthenticationResult.cs` | jellyfin/jellyfin | `MediaBrowser.Controller/Authentication/AuthenticationResult.cs` | `83d0d0e` | GPL-3.0-only (package `MediaBrowser.Controller`) |
| `src/sms/plugins/Stratos.Plugin.JellyfinCompat/Model/BrandingOptionsDto.cs` | jellyfin/jellyfin | `MediaBrowser.Model/Branding/BrandingOptionsDto.cs` | `83d0d0e` | GPL-3.0-only (package `MediaBrowser.Model`) |
| `src/sms/plugins/Stratos.Plugin.JellyfinCompat/Model/ServerDiscoveryInfo.cs` | jellyfin/jellyfin | `MediaBrowser.Model/ApiClient/ServerDiscoveryInfo.cs` | `83d0d0e` | GPL-3.0-only (package `MediaBrowser.Model`) |
| `src/sms/plugins/Stratos.Plugin.JellyfinCompat/Model/BaseItemDto.cs` | jellyfin/jellyfin | `MediaBrowser.Model/Dto/BaseItemDto.cs` | `83d0d0e` | GPL-3.0-only (package `MediaBrowser.Model`); a subset of the properties |
| `src/sms/plugins/Stratos.Plugin.JellyfinCompat/Model/UserItemDataDto.cs` | jellyfin/jellyfin | `MediaBrowser.Model/Dto/UserItemDataDto.cs` | `83d0d0e` | GPL-3.0-only (package `MediaBrowser.Model`); a subset of the properties |
| `src/sms/plugins/Stratos.Plugin.JellyfinCompat/Model/MediaSourceInfo.cs` | jellyfin/jellyfin | `MediaBrowser.Model/Dto/MediaSourceInfo.cs` | `83d0d0e` | GPL-3.0-only (package `MediaBrowser.Model`); a subset of the properties |
| `src/sms/plugins/Stratos.Plugin.JellyfinCompat/Model/PlaybackInfoResponse.cs` | jellyfin/jellyfin | `MediaBrowser.Model/MediaInfo/PlaybackInfoResponse.cs` | `83d0d0e` | GPL-3.0-only (package `MediaBrowser.Model`); without the error code |
| `src/sms/plugins/Stratos.Plugin.JellyfinCompat/Model/EncodingOptions.cs` | jellyfin/jellyfin | `MediaBrowser.Model/Configuration/EncodingOptions.cs` | `83d0d0e` | GPL-3.0-only (package `MediaBrowser.Model`); the defaults, without the paths |
| `src/sms/plugins/Stratos.Plugin.JellyfinCompat/Model/MediaStream.cs` | jellyfin/jellyfin | `MediaBrowser.Model/Entities/MediaStream.cs` | `83d0d0e` | GPL-3.0-only (package `MediaBrowser.Model`); a subset of the properties |
| `src/sms/plugins/Stratos.Plugin.JellyfinCompat/Model/DisplayPreferencesDto.cs` | jellyfin/jellyfin | `MediaBrowser.Model/Dto/DisplayPreferencesDto.cs` | `83d0d0e` | GPL-3.0-only (package `MediaBrowser.Model`); a subset of the properties |
| `src/sms/plugins/Stratos.Plugin.JellyfinCompat/Model/QueryResult.cs` | jellyfin/jellyfin | `MediaBrowser.Model/Querying/QueryResult.cs` | `83d0d0e` | GPL-3.0-only (package `MediaBrowser.Model`); a subset of the properties |
| `src/sms/plugins/Stratos.Plugin.JellyfinCompat/Model/EndPointInfo.cs` | jellyfin/jellyfin | `MediaBrowser.Model/Net/EndPointInfo.cs` | `83d0d0e` | GPL-3.0-only (package `MediaBrowser.Model`); a subset of the properties |
| `src/sms/plugins/Stratos.Plugin.JellyfinCompat/Model/ThemeMediaResult.cs` | jellyfin/jellyfin | `MediaBrowser.Model/Querying/ThemeMediaResult.cs` | `83d0d0e` | GPL-3.0-only (package `MediaBrowser.Model`); a subset of the properties |
| `src/sms/plugins/Stratos.Plugin.JellyfinCompat/Model/AllThemeMediaResult.cs` | jellyfin/jellyfin | `MediaBrowser.Model/Querying/AllThemeMediaResult.cs` | `83d0d0e` | GPL-3.0-only (package `MediaBrowser.Model`); a subset of the properties |
| `src/sms/plugins/Stratos.Plugin.JellyfinCompat/Model/CultureDto.cs` | jellyfin/jellyfin | `MediaBrowser.Model/Globalization/CultureDto.cs` | `83d0d0e` | GPL-3.0-only (package `MediaBrowser.Model`); a subset of the properties |
| `src/sms/plugins/Stratos.Plugin.JellyfinCompat/Model/CountryInfo.cs` | jellyfin/jellyfin | `MediaBrowser.Model/Globalization/CountryInfo.cs` | `83d0d0e` | GPL-3.0-only (package `MediaBrowser.Model`); a subset of the properties |
| `src/sms/plugins/Stratos.Plugin.JellyfinCompat/Model/LocalizationOption.cs` | jellyfin/jellyfin | `MediaBrowser.Model/Globalization/LocalizationOption.cs` | `83d0d0e` | GPL-3.0-only (package `MediaBrowser.Model`); a subset of the properties |
| `src/sms/plugins/Stratos.Plugin.JellyfinCompat/Model/ParentalRating.cs` | jellyfin/jellyfin | `MediaBrowser.Model/Entities/ParentalRating.cs` | `83d0d0e` | GPL-3.0-only (package `MediaBrowser.Model`); a subset of the properties |
| `src/sms/plugins/Stratos.Plugin.JellyfinCompat/Model/ParentalRatingScore.cs` | jellyfin/jellyfin | `MediaBrowser.Model/Entities/ParentalRatingScore.cs` | `83d0d0e` | GPL-3.0-only (package `MediaBrowser.Model`); a subset of the properties |
| `src/sms/plugins/Stratos.Plugin.JellyfinCompat/Endpoints/CompatSubtitleEndpoints.cs` | jellyfin/jellyfin | `Jellyfin.Api/Controllers/SubtitleController.cs` (`GetSubtitle`, `GetSubtitleWithTicks`) | `83d0d0e` | GPL-3.0-only (Jellyfin; file added to this list at the AGPL switch, 2026-10-18) |
| `src/sms/plugins/Stratos.Plugin.JellyfinCompat/Playback/CompatSubtitleDelivery.cs` | jellyfin/jellyfin | `MediaBrowser.Model/Dlna/StreamBuilder.cs` (`GetSubtitleProfile`, `GetExternalSubtitleProfile`), `Jellyfin.Api/Helpers/MediaInfoHelper.cs` (`SetDeviceSpecificSubtitleInfo`) | `83d0d0e` | GPL-3.0-only (package `MediaBrowser.Model`; file added to this list at the AGPL switch, 2026-10-18) |
| `src/sms/plugins/Stratos.Plugin.JellyfinCompat/Model/TrickplayInfoDto.cs` | jellyfin/jellyfin | `MediaBrowser.Model/Dto/TrickplayInfoDto.cs` | `83d0d0e` | GPL-3.0-only (package `MediaBrowser.Model`) |
| `src/sms/Stratos.MediaServer/Intro/IntroDetection.cs` | Intro-Skipper/intro-skipper | `IntroSkipper/Analyzers/ChromaprintAnalyzer.cs` | `36146503c210` | GPL-3.0-only; adapted pairwise raw Chromaprint matching, ±2 episode consensus, short-gap bridging and starts snapped within 5 s; whole-overlap comparison of shifted fingerprints (3614650) already the same, covered by a test |

## JFC-06 OpenAPI test data

`tests/sms/Stratos.MediaServer.Tests/Plugins/ReplayFixtures/jellyfin-openapi-12.4.json.gz` is a lossless compressed copy of the official Jellyfin 12.4.0 OpenAPI document at `https://api.jellyfin.org/openapi/stable/jellyfin-openapi-12.4.json`, SHA-256 `02a6064916b7e08f1f1d8d7ffc1fb1c7623df0e378729fcd7fd353766868036e`. Copyright Jellyfin Contributors; server model package declares GPL-3.0-only at the pinned source `83d0d0e`. It is test data, never shipped in an MIT package. No upstream client implementation code was copied.

## Fork apps (FORK-01, D-59)

Two whole applications are forks, not per-file copies, so they have one line each here and no per-file rows. Each folder keeps
the upstream `LICENSE`, `README.md`, `PRIVACY_POLICY.md` and every file header it came with; `scripts/ci/check-headers.py` skips
`src/apps/` for that reason (see `src/apps/README.md`). The history of our changes on top of the upstream commit is in the commit
message of the import.

| Our folder | Source repo | Imported from | Upstream commit | License |
|------------|-------------|---------------|-----------------|---------|
| src/apps/stratos-client/ | Moonfin-Client/Moonfin-Core | SPK-06 `stratos-client-nofb`, branch `poc/server-stratos` @ `04d87bd` | `b315be2` | GPL-3.0 (upstream LICENSE; our changes GPL-3.0-only); some bundled packages keep their own licences (see the notices in their folders) |
| src/apps/stratos-tv/ | Moonfin-Client/Smart-TV | SPK-06 `stratos-tv`, branch `poc/stratos-brand` @ `a4ffade` | `d079dd8` | MPL-2.0 for upstream files (they stay MPL-2.0); new files GPL-3.0-only |
