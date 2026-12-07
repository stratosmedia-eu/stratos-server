// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using Stratos.Core.Ffmpeg;
using Stratos.Core.Items;
using Stratos.Core.Libraries;
using Stratos.Core.Results;
using Stratos.Core.Storage;
using Stratos.Core.Subtitles;
using Stratos.MediaEngine.Commands;
using Stratos.MediaEngine.Inputs;
using Stratos.MediaEngine.Running;
using Stratos.MediaServer.Configuration;
using Stratos.Sdk.Libraries;
using Stratos.Sdk.Playback;
using Stratos.Storage.Local;

namespace Stratos.MediaServer.Subtitles;

/// <summary>
/// The <see cref="ISubtitleService"/> (SUB-02): finds the track in the item's list, gets its text (embedded: FFmpeg reads the
/// video through <see cref="IMediaInputResolver"/>, so a file on a share works; external: the storage provider reads the
/// file, or <see cref="IDownloadedSubtitleFiles"/> for a download kept by the server), and caches the result in
/// <c>{CacheDir}/subtitles/{item}</c>.
/// </summary>
/// <remarks>
/// <para>
/// <b>Which path.</b> A SubRip sidecar becomes WebVTT in plain C# (character set detected, <see cref="SubtitleText"/>). Every other
/// conversion, and every embedded track, runs FFmpeg; a sidecar goes to FFmpeg as UTF-8 in a temporary file, so the character
/// set is decided in one place. An ASS track asked for as ASS is passed through unchanged (decoded to UTF-8).
/// </para>
/// <para>
/// <b>Cache key.</b> Item, track index, format, and the facts of the source (the sidecar's size and modification time, or
/// the item's modification time), so a changed file is converted again. Old files are not deleted yet.
/// </para>
/// <para>
/// <b>Cost.</b> Extracting an embedded track makes FFmpeg read the whole video (subtitle packets lie all over a Matroska file); on
/// a share that is the file's size. So the first request for an embedded text track extracts every text track of the item in
/// that format in one run (one output per track, each cached under its own key), and the others are then served from the cache.
/// Image tracks are not part of the run.
/// </para>
/// </remarks>
internal sealed partial class SubtitleService(
    IMediaItemRepository items,
    IExternalSubtitleStore externals,
    ILibraryRepository libraries,
    IStorageRootResolver rootResolver,
    IEnumerable<IStorageProvider> storageProviders,
    ILibraryPathGuard pathGuard,
    IDownloadedSubtitleFiles downloads,
    IFfmpegRunner runner,
    IMediaInputResolver inputs,
    IOptions<StratosOptions> options,
    ILogger<SubtitleService> logger) : ISubtitleService
{
    /// <summary>The largest sidecar file the server reads, in bytes. Real subtitle files are well below 1 MB.</summary>
    public const long MaxSidecarBytes = 8L * 1024 * 1024;

    // One gate per cached file, kept while anyone holds or waits for it (SEC-R5, L2); guarded by its own lock.
    private static readonly Dictionary<string, Gate> _gates = new(StringComparer.Ordinal);

    /// <inheritdoc/>
    public async Task<Result<SubtitleFile>> GetAsync(Guid itemId, int streamIndex, SubtitleFormat format, CancellationToken cancellationToken = default)
    {
        if (!Enum.IsDefined(format))
        {
            throw new ArgumentOutOfRangeException(nameof(format), format, "Unknown subtitle format.");
        }

        if (await items.GetByIdAsync(itemId, cancellationToken).ConfigureAwait(false) is not { RootId: { } rootId, Path: { } path } item)
        {
            return SubtitleErrors.NotFound(streamIndex);
        }

        var embedded = await items.GetStreamsAsync(itemId, cancellationToken).ConfigureAwait(false);
        var track = embedded.FirstOrDefault(stream => stream.Index == streamIndex && stream.Kind == MediaStreamKind.Subtitle) is { } own
            ? new Track(own.Codec, own.LanguageTag, null)
            : await FindExternalAsync(itemId, streamIndex, embedded, cancellationToken).ConfigureAwait(false);
        if (track is null)
        {
            return SubtitleErrors.NotFound(streamIndex);
        }

        if (SubtitleCodecs.IsImage(track.Codec))
        {
            return SubtitleErrors.NeedsBurnIn;
        }

        var libraryRoot = (await libraries.ListAsync(cancellationToken).ConfigureAwait(false)).SelectMany(library => library.Roots).FirstOrDefault(root => root.Id == rootId);
        var provider = libraryRoot is null ? null : storageProviders.FirstOrDefault(candidate => candidate.Kind == libraryRoot.Kind);
        if (libraryRoot is null || provider is null)
        {
            return SubtitleErrors.NotFound(streamIndex);
        }

        var root = await rootResolver.ResolveAsync(libraryRoot, cancellationToken).ConfigureAwait(false);
        var fingerprint = track.External is { } file
            ? string.Create(CultureInfo.InvariantCulture, $"x|{file.Path}|{file.SizeBytes}|{file.ModifiedAt.UtcTicks}")
            : EmbeddedFingerprint(path, item.DateModified);
        var directory = Path.Combine(options.Value.CacheDir, "subtitles", itemId.ToString("N", CultureInfo.InvariantCulture));
        var key = KeyOf(streamIndex, format, fingerprint);
        var cached = Path.Combine(directory, key + "." + SubtitleFormats.Extension(format));
        if (File.Exists(cached))
        {
            return new SubtitleFile(await File.ReadAllBytesAsync(cached, cancellationToken).ConfigureAwait(false), format);
        }

        // An embedded track gates the whole item and format: one run writes every text track, so a request for another track
        // waits for that run and then finds its file. A sidecar gates its own file.
        var passTracks = track.External is null ? PassTracks(embedded, directory, format, fingerprint) : Array.Empty<TrackTarget>();
        var gateKey = track.External is null ? PassKey(itemId, format) : cached;
        var gate = Gate.Enter(gateKey);
        try
        {
            await gate.Semaphore.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            gate.Leave(gateKey);
            throw;
        }

        try
        {
            if (File.Exists(cached))
            {
                return new SubtitleFile(await File.ReadAllBytesAsync(cached, cancellationToken).ConfigureAwait(false), format);
            }

            Directory.CreateDirectory(directory);
            var made = track.External is { } sidecar
                ? await FromSidecarAsync(provider, root, sidecar, track.Codec, format, directory, key, cancellationToken).ConfigureAwait(false)
                : await FromVideoAsync(root, path, streamIndex, format, passTracks, cancellationToken).ConfigureAwait(false);
            if (made.IsFailure)
            {
                return made.Error;
            }

            // Written beside the final name and moved, so a reader never sees half a file.
            if (made.Value is { Length: > 0 } bytes)
            {
                var partial = cached + ".part";
                await File.WriteAllBytesAsync(partial, bytes, cancellationToken).ConfigureAwait(false);
                File.Move(partial, cached, overwrite: true);
            }

            return new SubtitleFile(await File.ReadAllBytesAsync(cached, cancellationToken).ConfigureAwait(false), format);
        }
        finally
        {
            gate.Semaphore.Release();
            gate.Leave(gateKey);
        }
    }

    // The cache key of one track: its index, the format and the facts of the source (see the class remarks).
    private static string KeyOf(int streamIndex, SubtitleFormat format, string fingerprint) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"{streamIndex}|{format}|{fingerprint}")))[..24];

    /// <summary>Whether an item has an embedded text subtitle track (image tracks do not count).</summary>
    internal async Task<bool> HasEmbeddedTextAsync(Guid itemId, CancellationToken cancellationToken = default) =>
        (await items.GetStreamsAsync(itemId, cancellationToken).ConfigureAwait(false)).Any(IsEmbeddedText);

    /// <summary>Whether every embedded text track of an item already has its cache file in <paramref name="format"/>; true when there is none.</summary>
    internal async Task<bool> EmbeddedTextCachedAsync(Guid itemId, SubtitleFormat format, CancellationToken cancellationToken = default)
    {
        var pass = await PlanPassAsync(itemId, format, cancellationToken).ConfigureAwait(false);
        return pass is null || pass.Tracks.All(track => File.Exists(track.Target));
    }

    /// <summary>
    /// Extracts every embedded text track of an item in <paramref name="format"/> in one FFmpeg run, unless they are all cached
    /// (the background analysis). A running pass of the same item and format is waited for, as in <see cref="GetAsync"/>.
    /// </summary>
    internal async Task<Result> ExtractTextTracksAsync(Guid itemId, SubtitleFormat format, CancellationToken cancellationToken = default)
    {
        var pass = await PlanPassAsync(itemId, format, cancellationToken).ConfigureAwait(false);
        if (pass is null || pass.Tracks.All(track => File.Exists(track.Target)))
        {
            return Result.Success();
        }

        if (await RootOfAsync(pass.RootId, cancellationToken).ConfigureAwait(false) is not { } root)
        {
            return SubtitleErrors.ConversionFailed;
        }

        var key = PassKey(itemId, format);
        var gate = Gate.Enter(key);
        try
        {
            await gate.Semaphore.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            gate.Leave(key);
            throw;
        }

        try
        {
            if (pass.Tracks.All(track => File.Exists(track.Target)))
            {
                return Result.Success();
            }

            Directory.CreateDirectory(pass.Directory);
            var made = await FromVideoAsync(root, pass.FilePath, pass.Tracks[0].Index, format, pass.Tracks, cancellationToken).ConfigureAwait(false);
            return made.IsFailure ? made.Error : Result.Success();
        }
        finally
        {
            gate.Semaphore.Release();
            gate.Leave(key);
        }
    }

    // The embedded text tracks of an item in one format with their cache files; null when the item cannot be read or has none.
    private async Task<EmbeddedPass?> PlanPassAsync(Guid itemId, SubtitleFormat format, CancellationToken cancellationToken)
    {
        if (await items.GetByIdAsync(itemId, cancellationToken).ConfigureAwait(false) is not { RootId: { } rootId, Path: { } path } item)
        {
            return null;
        }

        var embedded = await items.GetStreamsAsync(itemId, cancellationToken).ConfigureAwait(false);
        var directory = Path.Combine(options.Value.CacheDir, "subtitles", itemId.ToString("N", CultureInfo.InvariantCulture));
        var tracks = PassTracks(embedded, directory, format, EmbeddedFingerprint(path, item.DateModified));
        return tracks.Count == 0 ? null : new EmbeddedPass(rootId, path, directory, tracks);
    }

    private async Task<StorageRoot?> RootOfAsync(Guid rootId, CancellationToken cancellationToken)
    {
        var libraryRoot = (await libraries.ListAsync(cancellationToken).ConfigureAwait(false)).SelectMany(library => library.Roots).FirstOrDefault(root => root.Id == rootId);
        return libraryRoot is null ? null : await rootResolver.ResolveAsync(libraryRoot, cancellationToken).ConfigureAwait(false);
    }

    private static bool IsEmbeddedText(MediaStream stream) => stream.Kind == MediaStreamKind.Subtitle && !SubtitleCodecs.IsImage(stream.Codec);

    private static IReadOnlyList<TrackTarget> PassTracks(IReadOnlyList<MediaStream> embedded, string directory, SubtitleFormat format, string fingerprint) =>
        [.. embedded.Where(IsEmbeddedText).Select(stream => new TrackTarget(stream.Index, Path.Combine(directory, KeyOf(stream.Index, format, fingerprint) + "." + SubtitleFormats.Extension(format))))];

    private static string EmbeddedFingerprint(string path, DateTimeOffset modified) => string.Create(CultureInfo.InvariantCulture, $"e|{path}|{modified.UtcTicks}");

    private static string PassKey(Guid itemId, SubtitleFormat format) => $"pass|{itemId.ToString("N", CultureInfo.InvariantCulture)}|{format}";

    private async Task<Track?> FindExternalAsync(Guid itemId, int streamIndex, IReadOnlyList<MediaStream> embedded, CancellationToken cancellationToken)
    {
        var files = await externals.ListAsync(itemId, cancellationToken).ConfigureAwait(false);
        var indexes = SubtitleTrackIndex.Assign(embedded.Select(stream => stream.Index), [.. files.Select(file => file.Path)]);
        var position = -1;
        for (var i = 0; i < indexes.Count; i++)
        {
            if (indexes[i] == streamIndex)
            {
                position = i;
            }
        }

        return position < 0 ? null : new Track(files[position].Codec, files[position].Language, files[position]);
    }

    // On a local root the file must finally lie inside a library root after every link is followed (the path guard, SUB-PATHGUARD,
    // as for direct play), and it is read by the path the links lead to, as checked. Other roots use their provider's own check.
    private async Task<Result<Stream>> OpenSidecarAsync(IStorageProvider provider, StorageRoot root, string path, CancellationToken cancellationToken)
    {
        if (root.Kind != StorageKind.Local)
        {
            return await provider.OpenReadAsync(root, path, cancellationToken).ConfigureAwait(false);
        }

        var finalPath = await Task.Run(() => LocalStorageProvider.GetFinalPath(root, path), cancellationToken).ConfigureAwait(false);
        if (finalPath.IsFailure)
        {
            return finalPath.Error;
        }

        if (!await pathGuard.IsInsideLibraryAsync(finalPath.Value, cancellationToken).ConfigureAwait(false))
        {
            LogGuardRefused(logger);
            return SubtitleErrors.ConversionFailed;
        }

        try
        {
            return new FileStream(finalPath.Value, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, FileOptions.Asynchronous | FileOptions.SequentialScan);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return StorageErrors.NotFound;
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "A subtitle file leads outside every library root; it was not read.")]
    private static partial void LogGuardRefused(ILogger logger);

    // A sidecar: read it, decode it, and convert in C# when that is enough; else hand FFmpeg a UTF-8 copy.
    // Returns the bytes to store, or an empty array when FFmpeg already wrote the final file.
    private async Task<Result<byte[]>> FromSidecarAsync(
        IStorageProvider provider,
        StorageRoot root,
        ExternalSubtitle file,
        string codec,
        SubtitleFormat format,
        string directory,
        string key,
        CancellationToken cancellationToken)
    {
        // A download the library could not take lies in the server's data folder (BAB-02.2).
        var downloaded = DownloadedSubtitlePath.TryGetName(file.Path, out var downloadName);
        if ((!downloaded && !StoragePath.IsValid(file.Path)) || file.SizeBytes > MaxSidecarBytes)
        {
            return SubtitleErrors.ConversionFailed;
        }

        var opened = downloaded
            ? await downloads.OpenReadAsync(file.ItemId, downloadName, cancellationToken).ConfigureAwait(false)
            : await OpenSidecarAsync(provider, root, file.Path, cancellationToken).ConfigureAwait(false);
        if (opened.IsFailure)
        {
            return opened.Error;
        }

        byte[] raw;
        await using (opened.Value.ConfigureAwait(false))
        {
            using var buffer = new MemoryStream();
            await opened.Value.CopyToAsync(buffer, cancellationToken).ConfigureAwait(false);
            if (buffer.Length > MaxSidecarBytes)
            {
                return SubtitleErrors.ConversionFailed;
            }

            raw = buffer.ToArray();
        }

        var text = SubtitleText.Decode(raw, file.Language);
        if (SubtitleCodecs.IsSubRip(codec) && format == SubtitleFormat.WebVtt)
        {
            return Encoding.UTF8.GetBytes(SubtitleText.SubRipToWebVtt(text));
        }

        if ((SubtitleCodecs.IsSubRip(codec) && format == SubtitleFormat.SubRip)
            || (SubtitleCodecs.IsAss(codec) && format == SubtitleFormat.Ass)
            || (codec == "webvtt" && format == SubtitleFormat.WebVtt))
        {
            return Encoding.UTF8.GetBytes(text);
        }

        var source = Path.Combine(directory, key + ".source." + SourceExtension(codec));
        var target = Path.Combine(directory, key + "." + SubtitleFormats.Extension(format));
        await File.WriteAllBytesAsync(source, Encoding.UTF8.GetBytes(text), cancellationToken).ConfigureAwait(false);
        try
        {
            var converted = await ConvertAsync(MediaInput.FromFile(source), null, format, target, cancellationToken).ConfigureAwait(false);
            return converted.IsFailure ? converted.Error : Result.Success(Array.Empty<byte>());
        }
        finally
        {
            File.Delete(source);
        }
    }

    // Embedded tracks: FFmpeg reads the video through the input resolver (a loopback URL for a share) once for all of them.
    // When the run as a whole fails (one track FFmpeg cannot write), the requested track alone is tried again.
    private async Task<Result<byte[]>> FromVideoAsync(StorageRoot root, string path, int streamIndex, SubtitleFormat format, IReadOnlyList<TrackTarget> tracks, CancellationToken cancellationToken)
    {
        var resolved = await inputs.ResolveAsync(root, path, cancellationToken: cancellationToken).ConfigureAwait(false);
        if (resolved.IsFailure)
        {
            return resolved.Error;
        }

        using var lease = resolved.Value;
        var converted = await ConvertTracksAsync(lease.Input, tracks, streamIndex, format, cancellationToken).ConfigureAwait(false);
        if (converted.IsFailure && tracks.Count > 1 && converted.Error.Code != FfmpegErrors.Unavailable.Code)
        {
            converted = await ConvertTracksAsync(lease.Input, tracks.Where(track => track.Index == streamIndex).ToArray(), streamIndex, format, cancellationToken).ConfigureAwait(false);
        }

        return converted.IsFailure ? converted.Error : Result.Success(Array.Empty<byte>());
    }

    // One FFmpeg run with an output per track; each track is written beside its final name and moved when the run succeeds.
    // The requested track must have produced its file.
    private async Task<Result> ConvertTracksAsync(MediaInput input, IReadOnlyList<TrackTarget> tracks, int requestedIndex, SubtitleFormat format, CancellationToken cancellationToken)
    {
        var (codec, container) = WriterOf(format);
        var builder = new FfmpegCommandBuilder(FfmpegJobKind.Transcode).Overwrite().Input(input);
        foreach (var track in tracks)
        {
            builder = builder.Output(MediaOutput.ToFile(track.Target + ".part"), output => output
                .Map(0, null, track.Index)
                .SubtitleCodec(new FfmpegCodec(codec))
                .Format(container));
        }

        var run = await runner.RunAsync(builder.Build(), cancellationToken: cancellationToken).ConfigureAwait(false);
        if (run.IsFailure)
        {
            foreach (var track in tracks)
            {
                File.Delete(track.Target + ".part");
            }

            if (run.Error.Code == FfmpegErrors.Unavailable.Code)
            {
                return run.Error;
            }

            LogFailed(run.Error.Code);
            return SubtitleErrors.ConversionFailed;
        }

        foreach (var track in tracks)
        {
            if (File.Exists(track.Target + ".part"))
            {
                File.Move(track.Target + ".part", track.Target, overwrite: true);
            }
        }

        return tracks.Any(track => track.Index == requestedIndex && File.Exists(track.Target))
            ? Result.Success()
            : SubtitleErrors.ConversionFailed;
    }

    // FFmpeg reads one subtitle stream of the input (the first one when no index is given) and writes it in the format.
    private async Task<Result> ConvertAsync(MediaInput input, int? streamIndex, SubtitleFormat format, string target, CancellationToken cancellationToken)
    {
        var (codec, container) = WriterOf(format);
        var partial = target + ".part";
        var command = new FfmpegCommandBuilder(FfmpegJobKind.Transcode)
            .Overwrite()
            .Input(input)
            .Output(MediaOutput.ToFile(partial), output => output
                .Map(0, streamIndex is null ? StreamKind.Subtitle : null, streamIndex ?? 0)
                .SubtitleCodec(new FfmpegCodec(codec))
                .Format(container))
            .Build();
        var run = await runner.RunAsync(command, cancellationToken: cancellationToken).ConfigureAwait(false);
        if (run.IsFailure)
        {
            File.Delete(partial);
            if (run.Error.Code == FfmpegErrors.Unavailable.Code)
            {
                return run.Error;
            }

            LogFailed(run.Error.Code);
            return SubtitleErrors.ConversionFailed;
        }

        File.Move(partial, target, overwrite: true);
        return Result.Success();
    }

    // The FFmpeg subtitle codec and muxer that write a format.
    private static (string Codec, string Container) WriterOf(SubtitleFormat format) => format switch
    {
        SubtitleFormat.WebVtt => ("webvtt", "webvtt"),
        SubtitleFormat.SubRip => ("subrip", "srt"),
        _ => ("ass", "ass"),
    };

    private static string SourceExtension(string codec) => codec switch
    {
        "subrip" or "srt" => "srt",
        "ass" => "ass",
        "ssa" => "ssa",
        "webvtt" => "vtt",
        "microdvd" => "sub",
        _ => "txt",
    };

    [LoggerMessage(Level = LogLevel.Warning, Message = "Converting a subtitle track failed ({Code}).")]
    private partial void LogFailed(string code);

    private sealed record Track(string Codec, string? Language, ExternalSubtitle? External);

    // One embedded text track of a pass: its stream index and the cache file it is written to.
    private sealed record TrackTarget(int Index, string Target);

    // The embedded text tracks of one item in one format: the item's file, the cache folder, and the tracks with their files.
    private sealed record EmbeddedPass(Guid RootId, string FilePath, string Directory, IReadOnlyList<TrackTarget> Tracks);

    /// <summary>
    /// The gate of one cached file. It counts who holds or waits for it and leaves <see cref="_gates"/> only when that is
    /// nobody, so a request that comes while another converts always finds the same gate.
    /// </summary>
    private sealed class Gate
    {
        private int _users;

        public SemaphoreSlim Semaphore { get; } = new(1, 1);

        public static Gate Enter(string key)
        {
            lock (_gates)
            {
                if (!_gates.TryGetValue(key, out var gate))
                {
                    gate = new Gate();
                    _gates[key] = gate;
                }

                gate._users++;
                return gate;
            }
        }

        public void Leave(string key)
        {
            lock (_gates)
            {
                if (--_users == 0)
                {
                    _gates.Remove(key);
                }
            }
        }
    }
}
