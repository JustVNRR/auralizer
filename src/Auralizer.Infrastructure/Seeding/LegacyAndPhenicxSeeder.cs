using System.Globalization;
using System.IO.Compression;
using System.Text.Json;
using System.Text.Json.Serialization;
using Auralizer.Application.Ports;
using Auralizer.Domain.Acoustics;
using Auralizer.Domain.Entities;
using Auralizer.Domain.ValueObjects;

namespace Auralizer.Infrastructure.Seeding;

/// <summary>
/// Initialise de manière idempotente la base SQLite (profils HRTF, matériaux, salles glTF et pistes PHENICX).
/// </summary>
public sealed class LegacyAndPhenicxSeeder(
    IUserProfileRepository userRepository,
    IAcousticMaterialRepository materialRepository,
    IRoomRepository roomRepository,
    IAudioSourceRepository sourceRepository,
    IRoomGeometryLoader geometryLoader,
    ISofaValidator sofaValidator,
    IWavMetadataReader wavReader) : IDataSeeder
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
    };

    private readonly IUserProfileRepository _userRepository =
        userRepository ?? throw new ArgumentNullException(nameof(userRepository));

    private readonly IAcousticMaterialRepository _materialRepository =
        materialRepository ?? throw new ArgumentNullException(nameof(materialRepository));

    private readonly IRoomRepository _roomRepository =
        roomRepository ?? throw new ArgumentNullException(nameof(roomRepository));

    private readonly IAudioSourceRepository _sourceRepository =
        sourceRepository ?? throw new ArgumentNullException(nameof(sourceRepository));

    private readonly IRoomGeometryLoader _geometryLoader =
        geometryLoader ?? throw new ArgumentNullException(nameof(geometryLoader));

    private readonly ISofaValidator _sofaValidator =
        sofaValidator ?? throw new ArgumentNullException(nameof(sofaValidator));

    private readonly IWavMetadataReader _wavReader =
        wavReader ?? throw new ArgumentNullException(nameof(wavReader));

    public async Task<SeedSummary> SeedAsync(SeedOptions options, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentException.ThrowIfNullOrWhiteSpace(options.DataRootPath);

        Directory.CreateDirectory(options.DataRootPath);
        string hrtfDir = Path.Combine(options.DataRootPath, "hrtf");
        string roomsDir = Path.Combine(options.DataRootPath, "rooms");
        string anechoicsDir = Path.Combine(options.DataRootPath, "anechoics");
        Directory.CreateDirectory(hrtfDir);
        Directory.CreateDirectory(roomsDir);
        Directory.CreateDirectory(anechoicsDir);

        int usersAdded = await SeedUsersAndHrtfsAsync(options, hrtfDir, cancellationToken).ConfigureAwait(false);
        (int materialsAdded, int roomsAdded) = await SeedMaterialsAndRoomsAsync(options, roomsDir, cancellationToken)
            .ConfigureAwait(false);
        int sourcesAdded = await SeedAnechoicSourcesAsync(options, anechoicsDir, cancellationToken)
            .ConfigureAwait(false);

        return new SeedSummary(usersAdded, materialsAdded, roomsAdded, sourcesAdded);
    }

    private async Task<int> SeedUsersAndHrtfsAsync(
        SeedOptions options,
        string hrtfDir,
        CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(options.HrtfCatalogManifestPath))
        {
            string? bundledHrtfDir = Path.GetDirectoryName(options.HrtfCatalogManifestPath);
            CopyMissingSofaFiles(bundledHrtfDir, hrtfDir);
        }

        if (!string.IsNullOrWhiteSpace(options.LegacyAssetsRootPath))
        {
            CopyMissingSofaFiles(Path.Combine(options.LegacyAssetsRootPath, "hrtf"), hrtfDir);
        }

        List<HrtfCatalogEntry> catalog = LoadCatalog(options.HrtfCatalogManifestPath);
        int added = 0;

        foreach (HrtfCatalogEntry entry in catalog)
        {
            string sofaPath = Path.Combine(hrtfDir, entry.FileName);
            if (!File.Exists(sofaPath) || !_sofaValidator.Validate(sofaPath).IsValid)
            {
                continue;
            }

            UserProfile? existing = await _userRepository.GetByNameAsync(entry.DisplayName, cancellationToken)
                .ConfigureAwait(false);
            if (existing is not null)
            {
                continue;
            }

            bool hasDefault = await _userRepository.GetDefaultAsync(cancellationToken).ConfigureAwait(false) is not null;
            UserProfile profile = new(
                Guid.NewGuid(),
                entry.DisplayName,
                sofaPath,
                entry.DisplayName,
                headphoneEqProfile: null,
                isDefault: entry.IsDefault && !hasDefault);

            await _userRepository.AddAsync(profile, cancellationToken).ConfigureAwait(false);
            added++;
        }

        // Indexer également d'éventuels fichiers .sofa supplémentaires déjà présents dans data/hrtf.
        foreach (string sofaPath in Directory.EnumerateFiles(hrtfDir, "*.sofa"))
        {
            if (!_sofaValidator.Validate(sofaPath).IsValid)
            {
                continue;
            }

            string fileName = Path.GetFileName(sofaPath);
            if (catalog.Any(c => string.Equals(c.FileName, fileName, StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            string displayName = Path.GetFileNameWithoutExtension(sofaPath);
            if (await _userRepository.GetByNameAsync(displayName, cancellationToken).ConfigureAwait(false) is not null)
            {
                continue;
            }

            bool hasDefault = await _userRepository.GetDefaultAsync(cancellationToken).ConfigureAwait(false) is not null;
            UserProfile profile = new(
                Guid.NewGuid(),
                displayName,
                sofaPath,
                displayName,
                headphoneEqProfile: null,
                isDefault: !hasDefault);

            await _userRepository.AddAsync(profile, cancellationToken).ConfigureAwait(false);
            added++;
        }

        return added;
    }

    private async Task<(int MaterialsAdded, int RoomsAdded)> SeedMaterialsAndRoomsAsync(
        SeedOptions options,
        string roomsDir,
        CancellationToken cancellationToken)
    {
        string? bundledRoomsDir = ResolveBundledRoomsDir(options);
        string? soundstageDir = !string.IsNullOrWhiteSpace(options.LegacyAssetsRootPath)
            ? Path.Combine(options.LegacyAssetsRootPath, "soundstage")
            : null;
        if (soundstageDir is not null && !Directory.Exists(soundstageDir))
        {
            soundstageDir = null;
        }

        if (bundledRoomsDir is null && soundstageDir is null)
        {
            return (0, 0);
        }

        int materialsAdded = 0;
        string? srcMaterials = ResolveExistingFile(
            bundledRoomsDir is not null ? Path.Combine(bundledRoomsDir, "materials.glb") : null,
            soundstageDir is not null ? Path.Combine(soundstageDir, "materials.glb") : null);
        string? targetMaterialsPath = null;

        if (srcMaterials is not null)
        {
            targetMaterialsPath = Path.Combine(roomsDir, "materials.glb");
            CopyIfMissingOrUpdated(srcMaterials, targetMaterialsPath);

            IReadOnlyList<AcousticMaterial> loadedMaterials = _geometryLoader.LoadMaterialCatalog(targetMaterialsPath);
            int beforeCount = (await _materialRepository.GetAllAsync(cancellationToken).ConfigureAwait(false)).Count;
            await _materialRepository.UpsertRangeAsync(loadedMaterials, cancellationToken).ConfigureAwait(false);
            int afterCount = (await _materialRepository.GetAllAsync(cancellationToken).ConfigureAwait(false)).Count;
            materialsAdded = Math.Max(0, afterCount - beforeCount);
        }

        Room? legacyStudio = await _roomRepository.GetByNameAsync("Studio", cancellationToken).ConfigureAwait(false);
        if (legacyStudio is { IsSeeded: true })
        {
            await _roomRepository.DeleteAsync(legacyStudio.Id, cancellationToken).ConfigureAwait(false);
        }

        int roomsAdded = 0;
        foreach (string srcRoom in EnumerateAcousticRoomFiles(bundledRoomsDir, soundstageDir))
        {
            string fileName = Path.GetFileName(srcRoom);
            string dstRoom = Path.Combine(roomsDir, fileName);
            CopyIfMissingOrUpdated(srcRoom, dstRoom);

            AcousticRoomGeometry geometry = _geometryLoader.LoadRoomGeometry(dstRoom);
            string roomName = string.IsNullOrWhiteSpace(geometry.RoomName)
                ? Path.GetFileNameWithoutExtension(dstRoom)
                : geometry.RoomName;
            if (string.Equals(roomName, "Studio", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            string resolvedVisualPath = dstRoom;
            if (bundledRoomsDir is not null)
            {
                string srcVisual = Path.Combine(bundledRoomsDir, $"{roomName}_visual.glb");
                if (File.Exists(srcVisual))
                {
                    string dstVisual = Path.Combine(roomsDir, $"{roomName}_visual.glb");
                    CopyIfMissingOrUpdated(srcVisual, dstVisual);
                    resolvedVisualPath = dstVisual;
                }
            }

            Room? existing = await _roomRepository.GetByNameAsync(roomName, cancellationToken).ConfigureAwait(false);
            if (existing is not null)
            {
                if (existing.IsSeeded &&
                    !string.Equals(existing.VisualModelPath, resolvedVisualPath, StringComparison.OrdinalIgnoreCase))
                {
                    existing.UpdateGeometryMetrics(
                        resolvedVisualPath,
                        existing.AcousticModelPath,
                        existing.MaterialsCatalogPath,
                        existing.SurfaceCount,
                        existing.TriangleCount,
                        existing.ApproximateVolumeM3,
                        existing.TotalSurfaceAreaM2,
                        existing.Bounds);
                    await _roomRepository.UpdateAsync(existing, cancellationToken).ConfigureAwait(false);
                }

                continue;
            }

            Room room = new(
                Guid.NewGuid(),
                geometry.LegacyRoomId,
                roomName,
                $"Salle seedée depuis {fileName}",
                resolvedVisualPath,
                dstRoom,
                targetMaterialsPath,
                geometry.Surfaces.Count,
                geometry.TotalTriangleCount,
                geometry.ApproximateVolumeM3,
                geometry.TotalSurfaceAreaM2,
                geometry.Bounds,
                isSeeded: true);

            await _roomRepository.AddAsync(room, cancellationToken).ConfigureAwait(false);
            roomsAdded++;
        }

        return (materialsAdded, roomsAdded);
    }

    private static void CopyMissingSofaFiles(string? sourceDir, string destinationDir)
    {
        if (string.IsNullOrWhiteSpace(sourceDir) || !Directory.Exists(sourceDir))
        {
            return;
        }

        foreach (string srcSofa in Directory.EnumerateFiles(sourceDir, "*.sofa"))
        {
            string dstSofa = Path.Combine(destinationDir, Path.GetFileName(srcSofa));
            if (!File.Exists(dstSofa))
            {
                File.Copy(srcSofa, dstSofa);
            }
        }
    }

    private static string? ResolveBundledRoomsDir(SeedOptions options)
    {
        if (!string.IsNullOrWhiteSpace(options.VisualRoomsRootPath) &&
            Directory.Exists(options.VisualRoomsRootPath))
        {
            return options.VisualRoomsRootPath;
        }

        if (!string.IsNullOrWhiteSpace(options.HrtfCatalogManifestPath))
        {
            string? manifestDir = Path.GetDirectoryName(options.HrtfCatalogManifestPath);
            if (!string.IsNullOrWhiteSpace(manifestDir))
            {
                string candidate = Path.GetFullPath(Path.Combine(manifestDir, "..", "rooms"));
                if (Directory.Exists(candidate))
                {
                    return candidate;
                }
            }
        }

        return null;
    }

    private static string? ResolveExistingFile(params string?[] candidates)
        => candidates.FirstOrDefault(path => !string.IsNullOrWhiteSpace(path) && File.Exists(path));

    private static IEnumerable<string> EnumerateAcousticRoomFiles(string? bundledRoomsDir, string? soundstageDir)
    {
        HashSet<string> seenFileNames = new(StringComparer.OrdinalIgnoreCase);
        string?[] searchDirs =
        [
            bundledRoomsDir,
            soundstageDir is not null ? Path.Combine(soundstageDir, "rooms") : null,
        ];

        foreach (string? dir in searchDirs)
        {
            if (string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir))
            {
                continue;
            }

            foreach (string path in Directory.EnumerateFiles(dir, "*.glb"))
            {
                string fileName = Path.GetFileName(path);
                if (string.Equals(fileName, "materials.glb", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(fileName, "Studio.glb", StringComparison.OrdinalIgnoreCase) ||
                    fileName.EndsWith("_visual.glb", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (seenFileNames.Add(fileName))
                {
                    yield return path;
                }
            }
        }
    }

    private static void CopyIfMissingOrUpdated(string sourcePath, string destinationPath)
    {
        FileInfo srcInfo = new(sourcePath);
        FileInfo dstInfo = new(destinationPath);
        if (!dstInfo.Exists ||
            dstInfo.Length != srcInfo.Length ||
            srcInfo.LastWriteTimeUtc > dstInfo.LastWriteTimeUtc)
        {
            File.Copy(sourcePath, destinationPath, overwrite: true);
        }
    }

    private async Task<int> SeedAnechoicSourcesAsync(
        SeedOptions options,
        string anechoicsDir,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(options.LegacyAssetsRootPath))
        {
            return 0;
        }

        string legacyAnechoicsDir = Path.Combine(options.LegacyAssetsRootPath, "soundstage", "anechoics");
        if (!Directory.Exists(legacyAnechoicsDir))
        {
            return 0;
        }

        int added = 0;

        string phenicxZipPath = Path.Combine(legacyAnechoicsDir, "PHENICX-Anechoic_1.zip");
        if (File.Exists(phenicxZipPath))
        {
            added += await SeedPhenicxZipAsync(phenicxZipPath, anechoicsDir, cancellationToken).ConfigureAwait(false);
        }

        foreach (string srcWav in Directory.EnumerateFiles(legacyAnechoicsDir, "*.wav"))
        {
            string dstWav = Path.Combine(anechoicsDir, Path.GetFileName(srcWav));
            if (!File.Exists(dstWav))
            {
                File.Copy(srcWav, dstWav);
            }

            if (await _sourceRepository.GetByAudioFilePathAsync(dstWav, cancellationToken).ConfigureAwait(false) is not null)
            {
                continue;
            }

            AudioFormatInfo format = _wavReader.ReadMetadata(dstWav);
            string baseName = Path.GetFileNameWithoutExtension(dstWav);
            AudioSource source = new(
                Guid.NewGuid(),
                baseName,
                dstWav,
                visualModelPath: null,
                category: "Solo / Reference",
                workGroup: null,
                instrumentType: InferInstrumentType(baseName),
                format,
                isSeeded: true);

            await _sourceRepository.AddAsync(source, cancellationToken).ConfigureAwait(false);
            added++;
        }

        return added;
    }

    private async Task<int> SeedPhenicxZipAsync(
        string zipPath,
        string anechoicsDir,
        CancellationToken cancellationToken)
    {
        int added = 0;
        string phenicxOutDir = Path.GetFullPath(Path.Combine(anechoicsDir, "phenicx"));
        Directory.CreateDirectory(phenicxOutDir);
        string phenicxPrefix = phenicxOutDir.EndsWith(Path.DirectorySeparatorChar)
            ? phenicxOutDir
            : phenicxOutDir + Path.DirectorySeparatorChar;
        char[] invalidFileChars = Path.GetInvalidFileNameChars();

        using ZipArchive archive = ZipFile.OpenRead(zipPath);
        foreach (ZipArchiveEntry entry in archive.Entries)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (!entry.FullName.EndsWith(".wav", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            // Format attendu : PHENICX-Anechoic/audio/<work>/<track>.wav
            string[] segments = entry.FullName.Split('/', StringSplitOptions.RemoveEmptyEntries);
            if (segments.Length < 4 || !string.Equals(segments[1], "audio", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            string workRaw = segments[2];
            string fileName = segments[^1];
            if (string.IsNullOrWhiteSpace(workRaw) ||
                string.IsNullOrWhiteSpace(fileName) ||
                workRaw is "." or ".." ||
                fileName is "." or ".." ||
                workRaw.Contains("..", StringComparison.Ordinal) ||
                fileName.Contains("..", StringComparison.Ordinal) ||
                workRaw.IndexOfAny(invalidFileChars) >= 0 ||
                fileName.IndexOfAny(invalidFileChars) >= 0)
            {
                continue;
            }

            string workGroup = CultureInfo.InvariantCulture.TextInfo.ToTitleCase(workRaw.ToLowerInvariant());

            string workDir = Path.GetFullPath(Path.Combine(phenicxOutDir, workRaw.ToLowerInvariant()));
            string targetPath = Path.GetFullPath(Path.Combine(workDir, fileName));
            if (!targetPath.StartsWith(phenicxPrefix, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            Directory.CreateDirectory(workDir);
            if (!File.Exists(targetPath))
            {
                entry.ExtractToFile(targetPath, overwrite: false);
            }

            if (await _sourceRepository.GetByAudioFilePathAsync(targetPath, cancellationToken).ConfigureAwait(false) is not null)
            {
                continue;
            }

            AudioFormatInfo format = _wavReader.ReadMetadata(targetPath);
            string trackBase = Path.GetFileNameWithoutExtension(fileName);
            string instrument = InferInstrumentType(trackBase);
            string category = InferInstrumentFamily(instrument);

            AudioSource source = new(
                Guid.NewGuid(),
                $"{workGroup} — {trackBase}",
                targetPath,
                visualModelPath: null,
                category,
                workGroup,
                instrument,
                format,
                isSeeded: true);

            await _sourceRepository.AddAsync(source, cancellationToken).ConfigureAwait(false);
            added++;
        }

        return added;
    }

    private static List<HrtfCatalogEntry> LoadCatalog(string? manifestPath)
    {
        if (string.IsNullOrWhiteSpace(manifestPath) || !File.Exists(manifestPath))
        {
            return [];
        }

        string json = File.ReadAllText(manifestPath);
        return JsonSerializer.Deserialize<List<HrtfCatalogEntry>>(json, JsonOptions) ?? [];
    }

    private static string InferInstrumentType(string name)
    {
        string lower = name.ToLowerInvariant();
        if (lower.Contains("doublebass", StringComparison.Ordinal)) return "doublebass";
        if (lower.Contains("violin", StringComparison.Ordinal)) return "violin";
        if (lower.Contains("viola", StringComparison.Ordinal)) return "viola";
        if (lower.Contains("cello", StringComparison.Ordinal) || lower.Contains("violoncelle", StringComparison.Ordinal))
            return "cello";
        if (lower.Contains("flute", StringComparison.Ordinal)) return "flute";
        if (lower.Contains("oboe", StringComparison.Ordinal)) return "oboe";
        if (lower.Contains("clarinet", StringComparison.Ordinal)) return "clarinet";
        if (lower.Contains("bassoon", StringComparison.Ordinal)) return "bassoon";
        if (lower.Contains("horn", StringComparison.Ordinal)) return "horn";
        if (lower.Contains("trumpet", StringComparison.Ordinal)) return "trumpet";
        if (lower.Contains("voice", StringComparison.Ordinal) || lower.Contains("droits", StringComparison.Ordinal))
            return "voice";
        return "instrument";
    }

    private static string InferInstrumentFamily(string instrumentType)
        => instrumentType switch
        {
            "violin" or "viola" or "cello" or "doublebass" => "Strings",
            "flute" or "oboe" or "clarinet" or "bassoon" => "Woodwinds",
            "horn" or "trumpet" => "Brass",
            "voice" => "Voice",
            _ => "Orchestra",
        };

    private sealed class HrtfCatalogEntry
    {
        [JsonPropertyName("displayName")]
        public string DisplayName { get; init; } = string.Empty;

        [JsonPropertyName("fileName")]
        public string FileName { get; init; } = string.Empty;

        [JsonPropertyName("isDefault")]
        public bool IsDefault { get; init; }
    }
}
