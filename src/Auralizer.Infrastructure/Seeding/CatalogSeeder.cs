using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Auralizer.Application.Ports;
using Auralizer.Domain.Acoustics;
using Auralizer.Domain.Entities;
using Auralizer.Domain.ValueObjects;

namespace Auralizer.Infrastructure.Seeding;

/// <summary>
/// Initialise de manière idempotente la base locale SQLite depuis les assets embarqués (HRTF, matériaux, salles glTF)
/// et indexe automatiquement les fichiers .sofa, .wav et archives .zip déposés dans data/.
/// </summary>
public sealed class CatalogSeeder(
    IUserProfileRepository userRepository,
    IAcousticMaterialRepository materialRepository,
    IRoomRepository roomRepository,
    IAudioSourceRepository sourceRepository,
    IRoomGeometryLoader geometryLoader,
    ISofaValidator sofaValidator,
    IWavMetadataReader wavReader,
    IConcertArchiveImporter archiveImporter) : IDataSeeder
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

    private readonly IConcertArchiveImporter _archiveImporter =
        archiveImporter ?? throw new ArgumentNullException(nameof(archiveImporter));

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
        int sourcesAdded = await SeedAnechoicSourcesAsync(anechoicsDir, cancellationToken).ConfigureAwait(false);

        return new SeedSummary(usersAdded, materialsAdded, roomsAdded, sourcesAdded);
    }

    private async Task<int> SeedUsersAndHrtfsAsync(
        SeedOptions options,
        string hrtfDir,
        CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(options.HrtfCatalogManifestPath))
        {
            CopyMissingSofaFiles(Path.GetDirectoryName(options.HrtfCatalogManifestPath), hrtfDir);
        }

        List<HrtfCatalogEntry> catalog = LoadCatalog(options.HrtfCatalogManifestPath);
        IReadOnlyList<UserProfile> existingUsers = await _userRepository.GetAllAsync(cancellationToken).ConfigureAwait(false);
        HashSet<string> knownNames = existingUsers
            .Select(u => u.Name)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        HashSet<string> knownSofaFiles = existingUsers
            .Select(u => Path.GetFileName(u.HrtfFilePath))
            .Where(n => !string.IsNullOrWhiteSpace(n))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        bool hasDefault = existingUsers.Any(u => u.IsDefault);
        int added = 0;

        foreach (HrtfCatalogEntry entry in catalog)
        {
            string sofaPath = Path.Combine(hrtfDir, entry.FileName);
            if (!File.Exists(sofaPath) || !_sofaValidator.Validate(sofaPath).IsValid)
            {
                continue;
            }

            if (knownNames.Contains(entry.DisplayName) || knownSofaFiles.Contains(entry.FileName))
            {
                continue;
            }

            bool isDefault = entry.IsDefault && !hasDefault;
            UserProfile profile = new(
                Guid.NewGuid(),
                entry.DisplayName,
                sofaPath,
                entry.DisplayName,
                headphoneEqProfile: null,
                isDefault: isDefault);

            await _userRepository.AddAsync(profile, cancellationToken).ConfigureAwait(false);
            knownNames.Add(entry.DisplayName);
            knownSofaFiles.Add(entry.FileName);
            hasDefault |= isDefault;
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
            string displayName = Path.GetFileNameWithoutExtension(sofaPath);
            if (knownSofaFiles.Contains(fileName) || knownNames.Contains(displayName))
            {
                continue;
            }

            bool isDefault = !hasDefault;
            UserProfile profile = new(
                Guid.NewGuid(),
                displayName,
                sofaPath,
                displayName,
                headphoneEqProfile: null,
                isDefault: isDefault);

            await _userRepository.AddAsync(profile, cancellationToken).ConfigureAwait(false);
            knownNames.Add(displayName);
            knownSofaFiles.Add(fileName);
            hasDefault |= isDefault;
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
        if (bundledRoomsDir is null)
        {
            return (0, 0);
        }

        int materialsAdded = 0;
        string srcMaterials = Path.Combine(bundledRoomsDir, "materials.glb");
        string? targetMaterialsPath = null;

        if (File.Exists(srcMaterials))
        {
            targetMaterialsPath = Path.Combine(roomsDir, "materials.glb");
            CopyIfMissingOrUpdated(srcMaterials, targetMaterialsPath);

            IReadOnlyList<AcousticMaterial> loadedMaterials = _geometryLoader.LoadMaterialCatalog(targetMaterialsPath);
            int beforeCount = (await _materialRepository.GetAllAsync(cancellationToken).ConfigureAwait(false)).Count;
            await _materialRepository.UpsertRangeAsync(loadedMaterials, cancellationToken).ConfigureAwait(false);
            int afterCount = (await _materialRepository.GetAllAsync(cancellationToken).ConfigureAwait(false)).Count;
            materialsAdded = Math.Max(0, afterCount - beforeCount);
        }

        Room? excludedStudio = await _roomRepository.GetByNameAsync("Studio", cancellationToken).ConfigureAwait(false);
        if (excludedStudio is { IsSeeded: true })
        {
            await _roomRepository.DeleteAsync(excludedStudio.Id, cancellationToken).ConfigureAwait(false);
        }

        int roomsAdded = 0;
        foreach (string srcRoom in EnumerateAcousticRoomFiles(bundledRoomsDir))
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
            string srcVisual = Path.Combine(bundledRoomsDir, $"{roomName}_visual.glb");
            if (File.Exists(srcVisual))
            {
                string dstVisual = Path.Combine(roomsDir, $"{roomName}_visual.glb");
                CopyIfMissingOrUpdated(srcVisual, dstVisual);
                resolvedVisualPath = dstVisual;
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
                geometry.CatalogRoomId,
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

    private async Task<int> SeedAnechoicSourcesAsync(string anechoicsDir, CancellationToken cancellationToken)
    {
        if (!Directory.Exists(anechoicsDir))
        {
            return 0;
        }

        int added = 0;

        foreach (string zipPath in Directory.EnumerateFiles(anechoicsDir, "*.zip"))
        {
            added += await _archiveImporter.ImportZipAsync(zipPath, anechoicsDir, cancellationToken).ConfigureAwait(false);
        }

        foreach (string wavPath in Directory.EnumerateFiles(anechoicsDir, "*.wav", SearchOption.AllDirectories))
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (await _sourceRepository.GetByAudioFilePathAsync(wavPath, cancellationToken).ConfigureAwait(false) is not null)
            {
                continue;
            }

            AudioFormatInfo format = _wavReader.ReadMetadata(wavPath);
            string baseName = Path.GetFileNameWithoutExtension(wavPath);
            string parentDir = Path.GetDirectoryName(wavPath) ?? anechoicsDir;
            bool isRootSolo = string.Equals(
                Path.GetFullPath(parentDir),
                Path.GetFullPath(anechoicsDir),
                StringComparison.OrdinalIgnoreCase);

            string instrument = ConcertArchiveImporter.InferInstrumentType(baseName);
            string? workGroup = null;
            string displayName = baseName;
            string category = "Solo / Reference";

            if (!isRootSolo)
            {
                string folderName = Path.GetFileName(parentDir);
                workGroup = CultureInfo.InvariantCulture.TextInfo.ToTitleCase(folderName.ToLowerInvariant());
                displayName = $"{workGroup} — {baseName}";
                category = ConcertArchiveImporter.InferInstrumentFamily(instrument);
            }

            AudioSource source = new(
                Guid.NewGuid(),
                displayName,
                wavPath,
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
        if (!string.IsNullOrWhiteSpace(options.BundledRoomsRootPath) &&
            Directory.Exists(options.BundledRoomsRootPath))
        {
            return options.BundledRoomsRootPath;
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

    private static IEnumerable<string> EnumerateAcousticRoomFiles(string bundledRoomsDir)
    {
        foreach (string path in Directory.EnumerateFiles(bundledRoomsDir, "*.glb"))
        {
            string fileName = Path.GetFileName(path);
            if (string.Equals(fileName, "materials.glb", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(fileName, "Studio.glb", StringComparison.OrdinalIgnoreCase) ||
                fileName.EndsWith("_visual.glb", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            yield return path;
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

    private static List<HrtfCatalogEntry> LoadCatalog(string? manifestPath)
    {
        if (string.IsNullOrWhiteSpace(manifestPath) || !File.Exists(manifestPath))
        {
            return [];
        }

        string json = File.ReadAllText(manifestPath);
        return JsonSerializer.Deserialize<List<HrtfCatalogEntry>>(json, JsonOptions) ?? [];
    }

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
