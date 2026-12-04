using System.Globalization;
using System.IO.Compression;
using Auralizer.Application.Ports;
using Auralizer.Domain.Entities;
using Auralizer.Domain.ValueObjects;

namespace Auralizer.Infrastructure.Seeding;

/// <summary>
/// Extrait et indexe de façon sécurisée (anti Zip-Slip) les archives de concerts multipistes (.zip) contenant des pistes .wav.
/// </summary>
public sealed class ConcertArchiveImporter(
    IAudioSourceRepository sourceRepository,
    IWavMetadataReader wavReader) : IConcertArchiveImporter
{
    private readonly IAudioSourceRepository _sourceRepository =
        sourceRepository ?? throw new ArgumentNullException(nameof(sourceRepository));

    private readonly IWavMetadataReader _wavReader =
        wavReader ?? throw new ArgumentNullException(nameof(wavReader));

    public async Task<int> ImportZipAsync(
        string zipFilePath,
        string targetAnechoicsDir,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(zipFilePath);
        ArgumentException.ThrowIfNullOrWhiteSpace(targetAnechoicsDir);

        if (!File.Exists(zipFilePath))
        {
            throw new FileNotFoundException("Archive de concert introuvable.", zipFilePath);
        }

        string baseOutDir = Path.GetFullPath(targetAnechoicsDir);
        Directory.CreateDirectory(baseOutDir);
        string outPrefix = baseOutDir.EndsWith(Path.DirectorySeparatorChar)
            ? baseOutDir
            : baseOutDir + Path.DirectorySeparatorChar;
        char[] invalidFileChars = Path.GetInvalidFileNameChars();
        string archiveFallbackWork = SanitizeFolderToken(Path.GetFileNameWithoutExtension(zipFilePath), invalidFileChars);

        int added = 0;
        using ZipArchive archive = ZipFile.OpenRead(zipFilePath);
        foreach (ZipArchiveEntry entry in archive.Entries)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (string.IsNullOrWhiteSpace(entry.Name) ||
                !entry.FullName.EndsWith(".wav", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            string[] segments = entry.FullName.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries);
            if (segments.Length == 0 ||
                segments.Any(s => string.Equals(s, "__MACOSX", StringComparison.OrdinalIgnoreCase) ||
                                  s is "." or ".." ||
                                  s.Contains("..", StringComparison.Ordinal) ||
                                  s.IndexOfAny(invalidFileChars) >= 0))
            {
                continue;
            }

            string fileName = segments[^1];
            if (string.IsNullOrWhiteSpace(fileName))
            {
                continue;
            }

            string subRoot = baseOutDir;
            string workRaw;
            if (segments.Length >= 4 && string.Equals(segments[1], "audio", StringComparison.OrdinalIgnoreCase))
            {
                workRaw = segments[2];
                subRoot = Path.GetFullPath(Path.Combine(baseOutDir, "phenicx"));
            }
            else if (segments.Length >= 2)
            {
                workRaw = segments[^2];
            }
            else
            {
                workRaw = archiveFallbackWork;
            }

            if (string.IsNullOrWhiteSpace(workRaw))
            {
                workRaw = "concert";
            }

            string workDir = Path.GetFullPath(Path.Combine(subRoot, workRaw.ToLowerInvariant()));
            string targetPath = Path.GetFullPath(Path.Combine(workDir, fileName));
            if (!targetPath.StartsWith(outPrefix, StringComparison.OrdinalIgnoreCase))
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
            string workGroup = CultureInfo.InvariantCulture.TextInfo.ToTitleCase(workRaw.ToLowerInvariant());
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
                isSeeded: false);

            await _sourceRepository.AddAsync(source, cancellationToken).ConfigureAwait(false);
            added++;
        }

        return added;
    }

    internal static string InferInstrumentType(string name)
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

    internal static string InferInstrumentFamily(string instrumentType)
        => instrumentType switch
        {
            "violin" or "viola" or "cello" or "doublebass" => "Strings",
            "flute" or "oboe" or "clarinet" or "bassoon" => "Woodwinds",
            "horn" or "trumpet" => "Brass",
            "voice" => "Voice",
            _ => "Orchestra",
        };

    private static string SanitizeFolderToken(string raw, char[] invalidFileChars)
    {
        string cleaned = new(raw.Where(c => !invalidFileChars.Contains(c) && c != '.').ToArray());
        return string.IsNullOrWhiteSpace(cleaned) ? "concert" : cleaned.Trim();
    }
}
